import unittest
from src.adaptive import choose_polling
class AdaptiveTests(unittest.TestCase):
    def test_thresholds(self):
        for cpu,ram,mode in [(0,0,"normal"),(40,0,"economy"),(65,0,"minimal"),(0,80,"minimal"),(85,0,"overload"),(0,90,"overload")]:
            self.assertEqual(choose_polling(cpu,ram,visible=True).mode,mode)
    def test_closed(self):
        self.assertIsNone(choose_polling(0,0,visible=False).speed_seconds)
    def test_invalid(self):
        for x in (float("nan"),float("inf"),-1,101,None,True):
            self.assertIsNone(choose_polling(x,0,visible=True).speed_seconds)
    def test_gaming(self):
        self.assertEqual(choose_polling(0,0,visible=True,gaming=True).mode,"economy")
