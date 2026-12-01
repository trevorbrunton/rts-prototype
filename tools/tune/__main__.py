"""tools/tune.sh: the LLM tuning loop's command line. See docs/selfplay/tuning/README.md."""
import argparse
import os
import subprocess
import sys

from . import llm, loop

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
UNITY = os.environ.get("UNITY", "/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity")
DEFAULT_PLAYER_APP = os.path.join(ROOT, "Builds", "tune", "RTS.app")


def player_path(app):
    macos = os.path.join(app, "Contents", "MacOS")
    if not os.path.isdir(macos):
        sys.exit(f"no player at {app}; run `tools/tune.sh build` first")
    return os.path.join(macos, sorted(os.listdir(macos))[0])


def build(app):
    log = os.path.join(ROOT, "Logs", "tune-build.log")
    os.makedirs(os.path.dirname(log), exist_ok=True)
    subprocess.run([UNITY, "-batchmode", "-nographics", "-projectPath", ROOT, "-quit", "-logFile", log,
                    "-executeMethod", "RTS.EditorTools.BuildTools.BuildMac", "-rts-out", app], timeout=1800)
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
        r.add_argument("--screen-matches", type=int, default=40)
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
    a = ap.parse_args(argv)
    for name in ("out", "app", "report"):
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
    cfg = loop.RoundConfig(round=a.round, phase=a.phase, proposals=a.proposals, screen_matches=a.screen_matches, confirm=a.confirm,
                           confirm_matches=a.confirm_matches, perturb=a.perturb, out_dir=getattr(a, "out", ""), budget=getattr(a, "budget", 0.0))
    est = loop.estimate(cfg, parallel=a.par)
    print(f"round plan: up to {est['matches']} matches, about {est['hours']} h of Mac time at {a.par} at once")
    if a.cmd == "estimate":
        return
    player = player_path(a.app)
    cat_path = os.path.join(a.out, "catalog.txt")
    os.makedirs(a.out, exist_ok=True)
    catalog_text = loop.catalog(player, cat_path)
    acc_path = os.path.join(a.out, "accepted.tuning")
    accepted = open(acc_path).read() if os.path.exists(acc_path) else ""
    extra = open(a.report).read() if a.report else ""
    runner = loop.GameRunner(player, os.path.join(ROOT, "Logs", "tune", f"round-{a.round}"), parallel=a.par)
    out = loop.run_round(cfg, llm.make(a.provider, a.model), runner, catalog_text, accepted, loop.history_from(a.out), extra_report=extra)
    print(f"done: {len(out['accepted'])} accepted, model cost ${out['llm_cost']:.2f}; report {os.path.join(a.out, f'round-{a.round}.md')}")


if __name__ == "__main__":
    main()
