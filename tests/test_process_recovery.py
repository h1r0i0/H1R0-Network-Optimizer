"""Independent OS processes working on synthetic values in a temporary directory."""
import multiprocessing
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from src.rehearsal import Rehearsal, RecoveryUnconfirmed, DeviceLimitTrial
from src.vault import Vault, VaultError


def request_and_exit(channel):
    channel.send_bytes(b'1')
    if not channel.poll(4) or len(channel.recv_bytes(32)) != 32:
        raise RuntimeError('No acknowledgement')
    os._exit(17)  # Only this synthetic client exits. It never has the vault key.


def observer(directory, key, ready, channel):
    lab = Rehearsal(directory, Vault(key), timeout=1)
    ready.set()
    lab.serve_once(channel, online=True, dns=True, memory_ok=True)


def device_observer(directory, key, ready, channel):
    lab = DeviceLimitTrial(directory, Vault(key), timeout=1)
    ready.set()
    lab.serve_once(channel, online=True, dns=True, memory_ok=True)


def interrupted_observer(directory, key, ready, release):
    lab = Rehearsal(directory, Vault(key))
    with lab.observer_lease():
        lab.start(1, online=True, dns=True, memory_ok=True)
        ready.set()
        release.wait(5)
        os._exit(23)


def replacement_observer(directory, key, ready, _):
    lab = Rehearsal(directory, Vault(key))
    lab.recover_abandoned()
    ready.set()


def supervise(directory, key, ready, boot):
    lab = Rehearsal(directory, Vault(key), timeout=1)
    ready.set()
    lab.supervise(boot=boot)


