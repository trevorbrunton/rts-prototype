"""One tuning round: measure, ask the model for tweaks, screen each on the same seeds, confirm the best, accept
what really helped. See docs/selfplay/tuning/README.md."""
import json
import os
import subprocess
import time
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, asdict

from . import metrics, plan, proposals, results, stats

SIGNIFICANCE = 0.05     # a confirmed tweak must beat the baseline at this level on the same seeds


@dataclass
class RoundConfig:
    round: int
    phase: str                  # balance | ai | exploit
    proposals: int = 20
    screen_matches: int = 40
    confirm: int = 3
    confirm_matches: int = 20   # per pairing in a full run (20 -> 360 matches)
    out_dir: str = "docs/selfplay/tuning"
    perturb: str = "eval"
    budget: float = 6.0
    b0: dict = None             # behaviour of the B0 baseline (metrics.behaviour), for the T3 stop rule
    base: str = ""              # tuning in force under every match but never accepted (e.g. t3-base.tuning: brain on)


# ---------- Playing matches ----------

class GameRunner:
    """Plays jobs on a built development player, several processes at once. Callable as runner(jobs, tuning, perturb)."""

    def __init__(self, player, log_root, parallel=6, timeout=1800):
        self.player, self.log_root, self.parallel, self.timeout = player, log_root, parallel, timeout
        self.runs = 0
        self.shortfalls = []   # "runNNN job: got of planned", for the round report
        self.stamp = time.strftime("%Y%m%d-%H%M%S")

    def __call__(self, jobs, tuning_text, perturb):
        self.runs += 1
        # a fresh folder per invocation and per run, so a job that fails to start can never be read from an old log
        d = os.path.join(self.log_root, self.stamp, f"run{self.runs:03d}")
        os.makedirs(d, exist_ok=True)
        tuning_path = None
        if tuning_text and tuning_text.strip():
            tuning_path = os.path.join(d, "tuning.txt")
            with open(tuning_path, "w") as f:
                f.write(tuning_text.strip() + "\n")

        def one(job):
            log = os.path.join(d, job.name + ".log")
            if os.path.exists(log):
                os.remove(log)
            try:
                subprocess.run([self.player, "-logFile", log] + job.args(tuning_path, perturb),
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=self.timeout)
            except subprocess.TimeoutExpired:
                pass
            if not os.path.exists(log):
                return job, []
            with open(log, errors="replace") as f:
                text = f.read()
            if "RTS aitest error:" in text:
                raise RuntimeError(text.split("RTS aitest error:", 1)[1].splitlines()[0].strip())
            got = results.read_lines(text.splitlines())
            return job, got

        out, short = [], []
        with ThreadPoolExecutor(self.parallel) as pool:
            for job, got in pool.map(one, jobs):
                out += got
                if len(got) != job.count:
                    short.append(f"{job.name}: {len(got)} of {job.count}")
        if short:
            with open(os.path.join(d, "incomplete.txt"), "w") as f:
                f.write("\n".join(short) + "\n")
            self.shortfalls += [f"run{self.runs:03d} {x}" for x in short]
        return out


def catalog(player, out_path):
    """The player's list of tunable keys. A stale file is removed first, so a failed player can't feed an old list."""
    if os.path.exists(out_path):
        os.remove(out_path)
    r = subprocess.run([player, "-batchmode", "-nographics", "-logFile", out_path + ".log", "-rts-tuning-catalog", out_path], timeout=300)
    if r.returncode != 0 or not os.path.exists(out_path):
        raise RuntimeError(f"the player could not write the tuning catalogue (exit {r.returncode}, see {out_path}.log)")
    with open(out_path) as f:
        return f.read()


# ---------- Judging ----------

def worst_faction(summary):
    """The faction furthest from 50% (the one balance tweaks should move), and which way it should go."""
    if not summary.faction:
        return None, 0
    f = max(summary.faction, key=lambda k: abs(summary.faction[k] - 0.5))
    return f, (-1 if summary.faction[f] > 0.5 else 1)


