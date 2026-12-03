"""Balance search (build plan item A, docs/research/arxiv/build-plan.md).

A balance target is a matchup matrix: for each faction pair at each mirror difficulty, the share of matches the
first faction should win and how far from it is still fine (arXiv 2006.04419, "Metagame Autobalancing"). The search
looks for values of a few balance dials that bring every cell inside its tolerance, with Bayesian optimisation: a
Gaussian-process model of the loss over the dials, Expected Improvement to pick the next setting, and more matches
for settings the model finds more promising (arXiv 2602.06232, "RuleSmith"). The best setting is then checked on
fresh seeds. Nothing is written into the game: the result is a report and a best.tuning file for a person to adopt.

Pure Python (no numpy): the Mac's python only needs the standard library. See docs/selfplay/tuning/balance.md.
"""
import json
import math
import os
import random
import time
from dataclasses import dataclass, asdict

from . import metrics, plan, proposals

FACTIONS = ("compact", "drift", "seamkin")    # menu order: plan's faction indexes 0, 1, 2
DIFFS = ("easy", "normal", "hard")
DEFAULT_TOL = 0.10
RAW_WEIGHT = 0.25          # the loss also counts plain squared distance a little, so "inside" settings still rank
SEARCH_SEED = plan.FIRST_SEED + 20000    # seeds no tuning round, screen, confirm or league uses
SEED_STRIDE = 50           # each evaluation plays its own seeds (at most this many matches per cell)
CHECK_SEED = plan.FIRST_SEED + 90000
CHECK_Z = 1.645            # 90% intervals for the final check
CHECK_SHARE = 0.95         # and every cell must finish at least this share of its planned matches
POOL = 800                 # settings the acquisition step scores each iteration


# ---------- The target ----------

@dataclass
class Cell:
    a: str           # the faction whose win share is targeted
    b: str
    difficulty: str
    target: float = 0.5
    tol: float = DEFAULT_TOL

    @property
    def key(self):
        return f"{self.a}-{self.b}@{self.difficulty}"


def default_target(tol=DEFAULT_TOL):
    """Every faction pair at 50% at every mirror difficulty (the Seamkin thread's suggested start)."""
    return [Cell(a, b, d, 0.5, tol) for d in DIFFS for i, a in enumerate(FACTIONS) for b in FACTIONS[i + 1:]]


def parse_target(obj):
    """{"tolerance": 0.1, "cells": [{"pair": "compact-seamkin", "difficulty": "easy", "target": 0.5, "tol": 0.1}]}"""
    tol = float(obj.get("tolerance", DEFAULT_TOL))
    cells, seen = [], set()
    for c in obj.get("cells", []):
        a, _, b = str(c["pair"]).partition("-")
        d = c.get("difficulty", "normal")
        if a not in FACTIONS or b not in FACTIONS or a == b:
            raise ValueError(f"bad pair {c['pair']!r}: two different factions from {', '.join(FACTIONS)}")
        if d not in DIFFS:
            raise ValueError(f"bad difficulty {d!r}")
        t, ct = float(c.get("target", 0.5)), float(c.get("tol", tol))
        if not 0.0 < t < 1.0 or not 0.0 <= ct < 0.5:
            raise ValueError(f"{c['pair']}@{d}: target must be in (0, 1) and tol in [0, 0.5)")
        if (frozenset((a, b)), d) in seen:
            raise ValueError(f"{c['pair']}@{d} is listed twice")
        seen.add((frozenset((a, b)), d))
        cells.append(Cell(a, b, d, t, ct))
    if not cells:
        raise ValueError("the target has no cells")
    return cells


def load_target(path):
    if not path:
        return default_target()
    with open(path) as f:
        return parse_target(json.load(f))


def cell_rates(matches, cells):
    """{cell key: (a's share of points, matches)} over mirror-difficulty matches between the cell's two factions."""
    out = {}
    for c in cells:
        pts, n = 0.0, 0
        for m in matches:
            if m.d0 != c.difficulty or m.d1 != c.difficulty or {m.f0, m.f1} != {c.a, c.b}:
                continue
            pts += metrics.score_for(m, "p0" if m.f0 == c.a else "p1")
            n += 1
        out[c.key] = (pts / n if n else None, n)
    return out


