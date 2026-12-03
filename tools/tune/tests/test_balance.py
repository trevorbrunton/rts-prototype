"""Tests for the balance search (tools/tune/balance.py). Run from the repo root:
python3 -m unittest discover -s tools -p 'test_*.py'"""
import json
import os
import random
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", ".."))

from tune import balance, results  # noqa: E402

CATALOG = """compact.picket.ore=45  # int
seamkin.purl.ore=70  # int
seamkin.thrum.hp=50  # int
seamkin.fieldDamageBonus=0.2  # float
seamkin.purl.ability.enabled=1  # bool
ai.normal.holdBar=0.45  # float
"""
NAMES = balance.FACTIONS


def result_line(seed, winner, d, f0, f1):
    return (f"RTS aitest result: seed={seed} winner={winner} reason=destroyed time=500.0 exceptions=0 "
            f"| p0 difficulty={d} faction={f0} supply=10 mix=none | p1 difficulty={d} faction={f1} supply=10 mix=none")


class FakeRunner:
    """Seamkin wins more the cheaper its Purl is: an even matchup at 80 ore, 65% at the shipped 70 (made up)."""

    def __init__(self, even_at=80, slope=0.015):
        self.even_at, self.slope, self.calls = even_at, slope, []

    def chance(self, tuning):
        ore = 70.0
        for l in tuning.splitlines():
            if l.startswith("seamkin.purl.ore"):
                ore = float(l.split("=")[1])
        return min(0.95, max(0.05, 0.5 + (self.even_at - ore) * self.slope))

    def __call__(self, jobs, tuning, perturb):
        self.calls.append((jobs, tuning, perturb))
        p = self.chance(tuning)
        lines = []
        for j in jobs:
            for i in range(j.count):
                seed = j.seed + i
                f0, f1 = (j.f0, j.f1) if i % 2 == 0 else (j.f1, j.f0)
                a, b = NAMES[f0], NAMES[f1]
                rng = random.Random(f"{seed}-{a}-{b}-{j.d0}")
                if "seamkin" in (a, b):
                    sk_wins = rng.random() < p
                    winner = ("p0" if a == "seamkin" else "p1") if sk_wins else ("p1" if a == "seamkin" else "p0")
                else:
                    winner = "p0" if rng.random() < 0.5 else "p1"
                lines.append(result_line(seed, winner, j.d0, a, b))
        return results.read_lines(lines)


class TargetTest(unittest.TestCase):
    def test_default_target_is_every_pair_at_every_mirror_difficulty(self):
        cells = balance.default_target()
        self.assertEqual(len(cells), 9)
        self.assertIn("compact-seamkin@easy", [c.key for c in cells])
        self.assertTrue(all(c.target == 0.5 and c.tol == 0.1 for c in cells))

    def test_parse_target_checks_its_cells(self):
        cells = balance.parse_target({"tolerance": 0.05, "cells": [
            {"pair": "drift-seamkin", "difficulty": "hard", "target": 0.6},
            {"pair": "compact-drift", "tol": 0.2}]})
        self.assertEqual([(c.key, c.target, c.tol) for c in cells],
                         [("drift-seamkin@hard", 0.6, 0.05), ("compact-drift@normal", 0.5, 0.2)])
        for bad in ({"cells": []}, {"cells": [{"pair": "compact-compact"}]}, {"cells": [{"pair": "compact-zerg"}]},
                    {"cells": [{"pair": "compact-drift", "difficulty": "brutal"}]},
                    {"cells": [{"pair": "compact-drift", "target": 1.0}]},
                    {"cells": [{"pair": "compact-drift"}, {"pair": "drift-compact"}]}):
            with self.assertRaises(ValueError, msg=bad):
                balance.parse_target(bad)

    def test_shipped_target_file_parses(self):
        path = os.path.join(os.path.dirname(__file__), "..", "..", "..", "docs", "selfplay", "tuning", "target.json")
        with open(path) as f:
            self.assertEqual(len(balance.parse_target(json.load(f))), 9)

    def test_rates_loss_and_inside(self):
        cells = [balance.Cell("compact", "seamkin", "easy", 0.5, 0.1)]
        ms = results.read_lines([result_line(1, "p0", "easy", "seamkin", "compact"),     # Seamkin wins from slot 0
                                 result_line(2, "p0", "easy", "compact", "seamkin"),     # Compact wins
                                 result_line(3, "p1", "easy", "compact", "seamkin"),
                                 result_line(4, "draw", "easy", "compact", "seamkin"),
                                 result_line(5, "p0", "normal", "compact", "seamkin")])  # another difficulty
        rates = balance.cell_rates(ms, cells)
        self.assertEqual(rates["compact-seamkin@easy"], ((0 + 1 + 0 + 0.5) / 4, 4))
        # 12.5 points off with a 10 point band; the plain part is within sampling noise for 4 matches, so it counts 0
        self.assertAlmostEqual(balance.loss(rates, cells), 0.025 ** 2)
        self.assertAlmostEqual(balance.loss({"compact-seamkin@easy": (0.25, 40)}, cells),
                               0.15 ** 2 + 0.25 * (0.25 ** 2 - 0.25 * 0.75 / 39))
        self.assertEqual(balance.inside(rates, cells), {"compact-seamkin@easy": False})
        self.assertEqual(balance.loss({}, cells), 1.0)   # no matches is the worst case


