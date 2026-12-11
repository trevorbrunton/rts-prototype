"""Tests for tools/tune. Run from the repo root:  python3 -m unittest discover -s tools -p 'test_*.py'"""
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", ".."))

from tune import metrics, stats, proposals, plan, llm, results, loop, league  # noqa: E402


def read(path):
    with open(path) as f:
        return f.read()


def line(seed, winner, d0, f0, d1, f1, var=None, reason="destroyed"):
    s = (f"RTS aitest result: seed={seed} winner={winner} reason={reason} time=500.0 exceptions=0 "
         f"| p0 difficulty={d0} faction={f0} supply=10 mix=none | p1 difficulty={d1} faction={f1} supply=10 mix=none")
    if var:
        s += " | var " + var
    return s


def match(seed, winner, d0, f0, d1, f1, var=None):
    return results.parse(line(seed, winner, d0, f0, d1, f1, var))


class ResultsTest(unittest.TestCase):
    def test_parses_a_result_line_with_and_without_variations(self):
        m = match(1001, "p1", "normal", "compact", "hard", "drift", "swap=1 noise=0.20/0.70")
        self.assertEqual((m.seed, m.winner, m.d0, m.f0, m.d1, m.f1), (1001, "p1", "normal", "compact", "hard", "drift"))
        self.assertEqual(m.var["swap"], "1")
        self.assertEqual(m.key, ("normal", "hard", "compact", "drift", 1001))
        self.assertEqual(match(1, "draw", "easy", "seamkin", "easy", "drift").var, {})

    def test_old_faction_ids_are_mapped(self):
        self.assertEqual(match(1, "p0", "easy", "directorate", "easy", "thornwild").f1, "drift")

    def test_reads_result_lines_from_logs(self):
        with tempfile.TemporaryDirectory() as d:
            with open(os.path.join(d, "a.log"), "w") as f:
                f.write("noise\n" + line(5, "p0", "easy", "compact", "easy", "drift") + "\nmore\n")
            ms = results.read_dir(d)
        self.assertEqual(len(ms), 1)


class MetricsTest(unittest.TestCase):
    def behaving(self, seed, idle0=0, idle1=0, scouted0="120", scouted1="no", d="normal", close=None, comeback=None):
        m = match(seed, "p0", d, "compact", d, "drift")
        m.sides["p0"].update(idleArmy=str(idle0), scouted=scouted0)
        m.sides["p1"].update(idleArmy=str(idle1), scouted=scouted1)
        if close is not None:
            m.fun = {"close": str(close), "comeback": str(comeback)}
        return m

    def test_behaviour_metrics_for_t3(self):
        ms = [self.behaving(1, idle0=300, close=1, comeback=0),   # time is 500 s: 300 s idle is over half
              self.behaving(2, idle1=100, scouted1="200", close=0, comeback=1),
              self.behaving(3, d="hard", idle0=400, idle1=400)]   # no fun data
        b = metrics.behaviour(ms)
        self.assertAlmostEqual(b["idle"], 3 / 6)
        self.assertAlmostEqual(b["scout_normal"], 3 / 4, msg="only Normal sides count")
        self.assertAlmostEqual(b["close"], 0.5)
        self.assertAlmostEqual(b["comeback"], 0.5)
        self.assertIsNone(metrics.behaviour([self.behaving(4)])["close"], "no fun data: unknown")

    def test_behaviour_kept_allows_small_noise_only(self):
        base = {"idle": 0.20, "scout_normal": 0.80, "close": 0.40, "comeback": 0.20}
        self.assertTrue(metrics.behaviour_kept({"idle": 0.22, "scout_normal": 0.79, "close": 0.39, "comeback": 0.25}, base))
        self.assertFalse(metrics.behaviour_kept({"idle": 0.30, "scout_normal": 0.80, "close": 0.40, "comeback": 0.20}, base))
        self.assertFalse(metrics.behaviour_kept({"idle": 0.20, "scout_normal": 0.70, "close": 0.40, "comeback": 0.20}, base))
        self.assertFalse(metrics.behaviour_kept({"idle": 0.20, "scout_normal": 0.80, "close": 0.30, "comeback": 0.20}, base))
        self.assertTrue(metrics.behaviour_kept({"idle": 0.2, "scout_normal": 0.8, "close": None, "comeback": None}, base))

    def test_behaviour_gate_scales_with_sample_size(self):
        # 360 matches a run: a 4-point drop in close games is within noise, a 12-point one is not
        base = {"idle": 0.2, "scout_normal": 0.85, "close": 0.30, "comeback": 0.12, "n": {"idle": 720, "scout_normal": 240, "close": 360, "comeback": 360}}
        noisy = dict(base, close=0.26)
        worse = dict(base, close=0.18)
        self.assertTrue(metrics.behaviour_kept(noisy, base))
        self.assertFalse(metrics.behaviour_kept(worse, base))
        self.assertEqual(loop.behaviour_worse(dict(noisy, scout_normal=0.70), base), "Normal scouts less")
        self.assertEqual(loop.render_behaviour({"idle": None, "scout_normal": None, "close": None, "comeback": None, "n": {}}), [])

    def test_t3_idle_target_counts_normal_and_hard_sides_only(self):
        ms = [self.behaving(1, d="easy", idle0=400, idle1=400),   # Easy's scripted wait (12 Dec): not judged
              self.behaving(2, idle0=300),                          # one of two Normal sides idle
              self.behaving(3, d="hard")]
        b = metrics.behaviour(ms)
        self.assertAlmostEqual(b["idle"], 3 / 6)
        self.assertAlmostEqual(b["idle_nh"], 1 / 4)
        self.assertEqual(b["n"]["idle_nh"], 4)
        b0 = {"close": None, "comeback": None}
        self.assertFalse(metrics.t3_check(b, b0)["idle"], "25% of Normal and Hard sides")
        self.assertTrue(metrics.t3_check({**b, "idle_nh": 0.1}, b0)["idle"], "Easy idling doesn't count")
        self.assertTrue(metrics.t3_check({"idle": 0.1}, b0)["idle"], "older summaries without idle_nh still judge")
        easy_only = metrics.behaviour([self.behaving(5, d="easy", idle0=400)])
        self.assertIsNone(metrics.t3_check(easy_only, b0)["idle"], "no Normal or Hard sides: not judged on Easy")
        rows = "\n".join(loop.render_behaviour(b))
        self.assertIn("Normal and Hard sides", rows)

    def test_t3_unknown_is_not_failed(self):
        c = metrics.t3_check({"idle": 0.1, "scout_normal": 0.95, "close": None, "comeback": None}, {"close": None, "comeback": None})
        self.assertIsNone(c["close"]); self.assertIsNone(c["done"])

    def test_bad_idle_token_does_not_crash(self):
        m = self.behaving(9)
        m.sides["p0"]["idleArmy"] = "-"
        self.assertIsNotNone(metrics.behaviour([m])["idle"])

    def test_t3_stop_rule(self):
        b0 = {"idle": 0.19, "scout_normal": 0.85, "close": 0.30, "comeback": 0.12}
        self.assertTrue(metrics.t3_check({"idle": 0.14, "scout_normal": 0.91, "close": 0.33, "comeback": 0.15}, b0)["done"])
        c = metrics.t3_check({"idle": 0.16, "scout_normal": 0.91, "close": 0.33, "comeback": 0.15}, b0)
        self.assertFalse(c["idle"]); self.assertFalse(c["done"])
        self.assertFalse(metrics.t3_check({"idle": 0.1, "scout_normal": 0.95, "close": 0.30, "comeback": 0.15}, b0)["close"], "must go up")

    def test_faction_rates_on_mirror_difficulties_only(self):
        ms = [match(1, "p0", "normal", "drift", "normal", "compact"),
              match(2, "p1", "normal", "compact", "normal", "drift"),
              match(3, "p0", "normal", "compact", "normal", "drift"),
              match(4, "draw", "normal", "compact", "normal", "drift"),
              match(5, "p0", "hard", "compact", "normal", "drift")]   # cross difficulty: ignored
        r = metrics.faction_rates(ms)
        self.assertAlmostEqual(r["drift"], (1 + 1 + 0 + 0.5) / 4)
        self.assertAlmostEqual(r["compact"], (0 + 0 + 1 + 0.5) / 4)

    def test_faction_mirrors_count_for_nobody(self):
        r = metrics.faction_rates([match(1, "p0", "normal", "drift", "normal", "drift")])
        self.assertEqual(r, {})

    def test_difficulty_order(self):
        ms = [match(i, "p0", "hard", "compact", "easy", "drift") for i in range(8)]
        ms += [match(10 + i, "p1", "hard", "compact", "normal", "drift") for i in range(3)]
        ms += [match(20 + i, "p0", "hard", "compact", "normal", "drift") for i in range(7)]
        o = metrics.difficulty_order(ms)
        self.assertEqual(o["hard>easy"], 1.0)
        self.assertAlmostEqual(o["hard>normal"], 0.7)
        self.assertNotIn("normal>easy", o)
        self.assertTrue(metrics.order_holds(o))
        self.assertFalse(metrics.order_holds({"hard>normal": 0.55}))

    def test_slot_rate_and_balance_loss(self):
        ms = [match(1, "p0", "normal", "drift", "normal", "compact"), match(2, "p1", "normal", "drift", "normal", "compact")]
        self.assertEqual(metrics.slot_rate(ms, "p0"), 0.5)
        self.assertAlmostEqual(metrics.balance_loss({"drift": 0.8, "compact": 0.2}), 0.09 + 0.09)

    def test_stop_criteria(self):
        good = metrics.Summary(faction={"drift": 0.54, "compact": 0.47, "seamkin": 0.49},
                               order={"hard>normal": 0.8, "normal>easy": 0.9, "hard>easy": 1.0}, exploits={"rush": 0.6})
        self.assertTrue(metrics.stop_check(good)["done"])
        bad = metrics.Summary(faction={"drift": 0.56}, order={"hard>normal": 0.8}, exploits={})
        c = metrics.stop_check(bad)
        self.assertFalse(c["balance"]); self.assertFalse(c["done"])
        self.assertIsNone(c["exploits"], "no exploit runs yet: unknown, not passed")
        worse = metrics.Summary(faction={"drift": 0.5}, order={"hard>normal": 0.8}, exploits={"cheese": 0.75})
        self.assertFalse(metrics.stop_check(worse)["exploits"])