def loss(rates, cells):
    """Mean squared distance outside each cell's tolerance, plus a little plain squared distance. A cell with no
    matches counts as the worst case, so a broken setting can never look good. The plain part has the sampling
    noise taken out (a measured rate is off by about r(1-r)/n squared even when the true rate is on target), so
    settings played with fewer matches don't look worse just for being noisier."""
    total = 0.0
    for c in cells:
        r, n = rates.get(c.key, (None, 0))
        if r is None:
            total += 1.0
            continue
        d = abs(r - c.target)
        raw = max(0.0, d * d - (r * (1 - r) / (n - 1) if n > 1 else 0.0))
        total += max(0.0, d - c.tol) ** 2 + RAW_WEIGHT * raw
    return total / len(cells)


def inside(rates, cells):
    return {c.key: rates.get(c.key, (None, 0))[0] is not None and abs(rates[c.key][0] - c.target) <= c.tol for c in cells}


def wilson(r, n, z=CHECK_Z):
    """The Wilson score interval for a win share r measured over n matches."""
    if not n:
        return 0.0, 1.0
    den = 1 + z * z / n
    mid = (r + z * z / (2 * n)) / den
    half = z * math.sqrt(r * (1 - r) / n + z * z / (4 * n * n)) / den
    return max(0.0, mid - half), min(1.0, mid + half)


def consistent(rates, cells, z=CHECK_Z):
    """Per cell: the measured rate's 90% interval overlaps the target band, so the matches don't show it outside.
    (Demanding every measured rate inside the band fails a perfectly balanced game most of the time: at 50% and 20
    matches a cell lands within 10 points only about 74% of the time, so all 9 cells about 6% of the time.)"""
    out = {}
    for c in cells:
        r, n = rates.get(c.key, (None, 0))
        if r is None:
            out[c.key] = False
            continue
        lo, hi = wilson(r, n, z)
        out[c.key] = hi >= c.target - c.tol and lo <= c.target + c.tol
    return out


# ---------- Dials ----------

@dataclass
class Dial:
    key: str
    lo: float
    hi: float
    step: float      # values are snapped to lo + k * step (1 for whole numbers)
    default: float = None

    def snap(self, v):
        v = min(max(v, self.lo), self.hi)
        k = round((v - self.lo) / self.step)
        return round(min(self.lo + k * self.step, self.hi), 6)

    def to_unit(self, v):
        return 0.0 if self.hi == self.lo else (v - self.lo) / (self.hi - self.lo)

    def from_unit(self, u):
        return self.snap(self.lo + u * (self.hi - self.lo))


def parse_dials(spec, catalog_text, base=""):
    """'key:lo:hi[:step],...' checked against the player's catalogue. Whole-number keys get step 1 by default.
    The starting value of each dial is the one in force: the compiled value with base (accepted.tuning) applied."""
    cat = proposals.parse_catalog(proposals.apply_accepted(catalog_text, base))
    dials = []
    for part in [p.strip() for p in spec.split(",") if p.strip()]:
        bits = part.split(":")
        if len(bits) not in (3, 4):
            raise ValueError(f"bad dial {part!r}: use key:lo:hi or key:lo:hi:step")
        key = bits[0]
        if key not in cat:
            raise ValueError(f"{key} is not in the tuning catalogue")
        if key.startswith(("ai.", "slot", "seat", "rival")):
            raise ValueError(f"{key} is an AI key; the balance search moves balance numbers only")
        lo, hi = float(bits[1]), float(bits[2])
        if cat.types.get(key) == "bool":
            raise ValueError(f"{key} is a switch, not a dial")
        whole = cat.types.get(key) == "int"
        step = round(float(bits[3]) if len(bits) == 4 else (1.0 if whole else (hi - lo) / 20), 6)
        if not lo < hi or step <= 0 or (whole and step != int(step)):
            raise ValueError(f"bad range or step for {key}")
        if whole and (lo != int(lo) or hi != int(hi)):
            raise ValueError(f"{key} takes whole numbers: give whole bounds")
        d = cat[key]
        if not lo <= d <= hi:
            raise ValueError(f"{key}'s shipped value {d} is outside {lo}..{hi}")
        dials.append(Dial(key, lo, hi, step, d))
    if not dials:
        raise ValueError("no dials given")
    if len({d.key for d in dials}) != len(dials):
        raise ValueError("a dial is listed twice")
    return dials


