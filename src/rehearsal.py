"""Isolated failure rehearsal. No transport, shell, router config or write adapter.

The synthetic value is a UI refresh interval. A separate process can recover a
pending change on timeout or immediately during simulated boot.
"""
from contextlib import contextmanager
import fcntl
import json
import os
from pathlib import Path
import tempfile
import time

from src.vault import Vault

CONTEXT = b'h1r0/offline-rehearsal/v1'


class Rehearsal:
    def __init__(self, directory: Path, vault: Vault):
        self.root = directory
        self.vault = vault
        self.state = directory / 'fixture.bin'

    @contextmanager
    def locked(self):
        with (self.root / 'fixture.lock').open('a') as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            yield

    def load(self):
        if not self.state.exists():
            return dict(current=10, pending=None)
        return json.loads(self.vault.restore(self.state.read_bytes(), CONTEXT))

    def store(self, record):
        blob = self.vault.seal(json.dumps(record).encode(), CONTEXT)
        with tempfile.NamedTemporaryFile(dir=self.root, delete=False) as tmp:
            tmp.write(blob)
            tmp.flush()
            os.fsync(tmp.fileno())
        path = Path(tmp.name)
        try:
            if json.loads(self.vault.restore(path.read_bytes(), CONTEXT)) != record:
                raise ValueError('Verification failed')
            os.replace(path, self.state)
            fd = os.open(self.root, os.O_DIRECTORY)
            try:
                os.fsync(fd)
            finally:
                os.close(fd)
        finally:
            path.unlink(missing_ok=True)

    def start(self, seconds, *, online, dns, memory_ok):
        if (type(seconds) is not int or seconds not in (1, 3, 10)
                or not all(v is True for v in (online, dns, memory_ok))):
            raise PermissionError('Preflight denied')
        with self.locked():
            record = self.load()
            if record['pending'] is not None:
                raise BlockingIOError('Busy')
            token = os.urandom(16).hex()
            record['pending'] = dict(previous=record['current'], token=token,
                                     expires=time.monotonic() + 30)
            record['current'] = seconds
            self.store(record)
            return token

    def check(self, *, token=None, online=False, dns=False, boot=False, abort=False):
        with self.locked():
            record = self.load()
            tx = record['pending']
            if tx:
                if boot or abort or time.monotonic() >= tx['expires']:
                    record['current'] = tx['previous']
                elif token == tx['token']:
                    if online is not True or dns is not True:
                        record['current'] = tx['previous']
                else:
                    return 'pending'
                record['pending'] = None
                self.store(record)
            return record['current']
