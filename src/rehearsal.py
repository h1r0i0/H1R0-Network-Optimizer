"""Isolated failure rehearsal. No transport, shell, router config or write adapter.

The synthetic value is a UI refresh interval. A separate process can recover a
pending change on timeout or immediately during simulated boot.
"""
from contextlib import contextmanager
import fcntl
import json
import math
import re
import os
from pathlib import Path
import tempfile
import time

from src.vault import Vault

CONTEXT = b'h1r0/offline-rehearsal/v1'


class RecoveryUnconfirmed(OSError):
    """Do not report success or accept another transaction after this failure."""


class Rehearsal:
    def __init__(self, directory: Path, vault: Vault, *, timeout=30):
        if type(timeout) is not int or not 1 <= timeout <= 30:
            raise ValueError('Invalid timeout')
        self.timeout = timeout
        self.recovery_unconfirmed = False
        self.root = directory
        self.vault = vault
        self.state = directory / 'fixture.bin'

    @contextmanager
    def locked(self):
        with (self.root / 'fixture.lock').open('a') as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            yield

    def load(self):
        try:
            with self.state.open('rb') as handle:
                data = handle.read(4097)
        except FileNotFoundError:
            return dict(current=10, pending=None)
        if len(data) > 4096:
            raise ValueError('Oversized fixture')
        record = json.loads(self.vault.restore(data, CONTEXT))
        self.validate(record)
        return record

    @staticmethod
    def validate(record):
        def interval(value):
            return type(value) is int and value in (1, 3, 10)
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
        blob = self.vault.seal(json.dumps(record).encode(), CONTEXT)
        path = None
        try:
            with tempfile.NamedTemporaryFile(dir=self.root, delete=False) as tmp:
                path = Path(tmp.name)
                tmp.write(blob)
                tmp.flush()
                os.fsync(tmp.fileno())
            if json.loads(self.vault.restore(path.read_bytes(), CONTEXT)) != record:
                raise ValueError('Verification failed')
            os.replace(path, self.state)
            try:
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
        if (type(seconds) is not int or seconds not in (1, 3, 10)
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
                    if online is not True or dns is not True:
                        record['current'] = tx['previous']
                else:
                    return 'pending'
                record['pending'] = None
                self.store(record, fallback=tx["previous"])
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
        with (self.root / 'observer.lock').open('a') as owner:
            fcntl.flock(owner, fcntl.LOCK_EX | fcntl.LOCK_NB)
            yield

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
        Return the capability only after durable staging. If the reply is lost,
        the observer still supervises expiry.
        """
        if not channel.poll(2):
            raise TimeoutError('No stage request')
        choice = channel.recv_bytes(2)
        if choice not in (b'1', b'3', b'10'):
            raise PermissionError('Unknown interval')
        token = self.start(int(choice), online=online, dns=dns, memory_ok=memory_ok)
        try:
            channel.send_bytes(token.encode('ascii'))
        except OSError:
            pass
        return self.supervise()
