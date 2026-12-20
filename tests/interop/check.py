"""Run from repo root after building tests/interop. Synthetic data only."""
import base64
import os
import subprocess
from src.vault import Vault, VaultError, recover_preferences

for size in (0, 3, 256, 1024):
    key = os.urandom(32)
    data = os.urandom(size)
    vault = Vault(key)
    envelope = vault.seal(data, b'synthetic/test')
    payload = b'\n'.join(map(base64.b64encode, (key, envelope))) + b'\n'
    if size == 3:
        phrase = 'синтетика-' + os.urandom(18).hex()
        payload += phrase.encode('utf-8') + b'\n'
    result = subprocess.run(['dotnet', 'tests/interop/bin/Release/net8.0/Interop.dll'],
                            input=payload, stdout=subprocess.PIPE, check=True, timeout=15)
    lines = result.stdout.splitlines()
    updated = base64.b64decode(lines[0], validate=True)
    if size == 3:
        portable, wrapped = (base64.b64decode(line, validate=True) for line in lines[1:])
        if recover_preferences(portable, wrapped, phrase) != (3,1,2):
            raise RuntimeError('Incorrect recovery output')
        try:
            recover_preferences(portable, wrapped, phrase + '!')
        except VaultError:
            pass
        else:
            raise RuntimeError('Unexpected recovery success')
        print('PASS .NET portable recovery -> Python, Unicode and wrong passphrase')
    if updated == envelope or vault.restore(updated, b'synthetic/test') != data:
        raise RuntimeError('interoperability failure')
    print(size, 'bytes passed Python -> .NET -> Python, context and corruption checks')


# Cross-check Windows preflight against the real packaging function.
from tempfile import TemporaryDirectory
from pathlib import Path
from hashlib import sha256
from zipfile import ZipFile
from scripts.package import bundle, PAYLOAD, SHELL, TOOLS

with TemporaryDirectory() as folder:
    root = Path(folder)
    for directory, names in [('publish', PAYLOAD),('pwa', SHELL),('installer', TOOLS),('router',['api'])]:
        (root/directory).mkdir()
        for name in names:
            (root/directory/name).write_bytes(name.encode())
    package = root/'release.zip'
    _, _, digest = bundle(root/'publish',package,root)

    def check_zip(expected, result):
        process = subprocess.run(['dotnet','tests/interop/bin/Release/net8.0/Interop.dll',
                                  '--check-package', str(package), expected],timeout=10)
        if process.returncode != result:
            raise AssertionError(f'Unexpected preflight result {process.returncode}')

    check_zip(digest,0)
    check_zip('0'*64,3)
    with ZipFile(package,'a') as archive:
        archive.writestr('installer/publish/H1R0.Network.EXE', b'duplicate')
    check_zip(sha256(package.read_bytes()).hexdigest(),3)
    with ZipFile(package,'w') as archive:
        archive.writestr('installer/publish/checksums.json', b'{}')
    check_zip(sha256(package.read_bytes()).hexdigest(),3)
    print('PASS desktop preflight of ZIP, incorrect outer hash, duplicate and missing payloads')
