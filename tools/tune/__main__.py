"""tools/tune.sh: the LLM tuning loop's command line. See docs/selfplay/tuning/README.md."""
import argparse
import json
import os
import subprocess
import sys
import time

from . import balance, league, llm, loop, results, metrics

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
UNITY = os.environ.get("UNITY", "/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity")
DEFAULT_PLAYER_APP = os.path.join(ROOT, "Builds", "tune", "RTS.app")


def default_screen_matches(phase):
    """AI tweaks move results less than balance numbers: T3 (3 Dec) found 42-match screens too coarse to show them."""
    return 80 if phase == "ai" else 40


def player_path(app):
    macos = os.path.join(app, "Contents", "MacOS")
    if not os.path.isdir(macos):
        sys.exit(f"no player at {app}; run `tools/tune.sh build` first")
    return os.path.join(macos, sorted(os.listdir(macos))[0])


def build(app):
    log = os.path.join(ROOT, "Logs", "tune-build.log")
    os.makedirs(os.path.dirname(log), exist_ok=True)
    subprocess.run([UNITY, "-batchmode", "-nographics", "-projectPath", ROOT, "-quit", "-logFile", log,
                    "-executeMethod", "RTS.EditorTools.BuildTools.BuildMac", "-rts-out", app], timeout=1800, check=True)
    with open(log, errors="replace") as f:
        if "RTS build: Succeeded" not in f.read():
            sys.exit(f"build failed, see {log}")
    print("built", app)