def judge_balance(base, new, target, direction):
    """Paired change in the target faction's results, signed so that positive is toward 50%."""
    # mirror-difficulty matches only: cross-difficulty results barely depend on the factions and dilute the test
    c = stats.paired(base, new, lambda m: metrics.outcome_for_faction(m, target) if m.d0 == m.d1 else None)
    sb, sn = metrics.Summary.of(base), metrics.Summary.of(new)
    gain = metrics.balance_loss(sb.faction) - metrics.balance_loss(sn.faction)
    # toward 50% by the mean and by the count of matches that changed, so the sign test backs the direction
    toward = c.delta * direction if (c.down - c.up) * -direction > 0 else 0.0
    return {"gain": gain, "toward_half": toward, "p": c.p_value, "pairs": c.n,
            "faction": sn.faction, "order": sn.order, "target": target}


def exceptions_in(matches):
    return sum(1 for m in matches if getattr(m, "exceptions", 0))


def enough_pairs(got, planned, share=0.95):
    """A confirm only counts if nearly every planned match finished in both runs (crashes would bias it)."""
    return planned > 0 and got >= share * planned


def judge_head_to_head(base, new):
    """Slot 0 carries the tweak (or exploit): its paired change in results against the untweaked slot 1."""
    c = stats.paired(base, new, lambda m: metrics.score_for(m, "p0"))
    rate = sum(metrics.score_for(m, "p0") for m in new) / len(new) if new else 0.0
    return {"gain": c.delta, "rate": rate, "p": c.p_value, "pairs": c.n}


# ---------- A round ----------

