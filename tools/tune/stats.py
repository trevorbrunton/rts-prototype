"""Paired before/after comparisons on the same seeds."""
import math
from dataclasses import dataclass


def sign_test(wins, losses):
    """Two-sided exact sign test on the pairs that changed (ties dropped)."""
    n = wins + losses
    if n == 0:
        return 1.0
    k = min(wins, losses)
    tail = sum(math.comb(n, i) for i in range(k + 1)) / 2 ** n
    return min(1.0, 2 * tail)


def wilson(successes, n, z=1.96):
    if n == 0:
        return 0.0, 1.0
    p = successes / n
    d = 1 + z * z / n
    c = (p + z * z / (2 * n)) / d
    h = z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return c - h, c + h


@dataclass
class Paired:
    n: int            # pairs where both runs have a value
    before: float     # mean value before
    after: float
    delta: float      # mean(after - before)
    up: int           # pairs that went up
    down: int
    p_value: float


def paired(before, after, value):
    """Matches are paired by key (difficulties, seats' factions, seed); value(match) gives a number or None."""
    a = {m.key: m for m in after}
    xs = []
    for m in before:
        if m.key not in a:
            continue
        vb, va = value(m), value(a[m.key])
        if vb is None or va is None:
            continue
        xs.append((vb, va))
    if not xs:
        return Paired(0, 0.0, 0.0, 0.0, 0, 0, 1.0)
    up = sum(1 for b, x in xs if x > b)
    down = sum(1 for b, x in xs if x < b)
    n = len(xs)
    before_m = sum(b for b, _ in xs) / n
    after_m = sum(x for _, x in xs) / n
    return Paired(n, before_m, after_m, after_m - before_m, up, down, sign_test(up, down))
