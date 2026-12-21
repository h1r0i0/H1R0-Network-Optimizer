import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from src.rehearsal import Rehearsal, RecoveryUnconfirmed
from src.vault import Vault, VaultError


class Safety(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.r = Rehearsal(Path(directory.name), Vault(os.urandom(32)))
        self.ok = dict(online=True, dns=True, memory_ok=True)

    def test_denials(self):
        for flag in self.ok:
            self.assertRaises(PermissionError, self.r.start, 1, **(self.ok | {flag: False}))
        for invalid in (False, True, 0, 'wan', {}, 1.0):
            self.assertRaises(PermissionError, self.r.start, invalid, **self.ok)
        self.assertFalse(self.r.state.exists())

    def test_parallel_and_commit(self):
        with self.r.locked():
            self.assertRaises(BlockingIOError, self.r.start, 3, **self.ok)
        token = self.r.start(3, **self.ok)
        self.assertRaises(BlockingIOError, self.r.start, 1, **self.ok)
        self.assertEqual(self.r.check(token='wrong'), 'pending')
        self.assertEqual(self.r.check(token=token, online=True, dns=True), 3)
        self.assertEqual(self.r.check(boot=True), 3)

    def test_recovery(self):
        for flags in ({'boot': True}, {'abort': True}, {'online': True}, {'dns': True}):
            token = self.r.start(1, **self.ok)
            restarted = Rehearsal(self.r.root, self.r.vault)
            self.assertEqual(restarted.check(token=token, **flags), 10)
        with patch('src.rehearsal.time.monotonic', return_value=0):
            self.r.start(1, **self.ok)
        with patch('src.rehearsal.time.monotonic', return_value=30):
            self.assertEqual(self.r.check(), 10)

    def test_corruption(self):
        self.r.start(1, **self.ok)
        self.r.state.write_bytes(b'bad')
        self.assertRaises(VaultError, self.r.check, boot=True)
        self.assertEqual(self.r.state.read_bytes(), b'bad')

    def test_staged_record_disappearance_is_not_default_recovery(self):
        self.r.store(dict(current=3, pending=None))
        self.r.start(1, **self.ok)
        self.r.state.unlink()
        self.assertRaises(RecoveryUnconfirmed, self.r.supervise, boot=True)
        self.assertRaises(RecoveryUnconfirmed, self.r.start, 1, **self.ok)
        self.assertFalse(self.r.state.exists())