def run_round(cfg, provider, runner, catalog_text, accepted_text="", history=None, budget=None, extra_report="", log=print,
              base_text=""):
    """base_text: tuning in force under every match, before accepted_text, that accepted.tuning never takes in."""
    from .llm import Budget
    budget = budget or Budget(cfg.budget)
    started = time.time()
    phase = cfg.phase
    cfg.base = base_text.strip()
    saved_accepted = accepted_text            # what accepted.tuning keeps; the base stays out of it
    accepted_text = "\n".join(t for t in (cfg.base, accepted_text.strip()) if t)   # everything in force
    catalog_text = proposals.apply_accepted(catalog_text, accepted_text)   # the numbers really in force
    cat = proposals.parse_catalog(catalog_text)
    base_tuning = accepted_text.strip() or None
    rejected, failed = [], []     # refused before playing; failed while playing

    def with_base(text):
        return "\n".join(t for t in (accepted_text.strip(), text) if t) or None

    def guarded(p, what, fn):
        """A run the game refuses (e.g. a key or value it won't take) drops that proposal, not the round."""
        try:
            return fn()
        except RuntimeError as e:
            failed.append((p["id"], f"{what}: {e}"))
            log(f"  {p['id']}: {what} failed: {e}")
            return None

    log(f"round {cfg.round} ({phase}): baseline, {plan.count(plan.full(cfg.confirm_matches))} matches")
    base_full = runner(plan.full(cfg.confirm_matches), base_tuning, cfg.perturb)
    remeasured = remeasure_exploits(cfg, runner, accepted_text, log)
    base_sum = metrics.Summary.of(base_full, exploits=exploit_rates(cfg.out_dir))
    report = render_summary(base_sum) + ("\n\n" + extra_report if extra_report else "")
    target, direction = worst_faction(base_sum)
    screens, confirms, accepted, found, combined, error = {}, {}, [], {}, None, None
    ok = []

    def finish():
        os.makedirs(cfg.out_dir, exist_ok=True)
        new_accepted = saved_accepted.strip()
        if accepted:
            block = f"# round {cfg.round} ({phase})\n" + "\n".join(proposals.to_tuning(p) for p in accepted)
            new_accepted = (new_accepted + "\n\n" + block).strip()
        with open(os.path.join(cfg.out_dir, "accepted.tuning"), "w") as f:
            f.write(new_accepted + "\n" if new_accepted else "")
        if found:
            save_exploits(cfg.out_dir, found)
        out = {"config": asdict(cfg), "provider": provider.name, "llm_cost": round(budget.spent, 4), "llm_calls": budget.calls,
               "minutes": round((time.time() - started) / 60, 1), "error": error,
               "baseline": asdict(base_sum), "target": target, "proposals": ok, "rejected": rejected, "failed": failed,
               "screens": screens, "confirms": confirms, "accepted": accepted, "combined": combined,
               "exploits": {k: v["rate"] for k, v in found.items()}, "remeasured": remeasured,
               "incomplete": list(getattr(runner, "shortfalls", [])),
               "stop": metrics.stop_check(metrics.Summary.of(base_full, exploits=exploit_rates(cfg.out_dir)))}
        with open(os.path.join(cfg.out_dir, f"round-{cfg.round}.json"), "w") as f:
            json.dump(out, f, indent=1, sort_keys=True, default=str)
        with open(os.path.join(cfg.out_dir, f"round-{cfg.round}.md"), "w") as f:
            f.write(render_round(out))
        return out

    log(f"asking {provider.name} for {cfg.proposals} proposals (budget ${budget.left:.2f})")
    try:
        raw = provider.ask(proposals.SYSTEM, proposals.prompt(phase, report, catalog_text, history or [], cfg.proposals, accepted_text),
                           proposals.SCHEMA, budget)
        ok, rejected = proposals.validate(raw, cat, phase)
    except Exception as e:   # a failed or refused call, budget, unreadable reply: keep the baseline, report, stop
        error = f"model call failed: {e}"
        log(error)
        return finish()
    ok = ok[:cfg.proposals]
    log(f"{len(ok)} proposals to screen, {len(rejected)} refused")

    base_screens = {}
    slot = 0 if phase in ("ai", "exploit") else None
    # AI tweaks are screened in the shared position (as they would be accepted); exploit builds are applied last
    seat_prefix = "seat" if phase == "ai" else "slot"
    for p in list(ok):
        diff = proposals.difficulty_of(p)
        jobs = plan.screen(phase, cfg.screen_matches, diff)
        if diff not in base_screens:
            base_screens[diff] = runner(jobs, base_tuning, cfg.perturb)
        new = guarded(p, "screen", lambda: runner(jobs, with_base(proposals.to_tuning(p, slot, seat_prefix)), cfg.perturb))
        if new is None:
            ok.remove(p)
            continue
        j = judge_balance(base_screens[diff], new, target, direction) if phase == "balance" else judge_head_to_head(base_screens[diff], new)
        why = []
        if exceptions_in(new) > exceptions_in(base_screens[diff]):
            why.append(f"exceptions in {exceptions_in(new)} matches (baseline {exceptions_in(base_screens[diff])})")
        if len(new) < 0.95 * plan.count(jobs):
            why.append(f"only {len(new)} of {plan.count(jobs)} matches finished")
        if why:
            j["gain"], j["why"] = min(j["gain"], 0.0), why
        screens[p["id"]] = j
        log(f"  screened {p['id']}: gain {j['gain']:+.3f}{' (' + '; '.join(why) + ')' if why else ''}")

    ranked = sorted((p for p in ok if screens[p["id"]]["gain"] > 0), key=lambda p: -screens[p["id"]]["gain"])
    for p in ranked[:cfg.confirm]:
        why = []
        if phase == "balance":
            new = guarded(p, "confirm", lambda: runner(plan.full(cfg.confirm_matches), with_base(proposals.to_tuning(p)), cfg.perturb))
            if new is None:
                continue
            j = judge_balance(base_full, new, target, direction)
            planned = sum(1 for m in base_full if m.d0 == m.d1 and metrics.outcome_for_faction(m, target) is not None)
            checks = [(j["gain"] > 0, "balance no better"), (j["toward_half"] > 0, f"the {target} did not move toward 50%"),
                      (j["p"] < SIGNIFICANCE, f"p = {j['p']:.3f}"), (metrics.order_kept(j["order"], base_sum.order), "difficulty order worse"),
                      (enough_pairs(j["pairs"], planned), f"only {j['pairs']} of {planned} pairs"), (exceptions_in(new) <= exceptions_in(base_full), f"exceptions in {exceptions_in(new)} matches (baseline {exceptions_in(base_full)})")]
        else:
            diff = proposals.difficulty_of(p)
            jobs = plan.screen(phase, cfg.screen_matches * 3, diff, confirm=True)
            key = ("confirm", diff)
            if key not in base_screens:
                base_screens[key] = runner(jobs, base_tuning, cfg.perturb)
            new = guarded(p, "confirm", lambda: runner(jobs, with_base(proposals.to_tuning(p, 0, seat_prefix)), cfg.perturb))
            if new is None:
                continue
            j = judge_head_to_head(base_screens[key], new)
            checks = [(enough_pairs(j["pairs"], plan.count(jobs)), f"only {j['pairs']} of {plan.count(jobs)} pairs"),
                      (exceptions_in(new) <= exceptions_in(base_screens[key]), f"exceptions in {exceptions_in(new)} matches (baseline {exceptions_in(base_screens[key])})")]
            if phase == "exploit":
                trusted = all(c for c, _ in checks)
                if trusted and j["rate"] > 0.5:
                    found[f"r{cfg.round}-{p['id']}"] = {"rate": j["rate"], "round": cfg.round, "changes": p["changes"]}
                j["exploit"] = trusted and j["rate"] > metrics.MAX_EXPLOIT_RATE
                checks.append((False, "exploits are recorded, not accepted"))
            else:
                checks += [(j["gain"] > 0, "no better head to head"), (j["p"] < SIGNIFICANCE, f"p = {j['p']:.3f}")]
                if all(c for c, _ in checks):
                    # better head to head; applied to everyone, the difficulty order and balance must not get worse
                    full_new = guarded(p, "full check", lambda: runner(plan.full(cfg.confirm_matches), with_base(proposals.to_tuning(p)), cfg.perturb)) or []
                    s = metrics.Summary.of(full_new)
                    j.update(order=s.order, faction=s.faction)
                    checks += [(len(full_new) >= 0.95 * plan.count(plan.full(cfg.confirm_matches)), "full check incomplete"),
                               (metrics.order_kept(s.order, base_sum.order), "difficulty order worse"),
                               (metrics.balance_loss(s.faction) <= metrics.balance_loss(base_sum.faction) + 0.01, "balance worse"),
                               (exceptions_in(full_new) <= exceptions_in(base_full), "more exceptions in the full check than the baseline"),
                               (metrics.behaviour_kept(s.behaviour, base_sum.behaviour), behaviour_worse(s.behaviour, base_sum.behaviour))]
        why = [reason for passed, reason in checks if not passed]
        j["passes"], j["why"] = not why, why
        confirms[p["id"]] = j
        log(f"  confirmed {p['id']}: gain {j['gain']:+.3f} p={j['p']:.3f} {'PASS' if j['passes'] else '; '.join(why)}")

    # accept the best confirmed tweak, plus others that touch different keys if together they still do better
    passing = [p for p in ranked if confirms.get(p["id"], {}).get("passes")]
    if passing:
        accepted = [passing[0]]
        keys = {c["key"] for c in passing[0]["changes"]}
        for p in passing[1:]:
            if not keys & {c["key"] for c in p["changes"]}:
                accepted.append(p)
                keys |= {c["key"] for c in p["changes"]}
        if len(accepted) > 1:
            text = "\n".join(proposals.to_tuning(p) for p in accepted)
            try:
                new, run_error = runner(plan.full(cfg.confirm_matches), with_base(text), cfg.perturb), None
            except RuntimeError as e:
                new, run_error = [], str(e)
            s = metrics.Summary.of(new)
            best = confirms[accepted[0]["id"]]
            better = bool(new) and exceptions_in(new) <= exceptions_in(base_full) and metrics.order_kept(s.order, base_sum.order) and \
                metrics.balance_loss(s.faction) <= metrics.balance_loss(best.get("faction", base_sum.faction)) and \
                metrics.behaviour_kept(s.behaviour, base_sum.behaviour)
            combined = {"faction": s.faction, "order": s.order, "kept": better, "error": run_error,
                        "together": [p["id"] for p in accepted]}
            if not better:
                accepted = accepted[:1]
    return finish()


