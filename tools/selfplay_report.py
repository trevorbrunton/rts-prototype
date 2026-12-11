"""Turns self-play logs ("RTS aitest result:" lines) into a markdown data report.

usage: python3 tools/selfplay_report.py LOG_DIR OUT.md ROUND_NAME
"""
import argparse
import glob
import os
import re
import statistics as st
from collections import defaultdict


def parse_kv(text):
    out = {}
    for tok in text.split():
        if "=" in tok:
            k, v = tok.split("=", 1)
            out[k] = v
    return out


def num(v, default=0.0):
    try:
        return float(v)
    except (TypeError, ValueError):
        return default


# logs from before the story-3a rename use the old faction and unit ids; map them so old and new logs aggregate the same
# (same table as SaveMigration.RenamedIds in SaveFormat.cs)
OLD_FACTIONS = {"directorate": "compact", "thornwild": "drift"}
OLD_IDS = {
    "trooper": "picket", "lancer": "ringrunner", "bastion": "gantry",
    "command_hub": "gatehouse", "habitat": "bunkhouse", "barracks": "muster_yard", "foundry": "machine_works", "sentry": "redoubt",
    "tender": "diver", "spiner": "deckhand", "ravager": "scrapjack", "behemoth": "rambarge",
    "heartmound": "mooring", "spore_sac": "berth", "brood_pit": "slipway", "sinew_den": "wreckyard", "thornspire": "gun_mast",
}


def normalise_side(side):
    if "faction" in side:
        side["faction"] = OLD_FACTIONS.get(side["faction"], side["faction"])
    if side.get("mix", "none") != "none":
        items = []
        for item in side["mix"].split(","):
            k, v = item.split(":")
            items.append(OLD_IDS.get(k, k) + ":" + v)
        side["mix"] = ",".join(items)
    return side


def parse_line(line):
    body = line.split("RTS aitest result:", 1)[1]
    parts = [p.strip() for p in body.split("|")]
    head = parse_kv(parts[0])
    sides = {}
    snaps = {}
    for p in parts[1:]:
        if p.startswith("p0 ") or p.startswith("p1 "):
            sides[p[:2]] = normalise_side(parse_kv(p[3:]))
        elif p.startswith("at5") or p.startswith("at10"):
            tag = p.split()[0]
            m = re.findall(r"(p[01]) (\S+)", p)
            snaps[tag] = {k: dict(x.split("=") for x in v.split(",")) for k, v in m}
    return head, sides, snaps


def mix(side):
    out = {}
    m = side.get("mix", "none")
    if m == "none":
        return out
    for item in m.split(","):
        k, v = item.split(":")
        out[k] = int(v)
    return out


FACTION_ORDER = ["compact", "drift", "seamkin"]   # menu order (Factions.All)


def read_log(lines):
    """Read one batch once. Summary events can appear before or after their match result."""
    results = []
    fun = {}
    surge = {}
    exceptions = 0
    for line in lines:
        if "Exception" in line:
            exceptions += 1
        if "RTS aitest result:" in line:
            results.append(line)
        elif "RTS aitest fun:" in line:
            values = parse_kv(line.split("RTS aitest fun:", 1)[1])
            fun[values.get("seed")] = values
        elif "RTS aitest surge:" in line:
            values = parse_kv(line.split("RTS aitest surge:", 1)[1])
            surge[values.get("seed")] = values
    return results, fun, surge, exceptions


def surge_row(ms):
    """Seam Surge numbers for a group of matches with the rule on, or None."""
    ms = [m for m in ms if m[0].get("surge")]
    if not ms:
        return None
    sg = [h["surge"] for h, _, _ in ms]
    caps = [int(num(g.get("captures0"))) + int(num(g.get("captures1"))) for g in sg]
    behind = sum(int(num(g.get("behind"))) for g in sg)
    ore = [num(g.get("ore0")) + num(g.get("ore1")) for g in sg]
    opened = [num(g["firstOpen"]) for g in sg if g.get("firstOpen", "never") != "never"]
    # the side that took the node more often: how often it also won (the plan's guard: about 65% at most)
    decided = [(h, g) for h, _, _ in ms for g in [h["surge"]] if h.get("winner") in ("p0", "p1") and num(g.get("captures0")) != num(g.get("captures1"))]
    holder_wins = [((h["winner"] == "p0") == (num(g.get("captures0")) > num(g.get("captures1")))) for h, g in decided]
    return {"matches": len(ms), "captures": st.mean(caps), "behind": behind / sum(caps) if sum(caps) else None,
            "ore": st.mean(ore), "first_open": st.median(opened) if opened else None, "never": len(sg) - len(opened),
            "holder_wins": sum(holder_wins) / len(holder_wins) if holder_wins else None, "holder_n": len(holder_wins)}


