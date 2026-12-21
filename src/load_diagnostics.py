"""Aggregate timing probes without storing endpoints, addresses or credentials."""
from math import ceil, isfinite
from statistics import median


def summarize(times):
    if type(times) is not list or not 1 <= len(times) <= 10000:
        raise ValueError('Invalid probe count')
    good = []
    changes = []
    previous = None
    for sample in times:
        if sample is not None:
            if type(sample) not in (int, float) or not 0 < sample <= 120000 or not isfinite(sample):
                raise ValueError('Invalid elapsed time')
            good.append(sample)
            if previous is not None:
                changes.append(abs(sample - previous))
        previous = sample
    good.sort()
    return dict(samples=len(good), missing=len(times)-len(good),
                median_ms=median(good) if good else None,
                p95_ms=good[ceil(.95*len(good))-1] if good else None,
                jitter_ms=sum(changes)/len(changes) if changes else None)


def compare(idle, loaded, *, duration, transferred, saturated=False):
    """Positive delta means slower responses. HTTPS failures are not packet loss."""
    if (type(duration) not in (int, float) or not 0 < duration <= 3600 or
            type(transferred) is not int or not 0 < transferred <= 2**50):
        raise ValueError('Invalid transfer')
    before, during = summarize(idle), summarize(loaded)
    complete = all(p['samples'] >= 20 and p['missing'] == 0 for p in (before, during))
    return dict(idle=before, loaded=during, mbps=transferred*8e-6/duration,
                delta_p95_ms=during['p95_ms']-before['p95_ms'] if complete else None,
                sustained=complete and duration >= 8 and saturated is True)