def tuning_text(base, dials, values):
    lines = [base.strip()] if base and base.strip() else []
    lines += [f"{d.key} = {fmt(values[d.key])}" for d in dials]
    return "\n".join(lines) + "\n"


def fmt(v):
    return str(int(v)) if float(v).is_integer() else f"{v:g}"


# ---------- A small Gaussian process (no numpy) ----------

def _chol(a):
    n = len(a)
    l = [[0.0] * n for _ in range(n)]
    for i in range(n):
        for j in range(i + 1):
            s = a[i][j] - sum(l[i][k] * l[j][k] for k in range(j))
            if i == j:
                if s <= 0:
                    raise ValueError("matrix not positive definite")
                l[i][i] = math.sqrt(s)
            else:
                l[i][j] = s / l[j][j]
    return l


def _solve_lower(l, b):
    x = []
    for i in range(len(b)):
        x.append((b[i] - sum(l[i][k] * x[k] for k in range(i))) / l[i][i])
    return x


def _solve_upper_t(l, b):
    n = len(b)
    x = [0.0] * n
    for i in reversed(range(n)):
        x[i] = (b[i] - sum(l[k][i] * x[k] for k in range(i + 1, n))) / l[i][i]
    return x


class GP:
    """Zero-mean GP on standardised losses with a squared-exponential kernel, per-point noise, and a length scale
    picked from a few candidates by marginal likelihood."""
    SCALES = (0.1, 0.2, 0.35, 0.6, 1.0)

    def __init__(self, xs, ys, noise):
        self.xs = xs
        self.mu = sum(ys) / len(ys)
        sd = math.sqrt(sum((y - self.mu) ** 2 for y in ys) / max(1, len(ys) - 1)) or 1.0
        self.sd = sd
        self.ys = [(y - self.mu) / sd for y in ys]
        self.noise = [max(v / (sd * sd), 1e-6) for v in noise]
        best = None
        for ls in self.SCALES:
            try:
                l, alpha, ll = self._fit(ls)
            except ValueError:
                continue
            if best is None or ll > best[0]:
                best = (ll, ls, l, alpha)
        if best is None:
            raise ValueError("could not fit the model")
        _, self.ls, self.l, self.alpha = best

    def k(self, a, b, ls=None):
        ls = ls or self.ls
        return math.exp(-0.5 * sum((x - y) ** 2 for x, y in zip(a, b)) / (ls * ls))

    def _fit(self, ls):
        n = len(self.xs)
        kmat = [[self.k(self.xs[i], self.xs[j], ls) + (self.noise[i] if i == j else 0.0) for j in range(n)] for i in range(n)]
        l = _chol(kmat)
        alpha = _solve_upper_t(l, _solve_lower(l, self.ys))
        ll = -0.5 * sum(y * a for y, a in zip(self.ys, alpha)) - sum(math.log(l[i][i]) for i in range(n))
        return l, alpha, ll

    def predict(self, x):
        ks = [self.k(x, xi) for xi in self.xs]
        m = sum(k * a for k, a in zip(ks, self.alpha))
        v = _solve_lower(self.l, ks)
        var = max(1.0 - sum(t * t for t in v), 1e-12)
        return self.mu + self.sd * m, self.sd * math.sqrt(var)


# ---------- The search ----------

@dataclass
class SearchConfig:
    out_dir: str
    iterations: int = 40           # evaluations after the starting design
    hours: float = 8.0
    min_matches: int = 6           # per cell, for a setting the model is unsure about
    max_matches: int = 20          # per cell, for the most promising settings
    check_matches: int = 40        # per cell, for the final check on fresh seeds (best and shipped both play it)
    initial: int = 0               # starting settings (0: 2 x dials + 1, the shipped values first)
    seed: int = 1
    perturb: str = "eval"
    check_seed: int = CHECK_SEED   # first seed of the final check; give a later search its own (e.g. 92000)


