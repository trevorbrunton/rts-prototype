"""What a round is judged on: faction balance, difficulty order, slot bias and exploits, and the stop criteria."""
import math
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


# ---------- AI behaviour (training round T3) ----------

BEHAVIOUR_TOLERANCE = 0.03   # the smallest drop a behaviour share may take before a tweak is refused
BEHAVIOUR_Z = 2.0            # ...or this many standard errors of the difference between two runs, if larger
T3_MAX_IDLE = 0.15           # idle armies under 15% of Normal and Hard sides (Easy's long first-attack wait is by design)
T3_MIN_SCOUT = 0.90          # Normal finds the enemy main in 90% of games (counted per Normal side)


def behaviour(matches):
    """Shares a T3 round is judged on, with the counts they are over (in "n"):
    idle: sides whose army sat idle for more than half the match (as selfplay_report counts it);
    scout_normal: Normal sides (in any pairing; a Normal mirror counts twice) that found the enemy main base;
    close, comeback: matches the fun meter marked close / a comeback (None when no match has fun data)."""
    from .results import selfplay_report
    num = selfplay_report.num
    sides = [(m, m.sides.get(x)) for m in matches for x in ("p0", "p1") if m.sides.get(x)]
    idle = [1.0 if num(s.get("idleArmy")) > 0.5 * m.time else 0.0 for m, s in sides]
    # the T3 target leaves Easy out: Easy waits 360 s for its first attack and 150 s between attacks on purpose (12 Dec)
    idle_nh = [x for x, (_, s) in zip(idle, sides) if s.get("difficulty") in ("normal", "hard")]
    scout = [0.0 if s.get("scouted", "no") in ("no", None) else 1.0 for _, s in sides if s.get("difficulty") == "normal"]
    fun = [m.fun for m in matches if getattr(m, "fun", None)]
    close = [1.0 if f.get("close") == "1" else 0.0 for f in fun]
    comeback = [1.0 if f.get("comeback") == "1" else 0.0 for f in fun]

    def share(xs):
        return sum(xs) / len(xs) if xs else None
    return {"idle": share(idle), "idle_nh": share(idle_nh), "scout_normal": share(scout), "close": share(close), "comeback": share(comeback),
            "n": {"idle": len(idle), "idle_nh": len(idle_nh), "scout_normal": len(scout), "close": len(close), "comeback": len(comeback)}}


def behaviour_kept(new, base, tolerance=BEHAVIOUR_TOLERANCE, z=BEHAVIOUR_Z):
    """No behaviour share moved the wrong way by more than the larger of the tolerance and z standard errors of
    the difference (when both runs carry counts); unknown values are not judged."""
    def allowed(key, p):
        na, nb = (new.get("n") or {}).get(key), (base.get("n") or {}).get(key)
        if not na or not nb:
            return tolerance
        return max(tolerance, z * math.sqrt(max(p * (1 - p), 0.0) * (1 / na + 1 / nb)))

    def ok(key, higher_is_better):
        a, b = new.get(key), base.get(key)
        if a is None or b is None:
            return True
        return a >= b - allowed(key, b) if higher_is_better else a <= b + allowed(key, b)
    return ok("idle", False) and ok("scout_normal", True) and ok("close", True) and ok("comeback", True)


def t3_check(b, b0):
    """The plan's T3 stop rule: idle armies under 15% of Normal and Hard sides (all sides for a summary without them), Normal finds the enemy main in 90% of games,
    close games and comebacks up on the B0 baseline. None where a value is unknown."""
    def known(*vals):
        return all(v is not None for v in vals)
    idle = b["idle_nh"] if "idle_nh" in b else b.get("idle")   # an older summary has no idle_nh: all sides; no Normal or Hard sides: unknown
    c = {"idle": idle < T3_MAX_IDLE if known(idle) else None,
         "scout": b["scout_normal"] >= T3_MIN_SCOUT if known(b.get("scout_normal")) else None,
         "close": b["close"] > b0["close"] if known(b.get("close"), b0.get("close")) else None,
         "comeback": b["comeback"] > b0["comeback"] if known(b.get("comeback"), b0.get("comeback")) else None}
    c["done"] = None if any(v is None for v in c.values()) else all(c.values())
    return c


@dataclass
class Summary:
    faction: dict
    order: dict
    exploits: dict = field(default_factory=dict)   # exploit id -> its win rate against Normal
    slot1: float = None
    matches: int = 0
    behaviour: dict = field(default_factory=dict)

    @staticmethod
    def of(matches, exploits=None):
        return Summary(faction=faction_rates(matches), order=difficulty_order(matches), exploits=dict(exploits or {}),
                       slot1=slot_rate(matches), matches=len(matches), behaviour=behaviour(matches))


def stop_check(s):
    """The plan's three stop criteria. exploits is None (unknown) until an exploit round has run."""
    balance = bool(s.faction) and max(s.faction.values()) <= MAX_FACTION_RATE
    order = bool(s.order) and order_holds(s.order)
    exploits = None if not s.exploits else max(s.exploits.values()) <= MAX_EXPLOIT_RATE
    return {"balance": balance, "order": order, "exploits": exploits, "done": balance and order and exploits is True}