def main(argv=None):
    ap = argparse.ArgumentParser(prog="tools/tune.sh")
    sub = ap.add_subparsers(dest="cmd", required=True)
    b = sub.add_parser("build", help="build the development player the loop plays on")
    b.add_argument("--app", default=DEFAULT_PLAYER_APP)
    c = sub.add_parser("catalog", help="write every tunable key and value")
    c.add_argument("--app", default=DEFAULT_PLAYER_APP)
    c.add_argument("--out", default=os.path.join(ROOT, "docs", "selfplay", "tuning", "catalog.txt"))
    for name in ("round", "estimate"):
        r = sub.add_parser(name, help="run one tuning round" if name == "round" else "matches and Mac hours for a round")
        r.add_argument("--round", type=int, required=(name == "round"), default=1)
        r.add_argument("--phase", choices=("balance", "ai", "exploit"), required=True)
        r.add_argument("--proposals", type=int, default=20)
        r.add_argument("--screen-matches", type=int, default=None, help="matches per screen (default 80 for ai, 40 otherwise)")
        r.add_argument("--confirm", type=int, default=3)
        r.add_argument("--confirm-matches", type=int, default=20, help="per pairing in a full run (20 = 360 matches)")
        r.add_argument("--perturb", default="eval", help="off, eval, train or a list (see MatchVariation)")
        r.add_argument("--par", type=int, default=6, help="matches at once (other work shares this Mac)")
        if name == "round":
            r.add_argument("--provider", required=True, help="claude-cli, anthropic or replay:FILE")
            r.add_argument("--model", default=None)
            r.add_argument("--budget", type=float, default=6.0, help="most the model may cost this round, in USD")
            r.add_argument("--app", default=DEFAULT_PLAYER_APP)
            r.add_argument("--out", default=os.path.join(ROOT, "docs", "selfplay", "tuning"))
            r.add_argument("--report", default=None, help="extra markdown for the model, e.g. the last selfplay data report")
            r.add_argument("--b0-logs", default=None, help="log folder of the B0 baseline run, for the T3 stop rule in the report")
            r.add_argument("--base", default=None, help="tuning in force under every match but never accepted, e.g. "
                                                         "docs/selfplay/tuning/t3-base.tuning (brain on)")
    lg = sub.add_parser("league", help="ML phase 3: overnight league search over one rival's numbers (fun, not strength)")
    lg.add_argument("--rival", choices=league.RIVALS, required=True)
    lg.add_argument("--hours", type=float, default=8.0, help="stop starting generations after this long")
    lg.add_argument("--generations", type=int, default=30)
    lg.add_argument("--population", type=int, default=6, help="candidates a generation (plus the champion)")
    lg.add_argument("--per-pairing", type=int, default=2, help="matches per opponent per faction pairing (even)")
    lg.add_argument("--span", type=float, default=0.25, help="how far a number may move, as a share of its full range")
    lg.add_argument("--only", default="", help="comma list of numbers to search (default: all), e.g. holdBar,edge.from")
    lg.add_argument("--no-other-rivals", action="store_true", help="leave the other rivals out of the league")
    lg.add_argument("--exploits", default=os.path.join(ROOT, "docs", "selfplay", "tuning", "exploits.json"))
    lg.add_argument("--perturb", default="eval")
    lg.add_argument("--par", type=int, default=6)
    lg.add_argument("--seed", type=int, default=1)
    lg.add_argument("--estimate", action="store_true", help="only print matches and hours")
    lg.add_argument("--app", default=DEFAULT_PLAYER_APP)
    lg.add_argument("--out", default=None, help="default docs/selfplay/league/<rival>")
    bl = sub.add_parser("balance", help="build plan item A: Bayesian search over a few balance dials toward a matchup-matrix target")
    bl.add_argument("--dials", required=True, help="key:lo:hi[:step],... e.g. seamkin.purl.ore:60:90,seamkin.thrum.hp:40:60")
    bl.add_argument("--target", default=None, help="target JSON (default: every faction pair 50%% +-10 at each mirror difficulty)")
    bl.add_argument("--iterations", type=int, default=40, help="search settings after the starting design")
    bl.add_argument("--hours", type=float, default=8.0, help="stop starting new settings after this long")
    bl.add_argument("--initial", type=int, default=0, help="starting settings (default 2 x dials + 1, shipped values first)")
    bl.add_argument("--min-matches", type=int, default=6, help="matches per cell for a setting the model is unsure about (even)")
    bl.add_argument("--max-matches", type=int, default=20, help="matches per cell for the most promising settings (even, at most 50)")
    bl.add_argument("--check-matches", type=int, default=40, help="matches per cell for the final check on fresh seeds, played by the best and the shipped values (even)")
    bl.add_argument("--base", default=os.path.join(ROOT, "docs", "selfplay", "tuning", "accepted.tuning"),
                    help="tuning in force under every setting (default accepted.tuning, if it exists)")
    bl.add_argument("--perturb", default="eval")
    bl.add_argument("--par", type=int, default=6)
    bl.add_argument("--seed", type=int, default=1)
    bl.add_argument("--check-seed", type=int, default=balance.CHECK_SEED,
                    help="first seed of the final check; give a later search its own so it isn't checked on the same luck")
    bl.add_argument("--estimate", action="store_true", help="only print matches and hours")
    bl.add_argument("--app", default=DEFAULT_PLAYER_APP)
    bl.add_argument("--out", default=os.path.join(ROOT, "docs", "selfplay", "tuning", "balance"))
    a = ap.parse_args(argv)
    if a.cmd == "league" and not a.out:
        a.out = os.path.join(ROOT, "docs", "selfplay", "league", a.rival)
    for name in ("out", "app", "report", "b0_logs", "target", "base"):
        if getattr(a, name, None):
            setattr(a, name, os.path.abspath(getattr(a, name)))

    if a.cmd == "build":
        build(a.app)
        return
    if a.cmd == "catalog":
        os.makedirs(os.path.dirname(a.out), exist_ok=True)
        loop.catalog(player_path(a.app), a.out)
        print("wrote", a.out)
        return
    if a.cmd == "league":
        run_league(a)
        return
    if a.cmd == "balance":
        run_balance(a)
        return
    cfg = loop.RoundConfig(round=a.round, phase=a.phase, proposals=a.proposals, screen_matches=a.screen_matches if a.screen_matches is not None else default_screen_matches(a.phase), confirm=a.confirm,
                           confirm_matches=a.confirm_matches, perturb=a.perturb, out_dir=getattr(a, "out", ""), budget=getattr(a, "budget", 0.0))
    if getattr(a, "b0_logs", None):
        b0 = results.read_dir(a.b0_logs)
        if not b0:
            sys.exit(f"no result lines in {a.b0_logs}")
        cfg.b0 = metrics.behaviour(b0)
    est = loop.estimate(cfg, parallel=a.par)
    print(f"round plan: up to {est['matches']} matches, about {est['hours']} h of Mac time at {a.par} at once")
    if a.cmd == "estimate":
        return
    if a.base and not os.path.exists(a.base):
        sys.exit(f"no base tuning at {a.base}")
    base = open(a.base).read() if a.base else ""
    player = player_path(a.app)
    cat_path = os.path.join(a.out, "catalog.txt")
    os.makedirs(a.out, exist_ok=True)
    catalog_text = loop.catalog(player, cat_path)
    acc_path = os.path.join(a.out, "accepted.tuning")
    accepted = open(acc_path).read() if os.path.exists(acc_path) else ""
    extra = open(a.report).read() if a.report else ""
    runner = loop.GameRunner(player, os.path.join(ROOT, "Logs", "tune", f"round-{a.round}"), parallel=a.par)
    out = loop.run_round(cfg, llm.make(a.provider, a.model), runner, catalog_text, accepted, loop.history_from(a.out), extra_report=extra,
                         base_text=base)
    print(f"done: {len(out['accepted'])} accepted, model cost ${out['llm_cost']:.2f}; report {os.path.join(a.out, f'round-{a.round}.md')}")


