"""Independent OS processes working on synthetic values in a temporary directory."""
import multiprocessing
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from src.rehearsal import Rehearsal
from src.vault import Vault


def stage_and_exit(directory, key, ready, release):
    lab = Rehearsal(directory, Vault(key), timeout=1)
    lab.start(1, online=True, dns=True, memory_ok=True)
    ready.set()
    release.wait(5)
    os._exit(17)  # Deliberately skip all client cleanup in this child only.


def supervise(directory, key, ready, boot):
    lab = Rehearsal(directory, Vault(key), timeout=1)
    ready.set()
    lab.supervise(boot=boot)


class ProcessRecovery(unittest.TestCase):
    def setUp(self):
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        self.directory = Path(root.name)
        self.key = os.urandom(32)
        self.lab = Rehearsal(self.directory, Vault(self.key), timeout=1)
        self.ctx = multiprocessing.get_context('spawn')

    def launch(self, target, arg):
        ready = self.ctx.Event()
        child = self.ctx.Process(target=target, args=(self.directory, self.key, ready, arg))
        child.start()
        self.addCleanup(child.join, 6)
        self.assertTrue(ready.wait(5))
        return child

    def test_abrupt_exit(self):
        release = self.ctx.Event()
        client = self.launch(stage_and_exit, release)
        self.assertEqual(self.lab.load()['current'], 1)
        watchdog = self.launch(supervise, False)
        release.set()
        client.join(3)
        self.assertEqual(client.exitcode, 17)
        watchdog.join(5)
        self.assertEqual(watchdog.exitcode, 0)
        self.assertEqual(self.lab.load(), dict(current=10, pending=None))

    def test_boot_after_lock_contention(self):
        self.lab.start(3, online=True, dns=True, memory_ok=True)
        with self.lab.locked():
            worker = self.launch(supervise, True)
            worker.join(.2)
            self.assertTrue(worker.is_alive())
        worker.join(5)
        self.assertEqual(worker.exitcode, 0)
        self.assertEqual(self.lab.load(), dict(current=10, pending=None))

    def test_sync_failure_preserves_previous(self):
        self.lab.store(dict(current=3, pending=None))
        with patch('src.rehearsal.os.fsync', side_effect=OSError('synthetic fault')):
            with self.assertRaises(OSError):
                self.lab.start(1, online=True, dns=True, memory_ok=True)
        self.assertEqual(self.lab.load(), dict(current=3, pending=None))
        self.assertEqual({p.name for p in self.directory.iterdir()}, {'fixture.bin', 'fixture.lock'})

    def test_invalid_state(self):
        for record in (dict(current=True,pending=None), dict(current=3,pending={}),
                       dict(current=1,pending=dict(previous=10,token='a'*32,expires=float('nan')))):
            with self.assertRaises(ValueError):
                self.lab.store(record)
        self.assertFalse(self.lab.state.exists())
