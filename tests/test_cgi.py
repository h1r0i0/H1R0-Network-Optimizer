import json
import os
import subprocess
import unittest

from src.provider_shield import READ_ACTIONS


def call(**override):
    env = dict(HTTPS='on', REMOTE_USER='h1r0-reader', REQUEST_METHOD='GET',
               SERVER_ADDR='127.0.0.1', SERVER_PORT='443', HTTP_HOST='127.0.0.1',
               HTTP_REFERER='https://127.0.0.1/', HTTP_ACCEPT='application/json', REQUEST_URI='/api/read_health')
    result = subprocess.run(['sh', 'router/api'], env=env | override, timeout=2,
                            check=True, capture_output=True, text=True)
    head, body = result.stdout.split('\n\n')
    assert 'Cache-Control: no-store' in head
    return head, json.loads(body)


class Boundary(unittest.TestCase):
    def test_denial(self):
        for key in ('HTTPS', 'REMOTE_USER', 'REQUEST_METHOD', 'HTTP_SEC_FETCH_SITE',
                    'HTTP_HOST', 'HTTP_ACCEPT', 'HTTP_ORIGIN', 'HTTP_REFERER',
                    'HTTP_X_HTTP_METHOD_OVERRIDE', 'SERVER_ADDR', 'SERVER_PORT', 'CONTENT_LENGTH', 'QUERY_STRING', 'HTTP_TRANSFER_ENCODING'):
            with self.subTest(key=key):
                self.assertIn('403', call(**{key: 'invalid'})[0])
        for path in ('wan', 'read_devices?', 'read_wifi/..', 'exec', 'read_health%00',
                     'read_status;true', '../read_status'):
            self.assertIn('403', call(REQUEST_URI='/api/' + path)[0])

    def test_policy_parity(self):
        for action in READ_ACTIONS:
            head, value = call(REQUEST_URI='/api/' + action)
            self.assertNotIn('403', head)
            if action == 'read_health':
                if os.name == 'nt' and '503' in head:
                    # Git Bash has no Linux MemAvailable counter. Validate the
                    # unavailable response only. Linux still requires both metrics.
                    self.assertIn('503 Unavailable', head)
                    self.assertEqual(value, {})
                    continue
                for field in ('cpu', 'ram'):
                    self.assertTrue(0 <= value[field] <= 100)
            elif '503' in head:
                self.assertEqual(value, {})