class DialTest(unittest.TestCase):
    def test_parse_dials(self):
        ds = balance.parse_dials("seamkin.purl.ore:60:90, seamkin.fieldDamageBonus:0.1:0.3", CATALOG)
        self.assertEqual([(d.key, d.step, d.default) for d in ds], [("seamkin.purl.ore", 1.0, 70.0),
                                                                     ("seamkin.fieldDamageBonus", 0.01, 0.2)])
        self.assertEqual(ds[0].snap(73.6), 74.0)
        self.assertEqual(ds[0].snap(200), 90.0)
        self.assertEqual(ds[0].from_unit(ds[0].to_unit(81)), 81.0)

    def test_starting_value_is_the_one_in_force(self):
        d = balance.parse_dials("seamkin.purl.ore:60:90", CATALOG, "seamkin.purl.ore = 75\n")[0]
        self.assertEqual(d.default, 75.0)

    def test_parse_dials_refuses_bad_input(self):
        for spec in ("nope.key:1:2", "ai.normal.holdBar:0.1:0.9", "seamkin.purl.ore:80:90", "seamkin.purl.ore:60.5:90",
                     "seamkin.purl.ore:90:60", "seamkin.purl.ore:60", "seamkin.purl.ability.enabled:0:1",
                     "seamkin.purl.ore:60:90,seamkin.purl.ore:60:80", ""):
            with self.assertRaises(ValueError, msg=spec):
                balance.parse_dials(spec, CATALOG)

    def test_tuning_text_puts_dials_after_the_base(self):
        ds = balance.parse_dials("seamkin.purl.ore:60:90", CATALOG)
        self.assertEqual(balance.tuning_text("compact.picket.ore = 45", ds, {"seamkin.purl.ore": 80.0}),
                         "compact.picket.ore = 45\nseamkin.purl.ore = 80\n")


class ModelTest(unittest.TestCase):
    def test_gp_fits_and_predicts(self):
        xs = [[i / 10] for i in range(11)]
        ys = [(x[0] - 0.6) ** 2 for x in xs]
        gp = balance.GP(xs, ys, [1e-4] * len(xs))
        mu, sd = gp.predict([0.6])
        self.assertLess(abs(mu), 0.02)
        self.assertLess(sd, 0.05)
        self.assertGreater(gp.predict([3.0])[1], sd)   # far from the data the model is unsure

    def test_cell_models_find_the_even_setting(self):
        dials = balance.parse_dials("seamkin.purl.ore:60:100", CATALOG)
        cells = balance.default_target()
        st = balance.new_state(None, dials, cells, "")
        runner = FakeRunner()
        for k, ore in enumerate((60, 70, 90, 100)):
            balance.evaluate(st, dials, cells, runner, {"seamkin.purl.ore": float(ore)}, 20, "start", "eval")
        m = balance.model(st, cells)
        losses = {ore: m.expected_loss([dials[0].to_unit(ore)]) for ore in range(60, 101, 5)}
        self.assertLessEqual(abs(min(losses, key=losses.get) - 80), 5)
        self.assertGreater(m.ei([dials[0].to_unit(80)], 1.0), m.ei([dials[0].to_unit(80)], 0.0))
        self.assertEqual(m.ei([dials[0].to_unit(80)], -1.0), 0.0)

    def test_matches_scale_with_promise(self):
        cfg = balance.SearchConfig(out_dir="", min_matches=6, max_matches=20)
        self.assertEqual(balance.matches_for(0.0, 1.0, cfg), 6)
        self.assertEqual(balance.matches_for(1.0, 1.0, cfg), 20)
        self.assertEqual(balance.matches_for(0.5, 1.0, cfg) % 2, 0)


