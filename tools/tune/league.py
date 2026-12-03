"""ML phase 3: an evolutionary league search over one rival commander's numbers, scored for fun, not strength.

Each generation samples candidate versions of the rival (an evolution strategy over its RivalDef numbers, kept near
the hand-made values so the habit survives), plays each one in slot 0 against a league: the classic AI, the current
champion and past champions (the same rival with their numbers), the other rivals, and known exploit builds. A
candidate scores for close matches, comebacks and lead changes, and loses points for leaving the win band against
the classic AI, for falling behind its past selves, and for losing to cheese. The best candidate that also wins a
confirm on fresh seeds becomes the champion. Nothing is written into the game: the champion's lines
(champion.tuning) are copied into Rivals.cs by hand after a look at the report. See docs/selfplay/league/README.md.
"""
import hashlib
import json
import math
import os
import random
import re
import subprocess
import time
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field

from . import metrics, plan, proposals, results

RIVALS = ("unsung", "dane", "rhee")

# absolute limits per number (curve parts by their last name); anything else in the catalogue is not searched
LIMITS = {
    "holdBar": (0.05, 0.95), "pushDesire": (0.0, 1.0), "jitter": (0.0, 0.2),
    "lightWeight": (0.2, 2.5), "raiderWeight": (0.2, 2.5), "heavyWeight": (0.2, 2.5), "counterWeight": (0.0, 2.5),
    "pickTemperature": (0.0, 0.5), "economyBias": (0.0, 2.0), "defenceAversion": (0.0, 3.0),
    "baseValue": (0.05, 2.0), "productionValue": (0.05, 2.0), "turretValue": (0.0, 2.0), "signatureBonus": (0.0, 1.0),
    "aggression": (-1.0, 1.0), "risk": (-1.0, 1.0), "patience": (-1.0, 1.0), "greed": (-1.0, 1.0),
    "grudge": (0.0, 1.0), "moodSwing": (0.0, 1.0),
    "from": (0.0, 3.0), "to": (0.05, 3.0), "steep": (2.0, 16.0),
}
CURVE_GAP = 0.05        # a curve's "to" stays at least this far above its "from"

# fitness
FUN_WEIGHTS = {"close": 0.4, "comeback": 0.3, "leadChanges": 0.3}
LEAD_CHANGES_CAP = 3
CLASSIC_BAND = (0.45, 0.65)   # a rival should be a bit tougher than the classic AI, never a wall
PAST_FLOOR = 0.45             # and not clearly worse than the champions before it
EXPLOIT_FLOOR = 0.5           # and hold its own against known cheese
PENALTY = 2.0                 # fitness lost per unit of win rate outside those bounds
PROMOTE_MARGIN = 0.03         # a challenger must beat the champion by this much, on the generation and on a confirm

# opponent pruning (arXiv 2307.04893, "2L"): an opponent every version gets the same result against says nothing
SEPARATION_MIN = 0.002        # versions' spread against an opponent beyond luck (see separation), below which it is quiet
QUIET_GENERATIONS = 2         # quiet this many generations running: benched
RETRY_EVERY = 5               # a benched opponent is played again every this many generations
# ratings (arXiv 2611.28368): Bradley-Terry over every version and opponent, Elo scale, classic AI at 1500
ANCHOR = "classic"
ANCHOR_ELO = 1500.0
BOOTSTRAP = 100


@dataclass
class Param:
    key: str          # the rival path, e.g. "holdBar" or "edge.from" (set as rival0.<key> / rival1.<key>)
    default: float
    lo: float         # this search's range: the limits, narrowed to default +- span
    hi: float


def parse_rival_catalog(text, rival):
    """'rival.<id>.<path>=value  # float' lines (the player's -rts-rival-catalog) for one rival: {path: value}."""
    out = {}
    prefix = f"rival.{rival}."
    for raw in text.splitlines():
        line = raw.split("#", 1)[0].strip()
        if not line.startswith(prefix) or "=" not in line:
            continue
        k, v = line.split("=", 1)
        out[k[len(prefix):].strip()] = float(v)
    if not out:
        raise ValueError(f"no numbers for rival '{rival}' in the catalogue")
    return out


