"""Build only the isolated lab's document root. Never connect to a device."""
import gzip
import io
import os
from pathlib import Path
import shutil
import sys
import tarfile
import tempfile

from src.provider_shield import READ_ACTIONS

STATIC = ('index.html', 'app.js', 'style.css', 'app.webmanifest', '192.png', '512.png', 'sw.js')
LIMIT = 1_000_000
# Independent of API registration: expanding permissions requires an explicit package review.
ROUTES = frozenset(('read_health', 'read_devices', 'read_wifi', 'read_status'))


def stage(web, root=Path('.')):
    if READ_ACTIONS != ROUTES:
        raise ValueError('Unreviewed router route set')
    sources = [(root / 'pwa' / name, web / name) for name in STATIC]
    sources.append((root / 'router/api', web / 'api' / min(ROUTES)))
    size = 0
    for source, _ in sources:
        if (source.is_symlink() or not source.is_file() or not source.stat().st_size
                or source.stat().st_nlink != 1):
            raise ValueError('Missing, empty or linked input: ' + source.name)
        size += source.stat().st_size
    if size > LIMIT:
        raise ValueError('Payload over budget')
    web.mkdir()
    api = web / 'api'
    api.mkdir()
    for folder in (web, api):
        folder.chmod(0o755)
    for source, destination in sources:
        shutil.copyfile(source, destination)
        destination.chmod(0o755 if destination.parent == api else 0o644)
    for action in sorted(ROUTES)[1:]:
        os.link(api / min(ROUTES), api / action)


def metadata(info):
    # NTFS chmod does not encode the POSIX executable bits used by uhttpd.
    info.mode = 0o755 if info.isdir() or info.name.startswith('www/api/') else 0o644
    info.uname = info.gname = ''
    info.uid = info.gid = info.mtime = 0
    return info


def check(archive):
    static = {'www/' + name for name in STATIC}
    api = {'www/api/' + name for name in ROUTES}
    first = min(api)
    expected = {'www', 'www/api'} | static | api
    seen = set()
    total = 0
    for item in archive:
        if item.name not in expected or item.name in seen:
            raise ValueError('Unexpected or duplicate archive entry')
        if item.name in static or item.name == first:
            valid = item.isfile() and item.size > 0
        elif item.name in api:
            valid = item.islnk() and item.linkname == first and first in seen and item.size == 0
        else:
            valid = item.isdir() and item.size == 0
        mode = 0o644 if item.name in static else 0o755
        if not valid or item.mode != mode or item.uid or item.gid:
            raise ValueError('Unexpected type, link or permissions')
        seen.add(item.name)
        total += item.size
    if seen != expected or total > LIMIT:
        raise ValueError('Incomplete or oversized archive')
    return total


def build(destination, root=Path('.')):
    with tempfile.TemporaryDirectory() as working:
        web = Path(working) / 'www'
        stage(web, root)
        buffer = io.BytesIO()
        with gzip.GzipFile(fileobj=buffer, mode='wb', mtime=0) as compressed:
            with tarfile.open(fileobj=compressed, mode='w') as archive:
                archive.add(web, arcname='www', filter=metadata)
        buffer.seek(0)
        with tarfile.open(fileobj=buffer, mode='r:gz') as archive:
            total = check(archive)
        with destination.open('xb') as output:
            output.write(buffer.getbuffer())
        return total


if __name__ == '__main__':
    print('Webroot bytes excluding filesystem overhead:', build(Path(sys.argv[1])))
