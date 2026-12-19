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
