"""Fixed UDP device trials in disposable Linux network namespaces only."""
from contextlib import contextmanager, ExitStack
import ctypes
import errno
import json
import os
from pathlib import Path
import select
import shutil
import socket
import subprocess
import sys
import time

ROLES = ('manager', 'critical', 'guest')
RATES = ('1mbit', '2mbit')


class Unavailable(Exception):
    pass


def authorize(role, profile):
    if (type(role) is not str or role != 'guest' or type(profile) is not str
            or profile not in (*RATES, 'block')):
        raise PermissionError('Only fixed guest profiles are permitted')


def isolate():
    path = '/proc/self/ns/net'
    before = os.stat(path).st_ino
    if ctypes.CDLL(None).unshare(0x40000000):  # CLONE_NEWNET
        raise Unavailable('Cannot create a network namespace')
    if before == os.stat(path).st_ino or socket.if_nameindex() != [(1, 'lo')]:
        raise RuntimeError('Expected a new loopback-only namespace')


@contextmanager
def watchdog(restore, seconds):
    """The child restores on explicit release, parent exit or deadline."""
    reader, writer = os.pipe()
    pid = os.fork()
    if not pid:
        os.close(writer)
        try:
            select.select([reader], [], [], seconds)
            restore()
        except BaseException:
            os._exit(1)
        os._exit(0)
    os.close(reader)
    try:
        yield
    finally:
        os.close(writer)
        if os.waitpid(pid, 0)[1]:
            raise RuntimeError('Recovery not confirmed')


def run(*args, check=True):
    return subprocess.run(args, capture_output=True, text=True, timeout=3, check=check,
                          env={**os.environ, 'LC_ALL': 'C'})


def endpoint(index, side):
    return f'192.0.2.{index * 4 + side}', 9000


def configure(index, side):
    name = ROLES[index] if side == 1 else 'peer' + str(index)
    here, other = endpoint(index, side), endpoint(index, 3 - side)
    run('ip', 'addr', 'add', here[0] + '/30', 'dev', name)
    run('ip', 'link', 'set', name, 'up')
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(here)
    sock.connect(other)
    return sock


@contextmanager
def links():
    # Only the child ever enters the second namespace. Neither process
    # retains an fd for the original host network.
    isolate()
    control, peer = socket.socketpair()
    control.settimeout(8)
    pid = os.fork()
    if not pid:
        control.close()
        try:
            isolate()
            peer.sendall(b'R')
            if peer.recv(1) != b'G':
                os._exit(0)
            sockets = [configure(i, 2) for i in range(len(ROLES))]
            peer.sendall(b'Y')
            while True:
                ready = select.select([peer, *sockets], [], [], 30)[0]
                if not ready or peer in ready:
                    os._exit(0)
                for sock in ready:
                    sock.send(sock.recv(1500))
        except BaseException:
            os._exit(1)
    peer.close()
    with control, ExitStack() as stack:
        try:
            if control.recv(1) != b'R':
                raise RuntimeError('Peer namespace failed')
            clients = {}
            for i, role in enumerate(ROLES):
                name = 'peer' + str(i)
                result = run('ip', 'link', 'add', role, 'type', 'veth',
                             'peer', 'name', name, check=False)
                if result.returncode and 'Operation not supported' in result.stderr:
                    raise Unavailable('Virtual Ethernet unavailable')
                result.check_returncode()
                run('ip', 'link', 'set', name, 'netns', str(pid))
                clients[role] = stack.enter_context(configure(i, 1))
            control.sendall(b'G')
            if control.recv(1) != b'Y':
                raise RuntimeError('Peer setup failed')
            yield clients
        finally:
            control.close()
            if os.waitpid(pid, 0)[1]:
                raise RuntimeError('Peer failed')


def reachable(sock):
    data = os.urandom(8)
    end = time.monotonic() + .5
    try:
        sock.send(data)
        while (remaining := end - time.monotonic()) > 0:
            sock.settimeout(remaining)
            if sock.recv(1500) == data:
                return True
    except TimeoutError:
        pass
    except OSError as exc:
        if exc.errno not in (errno.ENETUNREACH, errno.ENETDOWN, errno.EHOSTUNREACH):
            raise
    return False


def verify(clients, blocked=False):
    for role, sock in clients.items():
        if reachable(sock) != (role != 'guest' or not blocked):
            raise RuntimeError(f'Unexpected reachability for {role}')


def rate(sock):
    # 160 kB in bounded batches to avoid UDP queue overflow.
    start = time.monotonic()
    for i in range(10):
        packet = bytes([i]) * 1000
        for _ in range(16):
            sock.send(packet)
        sock.settimeout(2)
        for _ in range(16):
            if sock.recv(1500) != packet:
                raise RuntimeError('Unexpected packet')
    return round(1.28 / (time.monotonic() - start), 3)


def trial():
    with links() as clients:
        verify(clients)
        for expiry in (False, True):
            authorize('guest', 'block')
            run('ip', 'link', 'set', 'guest', 'down')
            with watchdog(lambda: run('ip', 'link', 'set', 'guest', 'up'), 2):
                verify(clients, blocked=True)
                if expiry:
                    time.sleep(2.2)
                    verify(clients)
            verify(clients)
            print(json.dumps(dict(profile='block', recovery='expiry' if expiry else 'manual',
                                  verified=True)), flush=True)

        guest = clients['guest']
        for profile in RATES:
            authorize('guest', profile)
            before = rate(guest)
            for args in [('tbf', 'rate', profile, 'burst', '8kb', 'latency', '300ms'),
                         ('fq', 'maxrate', profile)]:
                result = run('tc', 'qdisc', 'add', 'dev', 'guest', 'root', *args, check=False)
                if not result.returncode:
                    break
                if not any(msg in result.stderr for msg in
                           ('qdisc kind is unknown', 'Operation not supported',
                            'No such file or directory')):
                    result.check_returncode()
                print(json.dumps(dict(profile=profile, queue=args[0], available=False)))
            else:
                continue
            with watchdog(lambda: run('tc', 'qdisc', 'del', 'dev', 'guest', 'root'), 6):
                verify(clients)
                measured = rate(guest)
                verify(clients)
                if args[0] not in run('tc', 'qdisc', 'show', 'dev', 'guest').stdout:
                    raise RuntimeError('Queue expired during measurement')
            if 'noqueue' not in run('tc', 'qdisc', 'show', 'dev', 'guest').stdout:
                raise RuntimeError('Queue restoration failed')
            verify(clients)
            after = rate(guest)
            target = int(profile[0])
            if not (.6 * target <= measured <= 1.25 * target < min(before, after)):
                raise RuntimeError(f'Unexpected rates {before}, {measured}, {after}')
            print(json.dumps(dict(profile=profile, queue=args[0], aggregate=args[0] == 'tbf',
                                  before_mbps=before, limited_mbps=measured, restored_mbps=after)))


if __name__ == '__main__':
    try:
        if len(sys.argv) == 1:
            if sys.platform != 'linux':
                raise Unavailable('Linux required')
            if not all(shutil.which(tool) for tool in ('unshare', 'ip', 'tc')):
                raise Unavailable('Requires unshare and iproute2')
            if run('unshare', '-Ur', 'true', check=False).returncode:
                raise Unavailable('User namespaces unavailable')
            subprocess.run(['unshare', '-Ur', sys.executable, str(Path(__file__).resolve()),
                            '--isolated'], check=True, timeout=35)
        elif sys.argv[1:] == ['--isolated']:
            trial()
        else:
            sys.exit('No arguments allowed')
    except Unavailable as exc:
        print(json.dumps(dict(skipped=str(exc))))