class SearchTest(unittest.TestCase):
    def search(self, d, runner, iterations=10, **kw):
        dials = balance.parse_dials("seamkin.purl.ore:60:100", CATALOG)
        cfg = balance.SearchConfig(out_dir=d, iterations=iterations, min_matches=6, max_matches=12, check_matches=20, **kw)
        return balance.run(cfg, runner, dials, balance.default_target(), "compact.picket.ore = 45", log=lambda *_: None)

    def test_search_moves_toward_balance_and_checks_on_fresh_seeds(self):
        with tempfile.TemporaryDirectory() as d:
            runner = FakeRunner()
            st = self.search(d, runner)
            self.assertEqual(len(st["evals"]), 3 + 10)
            shipped = st["evals"][0]
            best = balance.best_setting(st, balance.default_target())
            self.assertEqual(shipped["tag"], "shipped")
            self.assertLess(st["check"]["loss"], st["check"]["shipped"]["loss"])
            self.assertLessEqual(abs(best["values"]["seamkin.purl.ore"] - 80), 8)
            self.assertIsNotNone(st["check"])
            self.assertEqual(st["check"]["values"], best["values"])
            self.assertEqual(st["check"]["matches"], 9 * 20)
            self.assertEqual(st["check"]["shipped"]["values"], {"seamkin.purl.ore": 70.0})
            self.assertTrue(st["check"]["passed"], st["check"])
            # every setting keeps the base tuning and plays its own seeds; the check plays seeds no setting saw
            seeds = [{j.seed for j in jobs} for jobs, tuning, _ in runner.calls]
            self.assertTrue(all(t.startswith("compact.picket.ore = 45\n") for _, t, _ in runner.calls))
            self.assertEqual(seeds[-1], seeds[-2])               # best and shipped share the check's seeds
            for a in range(len(seeds) - 1):
                for b in range(a + 1, len(seeds) - 1):
                    self.assertFalse(seeds[a] & seeds[b])
            with open(os.path.join(d, "best.tuning")) as f:
                self.assertIn("seamkin.purl.ore = ", f.read())
            with open(os.path.join(d, "report.md")) as f:
                report = f.read()
            self.assertIn("## Check on fresh seeds", report)
            self.assertIn("compact-seamkin@easy", report)

    def test_resumes_from_state_and_refuses_other_dials(self):
        with tempfile.TemporaryDirectory() as d:
            first = self.search(d, FakeRunner(), iterations=2)["check"]["values"]
            runner = FakeRunner()
            st = self.search(d, runner, iterations=4)
            self.assertEqual(len(st["evals"]), 3 + 4)
            # two new settings, and a new check (best and shipped) only if the best setting changed
            self.assertEqual(len(runner.calls), 2 + (0 if st["check"]["values"] == first else 2))
            target = balance.default_target()
            for dial_spec, cells, base, perturb in (("seamkin.thrum.hp:40:60", target, "compact.picket.ore = 45", "eval"),
                                                    ("seamkin.purl.ore:70:90", target, "compact.picket.ore = 45", "eval"),
                                                    ("seamkin.purl.ore:60:100", balance.default_target(0.05), "compact.picket.ore = 45", "eval"),
                                                    ("seamkin.purl.ore:60:100", target, "", "eval"),
                                                    ("seamkin.purl.ore:60:100", target, "compact.picket.ore = 45", "off")):
                with self.assertRaises(RuntimeError, msg=(dial_spec, base, perturb)):
                    balance.run(balance.SearchConfig(out_dir=d, perturb=perturb), FakeRunner(),
                                balance.parse_dials(dial_spec, CATALOG), cells, base, log=lambda *_: None)

    def test_a_setting_with_exceptions_is_never_best(self):
        class Throwing(FakeRunner):
            def __call__(self, jobs, tuning, perturb):
                ms = super().__call__(jobs, tuning, perturb)
                if "seamkin.purl.ore = 80" in tuning:
                    for m in ms:
                        m.exceptions = 1
                return ms
        with tempfile.TemporaryDirectory() as d:
            st = self.search(d, Throwing(), iterations=6)
            for e in st["evals"]:
                if e["values"]["seamkin.purl.ore"] == 80:
                    self.assertEqual(e["loss"], 1.0)
            self.assertNotEqual(balance.best_setting(st, balance.default_target())["values"]["seamkin.purl.ore"], 80)

    def test_shipped_value_is_played_as_is_and_shortfalls_are_reported(self):
        class Short(FakeRunner):
            shortfalls = []

            def __call__(self, jobs, tuning, perturb):
                self.shortfalls.append(f"run {len(self.calls)}: 4 of 5")
                return super().__call__(jobs, tuning, perturb)
        with tempfile.TemporaryDirectory() as d:
            dials = balance.parse_dials("seamkin.fieldDamageBonus:0.05:0.5", CATALOG)    # step 0.0225: 0.2 is off the grid
            st = balance.run(balance.SearchConfig(out_dir=d, iterations=1), Short(), dials, balance.default_target(),
                             log=lambda *_: None)
            self.assertEqual(st["evals"][0]["values"], {"seamkin.fieldDamageBonus": 0.2})
            self.assertEqual(st["check"]["shipped"]["values"], {"seamkin.fieldDamageBonus": 0.2})
            self.assertEqual(len(st["shortfalls"]), 3 + 1 + 2)
            with open(os.path.join(d, "report.md")) as f:
                self.assertIn("Matches that did not finish", f.read())

    def test_a_short_check_cannot_pass_and_time_runs_out_in_the_starting_design(self):
        class ShortCheck(FakeRunner):
            def __call__(self, jobs, tuning, perturb):
                ms = super().__call__(jobs, tuning, perturb)
                return ms[::2] if jobs[0].seed >= balance.CHECK_SEED else ms     # the check loses half its matches
        with tempfile.TemporaryDirectory() as d:
            st = self.search(d, ShortCheck(), iterations=2)
            self.assertFalse(st["check"]["complete"])
            self.assertFalse(st["check"]["passed"])
        with tempfile.TemporaryDirectory() as d:
            ticks = iter(range(0, 100000, 3600))       # each clock read is an hour later
            dials = balance.parse_dials("seamkin.purl.ore:60:100", CATALOG)
            st = balance.run(balance.SearchConfig(out_dir=d, hours=1.5), FakeRunner(), dials, balance.default_target(),
                             log=lambda *_: None, clock=lambda: next(ticks))
            self.assertEqual(len(st["evals"]), 1)
            self.assertIsNone(st["check"])

    def test_estimate(self):
        cfg = balance.SearchConfig(out_dir="", iterations=10, min_matches=6, max_matches=20, check_matches=40)
        est = balance.estimate(cfg, [None], balance.default_target())
        self.assertEqual(est["matches"], 9 * (3 * 6 + 10 * 20 + 2 * 40))

    def test_check_tolerates_sampling_noise_but_not_a_clear_miss(self):
        cells = [balance.Cell("compact", "seamkin", "easy", 0.5, 0.1)]
        key = cells[0].key
        self.assertTrue(balance.consistent({key: (0.65, 20)}, cells)[key])     # 13 of 20: could be 60%
        self.assertFalse(balance.consistent({key: (0.85, 40)}, cells)[key])    # 34 of 40: clearly above 60%
        self.assertFalse(balance.consistent({}, cells)[key])
        lo, hi = balance.wilson(0.5, 40)
        self.assertAlmostEqual(lo + hi, 1.0)
        self.assertTrue(0.36 < lo < 0.38)


if __name__ == "__main__":
    unittest.main()
