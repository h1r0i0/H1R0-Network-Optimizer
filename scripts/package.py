"""Bundle a locally trusted win-x64 publish and built PWA for isolated checks."""
from hashlib import sha256
import json
from pathlib import Path
import sys
import zipfile

publish = Path(sys.argv[1])
files = ['H1R0.Network.' + suffix for suffix in ('exe','dll','deps.json','runtimeconfig.json')]
manifest = json.dumps({f: sha256((publish / f).read_bytes()).hexdigest() for f in files})
with zipfile.ZipFile(sys.argv[2], 'x', zipfile.ZIP_DEFLATED) as z:
    for f in files:
        z.write(publish / f, 'installer/publish/' + f)
    z.writestr('installer/publish/checksums.json', manifest)
    for f in ('Install.ps1', 'Update.ps1', 'Uninstall.ps1', 'README.md'):
        z.write('installer/' + f)
    for f in ('index.html','app.js','style.css','sw.js','app.webmanifest','192.png','512.png'):
        z.write('pwa/' + f)
    z.write('router/api')
    print('PWA deflate bytes', sum(i.compress_size for i in z.infolist() if i.filename.startswith('pwa/')))
print('Manifest SHA256', sha256(manifest.encode()).hexdigest())