class StatsTest(unittest.TestCase):
    def test_paired_comparison_on_matching_keys(self):
        base = [match(i, "p1", "normal", "drift", "normal", "compact") for i in range(20)]
        new = [match(i, "p0", "normal", "drift", "normal", "compact") for i in range(20)]
        new.append(match(99, "p0", "normal", "drift", "normal", "compact"))   # unpaired: dropped
        c = stats.paired(base, new, lambda m: metrics.outcome_for_faction(m, "drift"))
        self.assertEqual(c.n, 20)
        self.assertAlmostEqual(c.delta, 1.0)
        self.assertLess(c.p_value, 0.001)

    def test_no_change_is_not_significant(self):
        base = [match(i, "p0" if i % 2 else "p1", "normal", "drift", "normal", "compact") for i in range(20)]
        c = stats.paired(base, base, lambda m: metrics.outcome_for_faction(m, "drift"))
        self.assertEqual(c.delta, 0.0)
        self.assertEqual(c.p_value, 1.0)

    def test_sign_test_and_wilson(self):
        self.assertAlmostEqual(stats.sign_test(10, 0), 2 * 0.5 ** 10)
        self.assertEqual(stats.sign_test(0, 0), 1.0)
        lo, hi = stats.wilson(50, 100)
        self.assertLess(lo, 0.5); self.assertGreater(hi, 0.5)


CATALOG = """drift.deckhand.hp=32
drift.deckhand.ore=50
drift.salvageShare=0.15
compact.picket.damage=6
ai.normal.attackPowerRatio=1.25
ai.normal.harass=0  # bool
ai.normal.maxBarracks=3
"""