class ProcessRecovery(unittest.TestCase):
    def test_device_limit_reverts_after_client_disconnect(self):
        trial = DeviceLimitTrial(self.directory, Vault(self.key))
        trial.store(dict(current=25, pending=None))
        sender, receiver = self.ctx.Pipe()
        child = self.launch(device_observer, receiver)
        receiver.close()
        with sender:
            sender.send_bytes(b'5')
            self.assertTrue(sender.poll(4))
            self.assertEqual(len(sender.recv_bytes(32)),32)
            self.assertEqual(trial.load()['current'],5)
        child.join(5)
        self.assertEqual(child.exitcode,0)
        self.assertEqual(trial.load(),dict(current=25,pending=None))
        self.assertFalse(self.lab.state.exists())

    def test_device_trial_denies_provider_and_recovers_on_dns_failure(self):
        trial = DeviceLimitTrial(self.directory,Vault(self.key))
        flags = dict(online=True,dns=True,memory_ok=True)
        for rejected in (False, "wan", {"dns":"auto"}, 1500, 10):
            self.assertRaises(PermissionError,trial.start,rejected,**flags)
        token = trial.start(25,**flags)
        self.assertEqual(trial.check(token=token,online=True,dns=False),0)
        self.lab.state.write_bytes(trial.state.read_bytes())
        self.assertRaises(VaultError,self.lab.load)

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
        sender, receiver = self.ctx.Pipe()
        watchdog = self.launch(observer, receiver)
        receiver.close()
        client = self.ctx.Process(target=request_and_exit, args=(sender,))
        client.start()
        self.addCleanup(client.join, 5)
        sender.close()
        client.join(3)
        self.assertEqual(client.exitcode, 17)
        watchdog.join(5)
        self.assertEqual(watchdog.exitcode, 0)
        self.assertEqual(self.lab.load(), dict(current=10, pending=None))

    def test_observer_exit_releases_lease(self):
        release = self.ctx.Event()
        worker = self.launch(interrupted_observer, release)
        self.assertRaises(BlockingIOError, self.lab.recover_abandoned)
        self.assertEqual(self.lab.load()['current'], 1)
        release.set()
        worker.join(3)
        self.assertEqual(worker.exitcode, 23)
        successor = self.launch(replacement_observer, None)
        successor.join(3)
        self.assertEqual(successor.exitcode, 0)
        self.assertEqual(self.lab.load(), dict(current=10, pending=None))
        self.assertEqual(self.lab.recover_abandoned(), 10)

    def test_late_confirmation_after_observer_exit_restores_nondefault(self):
        self.lab.store(dict(current=3, pending=None))
        release = self.ctx.Event()
        worker = self.launch(interrupted_observer, release)
        token = self.lab.load()['pending']['token']
        release.set()
        worker.join(3)
        self.assertEqual(worker.exitcode, 23)
        self.assertEqual(self.lab.check(token=token, online=True, dns=True), 3)
        self.assertEqual(self.lab.load(), dict(current=3, pending=None))
        self.assertEqual(self.lab.recover_abandoned(), 3)

    def test_lease_exit_revokes_confirmation_even_if_object_is_reused(self):
        with self.lab.observer_lease():
            token = self.lab.start(1, online=True, dns=True, memory_ok=True)
        with self.lab.observer_lease():
            self.assertEqual(self.lab.check(token=token, online=True, dns=True), 10)

    def test_restart_discards_stale_request(self):
        self.lab.start(1, online=True, dns=True, memory_ok=True)
        sender, receiver = self.ctx.Pipe()
        with sender:
            sender.send_bytes(b'3')
            with self.assertRaises(PermissionError):
                self.lab.serve_once(receiver, online=True, dns=True, memory_ok=True)
        self.assertEqual(self.lab.load(), dict(current=10, pending=None))

    def test_no_observer_no_stage(self):
        sender, receiver = self.ctx.Pipe()
        with sender:
            receiver.close()
            with self.assertRaises(OSError):
                sender.send_bytes(b'1')
        self.assertFalse(self.lab.state.exists())

    def test_observer_rejects_bad_request(self):
        sender, receiver = self.ctx.Pipe()
        with sender:
            sender.send_bytes(b'99')
            with self.assertRaises(PermissionError):
                self.lab.serve_once(receiver, online=True, dns=True, memory_ok=True)
        self.assertFalse(self.lab.state.exists())

    def test_lost_key_or_corrupt_record_fails_closed(self):
        self.lab.start(3, online=True, dns=True, memory_ok=True)
        saved = self.lab.state.read_bytes()
        other = Rehearsal(self.directory, Vault(os.urandom(32)))
        with self.assertRaises(VaultError):
            other.supervise(boot=True)
        self.assertEqual(self.lab.state.read_bytes(), saved)
        self.lab.state.write_bytes(saved[:-1])
        with self.assertRaises(VaultError):
            self.lab.supervise(boot=True)
        self.assertEqual(self.lab.state.read_bytes(), saved[:-1])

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

    def test_directory_sync_failure_after_replace(self):
        ok = dict(online=True, dns=True, memory_ok=True)
        for phase in ('stage','confirm'):
            with self.subTest(phase=phase):
                self.lab.store(dict(current=3, pending=None))
                if phase == 'confirm':
                    token = self.lab.start(1, **ok)
                # First sync persists the temporary file. Second sync fails
                # after os.replace. Recovery still has a functioning disk.
                faults = [None, OSError('directory sync'), None, None]
                with patch('src.rehearsal.os.fsync', side_effect=faults):
                    with self.assertRaises(OSError):
                        if phase == 'stage':
                            self.lab.start(1, **ok)
                        else:
                            self.lab.check(token=token, online=True, dns=True)
                self.assertEqual(self.lab.load(), dict(current=3, pending=None))

    def test_oom_during_staging(self):
        self.lab.store(dict(current=3, pending=None))
        with patch.object(Vault, 'seal', side_effect=MemoryError):
            with self.assertRaises(MemoryError):
                self.lab.start(1, online=True, dns=True, memory_ok=True)
        self.assertEqual(self.lab.load(), dict(current=3, pending=None))

    def test_persistent_directory_failure_is_not_success(self):
        self.lab.store(dict(current=3, pending=None))
        faults = [None, OSError('directory sync'), None, OSError('still unavailable')]
        with patch('src.rehearsal.os.fsync', side_effect=faults) as sync:
            with self.assertRaises(RecoveryUnconfirmed):
                self.lab.start(1, online=True, dns=True, memory_ok=True)
            self.assertEqual(sync.call_count, 4)
        self.assertEqual(self.lab.load(), dict(current=3, pending=None))
        with self.assertRaises(RecoveryUnconfirmed):
            self.lab.start(1, online=True, dns=True, memory_ok=True)
        with self.assertRaises(RecoveryUnconfirmed):
            self.lab.supervise(boot=True)
