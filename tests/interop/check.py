"""Run from repo root after building tests/interop. Synthetic data only."""
import base64
import os
import subprocess
from src.vault import Vault

for size in (0, 3, 256, 1024):
    key = os.urandom(32)
    data = os.urandom(size)
    vault = Vault(key)
    envelope = vault.seal(data, b'synthetic/test')
    payload = b'\n'.join(map(base64.b64encode, (key, envelope))) + b'\n'
    result = subprocess.run(['dotnet', 'tests/interop/bin/Release/net8.0/Interop.dll'],
                            input=payload, stdout=subprocess.PIPE, check=True, timeout=15)
    updated = base64.b64decode(result.stdout.strip(), validate=True)
    if updated == envelope or vault.restore(updated, b'synthetic/test') != data:
        raise RuntimeError('interoperability failure')
    print(size, 'bytes passed Python -> .NET -> Python, context and corruption checks')