class ProposalsTest(unittest.TestCase):
    def setUp(self):
        self.cat = proposals.parse_catalog(CATALOG)

    def test_catalog(self):
        self.assertEqual(self.cat["drift.deckhand.hp"], 32.0)
        self.assertEqual(len(self.cat), 7)
        self.assertEqual(self.cat.types["ai.normal.harass"], "bool")

    def test_exploit_switches_take_only_0_or_1(self):
        raw = {"proposals": [{"id": "x", "rationale": "", "changes": [{"key": "slot0.harass", "value": 2}]}]}
        ok, rejected = proposals.validate(raw, self.cat, "exploit")
        self.assertEqual(ok, [])
        self.assertIn("0 or 1", rejected[0][1])

    def test_valid_balance_proposal_becomes_tuning_text(self):
        raw = {"proposals": [{"id": "deck-hp", "rationale": "Drift too strong", "changes": [{"key": "drift.deckhand.hp", "value": 30}]}]}
        ok, rejected = proposals.validate(raw, self.cat, "balance")
        self.assertEqual(rejected, [])
        self.assertEqual(proposals.to_tuning(ok[0]), "drift.deckhand.hp = 30")

    def test_rejects_unknown_keys_big_jumps_wrong_phase_and_dupes(self):
        raw = {"proposals": [
            {"id": "a", "rationale": "", "changes": [{"key": "drift.nonsense", "value": 1}]},
            {"id": "b", "rationale": "", "changes": [{"key": "drift.deckhand.hp", "value": 100}]},
            {"id": "c", "rationale": "", "changes": [{"key": "ai.normal.attackPowerRatio", "value": 1.2}]},
            {"id": "d", "rationale": "", "changes": [{"key": "drift.deckhand.hp", "value": 30}]},
            {"id": "e", "rationale": "", "changes": [{"key": "drift.deckhand.hp", "value": 30}]},
            {"id": "f", "rationale": "", "changes": [{"key": "drift.deckhand.ore", "value": 52.5}]},
            {"id": "g", "rationale": "", "changes": []},
        ]}
        ok, rejected = proposals.validate(raw, self.cat, "balance")
        self.assertEqual([p["id"] for p in ok], ["d"])
        reasons = " ".join(r for _, r in rejected)
        for word in ("unknown", "range", "phase", "duplicate", "whole", "no changes"):
            self.assertIn(word, reasons)

    def test_objective_rules_are_never_offered_or_accepted_in_a_round(self):
        # the Seam Surge is a skirmish rule: a balance round must not turn it on or tune it
        text = CATALOG + "objective.seamSurge=0  # bool\nobjective.gapOre=250.0  # float\n"
        cat = proposals.parse_catalog(text)
        for phase in ("balance", "ai", "exploit"):
            self.assertFalse(any(l.startswith(("objective.", "slot0.objective")) for l in proposals.phase_keys(text, phase)), phase)
        raw = {"proposals": [{"id": "on", "rationale": "", "changes": [{"key": "objective.seamSurge", "value": 1}]},
                             {"id": "gap", "rationale": "", "changes": [{"key": "objective.gapOre", "value": 200}]}]}
        for phase in ("balance", "ai", "exploit"):
            self.assertEqual(proposals.validate(raw, cat, phase)[0], [], phase)

    def test_rejects_negative_and_non_finite_values(self):
        raw = {"proposals": [{"id": "neg", "rationale": "", "changes": [{"key": "ai.normal.maxBarracks", "value": -1}]},
                             {"id": "nan", "rationale": "", "changes": [{"key": "drift.deckhand.hp", "value": float("nan")}]},
                             {"id": "inf", "rationale": "", "changes": [{"key": "slot0.attackPowerRatio", "value": float("inf")}]}]}
        self.assertEqual(proposals.validate(raw, self.cat, "ai")[0], [])
        self.assertEqual(proposals.validate(raw, self.cat, "balance")[0], [])
        self.assertEqual(proposals.validate(raw, self.cat, "exploit")[0], [])

    def test_catalogue_reflects_accepted_changes(self):
        cat = proposals.parse_catalog(CATALOG.replace("ai.normal.attackPowerRatio=1.25", "ai.normal.attackPowerRatio=1.25\nai.hard.attackPowerRatio=1.3"))
        text = proposals.apply_accepted(CATALOG + "ai.hard.attackPowerRatio=1.3\n", "# round 1\ndrift.deckhand.hp = 30\nai.all.attackPowerRatio *= 2\nslot0.harass = 1")
        cat = proposals.parse_catalog(text)
        self.assertEqual(cat["drift.deckhand.hp"], 30)
        self.assertAlmostEqual(cat["ai.normal.attackPowerRatio"], 2.5)
        self.assertAlmostEqual(cat["ai.hard.attackPowerRatio"], 2.6)
        self.assertEqual(cat.types["drift.deckhand.hp"], "int")
        self.assertIn("drift.deckhand.hp=30", text)

    def test_ai_phase_takes_profile_keys_and_screens_them_on_one_slot(self):
        raw = {"proposals": [{"id": "x", "rationale": "", "changes": [{"key": "ai.normal.attackPowerRatio", "value": 1.1}, {"key": "ai.normal.harass", "value": 1}]}]}
        ok, rejected = proposals.validate(raw, self.cat, "ai")
        self.assertEqual(rejected, [])
        self.assertEqual(proposals.to_tuning(ok[0], slot=0), "slot0.attackPowerRatio = 1.1\nslot0.harass = 1")
        self.assertEqual(proposals.to_tuning(ok[0], slot=0, prefix="seat"), "seat0.attackPowerRatio = 1.1\nseat0.harass = 1")
        self.assertEqual(proposals.to_tuning(ok[0]), "ai.normal.attackPowerRatio = 1.1\nai.normal.harass = 1")

    BRAIN = ("ai.normal.strategyLayer=1  # bool\nai.normal.fightPredictor=1  # bool\nai.normal.predictCommit=0.6  # float\n"
             "ai.normal.pushWindow=20.0  # float\nai.normal.moveOutRatio=0.7  # float\nai.normal.retreatRatio=0.7  # float\n"
             "ai.normal.stanceAttack=1.0  # float\nai.hard.strategyLayer=0  # bool\nai.hard.fightPredictor=0  # bool\n"
             "ai.hard.pushWindow=25.0  # float\nai.hard.retreatRatio=0.8  # float\n")

    def test_ai_phase_hides_and_refuses_knobs_the_brain_bypasses(self):
        cat = proposals.parse_catalog(self.BRAIN)
        self.assertEqual(proposals.brain_bypassed(cat), {
            "ai.normal.pushWindow": "strategyLayer", "ai.normal.moveOutRatio": "strategyLayer",
            "ai.normal.retreatRatio": "fightPredictor",
            "ai.normal.strategyLayer": "strategyLayer", "ai.normal.fightPredictor": "fightPredictor"})
        keys = [l.split("=")[0] for l in proposals.phase_keys(self.BRAIN, "ai")]
        self.assertEqual(keys, ["ai.normal.predictCommit", "ai.normal.stanceAttack", "ai.hard.strategyLayer", "ai.hard.fightPredictor",
                                "ai.hard.pushWindow", "ai.hard.retreatRatio"])
        raw = {"proposals": [{"id": "push", "rationale": "", "changes": [{"key": "ai.normal.pushWindow", "value": 25}]},
                             {"id": "ret", "rationale": "", "changes": [{"key": "ai.normal.retreatRatio", "value": 0.6}]},
                             {"id": "off", "rationale": "", "changes": [{"key": "ai.normal.strategyLayer", "value": 0}]},
                             {"id": "tilt", "rationale": "", "changes": [{"key": "ai.normal.stanceAttack", "value": 1.2}]},
                             {"id": "hard", "rationale": "", "changes": [{"key": "ai.hard.pushWindow", "value": 30}]}]}
        ok, rejected = proposals.validate(raw, cat, "ai")
        self.assertEqual([p["id"] for p in ok], ["tilt", "hard"])
        self.assertEqual(dict(rejected)["push"], "ai.normal.pushWindow: not read while strategyLayer is on")
        self.assertEqual(dict(rejected)["ret"], "ai.normal.retreatRatio: not read while fightPredictor is on")
        # the other phases are unchanged
        self.assertEqual(proposals.brain_bypassed(self.cat), {})
        self.assertEqual(len(proposals.phase_keys(self.BRAIN, "exploit")), 7)

    def test_bored_move_out_brings_the_move_out_ratio_back(self):
        cat = proposals.parse_catalog(self.BRAIN + "ai.normal.boredMoveOut=1  # bool\n")
        dead = proposals.brain_bypassed(cat)
        self.assertNotIn("ai.normal.moveOutRatio", dead, "boredMoveOut reads moveOutRatio")
        self.assertIn("ai.normal.pushWindow", dead)
        self.assertNotIn("ai.normal.boredMoveOut", dead)

    def test_brain_bypass_follows_the_base_in_force(self):
        text = proposals.apply_accepted(CATALOG + "ai.normal.strategyLayer=0  # bool\nai.normal.pushWindow=20.0  # float\n",
                                        "ai.all.strategyLayer = 1")
        self.assertIn("ai.normal.pushWindow", proposals.brain_bypassed(proposals.parse_catalog(text)))
        self.assertFalse(any(l.startswith("ai.normal.pushWindow") for l in proposals.phase_keys(text, "ai")))

    def test_exploit_phase_allows_wild_values_but_only_on_the_exploit_slot(self):
        raw = {"proposals": [{"id": "rush", "rationale": "", "changes": [{"key": "slot0.attackPowerRatio", "value": 0.3}, {"key": "slot0.maxBarracks", "value": 6}]},
                             {"id": "bad", "rationale": "", "changes": [{"key": "drift.deckhand.hp", "value": 30}]}]}
        ok, rejected = proposals.validate(raw, self.cat, "exploit")
        self.assertEqual([p["id"] for p in ok], ["rush"])
        self.assertEqual(len(rejected), 1)

    def test_prompt_mentions_phase_catalog_and_history(self):
        p = proposals.prompt("balance", "## Report\nDrift 76%", CATALOG, history=[{"id": "old", "verdict": "rejected"}], count=20, accepted="drift.salvageShare = 0.12")
        self.assertIn("Drift 76%", p); self.assertIn("drift.deckhand.hp=32", p); self.assertIn("old", p)
        self.assertIn("20", p); self.assertIn("drift.salvageShare = 0.12", p)
        self.assertNotIn("ai.normal.attackPowerRatio=1.25", p, "balance rounds only see balance knobs")

    def test_extract_json_from_prose(self):
        self.assertEqual(proposals.extract_json('Sure!\n```json\n{"proposals": []}\n```'), {"proposals": []})


