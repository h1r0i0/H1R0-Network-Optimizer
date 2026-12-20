from io import StringIO
from unittest import TestCase
from src.bench import analyze, compare_modes, FIELDS, MODES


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

    def comparisons(self, **overrides):
        lines = [','.join(FIELDS)]
        for mode in MODES:
            for i in range(1,6):
                sample = data(runs=[1], mode=mode, queue='unchanged', **overrides.get(mode, {}))
                parts = sample.getvalue().splitlines()[1].split(',')
                parts[2] = str(i)
                lines.append(','.join(parts))
        return analyze(StringIO('\n'.join(lines)))

    def test_compare_tie_or_tradeoff(self):
        self.assertEqual(compare_modes(self.comparisons()), MODES)
        tradeoff = self.comparisons(Lite=dict(down_mbps=100,up_mbps=10),
                                    Hybrid=dict(idle_ms=5,loaded_p95_ms=39))
        self.assertEqual(compare_modes(tradeoff), ('Lite','Hybrid'))

    def test_compare_requires_same_queue(self):
        results = self.comparisons()
        results['Lite','CAKE'] = results.pop(('Lite','unchanged'))
        self.assertRaises(ValueError, compare_modes, results)

    def test_compare_blocks_failed_modes(self):
        results = self.comparisons(Lite=dict(closed_requests=1),Hybrid=dict(monitor_cpu_pct=4))
        self.assertEqual(compare_modes(results), ('Minimal',))
        failures = {mode:dict(closed_requests=1) for mode in MODES}
        self.assertEqual(compare_modes(self.comparisons(**failures)), ())

    def test_compare_best_and_noise(self):
        results = self.comparisons(Hybrid=dict(idle_ms=5,loaded_p95_ms=38))
        self.assertEqual(compare_modes(results), ('Hybrid',))
        noise = self.comparisons(Lite=dict(down_mbps=105,up_mbps=11),
                                 Hybrid=dict(down_mbps=100,up_mbps=10))
        self.assertEqual(compare_modes(noise), ('Lite','Hybrid'))
