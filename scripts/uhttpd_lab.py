"""Ephemeral OpenWrt uhttpd integration. Only binds 127.0.0.1. No device access."""
import base64
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import ssl
import subprocess
import sys
import tempfile
import time
from contextlib import contextmanager

from scripts.webroot import stage
from playwright.sync_api import sync_playwright
from pwa.browser_fixture import launch


@contextmanager
def serve(directory, port, auth=True):
    authority = f'127.0.0.1:{port}'
    prefix = Path(sys.argv[1]).resolve()
    server = subprocess.Popen([
        str(prefix / 'bin/uhttpd'), '-f', '-s', authority, '-h', str(directory / 'www'),
        '-D', '-S', '-x', '/api', '-n', '2', '-W', '2', '-t', '3',
        '-C', str(directory / 'cert'), '-K', str(directory / 'key'),
        '-c', str(directory / ('auth' if auth else 'empty'))],
        env={'LD_LIBRARY_PATH': str(prefix / 'lib'), 'PATH': '/usr/bin:/bin'},
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL)
    try:
        for _ in range(60):
            if server.poll() is not None:
                raise RuntimeError('uhttpd start failed')
            try:
                with socket.create_connection(('127.0.0.1', port), timeout=.2):
                    break
            except OSError:
                time.sleep(.05)
        else:
            raise TimeoutError('uhttpd unavailable')
        yield
    finally:
        server.terminate()
        server.wait(timeout=3)


def main(root):
    web = root / 'www'
    stage(web)
    subprocess.run(['openssl','req','-x509','-newkey','rsa:2048','-nodes','-days','1',
                    '-keyout', str(root / 'key'), '-out', str(root / 'cert'),
                    '-subj','/CN=localhost','-addext','subjectAltName=IP:127.0.0.1'],
                   check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    password = secrets.token_urlsafe(32)
    digest = subprocess.check_output(['openssl','passwd','-6','-stdin'],
                                     input=password.encode()).decode().strip()
    (root / 'auth').write_text(f'/:h1r0-reader:{digest}\n')
    (root / 'empty').touch()
    context = ssl.create_default_context(cafile=str(root / 'cert'))
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        port = sock.getsockname()[1]
    authority = f'127.0.0.1:{port}'
    origin = 'https://' + authority
    auth = 'Basic ' + base64.b64encode(('h1r0-reader:' + password).encode()).decode()

    def check(code, path='/api/read_health', method='GET', body=None, **headers):
        client = http.client.HTTPSConnection('127.0.0.1', port, context=context, timeout=4)
        request = {'Authorization':auth, 'Referer':origin+'/', 'Accept':'application/json',
                   'Sec-Fetch-Site':'same-origin'} | headers
        client.request(method, path, body=body, headers={k:v for k,v in request.items() if v is not None})
        response = client.getresponse()
        data = response.read()
        client.close()
        if response.status not in (code if isinstance(code, tuple) else (code,)):
            raise AssertionError(f'{method} {path}: expected {code}, received {response.status}')
        if response.status == 200 and path.startswith('/api/'):
            assert response.getheader('Cache-Control') == 'no-store'
            return json.loads(data)

    with serve(root,port):
        check(401, Authorization=None)
        check(401, Authorization=None, **{'Remote-User':'h1r0-reader'})
        print('PASS server challenges anonymous requests before CGI')
        health = check(200)
        assert all(0 <= health[field] <= 100 for field in ('cpu','ram'))
        assert all(type(health[field]) is int and health[field] >= 0 for field in ('available_kib','uptime_s'))
        assert isinstance(check(200,'/api/read_devices'),list)
        for action in ('read_wifi','read_status'):
            check((200,503), '/api/'+action)
        print('PASS TLS authenticated health and neighbour reads, optional interfaces')
        check(403, Referer=None)
        check(403, Referer='https://other.invalid/')
        check(403, Origin='https://other.invalid')
        check(403, Accept='text/html')
        check(403, body=b'x')
        check(403, method='POST')
        check(403, '/api/read_health?extra=1')
        check(404, '/api/wan')
        print('PASS site, content, method, query and route restrictions')
        subprocess.run(['dotnet','tests/router/bin/Release/net8.0/Router.dll',origin],
                       input=password, text=True, check=True, timeout=15,
                       env={**os.environ,'SSL_CERT_FILE':str(root/'cert')})
        with sync_playwright() as pw:
            browser = launch(pw)
            page = browser.new_page(ignore_https_errors=True, http_credentials={
                'origin':origin, 'username':'h1r0-reader','password':password})
            statuses = {}
            def record(response):
                if response.url.startswith(origin + '/api/'):
                    statuses[response.url.split('/')[-1]] = response.status
            page.on('response',record)
            page.goto(origin+'/')
            page.locator('#info').get_by_text('только чтение',exact=False).wait_for(timeout=7000)
            assert statuses['read_health']==200 and statuses['read_devices']==200
            assert statuses['read_wifi'] in (200,503) and statuses['read_status'] in (200,503)
            if statuses['read_status']==503:
                assert page.locator('#rx').inner_text()=='—'
            browser.close()
            print('PASS PWA via authenticated uhttpd', sorted(statuses.items()))
    with serve(root,port,auth=False):
        check(403)
        print('PASS missing auth configuration fails closed')


if __name__ == '__main__':
    with tempfile.TemporaryDirectory() as directory:
        main(Path(directory))