class PlanTest(unittest.TestCase):
    def test_full_plan_is_360_with_even_side_swaps(self):
        jobs = plan.full(20)
        self.assertEqual(sum(j.count for j in jobs), 360)
        # every (faction pair, difficulty pair) has both seat orders equally often
        for fpair in ((0, 1), (0, 2), (1, 2)):
            js = [j for j in jobs if {j.f0, j.f1} == set(fpair) and j.d0 == "normal" and j.d1 == "normal"]
            self.assertEqual(sum(j.count for j in js), 20)

    def test_screen_plan_size(self):
        self.assertEqual(sum(j.count for j in plan.screen("balance", 40)), 42)   # rounded up to whole even blocks
        self.assertTrue(all(j.d0 == j.d1 == "normal" for j in plan.screen("balance", 40)))
        ex = plan.screen("exploit", 40)
        self.assertTrue(all(j.d0 == "normal" and j.d1 == "normal" for j in ex))

    def test_confirm_seeds_differ_from_screen_seeds(self):
        a = {j.seed for j in plan.screen("ai", 40)}
        b = {j.seed for j in plan.screen("ai", 120, confirm=True)}
        self.assertFalse(a & b)

    def test_args(self):
        j = plan.Job("normal", "hard", 0, 2, 1000, 5)
        a = j.args("/x/tuning.txt", "eval")
        self.assertIn("-rts-ai-p1", a); self.assertEqual(a[a.index("-rts-ai-p1") + 1], "hard")
        self.assertEqual(a[a.index("-rts-perturb") + 1], "eval")
        self.assertEqual(a[a.index("-rts-tuning") + 1], "/x/tuning.txt")
        self.assertNotIn("-rts-tuning", j.args(None, "off"))


class FakeProvider(llm.Provider):
    name = "fake"

    def __init__(self, reply, cost=0.5):
        self.reply, self.cost, self.calls = reply, cost, 0

    def _call(self, system, user, schema):
        self.calls += 1
        return json.dumps(self.reply), self.cost


