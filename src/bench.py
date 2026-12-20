"""Evaluate paired lab measurements. No network, hardware access or configuration changes."""
import argparse
import csv
from decimal import Decimal, InvalidOperation
from pathlib import Path
import sys

FIELDS = ('mode', 'queue', 'run', 'duration_s', 'router_bytes', 'pwa_bytes', 'extra_ram_bytes',
          'idle_cpu_pct', 'monitor_cpu_pct', 'closed_requests',
          'base_down_mbps', 'down_mbps', 'base_up_mbps', 'up_mbps',
          'base_idle_ms', 'idle_ms', 'base_loaded_p95_ms', 'loaded_p95_ms')
MODES = ('Lite', 'Hybrid', 'Minimal')
QUEUES = ('offload', 'fq_codel', 'CAKE', 'unchanged')
D = Decimal


def number(raw):
    if not isinstance(raw, str) or not raw or len(raw)>20 or raw.count('.')>1 or not raw.replace('.', '', 1).isascii():
        raise ValueError('Malformed measurement')
    if not raw.replace('.', '', 1).isdigit():
        raise ValueError('Expected unsigned decimal')
    try:
        return D(raw)
    except InvalidOperation:
        raise ValueError('Invalid decimal') from None


def analyze(stream):
    rows = csv.DictReader(stream)
    if rows.fieldnames != list(FIELDS):
        raise ValueError('Unexpected columns')
    groups = {}
    for row in rows:
        mode, queue = row['mode'], row['queue']
        if mode not in MODES or queue not in QUEUES or None in row:
            raise ValueError('Invalid profile or extra field')
        values = {k:number(row[k]) for k in FIELDS[2:]}
        for k in ('run','closed_requests','router_bytes','extra_ram_bytes','pwa_bytes'):
            if values[k] != int(values[k]):
                raise ValueError('Expected integer ' + k)
        if values['duration_s'] < 60 or max(values['idle_cpu_pct'], values['monitor_cpu_pct']) > 100:
            raise ValueError('Insufficient duration or impossible CPU')
        if any(values[k] <= 0 for k in ('base_down_mbps','base_up_mbps','base_idle_ms',
                                       'base_loaded_p95_ms','idle_ms','loaded_p95_ms','pwa_bytes')):
            raise ValueError('Missing baseline, latency or PWA size')
        if mode == 'Lite' and not values['router_bytes']:
            raise ValueError('Missing Lite payload')
        run = values['run']
        series = groups.setdefault((mode, queue), {})
        if run not in range(1,6) or run in series:
            raise ValueError('Expected distinct runs 1..5 per profile')
        series[run] = values
    if not groups:
        raise ValueError('No measurements')
    results = {}
    for profile, series in groups.items():
        if len(series) != 5:
            raise ValueError('Incomplete series')
        failures = set()
        losses, added, loaded = [], [], []
        for v in series.values():
            for field, cap in [('router_bytes',1000000),('pwa_bytes',250000),
                               ('extra_ram_bytes',3000000),('idle_cpu_pct',1),
                               ('monitor_cpu_pct',3),('closed_requests',0)]:
                if v[field] > cap:
                    failures.add(field)
            for direction in ('down_mbps', 'up_mbps'):
                base, active = v['base_'+direction], v[direction]
                losses.append(100*(base-active)/base)
                if 100*active < 99*base:
                    failures.add(direction)
            for metric in ('idle_ms','loaded_p95_ms'):
                added.append(v[metric]-v['base_'+metric])
                if added[-1] > 1:
                    failures.add(metric)
            loaded.append(v['loaded_p95_ms'] - v['idle_ms'])
        results[profile] = (sorted(failures), max(losses), max(added), max(loaded))
    return results


def compare_modes(results):
    """Compare placement only, keeping the router queue unchanged.

    A tie or conflicting metrics is reported as a set, never resolved by
    the order of rows in the CSV. No queue or mode is applied here.
    """
    if any((mode, 'unchanged') not in results for mode in MODES):
        raise ValueError('Need five unchanged pairs for each of Lite, Hybrid and Minimal')
    eligible = {}
    for mode in MODES:
        failures, loss, added, loaded = results[mode, 'unchanged']
        if not failures:
            # Negative overhead may be measurement noise. Do not reward it.
            eligible[mode] = tuple(max(D(0), n) for n in (loss, added, loaded))

    def dominates(left, right):
        return left != right and all(a <= b for a,b in zip(left, right))

    return tuple(mode for mode, metrics in eligible.items()
                 if not any(dominates(other, metrics) for other in eligible.values()))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('csv', type=Path)
    parser.add_argument('--compare-modes', action='store_true',
                        help='Compare all three placements with the queue unchanged')
    args = parser.parse_args()
    try:
        with args.csv.open(newline='',encoding='utf-8-sig') as handle:
            results = analyze(handle)
        if args.compare_modes:
            candidates = compare_modes(results)
    except (OSError,ValueError,csv.Error) as err:
        parser.error(str(err))
    for (mode, queue), (failures, loss, extra, delta) in sorted(results.items()):
        status = 'OUTSIDE ' + ','.join(failures) if failures else 'WITHIN'
        print(f'{mode}/{queue} {status} | worst loss {loss:.3f}% | added {extra:.3f} ms | loaded p95 - idle {delta:.3f} ms')
    if args.compare_modes:
        if not candidates:
            print('No eligible placement. Keep monitoring disabled.')
        elif len(candidates) == 1:
            print('Measured candidate (unchanged queue):', candidates[0])
        else:
            print('No unique placement. Compare:', ', '.join(candidates))
        print('Advisory only. No settings changed.')
    return int(any(values[0] for values in results.values()))


if __name__ == '__main__':
    sys.exit(main())