def history_from(out_dir):
    """What earlier rounds tried and how it went, for the next prompt."""
    h = []
    for name in sorted(os.listdir(out_dir)) if os.path.isdir(out_dir) else []:
        if not (name.startswith("round-") and name.endswith(".json")):
            continue
        with open(os.path.join(out_dir, name)) as f:
            r = json.load(f)
        acc = {p["id"] for p in r.get("accepted", [])}
        for p in r.get("proposals", []):
            s, c = r["screens"].get(p["id"], {}), r.get("confirms", {}).get(p["id"])
            if p["id"] in acc:
                verdict = "accepted"
            elif c and r["config"]["phase"] == "exploit":
                verdict = f"exploit build: won {c.get('rate', 0):.0%} against Normal" + (" (an exploit to fix)" if c.get("exploit") else "")
            elif c and c.get("passes"):
                verdict = "passed on its own, left out when combined"
            elif c:
                verdict = "confirmed, did not pass: " + "; ".join(c.get("why", []))
            else:
                verdict = "screened, no gain" if s.get("gain", 0) <= 0 else "screened, not among the best"
            h.append({"round": r["config"]["round"], "id": p["id"], "changes": p["changes"], "screen_gain": round(s.get("gain", 0), 3), "verdict": verdict})
    return h


# ---------- Exploits found (the third stop criterion) ----------