def surge_section(matches, w):
    """Only for logs played with the Seam Surge on (objective.seamSurge = 1)."""
    if not any(h.get("surge") for h, _, _ in matches):
        return
    w("## Seam Surge")
    w("")
    w("From the `RTS aitest surge:` lines (SeamSurge.cs): the comeback node was on. **Behind** is the share of captures made by the "
      "side whose army was behind at that moment. **Holder wins** is how often the side that took the node more often won the match "
      "(the build plan's guard is about 65% at most); matches where both took it equally often, and draws, are left out.")
    w("")
    groups = defaultdict(list)
    for m in matches:
        groups[f"{m[1]['p0']['difficulty']} vs {m[1]['p1']['difficulty']}"].append(m)
    w("| Pairing (p0 vs p1) | Matches | Captures per match | Behind | Ore per match | First open (median) | Never opened | Holder wins |")
    w("|---|---|---|---|---|---|---|---|")
    for k, v in sorted(groups.items()):
        r = surge_row(v)
        if not r:
            continue
        b = f"{100 * r['behind']:.0f}%" if r["behind"] is not None else "-"
        fo = f"{r['first_open']:.0f} s" if r["first_open"] is not None else "-"
        hw = f"{100 * r['holder_wins']:.0f}% of {r['holder_n']}" if r["holder_wins"] is not None else "-"
        w(f"| {k} | {r['matches']} | {r['captures']:.1f} | {b} | {r['ore']:.0f} | {fo} | {r['never']} | {hw} |")
    w("")


def quantile(xs, q):
    """The q-quantile of xs by nearest rank (xs not empty)."""
    xs = sorted(xs)
    return xs[min(len(xs) - 1, max(0, int(round(q * (len(xs) - 1)))))]


def fun_row(ms):
    """Fun proxies for a group of matches (see the report's Fun section), or None if none has fun data."""
    ms = [m for m in ms if m[0].get("fun")]   # only matches with fun data, so every column counts the same matches
    fun = [h["fun"] for h, _, _ in ms]
    if not fun:
        return None
    lengths = [num(h.get("time")) for h, _, _ in ms]
    first = [num(s[x]["firstAttack"]) for _, s, _ in ms for x in ("p0", "p1") if s[x].get("firstAttack", "none") != "none"]
    losses = [num(f["firstLoss"]) for f in fun if f.get("firstLoss", "none") != "none"]
    return {
        "matches": len(fun),
        "p0_wins": sum(1 for h, _, _ in ms if h.get("winner") == "p0") / len(ms),
        "close": sum(1 for f in fun if f.get("close") == "1") / len(fun),
        "comeback": sum(1 for f in fun if f.get("comeback") == "1") / len(fun),
        "lead_changes": st.mean(num(f.get("leadChanges")) for f in fun),
        "len_p10": quantile(lengths, 0.1), "len_med": st.median(lengths), "len_p90": quantile(lengths, 0.9),
        "first_attack": st.median(first) if first else None,
        "never_attacked": sum(1 for _, s, _ in ms for x in ("p0", "p1") if s[x].get("firstAttack") == "none"),
        "first_loss": st.median(losses) if losses else None,
        # the army lead (FunMeter.SampleArmy); "-" for logs from before it
        "army_comeback": (sum(1 for f in fun if f.get("armyComeback") == "1") / len(fun)) if all("armyComeback" in f for f in fun) else None,
        "army_lead_changes": st.mean(num(f.get("armyLeadChanges")) for f in fun) if all("armyLeadChanges" in f for f in fun) else None,
    }