def space(defaults, span=0.25, only=None):
    """The searched numbers: each one the catalogue lists and LIMITS covers, within default +- span of its full
    range (so the rival keeps its habit). only: a list of paths to search instead of all of them."""
    out = []
    for key in sorted(defaults):
        name = key.rsplit(".", 1)[-1]
        if name not in LIMITS or (only and key not in only):
            continue
        lo, hi = LIMITS[name]
        d = min(max(defaults[key], lo), hi)
        w = span * (hi - lo)
        out.append(Param(key, defaults[key], max(lo, d - w), min(hi, d + w)))
    # a curve end searched without its partner stays on the right side of the fixed one (decode only moves "to"
    # when both are searched)
    keys = {p.key for p in out}
    for p in out:
        if p.key.endswith(".from") and p.key[:-5] + ".to" in defaults and p.key[:-5] + ".to" not in keys:
            p.hi = max(p.lo, min(p.hi, defaults[p.key[:-5] + ".to"] - CURVE_GAP))
        if p.key.endswith(".to") and p.key[:-3] + ".from" in defaults and p.key[:-3] + ".from" not in keys:
            p.lo = min(p.hi, max(p.lo, defaults[p.key[:-3] + ".from"] + CURVE_GAP))
    if only:
        missing = set(only) - {p.key for p in out}
        if missing:
            raise ValueError("not searchable: " + ", ".join(sorted(missing)))
    return out


def decode(params, x):
    """Unit-cube point -> {path: value}, with each curve's 'to' kept above its 'from'."""
    v = {p.key: p.lo + min(max(xi, 0.0), 1.0) * (p.hi - p.lo) for p, xi in zip(params, x)}
    for k in list(v):
        if k.endswith(".from"):
            to = k[:-5] + ".to"
            if to in v and v[to] < v[k] + CURVE_GAP:
                v[to] = v[k] + CURVE_GAP
    return {k: round(val, 4) for k, val in v.items()}


def encode(params, values):
    return [0.5 if p.hi == p.lo else (min(max(values.get(p.key, p.default), p.lo), p.hi) - p.lo) / (p.hi - p.lo) for p in params]


def lines(values, slot):
    """A version's tuning lines for one seat."""
    return "\n".join(f"rival{slot}.{k} = {v:g}" for k, v in sorted(values.items()))


def diff_from_defaults(params, values, tol=1e-3):
    return {p.key: (p.default, values[p.key]) for p in params if abs(values[p.key] - p.default) > tol}


# ---------- The league ----------

@dataclass
class Opponent:
    name: str             # classic | champion | past-N | rival:<id> | exploit:<name>
    kind: str             # classic | past | rival | exploit (how the fitness counts it)
    rival1: str = "classic"
    tuning: str = ""      # slot 1's lines (a past version's rival1.*, or an exploit build as slot1.*)
    values: dict = None   # a past version's numbers (so the ratings know it is the same version as a candidate was)

    @property
    def rid(self):
        """Who this opponent is for the ratings: a past version by its numbers, anyone else by name."""
        return version_id(self.values) if self.values is not None else self.name


def exploit_opponents(exploits, limit=2):
    """The strongest known exploit builds (exploits.json from the tuning loop), moved from slot 0 to slot 1."""
    best = sorted(exploits.items(), key=lambda kv: -kv[1].get("rate", 0))[:limit]
    out = []
    for name, e in best:
        # changes are the proposal's [{"key", "value"}]; its slot0.* (or ai.*) lines become slot 1's, applied last
        moved = proposals.to_tuning({"changes": [c for c in e.get("changes", []) if c["key"].startswith(("slot0.", "ai."))]},
                                    slot=1, prefix="slot")
        if moved:
            out.append(Opponent(f"exploit:{name}", "exploit", "classic", moved))
    return out


def league(rival, champion, hall, exploits, others=True):
    ops = [Opponent("classic", "classic"), Opponent("champion", "past", rival, lines(champion, 1), champion)]
    for i, h in enumerate(hall[-2:]):
        ops.append(Opponent(f"past-{i + 1}", "past", rival, lines(h, 1), h))
    if others:
        ops += [Opponent(f"rival:{r}", "rival", r) for r in RIVALS if r != rival]
    return ops + exploit_opponents(exploits)


# ---------- Playing ----------

@dataclass
class Unfinished:
    """Stands for the planned matches of a game whose log shows an exception but no result for them: the exception
    count is only written on a finished match's result line, so without this a crash before the end would go unseen."""
    seed: int
    exceptions: int = 1
    winner: str = "draw"
    fun: dict = field(default_factory=dict)


EXCEPTION_LINE = re.compile(r"^[\w.]*Exception\b.*:", re.M)


@dataclass
class Game:
    """One job of the league: a version of the rival (slot 0) against one opponent on one faction pairing."""
    tag: str              # who is being scored, e.g. "g3c2" or "champ"
    opponent: Opponent
    job: plan.Job
    rival: str
    tuning: str           # slot 0's lines plus the opponent's

    def args(self, tuning_path, perturb):
        return self.job.args(tuning_path, perturb) + ["-rts-rival0", self.rival, "-rts-rival1", self.opponent.rival1]

    @property
    def name(self):
        return f"{self.tag}-{self.opponent.name.replace(':', '_')}-{self.job.name}"


