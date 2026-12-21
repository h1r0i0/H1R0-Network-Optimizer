from pathlib import Path
import tarfile
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import patch

from scripts.webroot import build, check, LIMIT, ROUTES, STATIC


class WebrootTests(TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.archive = self.root / 'web.tar.gz'
        (self.root / 'pwa').mkdir()
        for asset in STATIC:
            (self.root / 'pwa' / asset).write_bytes(b'asset')
        (self.root / 'router').mkdir()
        self.api = self.root / 'router/api'
        self.api.write_bytes(b'fixture')

    def test_exact_members_reproducible_and_no_overwrite(self):
        (self.root / 'pwa/unlisted.txt').write_bytes(b'excluded')
        self.assertEqual(build(self.archive,self.root), 5*len(STATIC)+7)
        copy = self.root / 'second.tar.gz'
        build(copy,self.root)
        self.assertEqual(self.archive.read_bytes(),copy.read_bytes())
        self.assertRaises(FileExistsError,build,self.archive,self.root)

    def test_corrupt_layout(self):
        build(self.archive,self.root)
        with tarfile.open(self.archive) as archive:
            members = archive.getmembers()
            self.assertRaises(ValueError, check, members[:-1])
            self.assertRaises(ValueError, check, members+[members[0]])
            link = next(item for item in members if item.islnk())
            link.linkname = 'www/index.html'
            self.assertRaises(ValueError, check, members)

    def test_unreviewed_route(self):
        with patch('scripts.webroot.READ_ACTIONS', ROUTES|{'unexpected'}):
            self.assertRaises(ValueError,build,self.archive,self.root)
        self.assertFalse(self.archive.exists())

    def test_bad_sources(self):
        self.api.write_bytes(b'x'*LIMIT)
        self.assertRaises(ValueError,build,self.archive,self.root)
        self.api.unlink()
        self.api.hardlink_to(self.root / 'pwa/index.html')
        self.assertRaises(ValueError,build,self.archive,self.root)
        self.assertFalse(self.archive.exists())

    def test_symlink(self):
        self.api.unlink()
        try:
            self.api.symlink_to(self.root / 'pwa/index.html')
        except OSError as exc:
            if getattr(exc, 'winerror', None) != 1314:
                raise
            self.skipTest('Windows denied symlink creation')
        self.assertRaises(ValueError,build,self.archive,self.root)
        self.assertFalse(self.archive.exists())
