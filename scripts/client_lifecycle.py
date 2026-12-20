"""Test a real .NET HTTPS request before any response bytes. Loopback only."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import os
from pathlib import Path
import secrets
import ssl
import subprocess
import tempfile
from threading import Event, Thread


def run(root, scenario):
    started, release = Event(), Event()
    requests = []

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_GET(self):
            requests.append(self.path)
            started.set()
            if scenario in ('401','403'):
                self.send_response(int(scenario))
                self.send_header('Content-Length','0')
                self.end_headers()
                return
            release.wait(14)

    with ThreadingHTTPServer(('127.0.0.1', 0), Handler) as server:
        context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        context.load_cert_chain(root/'cert', root/'key')
        server.socket = context.wrap_socket(server.socket, server_side=True)
        thread = Thread(target=server.serve_forever, daemon=True)
        thread.start()
        origin = f'https://127.0.0.1:{server.server_port}'
        with subprocess.Popen(['dotnet','tests/router/bin/Release/net8.0/Router.dll',origin,scenario],
                              env={**os.environ,'SSL_CERT_FILE':str(root/'cert')},
                              text=True, stdin=subprocess.PIPE) as reader:
            try:
                reader.stdin.write(secrets.token_urlsafe(32)+'\n')
                reader.stdin.flush()
                if not started.wait(5):
                    raise AssertionError('Client did not reach test listener')
                if scenario == 'cancel':
                    reader.stdin.write('cancel\n')
                    reader.stdin.flush()
                if reader.wait(timeout=3 if scenario=='cancel' else 11) != 0:
                    raise AssertionError('Reader failed')
                if requests != ['/api/read_health']:
                    raise AssertionError('Expected only the initial health request')
            finally:
                if reader.poll() is None:
                    reader.kill()
                release.set()
                server.shutdown()
                thread.join()


if __name__ == '__main__':
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        subprocess.run(['openssl','req','-x509','-newkey','rsa:2048','-nodes','-days','1',
                        '-keyout',str(root/'key'),'-out',str(root/'cert'),
                        '-subj','/CN=localhost','-addext','subjectAltName=IP:127.0.0.1'],
                       check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for case in ('401','403','cancel','timeout'):
            run(root,case)
