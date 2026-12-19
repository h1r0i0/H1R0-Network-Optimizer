import unittest
from scripts.scan import FORBIDDEN, PATTERN


class Scanner(unittest.TestCase):
    def test_synthetic(self):
        for prefix in (b'ghp_', b'github_pat_', b'AKIA'):
            self.assertTrue(PATTERN.search(prefix + b'A' * 40))
        self.assertTrue(PATTERN.search(b'password=' + b'"' + b'x'*10 + b'"'))
        self.assertTrue(FORBIDDEN.search(b'example/config.uci'))
        for path in (b"keys/test.dpapi", b"test.h1key", b"appearance.h1vault.previous"):
            self.assertTrue(FORBIDDEN.search(path))
        self.assertFalse(PATTERN.search(b'password=None'))
