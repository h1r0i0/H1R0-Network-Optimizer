"""Build only the isolated lab's document root. Never connect to a device."""
import os
from pathlib import Path
import shutil
import sys
import tarfile
import tempfile

from src.provider_shield import READ_ACTIONS

STATIC = ('index.html', 'app.js', 'style.css', 'app.webmanifest', '192.png', '512.png', 'sw.js')


def stage(web):
    web.mkdir()
    api = web / 'api'
    api.mkdir()
    for folder in (web, api):
        folder.chmod(0o755)
    for asset in STATIC:
        shutil.copyfile(Path('pwa') / asset, web / asset)
        (web / asset).chmod(0o644)
    first = None
    for action in sorted(READ_ACTIONS):
        if first is None:
            first = api / action
            shutil.copyfile('router/api', first)
            first.chmod(0o755)
        else:
            os.link(first, api / action)


def metadata(info):
    info.uname = info.gname = ''
    info.uid = info.gid = info.mtime = 0
    return info


if __name__ == '__main__':
    with tempfile.TemporaryDirectory() as working:
        web = Path(working) / 'www'
        stage(web)
        with tarfile.open(sys.argv[1], 'x:gz') as archive:
            archive.add(web, arcname='www', filter=metadata)
        with tarfile.open(sys.argv[1]) as archive:
            entries = archive.getmembers()
            if any(not (e.isfile() or e.isdir() or e.islnk()) for e in entries):
                raise ValueError('Unexpected archive entry')
            total = sum(e.size for e in entries)
            if total > 1_000_000:
                raise ValueError('Payload over budget')
            print('Webroot bytes excluding filesystem overhead:', total)
