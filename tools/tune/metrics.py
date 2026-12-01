"""What a round is judged on: faction balance, difficulty order, slot bias and exploits, and the stop criteria."""
from dataclasses import dataclass, field

RANK = {"easy": 0, "normal": 1, "hard": 2}

# the plan's stop criteria
MAX_FACTION_RATE = 0.55     # no faction wins more than this in mirror-difficulty matches
MIN_ORDER_RATE = 0.60       # each higher difficulty beats each lower one at least this often
MAX_EXPLOIT_RATE = 0.70     # no exploit build beats Normal more often than this


def score_for(m, side):
    """1 for a win, 0.5 for a draw, 0 for a loss, from one seat's point of view."""
    return 0.5 if m.winner == "draw" else 1.0 if m.winner == side else 0.0


def outcome_for_faction(m, faction):
    """The faction's result in this match, or None if it didn't play or played both seats."""
    if (m.f0 == faction) == (m.f1 == faction):
        return None
    return score_for(m, "p0" if m.f0 == faction else "p1")


def faction_rates(matches):
    """Each faction's share of points in matches between two different factions at the same difficulty."""
    pts, n = {}, {}
    for m in matches:
        if m.d0 != m.d1 or m.f0 == m.f1:
            continue
        for side, f in (("p0", m.f0), ("p1", m.f1)):
            pts[f] = pts.get(f, 0.0) + score_for(m, side)
            n[f] = n.get(f, 0) + 1
    return {f: pts[f] / n[f] for f in n}


def difficulty_order(matches):
    """For each cross-difficulty pairing that was played, the share the higher difficulty won ("hard>normal")."""
    pts, n = {}, {}
    for m in matches:
        if m.d0 == m.d1:
            continue
        hi, lo = ("p0", "p1") if RANK[m.d0] > RANK[m.d1] else ("p1", "p0")
        k = f"{m.d0 if hi == 'p0' else m.d1}>{m.d1 if hi == 'p0' else m.d0}"
        pts[k] = pts.get(k, 0.0) + score_for(m, hi)
        n[k] = n.get(k, 0) + 1
    return {k: pts[k] / n[k] for k in n}


def order_holds(order, threshold=MIN_ORDER_RATE):
    return all(v >= threshold for v in order.values())


ORDER_TOLERANCE = 0.05     # a tweak may leave a cross-difficulty rate at most this much below min(60%, baseline)


def order_kept(order, base_order, tolerance=ORDER_TOLERANCE):
    """The difficulty order is no worse than the baseline's: each pairing at least min(60%, baseline) - tolerance.
    (order_holds is the absolute stop criterion; a tweak is judged against where the game already is.)"""
    return bool(order) and all(v >= min(MIN_ORDER_RATE, base_order.get(k, MIN_ORDER_RATE)) - tolerance for k, v in order.items())


def slot_rate(matches, side="p1"):
    ms = [m for m in matches if m.d0 == m.d1]
    return sum(score_for(m, side) for m in ms) / len(ms) if ms else None


def balance_loss(rates):
    """Sum of squared distances from 50%: 0 is perfect balance."""
    return sum((r - 0.5) ** 2 for r in rates.values())


@dataclass
class Summary:
    faction: dict
    order: dict
    exploits: dict = field(default_factory=dict)   # exploit id -> its win rate against Normal
    slot1: float = None
    matches: int = 0

    @staticmethod
    def of(matches, exploits=None):
        return Summary(faction=faction_rates(matches), order=difficulty_order(matches), exploits=dict(exploits or {}),
                       slot1=slot_rate(matches), matches=len(matches))


def stop_check(s):
    """The plan's three stop criteria. exploits is None (unknown) until an exploit round has run."""
    balance = bool(s.faction) and max(s.faction.values()) <= MAX_FACTION_RATE
    order = bool(s.order) and order_holds(s.order)
    exploits = None if not s.exploits else max(s.exploits.values()) <= MAX_EXPLOIT_RATE
    return {"balance": balance, "order": order, "exploits": exploits, "done": balance and order and exploits is True}
