#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>Medal drills: each sets up, its goal ends it with a medal, a save is refused, Play again restarts it.</summary>
        IEnumerator DrillTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS drill test: FAILED " + what); } }
            var keepStore = Drills.Store;
            Drills.Store = new Drills.DictionaryStore();   // never the player's own medals
            var keepArmy = gm.armySize;
            gm.armySize = ArmySize.Squad;   // the drill sets full size itself: commanders never count as soldiers
            foreach (var d in Drills.All)
            {
                gm.StartDrill(d);
                yield return null;
                var w = World.I; var me = w.local;
                Expect(gm.drill == d && gm.ai == null && gm.state == GameState.Playing, d.id + ": running with the opponent off");
                Expect(!gm.SaveCurrentGame(out _), d.id + ": drills aren't saved");
                var hq = w.MainBase(me);
                if (d.kind == DrillGoal.ClearCamp)
                {
                    Expect(w.HasAnyBuilding(gm.enemy) && w.units.Exists(u => u.owner == me && !u.IsWorker), d.id + ": a camp to clear and a squad to do it");
                    foreach (var b in w.buildings.ToArray()) if (b.owner == gm.enemy) b.Die();
                }
                else
                {
                    Expect(!w.HasAnyBuilding(gm.enemy), d.id + ": no enemy base");
                    var def = d.kind == DrillGoal.Workers ? me.faction.WorkerDef : me.faction.Unit(me.faction.Building(me.faction.barracks).trains[0]);
                    for (int i = 0; i < d.target; i++) w.SpawnUnit(def, me, hq.Center + new Vector3(4 + i % 4, 0, 4 + i / 4));
                }
                float until = Time.realtimeSinceStartup + 3f;
                while (gm.state != GameState.Ended && Time.realtimeSinceStartup < until) yield return null;
                Expect(gm.state == GameState.Ended && gm.won && gm.endDetail.Contains("gold"), d.id + ": reaching the goal at once is gold (" + gm.endDetail + ")");
                Expect(Drills.Best(Drills.Store, d, me.faction.id) == Medal.Gold, d.id + ": the medal is kept");
                // Play again restarts the same drill; running out the clock ends it without a medal
                gm.StartDrill(gm.drill);
                yield return null;
                Expect(gm.drill == d && gm.state == GameState.Playing && gm.armySize == ArmySize.Full, d.id + ": Play again restarts it at full size");
                gm.ForceDrillClock(d.bronze + 5f);
                until = Time.realtimeSinceStartup + 2f;
                while (gm.state != GameState.Ended && Time.realtimeSinceStartup < until) yield return null;
                Expect(gm.state == GameState.Ended && !gm.won && gm.endDetail.Contains("out of time"), d.id + ": out of time (" + gm.endDetail + ")");
                Expect(!gm.endDetail.Contains("Tip:"), d.id + ": no defeat tip on a drill");
                gm.QuitToMenu();
                Expect(gm.drill == null, d.id + ": back at the menu, no drill");
                yield return null;
            }
            gm.armySize = keepArmy;
            Drills.Store = keepStore;
            Debug.Log("RTS drill test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