def games(tag, rival, values, opponents, seed, per_pairing=2, difficulty="normal"):
    """Every opponent on every faction pairing, per_pairing matches each (even: both seats play both factions)."""
    out = []
    for op in opponents:
        for job in plan.jobs_for(plan.FACTION_PAIRS, [(difficulty, difficulty)], per_pairing, first_seed=seed):
            out.append(Game(tag, op, job, rival, (lines(values, 0) + "\n" + op.tuning).strip()))
    return out


class LeagueRunner:
    """Plays games on the development player, several at once, each with its own tuning file."""

    def __init__(self, player, log_root, parallel=6, timeout=1800, perturb="eval"):
        self.player, self.log_root, self.parallel, self.timeout, self.perturb = player, log_root, parallel, timeout, perturb
        self.runs = 0
        self.played = 0

    def __call__(self, gs):
        self.runs += 1
        d = os.path.join(self.log_root, f"run{self.runs:03d}")
        os.makedirs(d, exist_ok=True)

        def one(g):
            log = os.path.join(d, g.name + ".log")
            tun = os.path.join(d, g.name + ".tuning")
            with open(tun, "w") as f:
                f.write(g.tuning + "\n")
            if os.path.exists(log):
                os.remove(log)
            try:
                subprocess.run([self.player, "-logFile", log] + g.args(tun, self.perturb),
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=self.timeout)
            except subprocess.TimeoutExpired:
                pass
            if not os.path.exists(log):
                return g, []
            with open(log, errors="replace") as f:
                text = f.read()
            if "RTS aitest error:" in text:
                raise RuntimeError(text.split("RTS aitest error:", 1)[1].splitlines()[0].strip())
            got = results.read_lines(text.splitlines())
            if len(got) < g.job.count and EXCEPTION_LINE.search(text):
                got.append(Unfinished(g.job.seed))
            return g, got

        out = {}
        with ThreadPoolExecutor(self.parallel) as pool:
            for g, got in pool.map(one, gs):
                out.setdefault(g.tag, []).extend((g.opponent, m) for m in got)
                self.played += len(got)
        return out


# ---------- Scoring ----------

def fun_value(m):
    """0..1 from one match's fun line: close, a comeback, lead changes. None without fun data."""
    f = getattr(m, "fun", None)
    if not f:
        return None
    lc = min(float(f.get("leadChanges", 0) or 0), LEAD_CHANGES_CAP) / LEAD_CHANGES_CAP
    return (FUN_WEIGHTS["close"] * (f.get("close") == "1") + FUN_WEIGHTS["comeback"] * (f.get("comeback") == "1")
            + FUN_WEIGHTS["leadChanges"] * lc)


def rate(ms):
    return sum(metrics.score_for(m, "p0") for m in ms) / len(ms) if ms else None


COMPLETE_SHARE = 0.95   # a version must finish this share of its planned matches (a hang must not hide a loss)


def score(played, planned=None):
    """Fitness and its parts for one version's [(opponent, match)]. Any exception in a match, or too few finished
    matches (of planned), disqualifies it."""
    if not played:
        return {"fitness": -1.0, "ok": False, "matches": 0, "why": "no matches"}
    if planned and len(played) < COMPLETE_SHARE * planned:
        return {"fitness": -1.0, "ok": False, "matches": len(played), "why": f"only {len(played)} of {planned} matches finished"}
    if any(m.exceptions for _, m in played):
        return {"fitness": -1.0, "ok": False, "matches": len(played), "why": "exceptions"}
    by = {}
    for op, m in played:
        by.setdefault(op.kind, []).append(m)
    funs = [v for v in (fun_value(m) for _, m in played) if v is not None]
    fun = sum(funs) / len(funs) if funs else 0.0
    rc, rp, rx = rate(by.get("classic")), rate(by.get("past")), rate(by.get("exploit"))
    pen = 0.0
    if rc is not None:
        pen += max(0.0, CLASSIC_BAND[0] - rc) + max(0.0, rc - CLASSIC_BAND[1])
    if rp is not None:
        pen += max(0.0, PAST_FLOOR - rp)
    if rx is not None:
        pen += max(0.0, EXPLOIT_FLOOR - rx)
    return {"fitness": round(fun - PENALTY * pen, 4), "ok": True, "fun": round(fun, 4), "classic": rc, "past": rp, "exploit": rx,
            "vs_rivals": rate(by.get("rival")), "matches": len(played)}