class LlmTest(unittest.TestCase):
    def test_budget_stops_calls(self):
        b = llm.Budget(1.0)
        p = FakeProvider({"proposals": []}, cost=0.6)
        p.ask("s", "u", {}, b)
        p.ask("s", "u", {}, b)
        self.assertAlmostEqual(b.spent, 1.2)
        with self.assertRaises(llm.BudgetExceeded):
            p.ask("s", "u", {}, b)
        self.assertEqual(p.calls, 2)

    def test_cost_is_recorded_even_when_the_call_fails(self):
        class Failing(llm.Provider):
            def _call(self, system, user, schema):
                raise llm.CallFailed("declined", cost=0.4)
        b = llm.Budget(5.0)
        with self.assertRaises(llm.CallFailed):
            Failing().ask("s", "u", {}, b)
        self.assertAlmostEqual(b.spent, 0.4)

    def test_anthropic_output_is_capped_by_the_budget_left(self):
        # Opus 5.5: $20 per million output tokens; with $0.50 left and a small prompt, about 25,000 tokens at most
        n = llm.AnthropicProvider.affordable_max_tokens("claude-opus-5-5", 0.5, input_chars=3500)
        self.assertLess(n, 25000); self.assertGreater(n, 20000)
        self.assertEqual(llm.AnthropicProvider.affordable_max_tokens("claude-opus-5-5", 100.0, 3500), 64000)
        self.assertEqual(llm.AnthropicProvider.affordable_max_tokens("claude-opus-5-5", 0.001, 3500), 0)

    def test_anthropic_cost(self):
        self.assertAlmostEqual(llm.anthropic_cost("claude-opus-5-5", 1_000_000, 100_000), 4.0 + 2.0)

    def test_claude_cli_command_is_restricted_and_structured(self):
        cmd = llm.ClaudeCLIProvider(model="opus").command({"type": "object"})
        self.assertIn("-p", cmd); self.assertIn("--restricted", cmd); self.assertIn("--json-schema", cmd)
        self.assertEqual(cmd[cmd.index("--output-format") + 1], "json")

    def test_claude_cli_reply(self):
        text, cost = llm.ClaudeCLIProvider.read_reply(json.dumps({"result": "x", "structured_output": {"proposals": []}, "total_cost_usd": 0.3}))
        self.assertEqual(json.loads(text), {"proposals": []}); self.assertEqual(cost, 0.3)

    def test_replay(self):
        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as f:
            json.dump({"proposals": [{"id": "a"}]}, f)
        text, cost = llm.ReplayProvider(f.name)._call("s", "u", {})
        self.assertEqual(json.loads(text)["proposals"][0]["id"], "a"); self.assertEqual(cost, 0.0)
        os.unlink(f.name)