def even(n):
    n = int(round(n))
    return n + (n % 2)


def jobs(cells, n, first_seed):
    out = []
    for d in DIFFS:
        pairs = [(FACTIONS.index(c.a), FACTIONS.index(c.b)) for c in cells if c.difficulty == d]
        if pairs:
            out += plan.jobs_for(pairs, [(d, d)], n, first_seed)
    return out


def new_state(cfg, dials, cells, base):
    return {"dials": [asdict(d) for d in dials], "cells": [asdict(c) for c in cells], "base": base,
            "perturb": cfg.perturb if cfg else "eval", "evals": [], "check": None, "shortfalls": []}


def state_mismatch(st, cfg, dials, cells, base):
    """What differs between a saved search and this command, or None. A resumed search must play exactly the
    same game, or its settings can't be compared."""
    if st["dials"] != [asdict(d) for d in dials]:
        return "other dials or bounds"
    if st["cells"] != [asdict(c) for c in cells]:
        return "another target"
    if (st.get("base") or "").strip() != (base or "").strip():
        return "another base tuning"
    if st.get("perturb", "eval") != cfg.perturb:
        return "other perturbations"
    return None


def load_state(path):
    if not os.path.exists(path):
        return None
    with open(path) as f:
        return json.load(f)


def save_state(path, st):
    tmp = path + ".tmp"
    with open(tmp, "w") as f:
        json.dump(st, f, indent=1, sort_keys=True)
    os.replace(tmp, path)


def evaluate(st, dials, cells, runner, values, n, tag, perturb, ei=None):
    k = len(st["evals"])
    if n > SEED_STRIDE:
        raise ValueError(f"at most {SEED_STRIDE} matches per cell")
    ms = runner(jobs(cells, n, SEARCH_SEED + SEED_STRIDE * k), tuning_text(st["base"], dials, values), perturb)
    bad = sum(1 for m in ms if getattr(m, "exceptions", 0))
    rates = cell_rates(ms, cells)
    lo = 1.0 if bad else loss(rates, cells)    # a setting that throws exceptions is never chosen
    rec = {"i": k, "tag": tag, "values": values, "x": [d.to_unit(values[d.key]) for d in dials], "n": n,
           "matches": len(ms), "exceptions": bad, "rates": {kk: v[0] for kk, v in rates.items()},
           "counts": {kk: v[1] for kk, v in rates.items()}, "loss": round(lo, 6), "ei": ei}
    st["evals"].append(rec)
    return rec


def starting_points(dials, count, rng):
    """The shipped values, then a spread of settings (one stratified sample per dial, shuffled: a Latin hypercube)."""
    pts = [{d.key: d.default for d in dials}]     # exactly the value in force, even if it is off the step grid
    m = max(count - 1, 0)
    cols = []
    for _ in dials:
        col = [(i + rng.random()) / m for i in range(m)] if m else []
        rng.shuffle(col)
        cols.append(col)
    for i in range(m):
        pts.append({d.key: d.from_unit(cols[j][i]) for j, d in enumerate(dials)})
    return pts


