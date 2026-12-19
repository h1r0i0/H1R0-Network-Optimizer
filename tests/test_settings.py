import unittest
from src.settings import Settings
class SettingsTests(unittest.TestCase):
    def test_defaults(self):
        self.assertEqual(Settings().theme,"system")
    def test_invalid(self):
        with self.assertRaises(ValueError):
            Settings(theme="wan")