def load_exploits(out_dir):
    """{name: {"rate", "round", "changes"}}: exploit builds found, with their latest win rate against Normal."""
    path = os.path.join(out_dir, "exploits.json")
    if not os.path.exists(path):
        return {}
    with open(path) as f:
        return json.load(f)


def save_exploits(out_dir, found):
    ex = load_exploits(out_dir)
    ex.update(found)
    os.makedirs(out_dir, exist_ok=True)
    with open(os.path.join(out_dir, "exploits.json"), "w") as f:
        json.dump(ex, f, indent=1, sort_keys=True)


def exploit_rates(out_dir):
    return {k: v["rate"] for k, v in load_exploits(out_dir).items()}


def remeasure_exploits(cfg, runner, accepted_text, log):
    """Play every known exploit again against the game as it now is, so the stop criterion reflects fixes."""
    ex = load_exploits(cfg.out_dir)
    if not ex:
        return {}
    jobs = plan.screen("exploit", cfg.screen_matches, confirm=True)
    now = {}
    for name, e in sorted(ex.items()):
        text = "\n".join(t for t in (accepted_text.strip(), proposals.to_tuning(e)) if t)
        try:
            ms = runner(jobs, text, cfg.perturb)
        except RuntimeError as err:
            ms, why = [], str(err)
        else:
            why = f"only {len(ms)} of {plan.count(jobs)} matches finished"
        if len(ms) < 0.95 * plan.count(jobs):
            # keep the old rate (the stop criterion stays cautious) and say so in the report
            log(f"  exploit {name} could not be replayed ({why}); keeping {e['rate']:.0%} from round {e['round']}")
            now[name] = {**e, "stale": why}
            continue
        rate = sum(metrics.score_for(m, "p0") for m in ms) / len(ms)
        now[name] = {**{k: v for k, v in e.items() if k != "stale"}, "rate": rate, "round": cfg.round}
        log(f"  exploit {name}: {e['rate']:.0%} -> {rate:.0%} against Normal")
    save_exploits(cfg.out_dir, now)
    return {k: (v["rate"] if "stale" not in v else f"not replayed ({v['stale']}), still {v['rate']:.0%} from round {v['round']}") for k, v in now.items()}


def estimate(cfg, seconds_per_match=4.8, parallel=8):
    """Matches and Mac hours for a round, worst case (every confirm slot used, a combined check), not counting
    the replay of known exploits (about screen_matches each). 4.8 s a match is round 2's rate on 8 processes."""
    full = plan.count(plan.full(cfg.confirm_matches))
    scr = plan.count(plan.screen(cfg.phase, cfg.screen_matches))
    big = plan.count(plan.screen(cfg.phase, cfg.screen_matches * 3))
    if cfg.phase == "balance":
        n = full + scr + cfg.proposals * scr + cfg.confirm * full + full
    else:
        # AI proposals may tune any of three difficulties, each needing its own baseline screen and confirm baseline
        diffs = 3 if cfg.phase == "ai" else 1
        n = full + diffs * scr + cfg.proposals * scr + min(cfg.confirm, diffs) * big + cfg.confirm * big
        if cfg.phase == "ai":
            n += cfg.confirm * full + full   # a winning AI tweak also gets a full run; then a combined check
    return {"matches": n, "hours": round(n * seconds_per_match * 8 / parallel / 3600, 1)}