class LoopTest(unittest.TestCase):
    """A whole round with a fake game: tweak 'good' makes the Drift lose more, 'noop' changes nothing."""

    def fake_runner(self, jobs, tuning_text, perturb):
        out = []
        good = tuning_text is not None and "drift.deckhand.hp = 30" in tuning_text
        for j in jobs:
            for i in range(j.count):
                seed = j.seed + i
                f0, f1 = (j.f1, j.f0) if (j.seed - 1000 + i) % 2 else (j.f0, j.f1)
                names = ["compact", "drift", "seamkin"]
                drift_side = "p0" if names[f0] == "drift" else "p1" if names[f1] == "drift" else None
                if drift_side:
                    # baseline: drift wins 3 of 4; with 'good' only 1 of 2
                    drift_wins = (seed % 4 != 0) if not good else (seed % 2 == 0)
                    winner = drift_side if drift_wins else ("p1" if drift_side == "p0" else "p0")
                else:
                    winner = "p0" if seed % 2 else "p1"
                if j.d0 != j.d1:
                    rank = {"easy": 0, "normal": 1, "hard": 2}
                    winner = "p0" if rank[j.d0] > rank[j.d1] else "p1"
                out.append(match(seed, winner, j.d0, names[f0], j.d1, names[f1], "swap=0"))
        self.runs += 1
        return out

    def test_round_screens_confirms_and_accepts_the_real_improvement(self):
        self.runs = 0
        reply = {"proposals": [
            {"id": "good", "rationale": "nerf deckhand", "changes": [{"key": "drift.deckhand.hp", "value": 30}]},
            {"id": "noop", "rationale": "nothing", "changes": [{"key": "compact.picket.damage", "value": 6}]},
            {"id": "junk", "rationale": "", "changes": [{"key": "drift.nope", "value": 1}]},
        ]}
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=1, phase="balance", proposals=3, screen_matches=40, confirm=2, confirm_matches=20,
                                   out_dir=d, perturb="eval", budget=6.0)
            res = loop.run_round(cfg, FakeProvider(reply), self.fake_runner, CATALOG, accepted_text="")
            self.assertEqual([p["id"] for p in res["accepted"]], ["good"])
            self.assertIn("junk", json.dumps(res["rejected"]))
            md = read(os.path.join(d, "round-1.md"))
            self.assertIn("good", md); self.assertIn("Stop criteria", md)
            self.assertIn("drift.deckhand.hp = 30", read(os.path.join(d, "accepted.tuning")))
            json.loads(read(os.path.join(d, "round-1.json")))
        # baseline full + baseline screen + 2 screens + 1 confirm: 'noop' gained nothing, so it isn't confirmed,
        # and with one tweak accepted there is no combined check
        self.assertEqual(self.runs, 1 + 1 + 2 + 1)

    def test_a_proposal_the_game_refuses_is_rejected_and_the_round_goes_on(self):
        self.runs = 0
        reply = {"proposals": [
            {"id": "boom", "rationale": "", "changes": [{"key": "compact.picket.damage", "value": 7}]},
            {"id": "good", "rationale": "", "changes": [{"key": "drift.deckhand.hp", "value": 30}]},
        ]}

        def runner(jobs, tuning_text, perturb):
            if tuning_text and "picket" in tuning_text:
                raise RuntimeError("tuning key refused")
            return self.fake_runner(jobs, tuning_text, perturb)
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=1, phase="balance", proposals=2, screen_matches=40, confirm=2, confirm_matches=20, out_dir=d)
            res = loop.run_round(cfg, FakeProvider(reply), runner, CATALOG, accepted_text="", log=lambda *_: None)
        self.assertEqual([p["id"] for p in res["accepted"]], ["good"])
        self.assertIn("boom", json.dumps(res["failed"]))

    def h2h_runner(self, slot0_wins=0.8, key="slot0.", order_normal_easy=1.0, exceptions_for=None):
        """A fake game for head-to-head rounds: slot 0 wins slot0_wins of its matches when its tuning contains key."""
        self.tunings = []

        def run(jobs, tuning_text, perturb):
            self.runs += 1
            self.tunings.append(tuning_text)
            out = []
            # only a slot-0 line favours slot 0; the same change for everyone leaves the fake game as it was
            tweaked = bool(tuning_text) and any(l.startswith(("slot0.", "seat0.")) and key in l for l in tuning_text.splitlines())
            names = ["compact", "drift", "seamkin"]
            for j in jobs:
                for i in range(j.count):
                    seed = j.seed + i
                    f0, f1 = (j.f1, j.f0) if (j.seed - 1000 + i) % 2 else (j.f0, j.f1)
                    if j.d0 != j.d1:
                        rank = {"easy": 0, "normal": 1, "hard": 2}
                        hi = "p0" if rank[j.d0] > rank[j.d1] else "p1"
                        upset = {j.d0, j.d1} == {"normal", "easy"} and (seed % 100) / 100 >= order_normal_easy
                        winner = ("p1" if hi == "p0" else "p0") if upset else hi
                    else:
                        winner = "p0" if (tweaked and (seed % 10) < slot0_wins * 10) or (not tweaked and seed % 2) else "p1"
                    m = match(seed, winner, j.d0, names[f0], j.d1, names[f1])
                    if exceptions_for and tuning_text and exceptions_for in tuning_text:
                        m.exceptions = 1
                    out.append(m)
            return out
        return run

    def test_a_failed_model_call_still_writes_the_baseline_report(self):
        self.runs = 0

        class Broken(llm.Provider):
            name = "broken"

            def _call(self, system, user, schema):
                raise llm.CallFailed("budget hit", cost=0.7)
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=2, phase="balance", proposals=3, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d)
            res = loop.run_round(cfg, Broken(), self.fake_runner, CATALOG, log=lambda *_: None)
            self.assertIn("budget hit", res["error"])
            self.assertAlmostEqual(res["llm_cost"], 0.7)
            self.assertIn("budget hit", read(os.path.join(d, "round-2.md")))
            self.assertIn("compact", read(os.path.join(d, "round-2.md")))

    def test_exploit_round_records_real_exploits_and_tells_the_next_prompt(self):
        self.runs = 0
        reply = {"proposals": [{"id": "rush", "rationale": "", "changes": [{"key": "slot0.firstAttackTime", "value": 90}]}]}
        cat = CATALOG + "ai.normal.firstAttackTime=260.0  # float\n"
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=5, phase="exploit", proposals=1, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d)
            res = loop.run_round(cfg, FakeProvider(reply), self.h2h_runner(0.8, "slot0.firstAttackTime"), cat, log=lambda *_: None)
            self.assertEqual(res["accepted"], [])
            ex = loop.load_exploits(d)
            self.assertEqual(list(ex), ["r5-rush"])
            self.assertGreater(ex["r5-rush"]["rate"], 0.7)
            self.assertFalse(res["stop"]["exploits"])
            h = loop.history_from(d)
            self.assertIn("exploit", h[0]["verdict"])
            self.assertNotIn("not significant", h[0]["verdict"])

    def test_known_exploits_are_measured_again_each_round(self):
        self.runs = 0
        with tempfile.TemporaryDirectory() as d:
            loop.save_exploits(d, {"r5-rush": {"rate": 0.9, "round": 5, "changes": [{"key": "slot0.firstAttackTime", "value": 90}]}})
            reply = {"proposals": []}
            cfg = loop.RoundConfig(round=6, phase="balance", proposals=1, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d)
            # the exploit no longer works: slot0 tuning makes no difference in this fake game
            loop.run_round(cfg, FakeProvider(reply), self.h2h_runner(0.8, "no-such-key"), CATALOG, log=lambda *_: None)
            ex = loop.load_exploits(d)
            self.assertLess(ex["r5-rush"]["rate"], 0.7)
            self.assertEqual(ex["r5-rush"]["round"], 6)

    def test_a_base_is_in_force_for_every_match_but_never_written_as_accepted(self):
        self.runs = 0
        reply = {"proposals": [{"id": "sharper", "rationale": "", "changes": [{"key": "ai.normal.attackPowerRatio", "value": 1.1}]}]}
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=4, phase="ai", proposals=1, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d)
            res = loop.run_round(cfg, FakeProvider(reply), self.h2h_runner(0.8, "attackPowerRatio"), CATALOG,
                                 accepted_text="drift.salvageShare = 0.12", base_text="ai.all.harass = 1", log=lambda *_: None)
            self.assertEqual([p["id"] for p in res["accepted"]], ["sharper"])
            acc = read(os.path.join(d, "accepted.tuning"))
            self.assertIn("ai.normal.attackPowerRatio = 1.1", acc)
            self.assertIn("drift.salvageShare = 0.12", acc)
            self.assertNotIn("harass", acc)
            self.assertEqual(res["config"]["base"], "ai.all.harass = 1")
            self.assertIn("never accepted: ai.all.harass = 1.", read(os.path.join(d, "round-4.md")))
        self.assertTrue(self.tunings and all("ai.all.harass = 1" in (t or "") for t in self.tunings), "the base plays in every match")

    def test_ai_rounds_screen_on_80_matches_by_default(self):
        from tools.tune import __main__ as cli
        self.assertEqual(cli.default_screen_matches("ai"), 80)
        self.assertEqual(cli.default_screen_matches("balance"), 40)
        self.assertEqual(cli.default_screen_matches("exploit"), 40)

    def test_ai_round_accepts_a_better_ai_even_if_the_order_was_already_borderline(self):
        self.runs = 0
        reply = {"proposals": [{"id": "sharper", "rationale": "", "changes": [{"key": "ai.normal.attackPowerRatio", "value": 1.1}]}]}
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=3, phase="ai", proposals=1, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d)
            # Normal beats Easy only 55%: below the 60% stop line, but the tweak doesn't make it worse
            res = loop.run_round(cfg, FakeProvider(reply), self.h2h_runner(0.8, "attackPowerRatio", order_normal_easy=0.55), CATALOG, log=lambda *_: None)
            self.assertEqual([p["id"] for p in res["accepted"]], ["sharper"], res["confirms"])
            self.assertIn("ai.normal.attackPowerRatio = 1.1", read(os.path.join(d, "accepted.tuning")))
        self.assertTrue(any("seat0.attackPowerRatio" in (t or "") for t in self.tunings), "AI tweaks are screened in the shared position")

    def test_ai_tweak_that_makes_armies_idle_is_not_accepted_and_t3_is_reported(self):
        self.runs = 0
        reply = {"proposals": [{"id": "sharper", "rationale": "", "changes": [{"key": "ai.normal.attackPowerRatio", "value": 1.1}]}]}
        inner = self.h2h_runner(0.8, "attackPowerRatio")

        def runner(jobs, tuning_text, perturb):
            out = inner(jobs, tuning_text, perturb)
            lazy = bool(tuning_text) and "ai.normal.attackPowerRatio" in tuning_text   # applied to everyone: armies idle
            for m in out:
                for x in ("p0", "p1"):
                    m.sides[x]["idleArmy"] = "400" if lazy else "10"
                    m.sides[x]["scouted"] = "100"
            return out
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=3, phase="ai", proposals=1, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d,
                                   b0={"idle": 0.19, "scout_normal": 0.85, "close": 0.3, "comeback": 0.12})
            res = loop.run_round(cfg, FakeProvider(reply), runner, CATALOG, log=lambda *_: None)
            self.assertEqual(res["accepted"], [])
            self.assertIn("idle", " ".join(res["confirms"]["sharper"]["why"]))
            md = read(os.path.join(d, "round-3.md"))
            self.assertIn("Idle armies", md)
            self.assertIn("T3 stop rule", md)

    def test_a_tweak_that_throws_exceptions_is_not_accepted(self):
        self.runs = 0
        reply = {"proposals": [{"id": "sharper", "rationale": "", "changes": [{"key": "ai.normal.attackPowerRatio", "value": 1.1}]}]}
        with tempfile.TemporaryDirectory() as d:
            cfg = loop.RoundConfig(round=3, phase="ai", proposals=1, screen_matches=40, confirm=1, confirm_matches=20, out_dir=d)
            res = loop.run_round(cfg, FakeProvider(reply), self.h2h_runner(0.8, "attackPowerRatio", exceptions_for="attackPowerRatio"), CATALOG, log=lambda *_: None)
            self.assertEqual(res["accepted"], [])
            self.assertIn("exceptions", json.dumps(res))

    def test_dry_run_estimates_without_running(self):
        cfg = loop.RoundConfig(round=1, phase="balance", proposals=20, screen_matches=40, confirm=3, confirm_matches=20, out_dir="/tmp", perturb="eval", budget=6.0)
        est = loop.estimate(cfg, seconds_per_match=4.8, parallel=8)
        self.assertEqual(est["matches"], 360 + 42 + 20 * 42 + 3 * 360 + 360)
        ai = loop.estimate(loop.RoundConfig(round=3, phase="ai", proposals=20, screen_matches=40, confirm=3, confirm_matches=20))
        self.assertEqual(ai["matches"], 360 + 3 * 42 + 20 * 42 + 3 * 120 + 3 * 120 + 3 * 360 + 360)
        self.assertGreater(est["hours"], 1.0)


