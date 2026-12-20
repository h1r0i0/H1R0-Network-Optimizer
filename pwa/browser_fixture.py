"""Shared browser selection for local synthetic UI tests."""
import os
from pathlib import Path

ENGINE = os.environ.get('H1R0_BROWSER', 'chromium')
if ENGINE not in ('chromium', 'webkit'):
    raise ValueError('H1R0_BROWSER must be chromium or webkit')
OUTPUT = Path('evidence') / ENGINE


def launch(pw, *, local_certificate=False):
    if ENGINE == 'webkit':
        browser = pw.webkit.launch(executable_path=pw.webkit.executable_path)
    else:
        browser = pw.chromium.launch(executable_path=pw.chromium.executable_path if os.getenv('GITHUB_ACTIONS') else '/usr/bin/chromium',
            args=['--ignore-certificate-errors'] if local_certificate else [])
    print(ENGINE, browser.version, flush=True)
    return browser
