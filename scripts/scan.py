"""Scan Git objects without printing offending content or file names."""
import re
import subprocess
import sys

PATTERN = re.compile(
    rb'-----BEGIN (?:[A-Z0-9 ]+ )?PRIVATE KEY-----|'
    rb'(?:gh[pousr]_|github_pat_|sk-proj-)[a-zA-Z0-9_-]{20,}|AKIA[A-Z0-9]{16}|'
    rb'(?i:\b(?:password|passwd|secret|token|api_key)\b[\x22\x27]?\s*[:=]\s*[\x22\x27][^\x22\x27\r\n]{8,})')
FORBIDDEN = re.compile(rb'(?i)(?:^|/)(?:backups|secrets)/|(?:\.env(?:\..*)?|\.(?:pem|pfx|key|p12|uci|dpapi|h1key|h1vault(?:\..*)?))$')


def git(*args):
    return subprocess.check_output(['git', *args])


def scan(history):
    entries = git('ls-files', '-s', '-z').split(b'\0')
    objects = set()
    for entry in entries:
        if entry:
            meta, path = entry.split(b'\t', 1)
            if FORBIDDEN.search(path):
                return False
            objects.add(meta.split()[1])
    if history:
        for line in git('rev-list', '--objects', '--all').splitlines():
            oid, _, path = line.partition(b' ')
            if FORBIDDEN.search(path):
                return False
            objects.add(oid)
    for oid in objects:
        if git('cat-file', '-t', oid).strip() in (b'blob', b'commit', b'tag'):
            if PATTERN.search(git('cat-file', '-p', oid)):
                return False
    return True


if __name__ == '__main__':
    if not scan('--history' in sys.argv):
        sys.exit('Sensitive material suspected. Review locally.')
    print('No matches in scanned Git objects')