# ---------- Opponent pruning ----------

def version_id(values):
    """A short stable name for a version of the rival: the same numbers always get the same id."""
    body = json.dumps({k: round(float(v), 4) for k, v in sorted(values.items())}, sort_keys=True)
    return "v" + hashlib.sha1(body.encode()).hexdigest()[:8]


def match_value(m):
    """One match from the version's side, as the pruning sees it: its result plus its fun (0..2)."""
    return metrics.score_for(m, "p0") + (fun_value(m) or 0.0)


def separation(played_by_version, opponent):
    """How much more the versions' results against one opponent differ than luck alone would make them: the variance
    of each version's mean match value, less the variance a mean of that many matches has by chance (the versions'
    average spread between their own matches, over the match count). At or below 0 the opponent can't tell the
    versions apart; exactly 0 when every version got the same results."""
    means, noise = [], []
    for ms in played_by_version:
        vs = [match_value(m) for op, m in ms if op.name == opponent and not isinstance(m, Unfinished)]
        if vs:
            mu = sum(vs) / len(vs)
            means.append(mu)
            noise.append(sum((v - mu) ** 2 for v in vs) / max(len(vs) - 1, 1) / len(vs))
    if len(means) < 2:
        return None
    mu = sum(means) / len(means)
    between = sum((x - mu) ** 2 for x in means) / (len(means) - 1)
    return between - sum(noise) / len(noise)


def active_opponents(st, ops, g):
    """The opponents this generation plays: all but the benched ones, and a benched one again every RETRY_EVERY
    generations so a change in the champion can bring it back. The classic AI is never benched (it anchors the win
    band and the ratings)."""
    bench = st.setdefault("bench", {})
    active, skipped = [], []
    for op in ops:
        since = (bench.get(op.name) or {}).get("since")
        if op.kind == "classic" or since is None or (g - since) % RETRY_EVERY == 0:
            active.append(op)
        else:
            skipped.append(op.name)
    return active, skipped


def update_bench(st, ops, played_by_version, g):
    """Count quiet generations per opponent; bench after QUIET_GENERATIONS, unbench as soon as one separates."""
    bench = st.setdefault("bench", {})
    seps = {}
    for op in ops:
        if op.kind == "classic":
            continue
        sep = separation(played_by_version, op.name)
        seps[op.name] = None if sep is None else round(sep, 5)
        b = bench.setdefault(op.name, {"quiet": 0, "since": None})
        if sep is not None and sep < SEPARATION_MIN:
            b["quiet"] += 1
            if b["since"] is None and b["quiet"] >= QUIET_GENERATIONS:
                b["since"] = g
        elif sep is not None:
            b["quiet"], b["since"] = 0, None
    return seps


def same_as_champion(champ_played, cand_played):
    """Share of candidates' matches with the same winner as the champion's match on the same opponent and seed: near
    1 means the candidates barely differ from the champion (a sign the step size is too small)."""
    ref = {(op.name, m.seed, m.f0, m.f1): m.winner for op, m in champ_played if not isinstance(m, Unfinished)}
    same = n = 0
    for ms in cand_played:
        for op, m in ms:
            k = (op.name, getattr(m, "seed", None), getattr(m, "f0", None), getattr(m, "f1", None))
            if k in ref and not isinstance(m, Unfinished):
                n += 1
                same += ref[k] == m.winner
    return round(same / n, 3) if n else None


# ---------- Ratings ----------

def record_games(st, vid, played):
    """Adds one version's matches to the pairwise tally the ratings are fitted on: {"a|b": [a's points, matches,
    draws]} (draws kept apart so the bootstrap resamples them as draws)."""
    pairs = st.setdefault("pairs", {})
    for op, m in played:
        if isinstance(m, Unfinished):
            continue
        oid = op.rid
        if oid == vid:
            continue      # the champion against itself
        pts = metrics.score_for(m, "p0")
        a, b = sorted((vid, oid))
        cell = pairs.setdefault(f"{a}|{b}", [0.0, 0, 0])
        if len(cell) < 3:
            cell.append(0)          # a tally from before draws were counted
        cell[0] += pts if a == vid else 1.0 - pts
        cell[1] += 1
        cell[2] += pts == 0.5


