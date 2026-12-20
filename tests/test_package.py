from hashlib import sha256
import json
from pathlib import Path
import random
from tempfile import TemporaryDirectory
from unittest import TestCase
from zipfile import ZipFile

from scripts.package import bundle, PAYLOAD, SHELL, TOOLS


class PackageTests(TestCase):
    def setUp(self):
        temporary = TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.output = self.root / 'bundle.zip'
        self.publish = self.root / 'publish'
        for folder, names in [('publish', PAYLOAD), ('pwa', SHELL), ('installer', TOOLS), ('router', ['api'])]:
            (self.root / folder).mkdir()
            for name in names:
                (self.root / folder / name).write_bytes(name.encode())

    def test_exact_payload_and_no_unlisted_files(self):
        (self.publish / 'extra.bin').write_bytes(b'test')
        _, manifest, digest = bundle(self.publish, self.output, self.root)
        self.assertEqual(digest, sha256(self.output.read_bytes()).hexdigest())
        with ZipFile(self.output) as archive:
            self.assertFalse(any('extra.bin' in entry for entry in archive.namelist()))
            self.assertIn('installer/Update.ps1', archive.namelist())
            self.assertTrue((archive.getinfo('router/api').external_attr >> 16) & 0o100)
            raw = archive.read('installer/publish/checksums.json')
            self.assertEqual(manifest, sha256(raw).hexdigest())
            self.assertEqual(json.loads(raw), {f:sha256(archive.read('installer/publish/'+f)).hexdigest() for f in PAYLOAD})

    def test_no_overwrite(self):
        self.output.write_bytes(b'old')
        self.assertRaises(FileExistsError, bundle, self.publish, self.output, self.root)
        self.assertEqual(self.output.read_bytes(), b'old')

    def test_incomplete_input_leaves_no_package(self):
        (self.root/'pwa/app.js').unlink()
        self.assertRaises(ValueError, bundle, self.publish, self.output, self.root)
        self.assertFalse(self.output.exists())

    def test_size_budget(self):
        (self.root/'pwa/app.js').write_bytes(random.Random(5).randbytes(260000))
        self.assertRaises(ValueError, bundle, self.publish, self.output, self.root)
        self.assertFalse(self.output.exists())