# ---------- Reports ----------

def pct(x):
    return "-" if x is None else f"{x * 100:.0f}%"


def behaviour_worse(new, base):
    """Which behaviour shares moved the wrong way, for a rejected tweak's reasons."""
    words = {"idle": "more idle armies", "scout_normal": "Normal scouts less", "close": "fewer close games", "comeback": "fewer comebacks"}
    bad = [w for k, w in words.items()
           if not metrics.behaviour_kept({k: new.get(k), "n": new.get("n")}, {k: base.get(k), "n": base.get("n")})]
    return "; ".join(bad) or "behaviour worse"


def render_behaviour(b):
    if not b or all(b.get(k) is None for k in ("idle", "scout_normal", "close", "comeback")):
        return []
    return ["", "| AI behaviour | Share |", "|---|---|",
            f"| Idle armies (sides idle over half the match) | {pct(b.get('idle'))} |",
            f"| Idle armies, Normal and Hard sides (T3 target) | {pct(b.get('idle_nh'))} |",
            f"| Normal found the enemy main | {pct(b.get('scout_normal'))} |",
            f"| Close games | {pct(b.get('close'))} |",
            f"| Comebacks | {pct(b.get('comeback'))} |"]


def render_summary(s):
    w = [f"Matches: {s.matches}. Slot 1 share in mirror-difficulty matches: {pct(s.slot1)}.", "",
         "| Faction | Win rate vs other factions, same difficulty |", "|---|---|"]
    w += [f"| {f} | {pct(r)} |" for f, r in sorted(s.faction.items())]
    w += ["", "| Higher vs lower difficulty | Higher won |", "|---|---|"]
    w += [f"| {k} | {pct(v)} |" for k, v in sorted(s.order.items())]
    if s.exploits:
        w += ["", "| Exploit build found so far | Win rate vs Normal |", "|---|---|"]
        w += [f"| {k} | {pct(v)} |" for k, v in sorted(s.exploits.items(), key=lambda kv: -kv[1])]
    w += render_behaviour(s.behaviour)
    return "\n".join(w)