RIVAL_CATALOG = """rival.rhee.holdBar=0.45  # float
rival.rhee.greed=0.8  # float
rival.rhee.edge.from=0.8  # float
rival.rhee.edge.to=1.3  # float
rival.rhee.edge.steep=8.0  # float
rival.dane.holdBar=0.55  # float
"""


def fun_line(seed, close=0, comeback=0, lc=0):
    return f"RTS aitest fun: seed={seed} leadChanges={lc} close={close} comeback={comeback} lead75=0.1"


class FakeLeagueRunner:
    """Scores versions by their numbers: a lower holdBar wins more and makes closer matches (made up, for the tests)."""

    def __init__(self):
        self.calls = []

    def __call__(self, gs):
        self.calls.append(gs)
        out = {}
        for g in gs:
            hold = 0.45
            for l in g.tuning.splitlines():
                if l.startswith("rival0.holdBar"):
                    hold = float(l.split("=")[1])
            for i in range(g.job.count):
                seed = g.job.seed + i
                win = "p0" if (seed % 10) / 10 > hold else "p1"
                ls = [line(seed, win, "normal", "drift", "normal", "compact"), fun_line(seed, close=int(hold < 0.4), lc=1)]
                out.setdefault(g.tag, []).extend((g.opponent, m) for m in results.read_lines(ls))
        return out