def fit_bt(pairs, iterations=200):
    """Bradley-Terry strengths by minorization-maximization (Hunter 2004), with one virtual drawn match of every
    player against the anchor so a player who won or lost everything still gets a finite rating. Elo scale."""
    players = sorted({p for k in pairs for p in k.split("|")} | {ANCHOR})
    wins = {p: 0.0 for p in players}
    games = {}
    for k, cell in pairs.items():
        w, n = cell[0], cell[1]
        a, b = k.split("|")
        wins[a] += w
        wins[b] += n - w
        games[(a, b)] = games.get((a, b), 0) + n
    for p in players:
        if p != ANCHOR:
            wins[p] += 0.5
            wins[ANCHOR] += 0.5
            key = tuple(sorted((p, ANCHOR)))
            games[key] = games.get(key, 0) + 1
    nb = {p: [] for p in players}
    for (a, b), n in games.items():
        nb[a].append((b, n))
        nb[b].append((a, n))
    s = {p: 1.0 for p in players}
    for _ in range(iterations):
        new = {}
        for p in players:
            den = sum(n / (s[p] + s[q]) for q, n in nb[p])
            new[p] = max(wins[p], 1e-9) / den if den else s[p]
        ref = new[ANCHOR]
        diff = max(abs(math.log(new[p] / ref) - math.log(s[p] / s[ANCHOR])) for p in players)
        s = new
        if diff < 1e-7:
            break
    return {p: ANCHOR_ELO + 400 * math.log10(s[p] / s[ANCHOR]) for p in players}


def ratings(pairs, rng=None, boots=BOOTSTRAP):
    """{player: (Elo, low, high, matches)} with a 95% bootstrap interval: each pair's matches resampled as wins, draws
    and losses in the shares observed."""
    if not pairs:
        return {}
    rng = rng or random.Random(0)
    centre = fit_bt(pairs)
    samples = {p: [] for p in centre}
    for _ in range(boots):
        bp = {}
        for k, cell in pairs.items():
            w, n = cell[0], cell[1]
            d = cell[2] if len(cell) > 2 else 0
            pw, pd = (w - 0.5 * d) / n, d / n
            pts = 0.0
            for _ in range(n):
                u = rng.random()
                pts += 1.0 if u < pw else 0.5 if u < pw + pd else 0.0
            bp[k] = [pts, n, 0]
        r = fit_bt(bp, iterations=100)
        for p in centre:
            samples[p].append(r.get(p, ANCHOR_ELO))
    played = {}
    for k, cell in pairs.items():
        n = cell[1]
        for p in k.split("|"):
            played[p] = played.get(p, 0) + n
    out = {}
    for p, c in centre.items():
        xs = sorted(samples[p])
        lo, hi = xs[int(0.025 * (len(xs) - 1))], xs[int(round(0.975 * (len(xs) - 1)))]
        out[p] = (round(c, 1), round(min(lo, c), 1), round(max(hi, c), 1), played.get(p, 0))
    return out


def settled(r, a, b):
    """Whether two players' order is settled: their 95% intervals don't overlap."""
    if a not in r or b not in r:
        return False
    return r[a][2] < r[b][1] or r[b][2] < r[a][1]


def not_clearly_weaker(r, challenger, champion):
    """The ratings guard on a promotion: the challenger's interval reaches the champion's rating. The league looks
    for fun, not strength, so a challenger needn't be stronger; it must not be clearly weaker than the champion."""
    if challenger not in r or champion not in r:
        return True
    return r[challenger][2] >= r[champion][0]


# ---------- The search ----------

def weights(mu):
    w = [math.log(mu + 0.5) - math.log(i + 1) for i in range(mu)]
    s = sum(w)
    return [x / s for x in w]


def sample(rng, mean, sigma, n):
    """n points around mean, in mirrored pairs (+z, -z) so a lucky direction and its opposite are both tried."""
    pts = []
    while len(pts) < n:
        z = [rng.gauss(0, 1) for _ in mean]
        for sgn in (1, -1):
            if len(pts) < n:
                pts.append([min(max(m + sgn * sigma * zi, 0.0), 1.0) for m, zi in zip(mean, z)])
    return pts


@dataclass
class SearchConfig:
    rival: str
    out_dir: str
    population: int = 6
    per_pairing: int = 2          # matches per opponent per faction pairing (6 per opponent)
    confirm_per_pairing: int = 4
    sigma: float = 0.2
    span: float = 0.25
    generations: int = 30
    hours: float = 8.0
    seed: int = 1
    only: list = field(default_factory=list)
    others: bool = True


def new_state(cfg, params):
    d = {p.key: p.default for p in params}
    return {"rival": cfg.rival, "gen": 0, "mean": encode(params, d), "sigma": cfg.sigma,
            "champion": d, "champion_fitness": None, "hall": [], "history": [],
            "params": [p.__dict__ for p in params]}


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