def run_league(a):
    if a.per_pairing % 2:
        sys.exit("--per-pairing must be even so both seats play both factions")
    cfg = league.SearchConfig(rival=a.rival, out_dir=a.out, population=a.population, per_pairing=a.per_pairing,
                              span=a.span, generations=a.generations, hours=a.hours, seed=a.seed,
                              only=[x.strip() for x in a.only.split(",") if x.strip()], others=not a.no_other_rivals)
    exploits = {}
    if os.path.exists(a.exploits):
        with open(a.exploits) as f:
            exploits = json.load(f)
    else:
        print(f"no exploit builds at {a.exploits}: the league plays without exploiters")
    st = league.load_state(os.path.join(a.out, "state.json"))
    ops = len(league.league(a.rival, {}, (st or {}).get("hall", []), exploits, cfg.others))
    est = league.estimate(cfg, ops, parallel=a.par)
    print(f"league: {ops} opponents, {est['per_generation']} matches a generation (+{est['confirm']} for a confirm), "
          f"about {est['hours_per_generation']} h each at {a.par} at once: {est['generations']} generations")
    if a.estimate:
        return
    player = player_path(a.app)
    os.makedirs(a.out, exist_ok=True)
    cat = league.rival_catalog(player, os.path.join(a.out, "rival-catalog.txt"))
    runner = league.LeagueRunner(player, os.path.join(ROOT, "Logs", "league", a.rival, time.strftime("%Y%m%d-%H%M%S")),
                                 parallel=a.par, perturb=a.perturb)
    st = league.run(cfg, runner, cat, exploits)
    print(f"done: generation {st['gen']}, {runner.played} matches; report {os.path.join(a.out, 'report.md')}")


def run_balance(a):
    for name in ("min_matches", "max_matches", "check_matches"):
        v = getattr(a, name)
        if v < 2 or v % 2:
            sys.exit(f"--{name.replace('_', '-')} must be even and at least 2 so both seats play both factions")
    if a.min_matches > a.max_matches or a.max_matches > balance.SEED_STRIDE:
        sys.exit(f"need --min-matches <= --max-matches <= {balance.SEED_STRIDE}")
    if a.initial < 0 or a.iterations < 0 or a.hours <= 0 or a.par < 1:
        sys.exit("need --initial >= 0, --iterations >= 0, --hours > 0 and --par >= 1")
    try:
        cells = balance.load_target(a.target)
    except (OSError, ValueError, KeyError) as e:
        sys.exit(f"bad target {a.target}: {e}")
    cfg = balance.SearchConfig(out_dir=a.out, iterations=a.iterations, hours=a.hours, min_matches=a.min_matches,
                               max_matches=a.max_matches, check_matches=a.check_matches, initial=a.initial,
                               seed=a.seed, perturb=a.perturb, check_seed=a.check_seed)
    n_dials = len([p for p in a.dials.split(",") if p.strip()])
    est = balance.estimate(cfg, [None] * n_dials, cells, parallel=a.par)
    print(f"balance search: {len(cells)} cells, {n_dials} dials, up to {est['matches']} matches, "
          f"about {est['hours']} h at {a.par} at once (usually less: most settings play fewer matches)")
    if a.estimate:
        return
    base = open(a.base).read() if a.base and os.path.exists(a.base) else ""
    player = player_path(a.app)
    os.makedirs(a.out, exist_ok=True)
    catalog_text = loop.catalog(player, os.path.join(a.out, "catalog.txt"))
    try:
        dials = balance.parse_dials(a.dials, catalog_text, base)
    except ValueError as e:
        sys.exit(f"bad --dials: {e}")
    runner = loop.GameRunner(player, os.path.join(ROOT, "Logs", "tune", "balance"), parallel=a.par)
    try:
        st = balance.run(cfg, runner, dials, cells, base)
    except RuntimeError as e:
        sys.exit(f"balance search stopped: {e}")
    check = st.get("check") or {}
    print(f"done: {len(st['evals'])} settings, check {'passed' if check.get('passed') else 'not passed'}; "
          f"report {os.path.join(a.out, 'report.md')}")


if __name__ == "__main__":
    main()
