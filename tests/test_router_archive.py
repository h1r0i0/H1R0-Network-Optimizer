from dataclasses import replace
import os
import unittest

from src import router_archive as archive
from src.vault import HEADER, LIMIT, Vault, VaultError


class RouterArchiveTests(unittest.TestCase):
    def setUp(self):
        self.vault = Vault(os.urandom(32))
        self.other = Vault(os.urandom(32))
        self.target = archive.Target('fixture-01', 'example,board', 'rev-2', 'lab-1.0+r12')
        self.args = (self.vault, self.target)
        self.data = b'synthetic configuration\x00\xff'
        self.first = archive.create(*self.args, self.data)
        self.second = archive.append_backup(*self.args, *self.first, b'synthetic update')

    def test_round_trip_and_randomized_identity(self):
        history, head = self.first
        self.assertNotIn(self.data, history[0])
        self.assertNotIn(self.target.device_id, repr(self.target))
        self.assertNotEqual(self.first, archive.create(*self.args, self.data))
        self.assertEqual(archive.preflight(*self.args, history, head), (1,))
        self.assertEqual(archive.recover(*self.args, *self.second, 1), self.data)
        self.assertEqual(archive.recover(*self.args, *self.second, 2), b'synthetic update')

    def test_retention_and_no_fallback(self):
        state = self.first
        for n in range(2, archive.RETAIN + 3):
            state = archive.append_backup(*self.args, *state, bytes([n]))
        self.assertEqual(archive.preflight(*self.args, *state), tuple(range(3, archive.RETAIN + 3)))
        self.assertEqual(archive.recover(*self.args, *state, 3), b'\x03')
        for bad in (1, 2, archive.RETAIN + 3, False, 3.0, '3', None):
            self.assertRaises(VaultError, archive.recover, *self.args, *state, bad)

    def test_replay_fork_and_corruption(self):
        history, head = self.second
        fork, _ = archive.append_backup(*self.args, *self.first, b'alternate')
        a, b = history
        for bad in (self.first[0], fork, (b, a), (b, b), (a, b[:-1]),
                    (a, b + b'!'), (a, b, b), (a, bytearray(b)), list(history),
                    (bytes(HEADER + 16), b), None):
            self.assertRaises(VaultError, archive.recover, *self.args, bad, head, 1)
            self.assertRaises(VaultError, archive.append_backup, *self.args, bad, head, self.data)
            self.assertRaises(VaultError, archive.rotate, *self.args, bad, head, self.other)
        for bad in (None, self.first[1], head.digest, replace(head, digest=bytes(32))):
            self.assertRaises(VaultError, archive.preflight, *self.args, history, bad)

    def test_authentication_independent_of_history_digest(self):
        history, _ = self.second
        # Simulate a bad checkpoint to exercise GCM independently of the digest.
        a, b = history
        for bad in ((b, a), (a, b[:-1] + bytes([b[-1] ^ 1]))):
            head = archive._head(bad, 2)
            self.assertRaises(VaultError, archive.recover, *self.args, bad, head, 1)
        for name in ('device_id', 'board', 'revision', 'firmware'):
            wrong = replace(self.target, **{name: 'other'})
            self.assertRaises(VaultError, archive.recover, self.vault, wrong, *self.second, 2)
        self.assertRaises(VaultError, archive.preflight, self.other, self.target, *self.second)

    def test_rotation_and_original_immutability(self):
        rotated = archive.rotate(*self.args, *self.second, self.other)
        self.assertEqual(rotated[1].latest, self.second[1].latest)
        self.assertNotEqual(rotated[1].digest, self.second[1].digest)
        self.assertRaises(VaultError, archive.preflight, *self.args, self.second[0], rotated[1])
        self.assertRaises(VaultError, archive.preflight, *self.args, *rotated)
        for n in (1, 2):
            self.assertEqual(archive.recover(self.other, self.target, *rotated, n),
                             archive.recover(*self.args, *self.second, n))
        for bad in (None, Vault(self.vault.key)):
            self.assertRaises(VaultError, archive.rotate, *self.args, *self.second, bad)

    def test_input_limits(self):
        for bad in (None, b'', bytearray(self.data), 'fixture', bytes(LIMIT + 1)):
            self.assertRaises(VaultError, archive.create, *self.args, bad)
            self.assertRaises(VaultError, archive.append_backup, *self.args, *self.first, bad)
        for bad in ('', None, True, 'UNKNOWN', 'n/a', 'rev\x00', 'rev\n', 'x' * 65, '../lab'):
            self.assertRaises(VaultError, replace, self.target, revision=bad)
        for bad in (False, 1.0, '1', 0, -1, archive.MAX_VERSION + 1):
            self.assertRaises(VaultError, archive.Head, bad, bytes(32))
        for bad in (bytes(31), bytes(33), bytearray(32), None):
            self.assertRaises(VaultError, archive.Head, 1, bad)
        self.assertRaises(VaultError, archive.create, self.vault, None, self.data)
        self.assertRaises(VaultError, archive.create, None, self.target, self.data)

    def test_version_overflow(self):
        latest = archive.MAX_VERSION
        history = tuple(self.vault.seal(self.data, self.target.context(n))
                        for n in range(latest - archive.RETAIN + 1, latest + 1))
        head = archive._head(history, latest)
        self.assertEqual(archive.recover(*self.args, history, head, latest), self.data)
        self.assertRaises(VaultError, archive.append_backup, *self.args, history, head, self.data)
