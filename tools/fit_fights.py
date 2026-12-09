#!/usr/bin/env python3
"""Fit the fight predictor from self-play fights (arXiv build plan item E; Assets/Game/Scripts/AI/FightPredictor.cs).

Usage:  tools/fit_fights.py FOLDER [FOLDER ...]   every *.log below each folder (a self-play round run with FIGHTS=1)
        tools/fit_fights.py --selftest            checks the maths on made-up fights

Reads the "RTS aitest fight:" lines (SelfPlay/FightLog.cs). A fight counts when it finished, both sides committed
power, no turret of either side was in reach, and one side kept a clearly larger share of what it committed.
Fights are split into a fitting half and a held-out half by match (log file and seed), so fights from one match
never land on both sides.

Win chance: FightPredictor.WinChance is 1 / (1 + exp(-Steep * ln(ours / theirs))). This fits Steep on the fitting
half by maximum likelihood, then compares the fitted Steep with the shipped one (FightPredictor.Steep) on the held-out
half: log loss, Brier score and accuracy. It does this twice, once with the power each side committed over the whole
fight and once with the power in reach at first contact, and says which predicts better.

Share left: FightPredictor.Survivors uses Lanchester's square law, sqrt(1 - r^2), where r is the loser's power over
the winner's (damage falls as a side's units die, and every unit can fire). The linear law, 1 - r (units fight one at
a time, so losses don't cut a side's damage), is the variant. Both are scored on the winner's real share left in the
held-out half (mean absolute error), and the better one is named.

Standard library only.
"""
import glob, math, os, sys, zlib

SHIPPED_STEEP = 4.0   # FightPredictor.Steep
PREFIX = "RTS aitest fight: "


def parse_line(line):
    i = line.find(PREFIX)
    if i < 0:
        return None
    f = {}
    for tok in line[i + len(PREFIX):].split():
        if "=" in tok:
            k, v = tok.split("=", 1)
            f[k] = v
    try:
        return {
            "seed": int(f["seed"]), "t": float(f["t"]), "p": (float(f["p0"]), float(f["p1"])),
            "first": (float(f["first0"]), float(f["first1"])), "left": (float(f["left0"]), float(f["left1"])),
            "turrets": (int(f["turrets0"]), int(f["turrets1"])), "winner": f["winner"],
            "unfinished": f.get("unfinished") == "1",
        }
    except (KeyError, ValueError):
        return None


def read(folders):
    fights = []
    for folder in folders:
        for path in sorted(glob.glob(os.path.join(folder, "**", "*.log"), recursive=True)):
            with open(path, errors="replace") as fh:
                for line in fh:
                    fight = parse_line(line)
                    if fight:
                        fight["match"] = os.path.relpath(path, folder) + "#" + str(fight["seed"])
                        fights.append(fight)
    return fights


def usable(f):
    return (not f["unfinished"] and f["p"][0] > 0 and f["p"][1] > 0 and f["turrets"] == (0, 0)
            and f["winner"] in ("p0", "p1"))


def held_out(f):
    """True for the held-out half: decided by the match, so one match's fights stay together."""
    return zlib.crc32(f["match"].encode()) % 2 == 1


def example(f, use):
    """(x, y): x = ln(slot 0's power / slot 1's), y = 1 if slot 0 won."""
    a, b = f[use]
    if a <= 0 or b <= 0:
        return None
    return math.log(a / b), 1.0 if f["winner"] == "p0" else 0.0


def sigmoid(z):
    if z >= 0:
        return 1.0 / (1.0 + math.exp(-z))
    e = math.exp(z)
    return e / (1.0 + e)


def fit_steep(data):
    """Maximum-likelihood slope k for P(y=1) = sigmoid(k x) (no intercept: the predictor is symmetric). Newton's method."""
    k = SHIPPED_STEEP
    for _ in range(100):
        g = h = 0.0
        for x, y in data:
            p = sigmoid(k * x)
            g += (y - p) * x
            h += p * (1 - p) * x * x
        if h <= 1e-12:
            break
        step = g / h
        k += step
        k = max(0.01, min(k, 100.0))
        if abs(step) < 1e-9:
            break
    return k


def scores(data, k):
    """(log loss, Brier score, accuracy) of sigmoid(k x) on data."""
    if not data:
        return float("nan"), float("nan"), float("nan")
    ll = br = acc = 0.0
    for x, y in data:
        p = min(max(sigmoid(k * x), 1e-9), 1 - 1e-9)
        ll -= y * math.log(p) + (1 - y) * math.log(1 - p)
        br += (p - y) ** 2
        acc += 1.0 if (p >= 0.5) == (y == 1.0) else 0.0
    n = len(data)
    return ll / n, br / n, acc / n