def render_round(r):
    cfg = r["config"]
    s = metrics.Summary(**{k: r["baseline"][k] for k in ("faction", "order", "exploits", "slot1", "matches", "behaviour") if k in r["baseline"]})
    stop = r["stop"]
    mark = {True: "met", False: "not met", None: "not measured yet"}
    w = [f"# Tuning round {cfg['round']}: {cfg['phase']}", "",
         f"Provider {r['provider']}, model cost ${r['llm_cost']:.2f} in {r['llm_calls']} call(s), {r['minutes']} minutes. "
         f"Perturbations: {cfg['perturb']}. Screens: about {cfg['screen_matches']} matches each; confirms: "
         f"{'full runs of ' + str(cfg['confirm_matches']) + ' a pairing' if cfg['phase'] == 'balance' else 'three times the screen, on fresh seeds'}.", ""]
    if cfg.get("base"):
        lines = [l.split("#", 1)[0].strip() for l in cfg["base"].splitlines()]
        w += ["Base in force under every match, never accepted: " + "; ".join(l for l in lines if l) + ".", ""]
    if r.get("error"):
        w += [f"**The round stopped early: {r['error']}.** The baseline below is still valid.", ""]
    w += ["## Baseline (accepted changes so far in force)", "", render_summary(s), "",
          "## Stop criteria", "",
          f"- No faction above 55% in mirror-difficulty matches: **{mark[stop['balance']]}**",
          f"- Difficulty order holds (each higher difficulty wins at least 60%): **{mark[stop['order']]}**",
          f"- No exploit beats Normal more than 70%: **{mark[stop['exploits']]}**", ""]
    if cfg.get("b0") and s.behaviour:
        t3 = metrics.t3_check(s.behaviour, cfg["b0"])
        w += ["T3 stop rule, this round's baseline against B0 "
              f"(idle {pct(cfg['b0'].get('idle'))}, Normal and Hard {pct(cfg['b0'].get('idle_nh'))}, scouting {pct(cfg['b0'].get('scout_normal'))}, close {pct(cfg['b0'].get('close'))}, comebacks {pct(cfg['b0'].get('comeback'))}):", "",
              f"- Idle armies under 15% of Normal and Hard sides: **{mark[t3['idle']]}**",
              f"- Normal finds the enemy main in 90% of games (per Normal side): **{mark[t3['scout']]}**",
              f"- Close games up on B0: **{mark[t3['close']]}**",
              f"- Comebacks up on B0: **{mark[t3['comeback']]}**", ""]
    if r.get("remeasured"):
        w += ["Known exploits replayed against this round's game: " + "; ".join(f"{k} {pct(v) if isinstance(v, float) else v}" for k, v in sorted(r["remeasured"].items())) + ".", ""]
    if r.get("target"):
        w += [f"Balance tweaks are judged on the {r['target']}, the faction furthest from 50%.", ""]
    if r["proposals"]:
        w += ["## Proposals", "", "| Proposal | Changes | Screen gain | Confirmed gain | p | Verdict |", "|---|---|---|---|---|---|"]
        acc = {p["id"] for p in r["accepted"]}
        for p in r["proposals"]:
            sc, co = r["screens"].get(p["id"], {}), r["confirms"].get(p["id"])
            ch = "; ".join(f"{c['key']} = {proposals.fmt(c['value'])}" for c in p["changes"])
            if p["id"] in acc:
                verdict = "**accepted**"
            elif co and cfg["phase"] == "exploit":
                verdict = f"wins {pct(co.get('rate'))} vs Normal" + (" (**exploit**)" if co.get("exploit") else "")
            elif co and co.get("passes"):
                verdict = "passed, left out when combined"
            elif co:
                verdict = "not accepted: " + "; ".join(co.get("why", []))
            else:
                verdict = "-" if not sc.get("why") else "; ".join(sc["why"])
            gain = sc.get("gain")
            w.append(f"| {p['id']} | {ch} | {'%+.3f' % gain if gain is not None else '-'} | {'%+.3f' % co['gain'] if co else '-'} | {'%.3f' % co['p'] if co else '-'} | {verdict} |")
    if r["rejected"]:
        w += ["", "Refused before playing: " + "; ".join(f"{i} ({why})" for i, why in r["rejected"]) + "."]
    if r.get("failed"):
        w += ["", "Failed while playing: " + "; ".join(f"{i} ({why})" for i, why in r["failed"]) + "."]
    if r.get("incomplete"):
        w += ["", f"Incomplete batches ({len(r['incomplete'])}): " + "; ".join(r["incomplete"][:20]) + ("; ..." if len(r["incomplete"]) > 20 else "") + "."]
    if r["exploits"]:
        w += ["", "## Exploit builds found this round (won more than half against Normal)", ""] + \
             [f"- {k}: wins {pct(v)}" + (" (over 70%: an exploit to fix)" if v > metrics.MAX_EXPLOIT_RATE else "") for k, v in r["exploits"].items()]
    w += ["", "## Accepted", ""]
    if r["accepted"]:
        w += ["These are now in `accepted.tuning` and in force for the next round. Port them into `Defs.cs` / `AIProfile.cs` in a PR before shipping.", ""]
        for p in r["accepted"]:
            w += [f"- **{p['id']}**: {p['rationale']}", "  ```", "  " + proposals.to_tuning(p).replace("\n", "\n  "), "  ```"]
    else:
        w += ["Nothing this round."]
    c = r.get("combined")
    if c:
        w += ["", "Combined check of " + ", ".join(c.get("together", [])) + ": " +
              ("kept all of them." if c["kept"] else f"the combined run failed ({c['error']}), so only the best is kept." if c.get("error")
               else "together they did worse, so only the best is kept.")]
    return "\n".join(w) + "\n"
