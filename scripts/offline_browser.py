"""Loopback-only browser integration. No production trust or router changes."""
import http.server
import sys
from pathlib import Path
import ssl
import subprocess
import tempfile
import threading
from playwright.sync_api import sync_playwright
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from pwa.browser_fixture import ENGINE, launch


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args):
        super().__init__(*args, directory='pwa')

    def log_message(self, *args):
        pass

    def do_GET(self):
        if not self.path.startswith('/api/'):
            return super().do_GET()
        env = dict(REMOTE_USER='h1r0-reader', REQUEST_METHOD='GET', HTTPS='on',
                   SERVER_ADDR='127.0.0.1', SERVER_PORT=str(self.server.server_port),
                   HTTP_HOST=self.headers.get('Host',''), HTTP_ACCEPT=self.headers.get('Accept',''),
                   HTTP_REFERER=self.headers.get('Referer',''),
                   HTTP_SEC_FETCH_SITE=self.headers.get('Sec-Fetch-Site', ''),
                   REQUEST_URI=self.path)
        response = subprocess.check_output(['sh', 'router/api'], env=env, timeout=3)
        head, data = response.split(b'\r\n\r\n')
        self.send_response(int(head.split()[1]) if head.startswith(b'Status:') else 200)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        try:
            self.wfile.write(data)
        except BrokenPipeError:
            pass  # client cancelled on navigation


with tempfile.TemporaryDirectory() as tmp, http.server.ThreadingHTTPServer(
        ('127.0.0.1', 0), Handler) as server, sync_playwright() as pw:
    cert, key = [str(Path(tmp) / s) for s in ('cert', 'key')]
    subprocess.run(['openssl', 'req', '-x509', '-newkey', 'rsa:2048', '-nodes',
                    '-keyout', key, '-out', cert, '-days', '1', '-subj', '/CN=localhost'],
                   check=True, stderr=subprocess.DEVNULL)
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(cert, key)
    server.socket = context.wrap_socket(server.socket, server_side=True)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    browser = launch(pw, local_certificate=True)
    session = browser.new_context(ignore_https_errors=True)
    page = session.new_page()
    page.set_default_timeout(6000)
    page.goto('https://127.0.0.1:%s/' % server.server_port)
    assert page.evaluate('Promise.race([navigator.serviceWorker.ready.then(()=>true), new Promise(done=>setTimeout(()=>done(false),6000))])')
    page.reload()
    page.wait_for_function('() => !!navigator.serviceWorker.controller')
    health = page.evaluate("fetch('/api/read_health',{headers:{Accept:'application/json'}}).then(r=>r.json())")
    assert set(health) == {'cpu', 'ram', 'available_kib', 'uptime_s'}
    assert all(type(health[field]) is int and health[field] >= 0 for field in ('available_kib','uptime_s'))
    assert page.evaluate("fetch('/api/wan',{headers:{Accept:'application/json'}}).then(r=>r.status)") == 403
    urls = page.evaluate('''async()=> (await Promise.all((await caches.keys()).map(
      async k=>(await (await caches.open(k)).keys()).map(r=>r.url)))).flat()''')
    assert urls and all('/api/' not in url for url in urls)
    print(browser.version, 'CGI health, denial and static cache passed', len(urls))
    # Both engines lose the actual TLS listener. Playwright's emulated offline
    # switch produced an internal navigation error in Linux WebKit 26.5.
    if ENGINE == 'chromium':
        session.set_offline(True)
    server.shutdown()
    server.server_close()
    page.reload()
    page.locator('#retry').wait_for(state='visible')
    assert 'Нет связи' in page.locator('#info').inner_text()
    assert page.evaluate("fetch('/api/read_health',{headers:{Accept:'application/json'}}).then(()=>false,()=>true)")
    print('Offline navigation and no cached health passed')
    browser.close()
