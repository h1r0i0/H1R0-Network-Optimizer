"""Isolated failure rehearsal. No transport, shell, router config or write adapter.

The synthetic value is a UI refresh interval. A separate process can recover a
pending change on timeout or immediately during simulated boot.
"""
from contextlib import contextmanager
import errno
import json
import math
import re
import os
from pathlib import Path
import tempfile
import time

from src.vault import Vault

if os.name == 'nt':
    import msvcrt
else:
    import fcntl

CONTEXT = b'h1r0/offline-rehearsal/v1'


@contextmanager
def _exclusive(path):
    """Local, nonblocking process lock released by the OS on process exit."""
    with path.open('a+b') as lock:
        if os.name == 'nt':
            lock.seek(0)
            try:
                # Windows allows locking a range beyond the end of a file.
                msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
            except OSError as exc:
                if exc.errno not in (errno.EACCES, errno.EAGAIN, errno.EDEADLK):
                    raise
                raise BlockingIOError('Another process holds this lock') from exc
            try:
                yield
            finally:
                msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)
        else:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            yield


class RecoveryUnconfirmed(OSError):
    """Do not report success or accept another transaction after this failure."""


class Rehearsal:
    values = (1, 3, 10)
    initial = 10
    context = CONTEXT
    filename = 'fixture.bin'

    def __init__(self, directory: Path, vault: Vault, *, timeout=30):
        if type(timeout) is not int or not 1 <= timeout <= 30:
            raise ValueError('Invalid timeout')
        self.timeout = timeout
        self.recovery_unconfirmed = False
        self.root = directory
        self.vault = vault
        self.state = directory / self.filename
        self._staged = None

    @contextmanager
    def locked(self):
        with _exclusive(self.root / 'fixture.lock'):
            yield

    def load(self):
        try:
            with self.state.open('rb') as handle:
                data = handle.read(4097)
        except FileNotFoundError:
            if self._staged is not None:
                self.recovery_unconfirmed = True
                raise RecoveryUnconfirmed('Staged state disappeared') from None
            return dict(current=self.initial, pending=None)
        if len(data) > 4096:
            raise ValueError('Oversized fixture')
        record = json.loads(self.vault.restore(data, self.context))
        self.validate(record)
        return record

    @classmethod
    def validate(cls, record):
        def interval(value):
            return type(value) is int and value in cls.values
        if (type(record) is not dict or set(record) != {'current', 'pending'}
                or not interval(record['current'])):
            raise ValueError('Invalid state')
        tx = record['pending']
        if tx is None:
            return
        if (type(tx) is not dict or set(tx) != {'previous', 'token', 'expires'}
                or not interval(tx['previous']) or type(tx['token']) is not str
                or not re.fullmatch('[0-9a-f]{32}', tx['token'])
                or type(tx['expires']) not in (int, float)
                or not 0 < tx['expires'] < math.inf):
            raise ValueError('Invalid transaction')

    def store(self, record, *, fallback=None):
        self.validate(record)
        blob = self.vault.seal(json.dumps(record).encode(), self.context)
        path = None
        try:
            with tempfile.NamedTemporaryFile(dir=self.root, delete=False) as tmp:
                path = Path(tmp.name)
                tmp.write(blob)
                tmp.flush()
                os.fsync(tmp.fileno())
            if json.loads(self.vault.restore(path.read_bytes(), self.context)) != record:
                raise ValueError('Verification failed')
            os.replace(path, self.state)
            try:
                if os.name == 'nt':
                    # File flush only. Windows does not expose POSIX directory
                    # fsync here. This fixture tests process death, not power loss.
                    with self.state.open('r+b') as installed:
                        os.fsync(installed.fileno())
                else:
                    fd = os.open(self.root, os.O_DIRECTORY)
                    try:
                        os.fsync(fd)
                    finally:
                        os.close(fd)
            except (OSError, MemoryError) as failure:
                # The new name is already visible. Revert under the same
                # transaction lock, without recursively retrying a bad disk.
                if fallback is None:
                    self.recovery_unconfirmed = True
                    raise RecoveryUnconfirmed('Directory sync failed') from failure
                try:
                    self.store(dict(current=fallback, pending=None))
                except (OSError, MemoryError, ValueError) as recovery:
                    self.recovery_unconfirmed = True
                    raise RecoveryUnconfirmed('Rollback not confirmed') from recovery
                raise
        finally:
            if path is not None:
                path.unlink(missing_ok=True)

    def start(self, seconds, *, online, dns, memory_ok):
        if (type(seconds) is not int or seconds not in self.values
                or not all(v is True for v in (online, dns, memory_ok))):
            raise PermissionError('Preflight denied')
        with self.locked():
            if self.recovery_unconfirmed:
                raise RecoveryUnconfirmed('Observer requires independent recovery')
            record = self.load()
            if record['pending'] is not None:
                raise BlockingIOError('Busy')
            token = os.urandom(16).hex()
            record['pending'] = dict(previous=record['current'], token=token,
                                     expires=time.monotonic() + self.timeout)
            record['current'] = seconds
            self.store(record, fallback=record["pending"]["previous"])
            # A replacement process cannot inherit confirmation authority by
            # reading a pending transaction left by a dead observer.
            self._staged = (os.getpid(), token)
            return token

    def check(self, *, token=None, online=False, dns=False, boot=False, abort=False):
        with self.locked():
            if self.recovery_unconfirmed:
                raise RecoveryUnconfirmed('Observer requires independent recovery')
            record = self.load()
            tx = record['pending']
            if tx:
                if boot or abort or time.monotonic() >= tx['expires']:
                    record['current'] = tx['previous']
                elif type(token) is str and token == tx['token']:
                    if (online is not True or dns is not True
                            or self._staged != (os.getpid(), token)):
                        record['current'] = tx['previous']
                else:
                    return 'pending'
                record['pending'] = None
                self.store(record, fallback=tx["previous"])
                self._staged = None
            return record['current']

    def supervise(self, *, boot=False):
        """One transaction only. Run in an independent lab process after staging.

        No client heartbeat or API is required. Report lock starvation rather
        than declaring success. Never commit or repair an unauthenticated file.
        """
        stop = time.monotonic() + self.timeout + 2
        while time.monotonic() < stop:
            try:
                result = self.check(boot=boot)
            except BlockingIOError:
                pass
            else:
                if result != 'pending':
                    return result
            time.sleep(.1)
        raise TimeoutError('Recovery not confirmed')

    @contextmanager
    def observer_lease(self):
        # Distinct from the short transaction lock. The kernel releases this
        # lease when a lab observer exits, even without Python cleanup.
        with _exclusive(self.root / 'observer.lock'):
            try:
                yield
            finally:
                self._staged = None

    def recover_abandoned(self):
        """Startup hook for a replacement observer. Never preempt a live one."""
        with self.observer_lease():
            return self.supervise(boot=True)

    def serve_once(self, channel, *, online, dns, memory_ok):
        """A new observer must recover orphaned state before accepting requests."""
        with channel, self.observer_lease():
            if self.load()['pending'] is not None:
                self.supervise(boot=True)
                # Refuse the queued request. Require fresh preflight after rollback.
                raise PermissionError('Recovered abandoned change, repeat preflight')
            return self._serve(channel, online=online, dns=dns, memory_ok=memory_ok)

    def _serve(self, channel, *, online, dns, memory_ok):
        """Lab observer owns staging. The client can request only an interval.

        The private pipe carries bounded bytes, never commands, paths or keys.
        Return a receipt only after staging. This pipe cannot authorize a
        commit. Only the staging object can confirm after independent checks.
        If the reply is lost, the observer still supervises expiry.
        """
        if not channel.poll(2):
            raise TimeoutError('No stage request')
        choice = channel.recv_bytes(2)
        if choice not in tuple(str(n).encode('ascii') for n in self.values):
            raise PermissionError('Unknown interval')
        token = self.start(int(choice), online=online, dns=dns, memory_ok=memory_ok)
        try:
            channel.send_bytes(token.encode('ascii'))
        except OSError:
            pass
        return self.supervise()


class DeviceLimitTrial(Rehearsal):
    """One synthetic LAN client, Mbps. Zero means no cap.

    A separate encrypted record is the entire simulated network state.
    There is deliberately no address, device selector or live I/O adapter.
    """
    values = (0, 5, 25)
    initial = 0
    context = b'h1r0/offline-device-limit/v1'
    filename = 'device-limit.bin'

    def start(self, mbps, *, online, dns, memory_ok):
        return super().start(mbps, online=online, dns=dns, memory_ok=memory_ok)