def fun_section(matches, w):
    w("## Fun proxies")
    w("")
    w("From the `RTS aitest fun:` lines (FunMeter.cs). The lead is (score0 - score1) / (score0 + score1), sampled every 10 s "
      "(lead changes, comebacks and peak leads count from 2 minutes on), where a score is supply x 10 plus the cost of standing structures. **Close**: the winner led by "
      "0.25 or less three quarters of the way through. **Comeback**: the winner was behind by 0.2 or more at some point. "
      "**Lead changes**: times the lead (outside a 0.1 dead band) passed from one side to the other. **Army comebacks** and "
      "**army lead changes** use fighting power on the field alone (units, no workers or structures): an army comeback is a winner "
      "whose army was behind by 0.4 or more (outgunned about 2.3 to 1) in three consecutive samples (one every 10 s); army lead changes use a 0.25 dead band. "
      "First attack is the median "
      "game time of each side's first launched attack; first loss is when either side first lost a unit.")
    w("")
    keyed = {"pairing": lambda s: f"{s['p0']['difficulty']} vs {s['p1']['difficulty']}"}
    if any(s[x].get("rival", "classic") != "classic" for _, s, _ in matches for x in ("p0", "p1")):
        keyed["rivals"] = lambda s: f"{s['p0'].get('rival', 'classic')} vs {s['p1'].get('rival', 'classic')}"
    wrote = False
    for title, key in keyed.items():
        groups = defaultdict(list)
        for m in matches:
            groups[key(m[1])].append(m)
        rows = [(k, fun_row(v)) for k, v in sorted(groups.items())]
        rows = [(k, r) for k, r in rows if r]
        if not rows:
            continue
        wrote = True
        w(f"| {title.capitalize()} (p0 vs p1) | Matches | p0 wins | Close | Comebacks | Lead changes | Army comebacks | Army lead changes | "
          "Length p10 / median / p90 | First attack | Sides never attacking | First loss |")
        w("|---|---|---|---|---|---|---|---|---|---|---|---|")
        for k, r in rows:
            fa = f"{r['first_attack']:.0f} s" if r["first_attack"] is not None else "-"
            fl = f"{r['first_loss']:.0f} s" if r["first_loss"] is not None else "-"
            ac = f"{100 * r['army_comeback']:.0f}%" if r["army_comeback"] is not None else "-"
            al = f"{r['army_lead_changes']:.1f}" if r["army_lead_changes"] is not None else "-"
            w(f"| {k} | {r['matches']} | {100 * r['p0_wins']:.0f}% | {100 * r['close']:.0f}% | {100 * r['comeback']:.0f}% | {r['lead_changes']:.1f} | {ac} | {al} | "
              f"{r['len_p10']:.0f} / {r['len_med']:.0f} / {r['len_p90']:.0f} s | {fa} | {r['never_attacked']} | {fl} |")
        w("")
    if not wrote:
        w("No fun data in these logs (they predate the fun meter).")
        w("")


def pct(a, b):
    return "-" if b == 0 else f"{100.0 * a / b:.0f}%"


