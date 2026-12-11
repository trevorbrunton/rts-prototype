"""Asking the model for tweaks, and checking what comes back before any match is played."""
import json
import math
import re

MAX_CHANGES = 3          # changes per proposal: small, so a result can be read
BALANCE_RANGE = 0.35     # balance and AI tweaks move a number at most this far (relative; 0.15 -> 0.10 is 33%)
DIFFS = ("easy", "normal", "hard")

# Profile fields the AI never reads while a brain switch is on (AIController.Army.cs / Brain.cs): with the strategy
# layer the stance decides the launch, so the classic move-out ratio and push window go unused; with the fight
# predictor its odds decide retreats, so the retreat ratio goes unused. T3 (3 Dec) spent most of its screens on these.
BRAIN_BYPASSES = {"strategyLayer": ("moveOutRatio", "pushWindow"), "fightPredictor": ("retreatRatio",)}

SCHEMA = {
    "type": "object",
    "properties": {
        "proposals": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {
                    "id": {"type": "string", "description": "short kebab-case name"},
                    "rationale": {"type": "string", "description": "one or two sentences: what in the report this answers and what it should change"},
                    "changes": {
                        "type": "array",
                        "items": {
                            "type": "object",
                            "properties": {"key": {"type": "string"}, "value": {"type": "number"}},
                            "required": ["key", "value"],
                            "additionalProperties": False,
                        },
                    },
                },
                "required": ["id", "rationale", "changes"],
                "additionalProperties": False,
            },
        }
    },
    "required": ["proposals"],
    "additionalProperties": False,
}

SYSTEM = ("You tune Shattered Meridian, an original real-time strategy game with three factions (the Compact, the Drift, "
          "the Seamkin), by proposing small numeric changes that are then tested in hundreds of AI-vs-AI matches. "
          "Each proposal is screened on its own against the same seeds as the unchanged game, so propose changes "
          "that are independent of each other and diverse: different units, different mechanisms, a few bold and "
          "most modest. Only use keys from the catalogue. Reply with JSON only.")

PHASES = {
    "balance": ("Balance round. Goal: every faction wins 45-55% of matches against the other factions at the same "
                "difficulty, while each higher difficulty keeps beating each lower one. Change unit, structure and "
                "faction numbers only (keys that do not start with 'ai.'). Each number may move at most 35%."),
    "ai": ("AI behaviour round. Goal: a computer player that plays better, measured head to head: each proposal is "
           "played as one tweaked AI against the unchanged AI at the same difficulty, across every faction pairing. "
           "Change profile numbers only (keys 'ai.<difficulty>.<field>'), all for one difficulty in a proposal. "
           "Each number may move at most 35% (switches 0/1 may flip). Watch the difficulty order: Easy must stay "
           "beatable, Hard must stay strongest. A tweak that wins is also played by both sides over all difficulties, "
           "and is refused if armies idle more, Normal scouts less, or close games or comebacks drop. Stop the dumb "
           "moves the report shows: idle armies, failed scouting, bad retreats. When the strategy layer "
           "(strategyLayer) is on it decides when to attack, expand, tech and raid; tune it through its stance tilts "
           "(stanceBuildUp, stanceAttack, stanceExpand, stanceTech, stanceRaid: multipliers on how much it likes each "
           "stance, 1 = as now), stanceSwitchMargin and stanceCommitSeconds, and the inputs it reads (idleMoveOut, "
           "moveOutSupply, moveOutMinSupply, attackPowerRatio, expandOreBank, harassInterval). When the fight predictor "
           "(fightPredictor) is on, predictCommit and predictRetreat decide fights. boredMoveOut (off by default) brings back the classic idle "
           "move-out under the strategy layer: an army idle past idleMoveOut with moveOutRatio of the enemy's power "
           "attacks whatever the odds; it targets the idle armies the brain leaves at even odds. Micro (focusFire, pullBackHurt, "
           "abilities) and scouting (scoutTime, rescoutInterval, intelFreshness) still apply. Keys the brain never "
           "reads are left out of the catalogue."),
    "exploit": ("Exploiter round. You play against the game: find rush, cheese and degenerate builds that beat the "
                "Normal AI. Each proposal is a build for one computer player, written as 'slot0.<field>' overrides of "
                "the Normal profile (any field from the ai.normal catalogue, any non-negative value), played against "
                "the unchanged Normal AI across every faction pairing. A build that wins more than 70% is an exploit "
                "the next rounds must fix, so aim to find them."),
}


