import os
import select
import unittest
from unittest.mock import patch, Mock

from scripts import device_lab as lab


class DeviceSafety(unittest.TestCase):
    def test_guest_profiles_only(self):
        for profile in ('block', '1mbit', '2mbit'):
            lab.authorize('guest', profile)
            for role in ('manager', 'critical', 'eth0', 'guest ', None, []):
                self.assertRaises(PermissionError, lab.authorize, role, profile)
        for profile in ('', '0mbit', '1mbit; true', 'down', True, None, {}):
            self.assertRaises(PermissionError, lab.authorize, 'guest', profile)

    @patch.object(lab, 'run')
    @patch.object(lab.ctypes, 'CDLL')
    @patch.object(lab.os, 'stat')
    @patch.object(lab.socket, 'if_nameindex')
    def test_refuse_unverified_namespace(self, interfaces, stat, libc, run):
        libc.return_value.unshare.return_value = -1
        self.assertRaises(lab.Unavailable, lab.trial)
        libc.return_value.unshare.return_value = 0
        self.assertRaises(RuntimeError, lab.trial)
        stat.side_effect = [Mock(st_ino=3), Mock(st_ino=4)]
        interfaces.return_value = [(1, 'lo'), (2, 'eth0')]
        self.assertRaises(RuntimeError, lab.trial)
        run.assert_not_called()

    @patch.object(lab, 'reachable')
    def test_block_requires_reachable_exclusions(self, reachable):
        clients = dict.fromkeys(lab.ROLES)
        for states in ([False], [True, False], [True, True, True]):
            reachable.side_effect = states
            self.assertRaises(RuntimeError, lab.verify, clients, blocked=True)
        reachable.side_effect = [True, True, False]
        lab.verify(clients, blocked=True)


@unittest.skipUnless(hasattr(os, 'fork'), 'POSIX process test')
class Watchdog(unittest.TestCase):
    def setUp(self):
        self.reader, self.writer = os.pipe()
        self.addCleanup(os.close, self.reader)
        self.addCleanup(os.close, self.writer)

    def signal(self):
        os.write(self.writer, b'R')

    def test_expiry_before_release(self):
        with lab.watchdog(self.signal, .05):
            self.assertTrue(select.select([self.reader], [], [], 2)[0])
            self.assertEqual(os.read(self.reader, 1), b'R')
        self.assertFalse(select.select([self.reader], [], [], 0)[0])

    def test_exception_restores(self):
        with self.assertRaises(ValueError), lab.watchdog(self.signal, 5):
            raise ValueError()
        self.assertTrue(select.select([self.reader], [], [], 0)[0])

    def test_failed_restore_propagates(self):
        def fail():
            raise OSError()
        with self.assertRaisesRegex(RuntimeError, 'Recovery'), lab.watchdog(fail, 5):
            pass