class LeagueTest(unittest.TestCase):
    def test_fun_lines_are_attached_to_their_match(self):
        ms = results.read_lines([line(5, "p0", "normal", "drift", "normal", "compact"), fun_line(5, close=1, lc=2),
                                 line(6, "p1", "normal", "drift", "normal", "compact")])
        self.assertEqual(ms[0].fun["close"], "1")
        self.assertEqual(ms[1].fun, {})
        self.assertAlmostEqual(league.fun_value(ms[0]), 0.4 + 0.3 * 2 / 3)
        self.assertIsNone(league.fun_value(ms[1]))

    def test_catalog_space_and_curves(self):
        d = league.parse_rival_catalog(RIVAL_CATALOG, "rhee")
        self.assertEqual(d, {"holdBar": 0.45, "greed": 0.8, "edge.from": 0.8, "edge.to": 1.3, "edge.steep": 8.0})
        with self.assertRaises(ValueError):
            league.parse_rival_catalog(RIVAL_CATALOG, "unsung")
        ps = {p.key: p for p in league.space(d, span=0.25)}
        self.assertAlmostEqual(ps["holdBar"].lo, 0.45 - 0.225)
        self.assertAlmostEqual(ps["greed"].hi, 1.0, msg="clipped to the limit")
        params = league.space(d)
        self.assertEqual(league.decode(params, league.encode(params, d)), {k: round(v, 4) for k, v in d.items()})
        # a curve's "to" never falls below its "from"
        x = league.encode(params, d)
        x[[p.key for p in params].index("edge.from")] = 1.0
        x[[p.key for p in params].index("edge.to")] = 0.0
        v = league.decode(params, x)
        self.assertGreaterEqual(v["edge.to"], v["edge.from"] + league.CURVE_GAP - 1e-6)
        self.assertEqual([p.key for p in league.space(d, only=["holdBar"])], ["holdBar"])
        # one curve end searched alone stays on its side of the other end
        only_from = league.space(d, only=["edge.from"])[0]
        self.assertLessEqual(only_from.hi, 1.3 - league.CURVE_GAP + 1e-9)
        self.assertLessEqual(league.decode([only_from], [1.0])["edge.from"], 1.3 - league.CURVE_GAP + 1e-9)
        only_to = league.space(d, only=["edge.to"])[0]
        self.assertGreaterEqual(only_to.lo, 0.8 + league.CURVE_GAP - 1e-9)
        with self.assertRaises(ValueError):
            league.space(d, only=["nonsense"])
        self.assertIn("rival1.holdBar = 0.45", league.lines(d, 1))

    def test_league_and_exploits_move_to_slot_one(self):
        # exploits.json as the tuning loop writes it: the proposal's changes as key/value pairs
        ex = {"rush": {"rate": 0.8, "round": 5, "changes": [{"key": "slot0.firstAttackTime", "value": 90}, {"key": "slot0.harass", "value": 1}]},
              "weak": {"rate": 0.1, "round": 5, "changes": []}}
        ops = league.league("rhee", {"holdBar": 0.4}, [{"holdBar": 0.5}], ex)
        names = [o.name for o in ops]
        self.assertEqual(names, ["classic", "champion", "past-1", "rival:unsung", "rival:dane", "exploit:rush"])
        self.assertEqual(ops[1].rival1, "rhee")
        self.assertIn("rival1.holdBar = 0.4", ops[1].tuning)
        self.assertEqual(ops[-1].tuning, "slot1.firstAttackTime = 90\nslot1.harass = 1")
        g = league.games("c0", "rhee", {"holdBar": 0.3}, ops[1:2], 2000)[0]
        self.assertIn("rival0.holdBar = 0.3", g.tuning)
        self.assertIn("rival1.holdBar = 0.4", g.tuning)
        a = g.args("/t", "eval")
        self.assertEqual(a[a.index("-rts-rival0") + 1], "rhee")
        self.assertEqual(a[a.index("-rts-rival1") + 1], "rhee")

    def test_score_rewards_fun_and_keeps_win_rates_in_band(self):
        def played(kind, wins, n=10, close=1):
            op = league.Opponent(kind, kind)
            return [(op, results.read_lines([line(i, "p0" if i < wins else "p1", "normal", "drift", "normal", "compact"),
                                             fun_line(i, close=close)])[0]) for i in range(n)]
        good = league.score(played("classic", 5) + played("past", 5))
        self.assertAlmostEqual(good["fitness"], 0.4)
        wall = league.score(played("classic", 10) + played("past", 5))
        self.assertAlmostEqual(wall["fitness"], 0.4 - league.PENALTY * 0.35, msg="beating the classic AI every time is not fun")
        dull = league.score(played("classic", 5, close=0))
        self.assertLess(dull["fitness"], good["fitness"])
        broken = played("classic", 5)
        broken[0][1].exceptions = 1
        self.assertEqual(league.score(broken)["fitness"], -1.0)
        self.assertEqual(league.score(played("classic", 5), planned=12)["fitness"], -1.0, "games that never finished")
        self.assertAlmostEqual(league.score(played("classic", 5), planned=10)["fitness"], 0.4)
        # a match that crashed before its result line still disqualifies the version
        crashed = played("classic", 5)[:9] + [(league.Opponent("classic", "classic"), league.Unfinished(9))]
        self.assertFalse(league.score(crashed, planned=10)["ok"])
        self.assertTrue(league.EXCEPTION_LINE.search("x\nNullReferenceException: Object reference not set\n  at RTS.AI"))
        self.assertIsNone(league.EXCEPTION_LINE.search("RTS aitest result: seed=1 exceptions=0"))
        # a disqualified version never beats a champion, even one whose fitness is below -1
        low = league.score(played("classic", 0, close=0) + played("past", 0, close=0))
        self.assertTrue(low["ok"])
        self.assertLess(low["fitness"], -1.0)
        self.assertFalse(league.beats(league.score(broken), low))
        self.assertTrue(league.beats(good, league.score(broken)))
        self.assertFalse(league.beats(good, good))

    def test_search_promotes_a_better_version_and_resumes(self):
        with tempfile.TemporaryDirectory() as d:
            cfg = league.SearchConfig(rival="rhee", out_dir=d, population=4, generations=2, sigma=0.4, only=["holdBar"], others=False)
            runner = FakeLeagueRunner()
            st = league.run(cfg, runner, RIVAL_CATALOG, {}, log=lambda *a: None)
            self.assertEqual(st["gen"], 2)
            self.assertTrue(os.path.exists(os.path.join(d, "champion.tuning")))
            self.assertIn("League search: rhee", read(os.path.join(d, "report.md")))
            self.assertEqual(len(read(os.path.join(d, "generations.jsonl")).splitlines()), 2)
            # every game of a generation shares the champion's seeds, and each candidate plays every opponent
            first = runner.calls[0]
            self.assertEqual({g.job.seed for g in first if g.tag == "champ"}, {g.job.seed for g in first if g.tag == "c0"})
            # resumes where it stopped
            cfg.generations = 3
            st = league.run(cfg, runner, RIVAL_CATALOG, {}, log=lambda *a: None)
            self.assertEqual(st["gen"], 3)
            for h in st["history"]:
                self.assertIn("best", h)
            if any(h["promoted"] for h in st["history"]):
                self.assertNotEqual(st["champion"]["holdBar"], 0.45)
                self.assertTrue(st["hall"])
            # a state for another rival, or for other numbers, is refused, not mixed up
            other = league.SearchConfig(rival="dane", out_dir=d, population=4, generations=4, only=["holdBar"], others=False)
            with self.assertRaises(RuntimeError):
                league.run(other, runner, RIVAL_CATALOG, {}, log=lambda *a: None)
            cfg.only = ["greed"]
            with self.assertRaises(RuntimeError):
                league.run(cfg, runner, RIVAL_CATALOG, {}, log=lambda *a: None)

    def test_disqualified_candidates_do_not_move_the_mean(self):
        class Crashing(FakeLeagueRunner):
            def __call__(self, gs):
                out = super().__call__(gs)
                for tag, ms in out.items():
                    if tag.startswith("c"):
                        for _, m in ms:
                            m.exceptions = 1
                return out
        with tempfile.TemporaryDirectory() as d:
            cfg = league.SearchConfig(rival="rhee", out_dir=d, population=4, generations=1, sigma=0.4, only=["holdBar"], others=False)
            params = league.space(league.parse_rival_catalog(RIVAL_CATALOG, "rhee"), only=["holdBar"])
            st = league.new_state(cfg, params)
            before = list(st["mean"])
            rec = league.generation(cfg, st, params, Crashing(), {}, log=lambda *a: None)
            self.assertEqual(st["mean"], before)
            self.assertFalse(rec["promoted"])

    def test_estimate(self):
        cfg = league.SearchConfig(rival="rhee", out_dir="", population=6, per_pairing=2, hours=8)
        est = league.estimate(cfg, 4)
        self.assertEqual(est["per_generation"], 7 * 4 * 3 * 2)
        self.assertGreater(est["generations"], 0)


if __name__ == "__main__":
    unittest.main()
