import os
import unittest
from src.vault import HEADER, Vault, VaultError


class VaultTests(unittest.TestCase):
    def setUp(self):
        self.old = Vault(os.urandom(32))
        self.new = Vault(os.urandom(32))
        self.data = b'synthetic fixture'
        self.ctx = b'device/test/1'
        self.blob = self.old.seal(self.data, self.ctx)

    def test_tampering(self):
        for i in range(len(self.blob)):
            bad = bytearray(self.blob)
            bad[i] ^= 1
            with self.assertRaises(VaultError):
                self.old.restore(bytes(bad), self.ctx)
        for bad in (b'', self.blob[:-1], self.blob + b'x'):
            self.assertRaises(VaultError, self.old.restore, bad, self.ctx)
        self.assertRaises(VaultError, self.old.restore, self.blob, b'device/test/2')

    def test_rotation_and_recovery(self):
        updated = self.old.rotate(self.blob, self.ctx, self.new)
        self.assertRaises(VaultError, self.old.rotate, self.blob, self.ctx, self.old)
        self.assertRaises(VaultError, self.old.restore, updated, self.ctx)
        self.assertEqual(self.new.restore(updated, self.ctx), self.data)
        self.assertEqual(self.old.restore(self.blob, self.ctx), self.data)
        self.assertNotIn(self.data, updated)
        self.assertNotIn(repr(self.old.key), repr(self.old))

    def test_nonce_sample(self):
        self.assertEqual(len({self.old.seal(self.data, self.ctx)[HEADER-12:HEADER]
                              for _ in range(1000)}), 1000)
