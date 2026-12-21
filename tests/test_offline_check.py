import tempfile
import unittest
from pathlib import Path
from scripts.offline_check import verify, digest


class Inventory(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.item = self.root / "sample"
        self.item.write_bytes(b"offline")
        self.index = self.root / "SHA256SUMS.txt"
        self.entry = digest(self.item) + "  "

    def check(self, *names):
        self.index.write_text("".join(self.entry + n + "\n" for n in names), encoding="utf-8")
        return verify(self.root, digest(self.index))

    def test_integrity(self):
        self.assertEqual(self.check("sample"), 1)
        pin = digest(self.index)
        self.item.write_bytes(b"changed")
        self.assertRaises(ValueError, verify, self.root, pin)
        self.index.write_text(digest(self.item) + "  sample")
        self.assertRaises(ValueError, verify, self.root, pin)

    def test_invalid_path(self):
        for name in ("../sample", r"..\sample", "/sample", "sample:ads", "NUL", "sample.", "C:sample"):
            with self.subTest(name=name):
                self.assertRaises(ValueError, self.check, name)
        self.assertRaises(ValueError, self.check, "sample", "Sample")
        self.assertRaises(ValueError, self.check)