def parse_catalog(text):
    """'key=value  # type' lines (the player's -rts-tuning-catalog) as {key: number}; types in .types."""
    cat = Catalog()
    for line in text.splitlines():
        body, _, comment = line.partition("#")
        if "=" not in body:
            continue
        k, v = body.split("=", 1)
        k, v = k.strip(), v.strip()
        t = comment.strip() or ("float" if "." in v else "int")
        cat[k] = float(v)
        cat.types[k] = t
    return cat


class Catalog(dict):
    def __init__(self):
        super().__init__()
        self.types = {}


def apply_accepted(catalog_text, accepted_text):
    """The catalogue with accepted changes applied in file order (as the player applies them), so proposals are
    judged against the numbers really in force. slot keys are left out: they never reach the shared game."""
    cat = parse_catalog(catalog_text)
    for raw in (accepted_text or "").splitlines():
        line = raw.split("#", 1)[0].strip()
        if "=" not in line:
            continue
        k, v = line.split("=", 1)
        scale = k.endswith("*")
        k, v = k.rstrip("*").strip(), float(v)
        keys = [k.replace("ai.all.", f"ai.{d}.", 1) for d in DIFFS] if k.startswith("ai.all.") else [k]
        for key in keys:
            if key in cat:
                cat[key] = cat[key] * v if scale else v
                if cat.types[key] in ("int", "bool"):
                    cat[key] = float(round(cat[key]))
    return "\n".join(f"{k}={fmt(cat[k]) if cat.types[k] != 'float' else repr(round(cat[k], 6))}  # {cat.types[k]}" for k in cat) + "\n"


def brain_bypassed(cat):
    """{key: switch} for the AI keys a round must not offer while that difficulty's brain switch is on: the fields the
    switch bypasses, and the switch itself (a round tuning the brain keeps it on)."""
    out = {}
    for d in DIFFS:
        for switch, fields in BRAIN_BYPASSES.items():
            if cat.get(f"ai.{d}.{switch}") == 1:
                out[f"ai.{d}.{switch}"] = switch
                for f in fields:
                    if f == "moveOutRatio" and cat.get(f"ai.{d}.boredMoveOut") == 1:
                        continue   # the bored move-out reads it again
                    if f"ai.{d}.{f}" in cat:
                        out[f"ai.{d}.{f}"] = switch
    return out


def phase_keys(catalog_text, phase):
    """The catalogue lines the model sees in this phase (catalog_text: the numbers in force)."""
    lines = [l for l in catalog_text.splitlines() if "=" in l]
    if phase == "balance":
        # objective.* lines are skirmish rules (the Seam Surge), not faction numbers: never offered to a balance round
        return [l for l in lines if not l.startswith(("ai.", "objective."))]
    if phase == "ai":
        dead = brain_bypassed(parse_catalog(catalog_text))
        return [l for l in lines if l.startswith("ai.") and l.split("=", 1)[0].strip() not in dead]
    return [l.replace("ai.normal.", "slot0.", 1) for l in lines if l.startswith("ai.normal.")]


def prompt(phase, report_md, catalog_text, history, count, accepted=""):
    parts = [PHASES[phase], "",
             f"Propose {count} changes. Each has an id, a rationale and 1 to {MAX_CHANGES} changes (key and new value).", "",
             "## Latest round report", report_md.strip(), ""]
    if accepted.strip():
        parts += ["## Changes already accepted (in force for every test)", accepted.strip(), ""]
    if history:
        parts += ["## Earlier proposals and what happened (don't repeat failures)"]
        parts += [json.dumps(h, sort_keys=True) for h in history]
        parts += [""]
    parts += ["## Catalogue: every key you may change, with its current value and type", *phase_keys(catalog_text, phase)]
    return "\n".join(parts)


def extract_json(text):
    """The first JSON object in a reply (models sometimes wrap it in prose or a code fence)."""
    try:
        return json.loads(text)
    except (json.JSONDecodeError, TypeError):
        pass
    m = re.search(r"\{.*\}", text or "", re.S)
    if not m:
        raise ValueError("no JSON object in the model's reply")
    return json.loads(m.group(0))


