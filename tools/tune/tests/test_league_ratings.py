"""Tests for the league's opponent pruning and Bradley-Terry ratings (build plan item B). Run from the repo root:
python3 -m unittest discover -s tools -p 'test_*.py'"""
import os
import random
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", ".."))

from tune import league, results  # noqa: E402
from tune.tests.test_tune import FakeLeagueRunner, RIVAL_CATALOG, fun_line, line, read  # noqa: E402


def played(op, outcomes, start=0):
    """[(op, match)] with p0's results given as a string of w/l/d."""
    out = []
    for i, o in enumerate(outcomes):
        win = {"w": "p0", "l": "p1", "d": "draw"}[o]
        out.append((op, results.read_lines([line(start + i, win, "normal", "drift", "normal", "compact")])[0]))
    return out


class RatingsTest(unittest.TestCase):
    def test_version_ids_are_stable(self):
        self.assertEqual(league.version_id({"a": 0.45, "b": 1}), league.version_id({"b": 1.0, "a": 0.450001}))
        self.assertNotEqual(league.version_id({"a": 0.45}), league.version_id({"a": 0.46}))
        op = league.Opponent("champion", "past", "rhee", "", {"a": 0.45})
        self.assertEqual(op.rid, league.version_id({"a": 0.45}))
        self.assertEqual(league.Opponent("rival:dane", "rival", "dane").rid, "rival:dane")

    def test_bradley_terry_recovers_a_known_edge(self):
        # A beats the classic AI 3 times in 4: about 1500 + 400 log10(3) = 1691 (a little less for the prior)
        st = {}
        league.record_games(st, "vA", played(league.Opponent("classic", "classic"), "wwwl" * 20))
        r = league.ratings(st["pairs"], random.Random(1))
        c, lo, hi, n = r["vA"]
        self.assertEqual(r["classic"][0], 1500.0)
        self.assertTrue(1660 < c < 1695, c)
        self.assertTrue(lo < c < hi)
        self.assertGreater(lo, 1500)
        self.assertEqual(n, 80)
        # fewer matches, wider interval
        few = {}
        league.record_games(few, "vA", played(league.Opponent("classic", "classic"), "wwwl" * 2))
        r2 = league.ratings(few["pairs"], random.Random(1))
        self.assertGreater(r2["vA"][2] - r2["vA"][1], hi - lo)

    def test_winning_everything_still_gives_a_finite_rating_and_ratings_chain(self):
        st = {}
        league.record_games(st, "vA", played(league.Opponent("classic", "classic"), "w" * 10))
        b = league.Opponent("champion", "past", "rhee", "", {"x": 1})
        league.record_games(st, "vC", played(league.Opponent("classic", "classic"), "wl" * 10))
        league.record_games(st, "vA", played(b, "ww"))            # a past version, rated under its own id
        r = league.fit_bt(st["pairs"])
        self.assertTrue(1500 < r["vA"] < 3000)
        self.assertAlmostEqual(r["vC"], 1500, delta=5)
        league.record_games(st, b.rid, [])                         # nothing to add is fine
        # a version never plays itself
        league.record_games(st, b.rid, played(b, "w"))
        self.assertNotIn(f"{b.rid}|{b.rid}", st["pairs"])

    def test_draws_stay_draws_in_the_bootstrap(self):
        st = {}
        league.record_games(st, "vA", played(league.Opponent("classic", "classic"), "d" * 30))
        self.assertEqual(st["pairs"]["classic|vA"], [15.0, 30, 30])
        c, lo, hi, _ = league.ratings(st["pairs"], random.Random(1))["vA"]
        self.assertEqual((c, lo, hi), (1500.0, 1500.0, 1500.0))      # all draws: no spread at all
        mixed = {}
        league.record_games(mixed, "vA", played(league.Opponent("classic", "classic"), "wl" * 15))
        self.assertGreater(league.ratings(mixed["pairs"], random.Random(1))["vA"][2], 1550)

    def test_settled_and_guard(self):
        r = {"a": (1700, 1650, 1750, 50), "b": (1500, 1450, 1560, 50), "c": (1690, 1600, 1720, 20)}
        self.assertTrue(league.settled(r, "a", "b"))
        self.assertFalse(league.settled(r, "a", "c"))
        self.assertFalse(league.settled(r, "a", "missing"))
        self.assertTrue(league.not_clearly_weaker(r, "c", "a"))     # 1720 reaches 1700
        self.assertFalse(league.not_clearly_weaker(r, "b", "a"))    # 1560 doesn't
        self.assertTrue(league.not_clearly_weaker(r, "new", "a"))   # no rating yet: no guard


