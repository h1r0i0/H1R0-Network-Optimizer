"""Bundle the exact bytes of a trusted win-x64 publish and built PWA."""
from hashlib import sha256
import io
import json
from pathlib import Path
import sys
import zipfile

PAYLOAD = tuple('H1R0.Network.' + ext for ext in ('exe','dll','deps.json','runtimeconfig.json'))
TOOLS = ('Install.ps1', 'Update.ps1', 'Uninstall.ps1', 'README.md')
SHELL = ('index.html','app.js','style.css','sw.js','app.webmanifest','192.png','512.png')


def bundle(publish: Path, destination: Path, root=Path('.')):
    # Fail before creating the output if a source is incomplete or oversized.
    # Read each executable exactly once, including when hashing the manifest.
    def read(path, maximum):
        if path.is_symlink() or not path.is_file():
            raise ValueError('Missing or linked input: ' + path.name)
        with path.open('rb') as source:
            data = source.read(maximum + 1)
        if not 0 < len(data) <= maximum:
            raise ValueError('Empty or oversized input: ' + path.name)
        return data

    archive = io.BytesIO()
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as out:
        hashes = {}
        for name in PAYLOAD:
            data = read(publish / name, 16 * 1024**2)
            hashes[name] = sha256(data).hexdigest()
            out.writestr('installer/publish/' + name, data)
        manifest = json.dumps(hashes).encode()
        out.writestr('installer/publish/checksums.json', manifest)
        for folder, entries in (('installer', TOOLS), ('pwa', SHELL)):
            for name in entries:
                out.writestr(folder + '/' + name, read(root / folder / name, 1024**2))
        api = zipfile.ZipInfo('router/api')
        api.external_attr = 0o100755 << 16
        api.create_system = 3
        out.writestr(api, read(root / 'router/api', 1_000_000), zipfile.ZIP_DEFLATED)
        size = sum(entry.compress_size for entry in out.infolist() if entry.filename.startswith('pwa/'))
    if size > 250_000 or archive.tell() > 64 * 1024**2:
        raise ValueError('Package exceeds size budget')
    with zipfile.ZipFile(archive) as check:
        if check.testzip() is not None:
            raise ValueError('Archive verification failed')
    data = archive.getbuffer()
    with destination.open('xb') as output:
        output.write(data)
    return size, sha256(manifest).hexdigest(), sha256(data).hexdigest()


if __name__ == '__main__':
    size, manifest, digest = bundle(Path(sys.argv[1]), Path(sys.argv[2]))
    print('PWA deflate bytes', size)
    print('Manifest SHA256', manifest)
    print('Archive SHA256', digest)
