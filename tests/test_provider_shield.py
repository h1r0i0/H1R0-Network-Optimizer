import unittest
from src.provider_shield import authorize, READ_ACTIONS, recovery_blockers
class ShieldTests(unittest.TestCase):
    def test_recovery_evidence_never_authorizes_writes(self):
        required = recovery_blockers(None)
        for field in ("wan_mtu","wan_vlan","individual_backup","independent_uplink"):
            self.assertIn(field, required)
        facts = dict.fromkeys(required, True)
        for value in (None, False, 0, 1, "auto", 1500):
            self.assertEqual(recovery_blockers(facts | {"wan_mtu": value}), ("wan_mtu",))
        self.assertEqual(recovery_blockers(facts), ())
        self.assertFalse(authorize("restore", {}, ready=not recovery_blockers(facts)))

    def test_reads(self):
        for action in READ_ACTIONS:
            self.assertTrue(authorize(action, {}, ready=True))
    def test_default_deny(self):
        self.assertFalse(authorize("read_status", {}))
    def test_mutations(self):
        for action in ("wan","wan6","pppoe","mac","vlan","mtu","dhcp","route","dns","firewall","sqm","offload","reboot","reset","upgrade","restore","exec","uci","set_ui_theme","unknown"):
            self.assertFalse(authorize(action, {}, ready=True))
    def test_payload(self):
        for payload in (None, [], {"command":"uci"}, {"wan":"changed"}):
            self.assertFalse(authorize("read_status", payload, ready=True))
    def test_types(self):
        for action in (None, [], {}, 1, "READ_STATUS"):
            self.assertFalse(authorize(action, {}, ready=True))
        self.assertFalse(authorize("read_status", {}, ready=1))
