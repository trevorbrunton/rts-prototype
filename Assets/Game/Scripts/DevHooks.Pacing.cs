#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>Opening milestones pay once; a broken enemy brings the claim-or-twist card; both answers work.</summary>
        IEnumerator PacingTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS pacing test: FAILED " + what); } }
            for (int round = 0; round < 2; round++)
            {
                gm.scenario = ScenarioId.Skirmish;
                gm.StartGame();
                yield return null;
                var w = World.I; var me = w.local; var f = me.faction;
                var hq = w.MainBase(me);
                // a barracks the player built: the milestone pays once
                var rax = w.SpawnBuilding(f.Building(f.barracks), me, w.grid.NearestFree(hq.cell + new Vector2Int(7, 0), 10), true);
                rax.paid = true;
                Time.timeScale = 4f;
                yield return new WaitForSecondsRealtime(0.6f);
                int paid = gm.pacing.paidCount;
                if (round == 0) Expect(paid >= 1, "the first barracks pays its milestone (" + paid + " paid)");
                yield return new WaitForSecondsRealtime(0.6f);
                if (round == 0) Expect(gm.pacing.paidCount == paid, "and only once");
                if (round == 0)
                {
                    // a save and load never pays a milestone again
                    UseTempSaves();
                    Expect(gm.SaveCurrentGame(out var msg), "save: " + msg);
                    gm.QuitToMenu();
                    Expect(gm.ContinueSavedGame(out msg), "load: " + msg);
                    Time.timeScale = 4f;
                    yield return new WaitForSecondsRealtime(0.6f);
                    Expect(gm.pacing.paidCount == 0, "a load pays nothing again (" + gm.pacing.paidCount + ")");
                    w = World.I; me = w.local; f = me.faction; hq = w.MainBase(me);
                }
                // break the enemy: no main base and no army, but one structure left so the match goes on
                Building keep = null;
                foreach (var b in w.buildings.ToArray()) if (b.owner == gm.enemy) { if (keep == null && !b.def.dropOff) keep = b; else b.Die(); }
                if (keep == null) { var e = gm.enemy.faction; keep = w.SpawnBuilding(e.Building(e.supply), gm.enemy, w.grid.NearestFree(new Vector2Int(w.width - 20, w.height - 20), 10), true); }
                foreach (var u in w.units.ToArray()) if (u.owner == gm.enemy) u.TakeDamage(100000f, null);
                var mine = f.Unit(f.Building(f.barracks).trains[0]);
                for (int i = 0; i < 4; i++) w.SpawnUnit(mine, me, hq.Center + new Vector3(4 + i, 0, 4));
                float until = Time.realtimeSinceStartup + DecisiveMoment.Hold / 4f + 4f;
                while (!(gm.pacing != null && gm.pacing.offering) && Time.realtimeSinceStartup < until) yield return null;
                Expect(gm.pacing != null && gm.pacing.offering && gm.state == GameState.Playing, "the broken enemy brings the offer, and the match is still on");
                if (round == 0)
                {
                    int before = w.units.FindAll(u => u.owner == gm.enemy && u.alive).Count;
                    gm.CallFinalTwist();
                    int after = w.units.FindAll(u => u.owner == gm.enemy && u.alive).Count;
                    Expect(after == before + 8 && !gm.pacing.offering && gm.state == GameState.Playing, "the twist brings eight enemy units and play goes on (" + before + " -> " + after + ")");
                    var twist = w.units.FindAll(u => u.owner == gm.enemy && u.alive);
                    Expect(twist.TrueForAll(u => !w.grid.IsBlockedWorld(u.Pos) && u.order == OrderType.AttackMove), "they stand on open ground and march");
                }
                else
                {
                    gm.ClaimVictory();
                    Expect(gm.state == GameState.Ended && gm.won, "claiming victory ends the match as a win");
                }
                gm.QuitToMenu();
                yield return null;
            }
            Time.timeScale = 1f;
            Debug.Log("RTS pacing test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
