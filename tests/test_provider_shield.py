import unittest
from src.provider_shield import authorize, READ_ACTIONS
class ShieldTests(unittest.TestCase):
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
