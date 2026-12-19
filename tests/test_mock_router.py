import unittest
from src.mock_router import request
class MockTests(unittest.TestCase):
    def test_read(self):
        self.assertTrue(request("read_status",{})["simulated"])
    def test_denial(self):
        with self.assertRaises(PermissionError):
            request("reboot",{})
    def test_isolation(self):
        result=request("read_status",{})
        result["connected"]=False
        self.assertTrue(request("read_status",{})["connected"])
