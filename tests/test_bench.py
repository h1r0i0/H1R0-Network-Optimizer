from io import StringIO
from unittest import TestCase
from src.bench import analyze, FIELDS


def data(runs=(1,2,3,4,5), **override):
    lines = [','.join(FIELDS)]
    for run in runs:
        row = dict(zip(FIELDS, ['Lite','CAKE',run,60,1000000,250000,3000000,1,3,0,
                                100,99,10,9.9,5,6,40,41]))
        if run==1:
            row.update(override)
        lines.append(','.join(str(row[k]) for k in FIELDS))
    return StringIO('\n'.join(lines))


class BudgetTests(TestCase):
    def test_inclusive(self):
        self.assertEqual(analyze(data())[('Lite','CAKE')], ([],1,1,35))

    def test_one_outlier_blocks(self):
        for k,v in dict(idle_cpu_pct=1.01,monitor_cpu_pct=3.1,router_bytes=1000001,
                        pwa_bytes=250001,extra_ram_bytes=3000001,closed_requests=1,
                        down_mbps=98.99,up_mbps=9.89,idle_ms=6.01,loaded_p95_ms=41.01).items():
            with self.subTest(k=k):
                self.assertEqual(analyze(data(**{k:v}))[('Lite','CAKE')][0],[k])

    def test_invalid_or_incomplete(self):
        for kwargs in (dict(runs=[]), dict(runs=[1,2,3,4]), dict(runs=[1,2,2,3,4]),
                       dict(queue='other'),dict(base_up_mbps=0),dict(duration_s=59),
                       dict(idle_cpu_pct='NaN'),dict(idle_ms='Infinity'),dict(loaded_p95_ms=-2),
                       dict(mode='Hybrid'),dict(router_bytes=0),dict(closed_requests=.5)):
            self.assertRaises(ValueError, analyze, data(**kwargs))