def survivors_error(fights):
    """Mean absolute error of the square law and the linear law for the winner's share left."""
    sq = lin = 0.0
    n = 0
    for f in fights:
        w = 0 if f["winner"] == "p0" else 1
        ours, theirs = f["p"][w], f["p"][1 - w]
        if ours <= 0:
            continue
        r = theirs / ours
        square = math.sqrt(1 - r * r) if r < 1 else 0.0
        linear = 1 - r if r < 1 else 0.0
        real = f["left"][w]
        sq += abs(square - real)
        lin += abs(linear - real)
        n += 1
    return (sq / n, lin / n, n) if n else (float("nan"), float("nan"), 0)


def report(fights, out=print):
    all_n = len(fights)
    good = [f for f in fights if usable(f)]
    out("Fights read: %d. Used: %d (left out: unfinished, a turret in reach, an even result, or no power on a side)." % (all_n, len(good)))
    if len(good) < 20:
        out("Too few fights to fit (need at least 20). Run a self-play round with FIGHTS=1.")
        return None
    train = [f for f in good if not held_out(f)]
    test = [f for f in good if held_out(f)]
    out("Fitting half: %d fights. Held-out half: %d fights." % (len(train), len(test)))
    out("")
    out("Win chance, held-out half (lower log loss and Brier are better):")
    out("| Power used | Steep | Log loss | Brier | Accuracy |")
    out("|---|---|---|---|---|")
    best = None
    for use, label in (("p", "committed"), ("first", "at first contact")):
        tr = [e for e in (example(f, use) for f in train) if e]
        te = [e for e in (example(f, use) for f in test) if e]
        if len(tr) < 10 or not te:
            out("| %s | - | too few fights | | |" % label)
            continue
        k = fit_steep(tr)
        for kk, name in ((SHIPPED_STEEP, "shipped %.2f" % SHIPPED_STEEP), (k, "fitted %.2f" % k)):
            ll, b, a = scores(te, kk)
            out("| %s | %s | %.4f | %.4f | %.1f%% |" % (label, name, ll, b, 100 * a))
            if best is None or ll < best[0]:
                best = (ll, label, kk, name.startswith("fitted"))
    sq, lin, n = survivors_error(test)
    out("")
    out("Share left by the winner, held-out half (%d fights), mean absolute error: square law %.3f, linear law %.3f." % (n, sq, lin))
    out("")
    if best:
        out("Best win-chance predictor: %s power with Steep %.2f%s." % (best[1], best[2], "" if best[3] else " (the shipped value)"))
    if n:
        out("Better share-left law: %s." % ("square (as shipped)" if sq <= lin else "linear"))
    return best, (sq, lin)


def selftest():
    import random
    rng = random.Random(7)
    true_k = 2.5
    fights = []
    for m in range(400):
        for _ in range(3):
            a = rng.uniform(100, 1000)
            b = a * math.exp(rng.gauss(0, 0.5))
            win0 = rng.random() < sigmoid(true_k * math.log(a / b))
            w, l = (a, b) if win0 else (b, a)
            r = l / w
            share = math.sqrt(1 - r * r) if r < 1 else 0.05
            left = (share, 0.0) if win0 else (0.0, share)
            fights.append({"seed": m, "t": 100.0, "p": (a, b), "first": (a, b), "left": left, "turrets": (0, 0),
                           "winner": "p0" if win0 else "p1", "unfinished": False, "match": "selftest#%d" % m})
    # filtered out: unfinished, turrets, even, no power
    fights.append(dict(fights[0], unfinished=True))
    fights.append(dict(fights[0], turrets=(1, 0)))
    fights.append(dict(fights[0], winner="even"))
    fights.append(dict(fights[0], p=(0.0, 100.0)))
    assert sum(1 for f in fights if usable(f)) == 1200
    line = "x RTS aitest fight: seed=5 t=301 dur=22 p0=812.5 p1=640 first0=500 first1=400 left0=0.4 left1=0 n0=8 n1=6 lost0=3 lost1=6 turrets0=0 turrets1=1 winner=p0"
    f = parse_line(line)
    assert f and f["p"] == (812.5, 640.0) and f["turrets"] == (0, 1) and f["winner"] == "p0" and not f["unfinished"]
    assert parse_line(line + " unfinished=1")["unfinished"]
    assert parse_line("RTS aitest fight: seed=1") is None
    lines = []
    best, (sq, lin) = report(fights, out=lines.append)
    k = best[2]
    assert abs(k - true_k) < 0.5, "fitted Steep %.2f should be near %.2f" % (k, true_k)
    assert sq < lin, "made-up fights follow the square law"
    k0 = fit_steep([(1.0, 1.0), (-1.0, 0.0), (0.5, 0.0), (-0.5, 1.0)])
    assert 0.01 <= k0 <= 100
    print("fit_fights selftest: PASS (fitted Steep %.2f from true %.2f)" % (k, true_k))


def main(argv):
    if len(argv) == 2 and argv[1] == "--selftest":
        selftest()
        return 0
    if len(argv) < 2:
        print(__doc__.strip().split("\n\n")[1])
        return 2
    fights = read(argv[1:])
    return 0 if report(fights) is not None else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