def main():
    parser = argparse.ArgumentParser(description="Generate a Markdown report from self-play logs.")
    parser.add_argument("log_dir")
    parser.add_argument("out_path")
    parser.add_argument("round_name")
    args = parser.parse_args()
    log_dir, out_path, round_name = args.log_dir, args.out_path, args.round_name
    matches = []
    exceptions_total = 0
    missing = []
    for path in sorted(glob.glob(os.path.join(glob.escape(log_dir), "*-vs-*.log"))):
        with open(path, errors="replace") as log:
            lines, fun, surge, exceptions = read_log(log)
        exceptions_total += exceptions
        if not lines:
            missing.append(os.path.basename(path))
        for l in lines:
            head, sides, snaps = parse_line(l)
            if "p0" in sides and "p1" in sides:
                head["fun"] = fun.get(head.get("seed"))
                head["surge"] = surge.get(head.get("seed"))
                matches.append((head, sides, snaps))

    lines = []
    w = lines.append
    w(f"# Self-play {round_name}: data")
    w("")
    w("Generated by `tools/selfplay.sh` and `tools/selfplay_report.py` from AI-vs-AI skirmishes on the Ridgeline map "
      "(fixed 1/30 s step, seeded, 1500 s game-time limit; a timeout is scored on supply and structures, a draw if within 10%).")
    w("")
    n = len(matches)
    timeouts = sum(1 for h, _, _ in matches if h.get("reason") == "timeout")
    lengths = [num(h.get("time")) for h, _, _ in matches]
    w(f"- Matches: **{n}**; timeouts: {timeouts}; exceptions in logs: {exceptions_total}; processes with no result: {len(missing)}")
    if lengths:
        w(f"- Match length: median {st.median(lengths):.0f} s, range {min(lengths):.0f}-{max(lengths):.0f} s")
    w("")

    # factions in menu order, then any others the logs name
    factions = [f for f in FACTION_ORDER if any(s[x]["faction"] == f for _, s, _ in matches for x in ("p0", "p1"))]
    factions += sorted({s[x]["faction"] for _, s, _ in matches for x in ("p0", "p1")} - set(factions))

    def wins_of(ms, faction):
        """Wins for a faction in these matches, and the matches it played (a mirror match counts once, as a win)."""
        won = sum(1 for h, s, _ in ms if h["winner"] in ("p0", "p1") and s[h["winner"]]["faction"] == faction)
        played = sum(1 for _, s, _ in ms if faction in (s["p0"]["faction"], s["p1"]["faction"]))
        return won, played

    # ---- win rates by difficulty pairing and faction
    w("## Win rates")
    w("")
    w("A faction's wins are out of the decided matches it played in that row.")
    w("")
    w("| Pairing (p0 vs p1) | Matches | p0 wins | p1 wins | Draws | " + " | ".join(f"{f.capitalize()} wins" for f in factions) + " | Median length |")
    w("|---|---|---|---|---|" + "---|" * len(factions) + "---|")
    by_pair = defaultdict(list)
    for m in matches:
        h, s, _ = m
        by_pair[(s["p0"]["difficulty"], s["p1"]["difficulty"])].append(m)
    for pair in sorted(by_pair, key=lambda p: (p[0] != p[1], p)):
        ms = by_pair[pair]
        p0w = sum(1 for h, _, _ in ms if h["winner"] == "p0")
        p1w = sum(1 for h, _, _ in ms if h["winner"] == "p1")
        dr = len(ms) - p0w - p1w
        decided = [m for m in ms if m[0]["winner"] in ("p0", "p1")]
        cells = []
        for f in factions:
            won, played = wins_of(decided, f)
            cells.append(f"{won}/{played} ({pct(won, played)})")
        med = st.median([num(h["time"]) for h, _, _ in ms])
        w(f"| {pair[0]} vs {pair[1]} | {len(ms)} | {p0w} ({pct(p0w, len(ms))}) | {p1w} ({pct(p1w, len(ms))}) | {dr} | "
          + " | ".join(cells) + f" | {med:.0f} s |")
    w("")

    # ---- faction pairings
    w("## Faction pairings")
    w("")
    w("Each pairing of two factions over all difficulty pairings, and over mirror difficulties only (the fair test of "
      "faction balance). Win shares are of decided matches.")
    w("")
    w("| Factions | Matches | Wins | Draws | Mirror-difficulty matches | Mirror-difficulty wins |")
    w("|---|---|---|---|---|---|")
    by_factions = defaultdict(list)
    for m in matches:
        _, s, _ = m
        a, b = s["p0"]["faction"], s["p1"]["faction"]
        key = tuple(sorted((a, b), key=lambda f: factions.index(f)))
        by_factions[key].append(m)
    for key in sorted(by_factions, key=lambda k: (factions.index(k[0]), factions.index(k[1]))):
        ms = by_factions[key]
        mirror_ms = [m for m in ms if m[1]["p0"]["difficulty"] == m[1]["p1"]["difficulty"]]

        def split(sub):
            decided = [m for m in sub if m[0]["winner"] in ("p0", "p1")]
            if key[0] == key[1]:
                return f"{len(decided)} decided"
            a, _ = wins_of(decided, key[0])
            b, _ = wins_of(decided, key[1])
            return f"{key[0].capitalize()} {a} ({pct(a, a + b)}), {key[1].capitalize()} {b} ({pct(b, a + b)})"
        draws = sum(1 for h, _, _ in ms if h["winner"] not in ("p0", "p1"))
        w(f"| {key[0]} vs {key[1]} | {len(ms)} | {split(ms)} | {draws} | {len(mirror_ms)} | {split(mirror_ms)} |")
    w("")
    mirror = [m for m in matches if m[1]["p0"]["difficulty"] == m[1]["p1"]["difficulty"] and m[0]["winner"] in ("p0", "p1")]
    parts = []
    for f in factions:
        won, played = wins_of([m for m in mirror if m[1]["p0"]["faction"] != m[1]["p1"]["faction"]], f)
        parts.append(f"{f.capitalize()} {won}/{played} ({pct(won, played)})")
    w("**Faction balance in mirror-difficulty matches** (decided, faction mirrors left out): " + ", ".join(parts) + ".")
    # slot bias: in a mirror both sides play by the same rules, so p0 against p1 should be even
    def slot_split(ms):
        return (sum(1 for h, _, _ in ms if h["winner"] == "p0"), sum(1 for h, _, _ in ms if h["winner"] == "p1"))
    per_diff = []
    for d in ("easy", "normal", "hard"):
        ms = [m for m in mirror if m[1]["p0"]["difficulty"] == d]
        if ms:
            a, b = slot_split(ms)
            per_diff.append(f"{d} {a}-{b}")
    s0, s1 = slot_split(mirror)
    slot0 = ", ".join(f"{f.capitalize()} {sum(1 for _, s_, _ in matches if s_['p0']['faction'] == f)}" for f in factions)
    w(f"**p0 vs p1 by slot (decided mirror-difficulty matches):** p0 {s0} wins, p1 {s1} wins ({pct(s0, s0 + s1)} p0; " + ", ".join(per_diff) + "). "
      f"Slot 0 played: {slot0} (of {n} matches).")
    # cross matches: compare the two sides' difficulty ranks in each match (either slot may hold the higher one)
    rank = {"easy": 0, "normal": 1, "hard": 2}
    cross = [m for m in matches if m[1]["p0"]["difficulty"] != m[1]["p1"]["difficulty"]]

    def higher(s):
        return "p0" if rank.get(s["p0"]["difficulty"], -1) > rank.get(s["p1"]["difficulty"], -1) else "p1"
    upsets = [m for m in cross if m[0]["winner"] in ("p0", "p1") and m[0]["winner"] != higher(m[1])]
    cross_draws = sum(1 for h, _, _ in cross if h["winner"] not in ("p0", "p1"))

    def upset_text(h, s):
        lo = h["winner"]
        hi = "p1" if lo == "p0" else "p0"
        return f"seed {h['seed']} {s[hi]['difficulty']} {s[hi]['faction']} lost to {s[lo]['difficulty']} {s[lo]['faction']}"
    w(f"**Difficulty order in cross matches:** the higher difficulty won {len(cross) - len(upsets) - cross_draws} of {len(cross)}; upsets: {len(upsets)}"
      + ("" if not upsets else (" (" if len(upsets) <= 8 else f" (first 8 of {len(upsets)}: ")
         + ", ".join(upset_text(h, s) for h, s, _ in upsets[:8]) + ")") + ".")
    w("")

    # ---- unit mixes of winners and losers
    w("## What winners built")
    w("")
    w("Average units trained per match (combat units and workers), winners vs losers, by faction.")
    w("")
    for faction in factions:
        tot = {"win": defaultdict(int), "lose": defaultdict(int)}
        cnt = {"win": 0, "lose": 0}
        research = {"win": [], "lose": []}
        salvage = {"win": [], "lose": []}
        debris = {"win": [], "lose": []}
        for h, s, _ in matches:
            if h["winner"] not in ("p0", "p1"):
                continue
            for side in ("p0", "p1"):
                if s[side]["faction"] != faction:
                    continue
                key = "win" if h["winner"] == side else "lose"
                cnt[key] += 1
                for k, v in mix(s[side]).items():
                    tot[key][k] += v
                r = s[side].get("researched", "0/0").split("/")
                research[key].append(num(r[0]) + num(r[1]))
                salvage[key].append(num(s[side].get("salvaged", 0)))
                debris[key].append(num(s[side].get("debris", 0)))
        types = sorted(set(tot["win"]) | set(tot["lose"]))
        w(f"**The {faction.capitalize()}** ({cnt['win']} wins, {cnt['lose']} losses)")
        w("")
        w("| Unit | Avg in wins | Avg in losses |")
        w("|---|---|---|")
        for t in types:
            aw = tot["win"][t] / cnt["win"] if cnt["win"] else 0
            al = tot["lose"][t] / cnt["lose"] if cnt["lose"] else 0
            w(f"| {t} | {aw:.1f} | {al:.1f} |")
        if research["win"] or research["lose"]:
            rw = st.mean(research["win"]) if research["win"] else 0
            rl = st.mean(research["lose"]) if research["lose"] else 0
            w(f"| upgrade levels researched | {rw:.1f} | {rl:.1f} |")
        if any(salvage["win"]) or any(salvage["lose"]):
            w(f"| ore salvaged | {st.mean(salvage['win']) if salvage['win'] else 0:.0f} | {st.mean(salvage['lose']) if salvage['lose'] else 0:.0f} |")
        if any(debris["win"]) or any(debris["lose"]):
            # Sounding Post trickle, kept out of "mined" (which is ore and flux gathered by workers)
            w(f"| ore from debris | {st.mean(debris['win']) if debris['win'] else 0:.0f} | {st.mean(debris['lose']) if debris['lose'] else 0:.0f} |")
        w("")

    # ---- economy curves
    w("## Build-up at 5 and 10 minutes")
    w("")
    w("Averages over every match still running at that time.")
    w("")
    w("| Difficulty | Faction | Supply @5 | Workers @5 | Army power @5 | Supply @10 | Workers @10 | Army power @10 |")
    w("|---|---|---|---|---|---|---|---|")
    acc = defaultdict(lambda: defaultdict(list))
    for h, s, snaps in matches:
        for side in ("p0", "p1"):
            key = (s[side]["difficulty"], s[side]["faction"])
            for tag in ("at5", "at10"):
                if tag in snaps and side in snaps[tag]:
                    for k, v in snaps[tag][side].items():
                        acc[key][tag + k].append(num(v))
    for key in sorted(acc, key=lambda k: (["easy", "normal", "hard"].index(k[0]), k[1])):
        a = acc[key]

        def avg(k):
            return f"{st.mean(a[k]):.0f}" if a[k] else "-"
        w(f"| {key[0]} | {key[1]} | {avg('at5supply')} | {avg('at5workers')} | {avg('at5power')} | {avg('at10supply')} | {avg('at10workers')} | {avg('at10power')} |")
    w("")

    # ---- research, abilities and moving out (fields added in round 1b; older logs show zeros)
    w("## Research, abilities and moving out")
    w("")
    w("Per side, averaged by difficulty and faction. Research is upgrade levels reached (weapons + armour, 0-4); "
      "abilities counts uses per side; idle share is the share of the match the army sat idle at home; "
      "move-outs are attacks launched because the army idled or grew big, pushes are counter-attacks right after a won defence.")
    w("")
    w("| Difficulty | Faction | Sides | Research levels | Sides with research | Ability uses | Most used (per side) | Idle share | Move-outs | Pushes | Evacuations |")
    w("|---|---|---|---|---|---|---|---|---|---|---|")
    groups = defaultdict(list)
    for h, s_, _ in matches:
        for side in ("p0", "p1"):
            groups[(s_[side]["difficulty"], s_[side]["faction"])].append((h, s_[side]))
    for key in sorted(groups, key=lambda k: (["easy", "normal", "hard"].index(k[0]), k[1])):
        rows = groups[key]
        lv = [sum(num(x) for x in r.get("researched", "0/0").split("/")) for _, r in rows]
        ab = [num(r.get("abilities")) for _, r in rows]
        kinds = defaultdict(int)
        for _, r in rows:
            m_ = r.get("abilityMix", "none")
            if m_ != "none":
                for item in m_.split(","):
                    k, v = item.split(":")
                    kinds[k] += int(v)
        top = ", ".join(f"{k} {v / len(rows):.1f}" for k, v in sorted(kinds.items(), key=lambda kv: -kv[1])[:3]) or "-"
        idle = [num(r.get("idleArmy")) / max(1.0, num(h.get("time"))) for h, r in rows]
        w(f"| {key[0]} | {key[1]} | {len(rows)} | {st.mean(lv):.1f} | {sum(1 for x in lv if x > 0)} | {st.mean(ab):.1f} | {top} | "
          f"{100 * st.mean(idle):.0f}% | {st.mean(num(r.get('moveOuts')) for _, r in rows):.1f} | "
          f"{st.mean(num(r.get('pushes')) for _, r in rows):.1f} | {st.mean(num(r.get('evacuations')) for _, r in rows):.2f} |")
    w("")

    fun_section(matches, w)
    surge_section(matches, w)

    # ---- AI failure points
    w("## AI failure points")
    w("")
    w("Per side, averaged by difficulty. idleArmy and supplyBlocked are seconds; cancelled counts foundations abandoned; "
      "rebuilds counts lost main bases rebuilt.")
    w("")
    w("| Difficulty | Sides | Idle army s | Supply-blocked s | Attacks | Retreats | Raids | Cancelled foundations | Rebuilds | Never scouted | Ended all-in |")
    w("|---|---|---|---|---|---|---|---|---|---|---|")
    per = defaultdict(list)
    for h, s, _ in matches:
        for side in ("p0", "p1"):
            per[s[side]["difficulty"]].append((h, s[side], h["winner"] == side))
    for d in ("easy", "normal", "hard"):
        rows = per.get(d, [])
        if not rows:
            continue

        def m(k):
            return f"{st.mean(num(r[1].get(k)) for r in rows):.1f}"
        never = sum(1 for r in rows if r[1].get("scouted") in ("no", None))
        allin = sum(1 for r in rows if r[1].get("plan") == "all-in")
        w(f"| {d} | {len(rows)} | {m('idleArmy')} | {m('supplyBlocked')} | {m('attacks')} | {m('retreats')} | {m('raids')} | "
          f"{m('cancelled')} | {m('rebuilds')} | {never} | {allin} |")
    w("")
    # losers that never attacked, or attacked with no retreat and lost everything
    passive = [(h, s[side]) for h, s, _ in matches for side in ("p0", "p1")
               if h["winner"] not in (side, "draw") and num(s[side].get("attacks")) == 0]
    w(f"- Losers that never launched an attack: {len(passive)} of {sum(1 for h,_,_ in matches if h['winner'] in ('p0','p1'))}.")
    long_idle = [(h, s[side]) for h, s, _ in matches for side in ("p0", "p1") if num(s[side].get("idleArmy")) > 0.5 * num(h.get("time"))]
    w(f"- Sides whose army sat idle for more than half the match: {len(long_idle)}.")
    blocked = [(h, s[side]) for h, s, _ in matches for side in ("p0", "p1") if num(s[side].get("supplyBlocked")) > 60]
    w(f"- Sides supply-blocked for over a minute: {len(blocked)}.")
    if missing:
        w(f"- Processes with no result line (crash or time limit): {', '.join(missing)}")
    incomplete = os.path.join(log_dir, "incomplete.txt")
    if os.path.exists(incomplete):
        with open(incomplete) as batches:
            details = "; ".join(line.strip() for line in batches if line.strip())
        w("- **Incomplete batches** (fewer result lines than matches asked for): "
          + details)
    w("")
    with open(out_path, "w") as report:
        report.write("\n".join(lines) + "\n")
    print(f"wrote {out_path}: {n} matches")


if __name__ == "__main__":
    main()