class PruningTest(unittest.TestCase):
    def test_separation(self):
        op = league.Opponent("rival:dane", "rival", "dane")
        same = [played(op, "lll"), played(op, "lll"), played(op, "lll")]
        self.assertEqual(league.separation(same, "rival:dane"), 0.0)
        self.assertGreater(league.separation([played(op, "lll"), played(op, "www")], "rival:dane"), 0.2)
        # versions that differ only by luck: as much spread inside each version as between them
        self.assertLess(league.separation([played(op, "wlwlwl"), played(op, "wwwlll"), played(op, "lwlwlw")], "rival:dane"), 0)
        self.assertIsNone(league.separation([played(op, "lll")], "rival:dane"))
        self.assertIsNone(league.separation(same, "classic"))

    def test_bench_and_retry(self):
        ops = [league.Opponent("classic", "classic"), league.Opponent("rival:dane", "rival", "dane")]
        quiet = [played(ops[0], "ll") + played(ops[1], "ll"), played(ops[0], "ww") + played(ops[1], "ll")]
        st = {}
        for g in (1, 2):
            active, skipped = league.active_opponents(st, ops, g)
            self.assertEqual(skipped, [])
            league.update_bench(st, active, quiet, g)
        self.assertEqual(st["bench"]["rival:dane"], {"quiet": 2, "since": 2})
        self.assertNotIn("classic", st["bench"])                         # never benched, however quiet
        for g in (3, 4, 5, 6):
            self.assertEqual(league.active_opponents(st, ops, g)[1], ["rival:dane"])
        active, skipped = league.active_opponents(st, ops, 7)             # retried every 5 generations
        self.assertEqual(skipped, [])
        loud = [played(ops[1], "ll"), played(ops[1], "ww")]
        league.update_bench(st, active, loud, 7)
        self.assertEqual(st["bench"]["rival:dane"], {"quiet": 0, "since": None})

    def test_same_as_champion(self):
        op = league.Opponent("classic", "classic")
        champ = played(op, "wwll")
        self.assertEqual(league.same_as_champion(champ, [played(op, "wwll"), played(op, "llww")]), 0.5)
        self.assertIsNone(league.same_as_champion(champ, []))


class QuietDane(FakeLeagueRunner):
    """Like the fake league, but Dane beats every version the same way: an opponent that separates nobody."""

    def __call__(self, gs):
        out = super().__call__(gs)
        for tag, ms in out.items():
            for k, (op, m) in enumerate(ms):
                if op.name == "rival:dane":
                    m.winner, m.fun = "p1", {}
        return out


class SearchWithPruningTest(unittest.TestCase):
    def test_quiet_opponent_is_benched_and_ratings_reported(self):
        with tempfile.TemporaryDirectory() as d:
            cfg = league.SearchConfig(rival="rhee", out_dir=d, population=4, generations=4, sigma=0.4, only=["holdBar"])
            runner = QuietDane()
            st = league.run(cfg, runner, RIVAL_CATALOG, {}, log=lambda *a: None)
            names = [{g.opponent.name for g in call if g.tag == "c0"} for call in runner.calls if any(g.tag == "c0" for g in call)]
            self.assertIn("rival:dane", names[0])
            self.assertIn("rival:dane", names[1])
            self.assertNotIn("rival:dane", names[2])                       # benched after two quiet generations
            for call in runner.calls:                                      # but a confirm still plays it
                if any(g.tag == "chal" for g in call):
                    self.assertIn("rival:dane", {g.opponent.name for g in call if g.tag == "chal"})
            self.assertIn("classic", names[3])
            self.assertEqual(st["bench"]["rival:dane"]["since"], 2)
            self.assertEqual([h["benched"] for h in st["history"]], [0, 0, 1, 1])
            self.assertLess(min(h["matches"] for h in st["history"][2:]), st["history"][0]["matches"])   # fewer matches benched
            self.assertIn("classic", st["ratings"])
            self.assertIn(league.version_id(st["champion"]), st["ratings"])
            report = read(os.path.join(d, "report.md"))
            self.assertIn("## Ratings", report)
            self.assertIn("**champion**", report)
            self.assertIn("hand-made", report)
            self.assertIn("| gen | best | champion | step | opponents | same | matches | promoted |", report)

    def test_a_promotion_needs_the_ratings_guard(self):
        with tempfile.TemporaryDirectory() as d:
            cfg = league.SearchConfig(rival="rhee", out_dir=d, population=4, generations=3, sigma=0.4, only=["holdBar"], others=False)
            st = league.run(cfg, FakeLeagueRunner(), RIVAL_CATALOG, {}, log=lambda *a: None)
            with open(os.path.join(d, "generations.jsonl")) as f:
                recs = [__import__("json").loads(x) for x in f]
            self.assertTrue(any("confirm" in rec for rec in recs), "the fake league should reach a confirm")
            for rec in recs:
                if "confirm" in rec:
                    self.assertIn("guard", rec["confirm"])
                    self.assertIn("ratings", rec["confirm"])
                    if not rec["confirm"]["guard"]:
                        self.assertFalse(rec["promoted"])
            self.assertTrue(st["pairs"])


if __name__ == "__main__":
    unittest.main()