def _check_change(key, value, cat, phase):
    """None if fine, else the reason it is refused."""
    if not math.isfinite(value):
        return f"{key}: not a finite number"
    if value < 0:
        return f"{key}: out of range (negative)"
    if phase == "exploit":
        if not key.startswith("slot0."):
            return f"{key}: wrong phase (exploit builds use slot0.<field>)"
        base = "ai.normal." + key[6:]
        if base not in cat:
            return f"{key}: unknown key"
        t = cat.types.get(base)
        if t == "bool" and value not in (0, 1):
            return f"{key}: a switch takes 0 or 1"
    else:
        is_ai = key.startswith("ai.")
        if (phase == "balance") == is_ai:
            return f"{key}: wrong phase for a {phase} round"
        if key.startswith("objective."):
            return f"{key}: wrong phase (objective.* are skirmish rules, not balance numbers)"
        if key not in cat:
            return f"{key}: unknown key"
        if is_ai and key in (dead := brain_bypassed(cat)):
            return f"{key}: not read while {dead[key]} is on"
        t, cur = cat.types.get(key), cat[key]
        if t == "bool" or (t == "int" and cur in (0, 1) and value in (0, 1)):
            if value not in (0, 1):
                return f"{key}: a switch takes 0 or 1"
            return None
        if cur == 0:
            if t != "int" or abs(value) > 2:
                return f"{key}: out of range (from 0)"
        elif abs(value - cur) > max(BALANCE_RANGE * abs(cur), 2 if t == "int" else 0):
            return f"{key}: out of range ({cur:g} -> {value:g}, at most {BALANCE_RANGE:.0%})"
    if t in ("int", "bool") and value != int(value):
        return f"{key}: needs a whole number"
    return None


def validate(raw, cat, phase, max_changes=MAX_CHANGES):
    """(accepted proposals, [(id, reason)]). Refuses unknown keys, out-of-range values, wrong-phase keys,
    duplicates (same id or same changes) and empty or oversized proposals."""
    ok, rejected, seen_ids, seen_changes = [], [], set(), set()
    for p in (raw or {}).get("proposals", []):
        pid = str(p.get("id", "")).strip() or f"p{len(ok) + len(rejected) + 1}"
        changes = p.get("changes") or []
        if not changes:
            rejected.append((pid, "no changes")); continue
        if len(changes) > max_changes:
            rejected.append((pid, f"too many changes ({len(changes)} > {max_changes})")); continue
        reason = None
        for c in changes:
            try:
                reason = _check_change(str(c["key"]), float(c["value"]), cat, phase)
            except (KeyError, TypeError, ValueError):
                reason = "malformed change"
            if reason:
                break
        if not reason and phase == "ai" and len({c["key"].split(".")[1] for c in changes}) > 1:
            reason = "mixes difficulties"
        sig = tuple(sorted((c["key"], float(c["value"])) for c in changes)) if not reason else None
        if not reason and (pid in seen_ids or sig in seen_changes):
            reason = "duplicate"
        if reason:
            rejected.append((pid, reason)); continue
        seen_ids.add(pid); seen_changes.add(sig)
        ok.append({"id": pid, "rationale": str(p.get("rationale", "")), "changes": [{"key": c["key"], "value": float(c["value"])} for c in changes]})
    return ok, rejected


def difficulty_of(p):
    """The difficulty an AI-phase proposal tunes ("normal" for anything else)."""
    for c in p["changes"]:
        parts = c["key"].split(".")
        if parts[0] == "ai" and parts[1] in DIFFS:
            return parts[1]
    return "normal"


def fmt(v):
    return str(int(v)) if float(v) == int(v) else format(v, "g")


def to_tuning(p, slot=None, prefix="slot"):
    """A proposal as -rts-tuning lines. slot: put AI changes on that seat only (head-to-head screening), as
    "seat" lines (the shared position: AI tweaks) or "slot" lines (applied last: exploit builds)."""
    lines = []
    for c in p["changes"]:
        k = c["key"]
        if slot is not None and k.startswith(("ai.", "slot0.")):
            k = f"{prefix}{slot}." + (k.split(".", 2)[2] if k.startswith("ai.") else k.split(".", 1)[1])
        lines.append(f"{k} = {fmt(c['value'])}")
    return "\n".join(lines)
