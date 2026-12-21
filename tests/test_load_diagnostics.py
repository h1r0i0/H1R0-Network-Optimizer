import unittest
from src.load_diagnostics import compare, summarize


class LoadDiagnostics(unittest.TestCase):
    def test_no_gap_interpolation(self):
        r = summarize([1, 3, None, 10])
        self.assertEqual((r['missing'], r['jitter_ms']), (1, 2))
        self.assertIsNone(summarize([None])['median_ms'])

    def test_paired(self):
        args = dict(duration=10, transferred=12500000)
        r = compare([1]*20, [4]*19+[100], **args)
        self.assertEqual((r['delta_p95_ms'], r['mbps']), (3, 10))
        self.assertFalse(r['sustained'])
        self.assertTrue(compare([1]*20, [2]*20, saturated=True, **args)['sustained'])
        self.assertIsNone(compare([1]*20, [2]*19, **args)['delta_p95_ms'])
        self.assertIsNone(compare([1]*20, [2]*20+[None], **args)['delta_p95_ms'])

    def test_reject_invalid(self):
        for value in (0, True, -1, '2', float('nan'), float('inf')):
            self.assertRaises(ValueError, summarize, [value])