class Model:
    """One Gaussian process per cell, of that cell's win share over the dials, each measurement weighted by its
    binomial noise r(1-r)/n. A win share moves smoothly with a dial, so a cell model learns from a few noisy
    settings what a model of the summed loss could not (a 6-match cell is off by about 20 points by chance alone).
    The loss at a setting is then judged from draws of every cell's share: its mean is the expected loss, and
    Expected Improvement is the mean gain over the best expected loss so far (common draws for every setting, so
    settings are compared on the same luck)."""
    DRAWS = 48

    def __init__(self, st, cells):
        self.cells = cells
        ev = [e for e in st["evals"] if e["matches"] and not e["exceptions"]]   # a broken setting is avoided, not modelled
        if not ev:
            raise RuntimeError("every setting so far threw exceptions or played no matches; see the game logs")
        self.evals = ev
        self.gps = {}
        for c in cells:
            pts = [(e["x"], e["rates"][c.key], e["counts"][c.key]) for e in ev if e["rates"].get(c.key) is not None]
            if not pts:
                raise RuntimeError(f"no setting has played {c.key}; see the game logs")
            self.gps[c.key] = GP([p[0] for p in pts], [p[1] for p in pts], [max(p[1] * (1 - p[1]), 0.05) / p[2] for p in pts])
        rng = random.Random(0)
        self.z = [[rng.gauss(0, 1) for _ in cells] for _ in range(self.DRAWS)]

    def predict(self, x):
        """[(mean share, sd)] per cell."""
        return [self.gps[c.key].predict(x) for c in self.cells]

    def draws(self, x):
        pr = self.predict(x)
        out = []
        for z in self.z:
            rates = {c.key: (min(1.0, max(0.0, m + s * zz)), 0) for c, (m, s), zz in zip(self.cells, pr, z)}
            out.append(loss(rates, self.cells))
        return out

    def expected_loss(self, x):
        d = self.draws(x)
        return sum(d) / len(d)

    def ei(self, x, best):
        d = self.draws(x)
        return sum(max(best - v, 0.0) for v in d) / len(d)

    def incumbent(self):
        """The evaluated setting with the lowest expected loss, and that loss."""
        scored = [(self.expected_loss(e["x"]), e) for e in self.evals]
        lo, e = min(scored, key=lambda t: t[0])
        return e, lo


def model(st, cells):
    return Model(st, cells)