def beats(challenger, champion):
    """A disqualified version (exceptions, unfinished matches) never wins, and always loses to a qualified one; a
    fitness can fall below the -1 a disqualification is given, so the number alone can't decide."""
    if not challenger.get("ok"):
        return False
    return not champion.get("ok") or challenger["fitness"] > champion["fitness"] + PROMOTE_MARGIN


def generation(cfg, st, params, runner, exploits, log=print):
    """One generation: candidates and the champion on the same seeds, then a confirm for a challenger."""
    g = st["gen"] + 1
    rng = random.Random(f"{cfg.seed}-{cfg.rival}-{g}")
    seed = plan.FIRST_SEED + 10000 + 100 * g
    all_ops = league(cfg.rival, st["champion"], st["hall"], exploits, cfg.others)
    ops, benched = active_opponents(st, all_ops, g)
    xs = sample(rng, st["mean"], st["sigma"], cfg.population)
    cands = [decode(params, x) for x in xs]
    gs = games("champ", cfg.rival, st["champion"], ops, seed, cfg.per_pairing)
    for i, c in enumerate(cands):
        gs += games(f"c{i}", cfg.rival, c, ops, seed, cfg.per_pairing)
    log(f"gen {g}: {len(cands)} candidates + champion against {len(ops)} opponents"
        + (f" ({len(benched)} benched)" if benched else "") + f", {sum(x.job.count for x in gs)} matches")
    played = runner(gs)
    planned = sum(x.job.count for x in gs if x.tag == "champ")   # every version plays the same games
    if not any(m.fun for ms in played.values() for _, m in ms):
        log("warning: no match has a fun line (an old player?): fitness is the win-rate penalties only")
    champ = score(played.get("champ", []), planned)
    scored = sorted(((score(played.get(f"c{i}", []), planned), i) for i in range(len(cands))), key=lambda t: (not t[0]["ok"], -t[0]["fitness"]))   # disqualified versions last, whatever their number

    # move the mean toward the best half (weighted), in the unit cube
    # (qualified versions only: a disqualified one says nothing about where to go; none qualified, the mean stays)
    top = [t for t in scored if t[0]["ok"]][:max(1, cfg.population // 2)]
    if top:
        w = weights(len(top))
        st["mean"] = [sum(wi * xs[i][j] for wi, (_, i) in zip(w, top)) for j in range(len(params))]

    best, bi = scored[0]
    # pruning: which opponents told the versions apart (qualified versions only)
    ok_played = [played.get("champ", [])] if champ["ok"] else []
    ok_played += [played.get(f"c{i}", []) for sc, i in scored if sc["ok"]]
    seps = update_bench(st, ops, ok_played, g)
    # ratings: every match of every version so far
    champ_id = version_id(st["champion"])
    if champ["ok"]:                       # a disqualified version's crashes are not results
        record_games(st, champ_id, played.get("champ", []))
    seen = {champ_id}
    for sc, i in scored:
        vid = version_id(cands[i])
        if sc["ok"] and vid not in seen:      # a duplicate candidate replays the same seeds: count its evidence once
            seen.add(vid)
            record_games(st, vid, played.get(f"c{i}", []))
    label(st, champ_id, "hand-made" if not diff_from_defaults(params, st["champion"]) else None, g)
    for i, c in enumerate(cands):
        label(st, version_id(c), f"g{g}c{i}", g)
    r = ratings(st.get("pairs", {}), random.Random(f"{cfg.seed}-{g}-r"))
    rec = {"gen": g, "seed": seed, "sigma": st["sigma"], "champion": champ, "best": best, "best_values": cands[bi],
           "opponents": [o.name for o in ops], "benched": benched, "separation": seps,
           "same_as_champion": same_as_champion(played.get("champ", []), [played.get(f"c{i}", []) for i in range(len(cands))]),
           "promoted": False}
    if beats(best, champ):
        # confirm on seeds no generation uses, champion and challenger paired, against every opponent (benched ones
        # too, so no floor goes unchecked before a promotion); opponents that are benched, or whose order against the
        # champion is already settled, get about half the matches (arXiv 2611.28368's target reduction)
        cseed = plan.FIRST_SEED + 50000 + 100 * g
        light = max(2, even_up(cfg.confirm_per_pairing / 2))
        quick = [o for o in all_ops if o.kind != "classic" and ((st["bench"].get(o.name) or {}).get("since") is not None
                                                          or settled(r, champ_id, o.rid))]
        full = [o for o in all_ops if o not in quick]
        cgs = []
        for tag, vals in (("champ", st["champion"]), ("chal", cands[bi])):
            cgs += games(tag, cfg.rival, vals, full, cseed, cfg.confirm_per_pairing)
            cgs += games(tag, cfg.rival, vals, quick, cseed, light)
        cp = runner(cgs)
        cplanned = sum(x.job.count for x in cgs if x.tag == "champ")
        cc, ch = score(cp.get("champ", []), cplanned), score(cp.get("chal", []), cplanned)
        chal_id = version_id(cands[bi])
        if cc["ok"]:
            record_games(st, champ_id, cp.get("champ", []))
        if ch["ok"]:
            record_games(st, chal_id, cp.get("chal", []))
        r = ratings(st.get("pairs", {}), random.Random(f"{cfg.seed}-{g}-c"))
        guard = not_clearly_weaker(r, chal_id, champ_id)
        rec["confirm"] = {"champion": cc, "challenger": ch, "quick": [o.name for o in quick],
                          "ratings": {"challenger": r.get(chal_id), "champion": r.get(champ_id)}, "guard": guard}
        if beats(ch, cc) and guard:
            st["hall"].append(st["champion"])
            st["champion"], st["champion_fitness"] = cands[bi], ch["fitness"]
            rec["promoted"] = True
            label(st, chal_id, f"champion from gen {g}", g, force=True)
            for name in list(st["bench"]):          # the past versions behind these names have changed
                if name == "champion" or name.startswith("past-"):
                    del st["bench"][name]
    st["ratings"] = r
    st["sigma"] = min(0.4, st["sigma"] * 1.2) if rec["promoted"] else max(0.02, st["sigma"] * 0.9)
    st["gen"] = g
    st["history"].append({"gen": g, "sigma": rec["sigma"], "promoted": rec["promoted"], "best": best["fitness"], "champion": champ["fitness"],
                          "opponents": len(ops), "benched": len(benched), "same": rec["same_as_champion"],
                          "matches": sum(len(ms) for ms in played.values()) + (sum(len(ms) for ms in cp.values()) if "confirm" in rec else 0)})
    log(f"gen {g}: best {best['fitness']:.3f} (fun {best.get('fun', 0):.2f}), champion {champ['fitness']:.3f}"
        + (" -> promoted" if rec["promoted"] else ""))
    return rec


def even_up(x):
    n = int(math.ceil(x))
    return n + (n % 2)


def label(st, vid, name, g, force=False):
    """A readable name per rated version (its first, or a promotion)."""
    labels = st.setdefault("labels", {})
    if force or (vid not in labels and name):
        labels[vid] = name


def run(cfg, runner, catalog_text, exploits, log=print, clock=time.monotonic):
    """Runs generations until cfg.generations or cfg.hours, saving after each so a stopped run resumes."""
    os.makedirs(cfg.out_dir, exist_ok=True)
    params = space(parse_rival_catalog(catalog_text, cfg.rival), cfg.span, cfg.only or None)
    sp = os.path.join(cfg.out_dir, "state.json")
    st = load_state(sp) or new_state(cfg, params)
    if st.get("rival") != cfg.rival:
        raise RuntimeError(f"{sp} is a search for {st.get('rival')}, not {cfg.rival}; use another --out")
    if [p["key"] for p in st["params"]] != [p.key for p in params]:
        raise RuntimeError(f"{sp} searches other numbers; move it away to start a new search")
    params = [Param(**p) for p in st["params"]]   # the ranges the search started with
    start = clock()
    while st["gen"] < cfg.generations and (clock() - start) / 3600 < cfg.hours:
        rec = generation(cfg, st, params, runner, exploits, log)
        with open(os.path.join(cfg.out_dir, "generations.jsonl"), "a") as f:
            f.write(json.dumps(rec, sort_keys=True) + "\n")
        save_state(sp, st)
        write_outputs(cfg, st, params)
    return st


def write_outputs(cfg, st, params):
    with open(os.path.join(cfg.out_dir, "champion.tuning"), "w") as f:
        f.write(f"# {cfg.rival} champion after generation {st['gen']}; set with -rts-rival0 {cfg.rival} -rts-tuning this file\n")
        f.write(lines(st["champion"], 0) + "\n")
    with open(os.path.join(cfg.out_dir, "report.md"), "w") as f:
        f.write(report(cfg, st, params))


def report(cfg, st, params):
    w = [f"# League search: {cfg.rival}", "",
         f"{st['gen']} generations; step size now {st['sigma']:.3f}. Fitness = fun (0..1: close {FUN_WEIGHTS['close']}, "
         f"comeback {FUN_WEIGHTS['comeback']}, lead changes {FUN_WEIGHTS['leadChanges']}) minus {PENALTY} x win rate outside: "
         f"{CLASSIC_BAND[0]:.0%}-{CLASSIC_BAND[1]:.0%} against the classic AI, at least {PAST_FLOOR:.0%} against past champions, "
         f"at least {EXPLOIT_FLOOR:.0%} against exploit builds.", "",
         "Opponents is how many were played (skipped this generation in brackets: benched, they stopped telling versions apart). Same is the "
         "share of candidates' matches that ended as the champion's did on the same seed: near 100% means candidates rarely "
         "change who wins (check the fitness too before widening the step).", "",
         "| gen | best | champion | step | opponents | same | matches | promoted |", "|---|---|---|---|---|---|---|---|"]
    for h in st["history"]:
        ops = f"{h['opponents']}" + (f" ({h['benched']})" if h.get("benched") else "") if "opponents" in h else ""
        same = "" if h.get("same") is None else f"{h['same']:.0%}"
        w.append(f"| {h['gen']} | {h['best']:.3f} | {h['champion']:.3f} | {h['sigma']:.3f} | {ops} | {same} | "
                 f"{h.get('matches', '')} | {'yes' if h['promoted'] else ''} |")
    w += ratings_section(st)
    d = diff_from_defaults(params, st["champion"])
    w += ["", "## Champion against the hand-made rival", ""]
    if d:
        w += ["| number | Rivals.cs | champion |", "|---|---|---|"] + [f"| {k} | {a:g} | {b:g} |" for k, (a, b) in sorted(d.items())]
        w += ["", "To adopt it, copy these numbers into the rival in Assets/Game/Scripts/AI/Rivals.cs by hand, then run a "
              "normal self-play report. Check the habit still reads as written before shipping."]
    else:
        w.append("No change yet: the hand-made numbers are still the champion.")
    return "\n".join(w) + "\n"


def ratings_section(st):
    r = st.get("ratings") or {}
    if not r:
        return []
    labels = st.get("labels", {})
    champ = version_id(st["champion"])
    hall = [version_id(h) for h in st["hall"]]
    shown = [ANCHOR] + [p for p in sorted(r) if not p.startswith("v") and p != ANCHOR] + [champ] + hall[::-1]
    rest = sorted((p for p in r if p.startswith("v") and p not in shown), key=lambda p: -r[p][0])[:5]
    w = ["", "## Ratings", "",
         f"Bradley-Terry over every match so far, Elo scale with the classic AI at {ANCHOR_ELO:.0f}, 95% bootstrap intervals. "
         "Promotion needs the challenger's interval to reach the champion's rating (not clearly weaker; the search is for "
         "fun, not strength).", "", "| who | rating | 95% interval | matches |", "|---|---|---|---|"]
    for p in shown + rest:
        if p not in r:
            continue
        who = labels.get(p, p)
        if p == champ:
            who = f"**champion** ({who})"
        elif p in hall:
            who = f"past champion ({who})"
        elif p in rest:
            who = f"candidate {who}"
        c, lo, hi, n = r[p]
        w.append(f"| {who} | {c:.0f} | {lo:.0f} to {hi:.0f} | {n} |")
    return w


def estimate(cfg, opponents, seconds_per_match=4.8, parallel=8):
    """Matches and Mac hours per generation, and how many generations fit in cfg.hours (a confirm, when a challenger
    shows up, adds the second figure). 4.8 s a match is round 2's rate on 8 processes."""
    per_version = opponents * len(plan.FACTION_PAIRS) * cfg.per_pairing
    gen = (cfg.population + 1) * per_version
    confirm = 2 * opponents * len(plan.FACTION_PAIRS) * cfg.confirm_per_pairing
    hours = gen * seconds_per_match * 8 / parallel / 3600
    return {"per_generation": gen, "confirm": confirm, "hours_per_generation": round(hours, 2),
            "generations": min(cfg.generations, int(cfg.hours / hours)) if hours > 0 else cfg.generations}


def rival_catalog(player, out_path):
    """The player's list of rival numbers (-rts-rival-catalog). A stale file is removed first."""
    if os.path.exists(out_path):
        os.remove(out_path)
    r = subprocess.run([player, "-batchmode", "-nographics", "-logFile", out_path + ".log", "-rts-rival-catalog", out_path], timeout=300)
    if r.returncode != 0 or not os.path.exists(out_path):
        raise RuntimeError(f"the player could not write the rival catalogue (exit {r.returncode}, see {out_path}.log)")
    with open(out_path) as f:
        return f.read()