def propose(st, dials, cells, rng, pool=POOL):
    """The pool setting with the highest Expected Improvement: random settings plus small moves around the best."""
    m = model(st, cells)
    inc, best_loss = m.incumbent()
    broken = [e["values"] for e in st["evals"] if e["exceptions"]]
    cands = [[rng.random() for _ in dials] for _ in range(pool // 2)]
    cands += [[min(1.0, max(0.0, u + rng.gauss(0, 0.1))) for u in inc["x"]] for _ in range(pool - pool // 2)]
    best, seen = None, set()
    for u in cands:
        vals = {d.key: d.from_unit(x) for d, x in zip(dials, u)}
        key = tuple(vals[d.key] for d in dials)
        if vals in broken or key in seen:
            continue
        seen.add(key)
        x = [d.to_unit(vals[d.key]) for d in dials]       # score the snapped setting, the one that would be played
        ei = m.ei(x, best_loss)
        if best is None or ei > best[0]:
            best = (ei, vals)
    if best is None:
        raise RuntimeError("no setting left to try")
    return best[1], best[0], best_loss


def matches_for(ei, ei_ref, cfg):
    """More matches for more promising settings (RuleSmith's adaptive replication), between min and max per cell."""
    r = 0.0 if ei_ref <= 0 else min(1.0, ei / ei_ref)
    return min(even(cfg.min_matches + r * (cfg.max_matches - cfg.min_matches)), SEED_STRIDE)


def best_setting(st, cells):
    """The evaluated setting the model expects to be best (its prediction, not one lucky measurement)."""
    if not any(e["matches"] and not e["exceptions"] for e in st["evals"]):
        return None
    return model(st, cells).incumbent()[0]


def run(cfg, runner, dials, cells, base="", log=print, clock=time.monotonic):
    """Starting design, then Bayesian iterations until cfg.iterations or cfg.hours, then the check. Resumable."""
    os.makedirs(cfg.out_dir, exist_ok=True)
    sp = os.path.join(cfg.out_dir, "state.json")
    st = load_state(sp)
    if st is None:
        st = new_state(cfg, dials, cells, base)
    else:
        why = state_mismatch(st, cfg, dials, cells, base)
        if why:
            raise RuntimeError(f"{sp} was started with {why}; resume with the same options or use another --out")
    seen = [len(getattr(runner, "shortfalls", []))]

    def note_shortfalls():
        got = getattr(runner, "shortfalls", [])
        st.setdefault("shortfalls", []).extend(got[seen[0]:])
        seen[0] = len(got)
    dials = [Dial(**d) for d in st["dials"]]
    cells = [Cell(**c) for c in st["cells"]]
    rng = random.Random(f"{cfg.seed}-{len(st['evals'])}")
    start = clock()
    if cfg.initial < 0 or cfg.iterations < 0:
        raise ValueError("initial and iterations can't be negative")
    n_init = cfg.initial or 2 * len(dials) + 1
    pts = starting_points(dials, n_init, random.Random(cfg.seed))
    def time_left():
        return (clock() - start) / 3600 < cfg.hours

    while len(st["evals"]) < n_init:
        if not time_left():
            log(f"out of time during the starting design ({len(st['evals'])}/{n_init}); run again to resume")
            write_report(cfg, st, dials, cells)
            return st
        i = len(st["evals"])
        rec = evaluate(st, dials, cells, runner, pts[i], cfg.min_matches, "shipped" if i == 0 else "start", cfg.perturb)
        log(f"start {i + 1}/{n_init}: loss {rec['loss']:.4f}")
        note_shortfalls()
        save_state(sp, st)
    ei_ref = max([e["ei"] or 0.0 for e in st["evals"]] + [0.0])
    while len(st["evals"]) < n_init + cfg.iterations and time_left():
        vals, ei, model_best = propose(st, dials, cells, rng)
        ei_ref = max(ei_ref, ei)
        n = matches_for(ei, ei_ref, cfg)
        rec = evaluate(st, dials, cells, runner, vals, n, "search", cfg.perturb, ei=round(ei, 6))
        rec["model_best"] = round(model_best, 6)    # the model's best expected loss before this setting: should fall
        log(f"iteration {len(st['evals']) - n_init}: {fmt_values(vals)} at {n}/cell -> loss {rec['loss']:.4f} (EI {ei:.4f})")
        note_shortfalls()
        save_state(sp, st)
        write_report(cfg, st, dials, cells)
    best = best_setting(st, cells)
    c = st["check"]
    if best and (c is None or c["values"] != best["values"] or c.get("n") != cfg.check_matches or c.get("seed") != cfg.check_seed):
        st["check"] = check(cfg, st, dials, cells, runner, best["values"])
        note_shortfalls()
        save_state(sp, st)
        c = st["check"]
        log(f"check: {'passed' if c['passed'] else 'not passed'} (loss {c['loss']:.4f}, shipped {c['shipped']['loss']:.4f} on the same seeds)")
    write_report(cfg, st, dials, cells)
    return st


def check(cfg, st, dials, cells, runner, values):
    """The best setting and the shipped values on the same fresh seeds. Passed: no exceptions, no cell shown
    outside its band (90% interval), and a loss no worse than the shipped values' on those seeds."""
    def play(vals):
        ms = runner(jobs(cells, cfg.check_matches, cfg.check_seed), tuning_text(st["base"], dials, vals), cfg.perturb)
        rates = cell_rates(ms, cells)
        return {"values": vals, "matches": len(ms), "exceptions": sum(1 for m in ms if getattr(m, "exceptions", 0)),
                "rates": {k: v[0] for k, v in rates.items()}, "counts": {k: v[1] for k, v in rates.items()},
                "inside": inside(rates, cells),
                "consistent": consistent(rates, cells), "loss": round(loss(rates, cells), 6)}
    out = play(values)
    shipped = st["evals"][0]["values"]
    out["shipped"] = dict(out) if values == shipped else play(shipped)
    out["n"], out["seed"] = cfg.check_matches, cfg.check_seed
    # a cell that lost more than 5% of its planned matches (timeouts, crashes) can't pass on what is left
    out["complete"] = all(n >= CHECK_SHARE * cfg.check_matches for n in out["counts"].values())
    out["passed"] = (out["complete"] and not out["exceptions"] and all(out["consistent"].values())
                     and out["loss"] <= out["shipped"]["loss"])
    return out


def pct(r):
    return "-" if r is None else f"{r:.0%}"


def fmt_ei(ei):
    return "" if ei is None else f"{ei:.4f}"


def fmt_values(vals):
    return ", ".join(f"{k}={fmt(v)}" for k, v in vals.items())


def write_report(cfg, st, dials, cells):
    best = best_setting(st, cells)
    if best:
        with open(os.path.join(cfg.out_dir, "best.tuning"), "w") as f:
            f.write("# balance search: the setting the model expects to be best; check it before adopting\n")
            f.write(tuning_text("", dials, best["values"]))
    lines = ["# Balance search", "", f"{len(st['evals'])} settings played. Target: {len(cells)} cells "
             "(faction pair at a mirror difficulty, win share of the first faction).", ""]
    if best:
        lines += ["## Best setting", "", "| Dial | Shipped | Best |", "|---|---|---|"]
        lines += [f"| `{d.key}` | {fmt(d.default)} | {fmt(best['values'][d.key])} |" for d in dials]
        lines += [""]
    c = st.get("check")
    if c and best and c["values"] != best["values"]:
        lines += ["## Check on fresh seeds: not yet run for this best setting", ""]   # the search moved on since
    elif c:
        sh = c["shipped"]
        lines += [f"## Check on fresh seeds: {'passed' if c['passed'] else 'not passed'}", "",
                  f"Best setting and shipped values on the same {c['n']} fresh seeds per cell. Best: {c['matches']} matches, "
                  f"{c['exceptions']} with exceptions, loss {c['loss']:.4f}. Shipped: loss {sh['loss']:.4f}."
                  + ("" if c.get("complete", True) else " Some cells finished under 95% of their matches, so it can't pass."), "",
                  "Passed means every cell finished at least 95% of its matches, no exceptions, every cell's 90% interval overlaps its band (\"fits\"), and a loss no worse "
                  "than the shipped values. \"Inside\" is the stricter measured-rate test, shown for reference.", "",
                  "| Cell | Target | Shipped | Best | Inside | Fits |", "|---|---|---|---|---|---|"]
        for cl in cells:
            r, r0 = c["rates"].get(cl.key), sh["rates"].get(cl.key)
            lines.append(f"| {cl.key} | {cl.target:.0%} ±{cl.tol:.0%} | {pct(r0)} | {pct(r)} | "
                         f"{'yes' if c['inside'].get(cl.key) else 'no'} | {'yes' if c['consistent'].get(cl.key) else 'no'} |")
        lines += [""]
    if st.get("shortfalls"):
        lines += ["## Matches that did not finish", "", f"{len(st['shortfalls'])} jobs came back short (timeouts or crashes); "
                  "their cells have fewer matches, and the seats may not be even:", ""]
        lines += [f"- {x}" for x in st["shortfalls"]] + [""]
    lines += ["## Every setting", "", "Loss is this setting's measured loss (noisy at few matches). Model's best is the lowest loss the "
              "model expected among the settings played before it: it should fall as the search learns.", "",
              "| # | Kind | Values | Matches/cell | Loss | EI | Model's best |", "|---|---|---|---|---|---|---|"]
    for e in st["evals"]:
        lines.append(f"| {e['i']} | {e['tag']} | {fmt_values(e['values'])} | {e['n']} | {e['loss']:.4f} | {fmt_ei(e['ei'])} | {fmt_ei(e.get('model_best'))} |")
    with open(os.path.join(cfg.out_dir, "report.md"), "w") as f:
        f.write("\n".join(lines) + "\n")


def estimate(cfg, dials, cells, seconds_per_match=4.8, parallel=8):
    """Worst case matches and Mac hours. 4.8 s a match is the wall time per match with 8 running (round 2)."""
    if cfg.initial < 0 or cfg.iterations < 0:
        raise ValueError("initial and iterations can't be negative")
    n_init = cfg.initial or 2 * len(dials) + 1
    n = len(cells) * (n_init * cfg.min_matches + cfg.iterations * cfg.max_matches + 2 * cfg.check_matches)
    return {"matches": n, "hours": round(n * seconds_per_match * 8 / parallel / 3600, 1)}
