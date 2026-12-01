#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>The opening doctrine: a new match waits for the pick, the pick applies, and a load keeps it.</summary>
        IEnumerator DoctrineTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS doctrine test: FAILED " + what); } }
            UseTempSaves();
            gm.askDoctrine = true;
            gm.scenario = ScenarioId.Skirmish;
            gm.StartGame();
            yield return null;   // the frame the pick opened in was timed before it froze the clock
            float t0 = World.I.elapsed;
            yield return new WaitForSecondsRealtime(0.5f);
            Expect(gm.doctrinePending && Time.timeScale == 0f && Mathf.Approximately(World.I.elapsed, t0), "the match waits for the pick");
            float gather = World.I.local.gatherMultiplier;
            var u0 = World.I.units.Find(u => u.owner == World.I.local);
            float sight = u0 != null ? u0.vision : 0f;
            var b0 = World.I.MainBase(World.I.local);
            float hp = b0 != null ? b0.maxHp : 0f;
            gm.PickDoctrine(Doctrine.SteadyHands);
            Expect(!gm.doctrinePending && Time.timeScale == 1f, "picking lets the match run");
            Expect(Mathf.Approximately(World.I.local.gatherMultiplier, gather * 1.1f), "Steady Hands: +10% gathering");
            Expect(u0 == null || Mathf.Approximately(u0.vision, sight), "Steady Hands leaves sight alone");
            Expect(b0 == null || Mathf.Approximately(b0.maxHp, hp), "Steady Hands leaves structures alone");
            yield return new WaitForSecondsRealtime(0.5f);
            Expect(World.I.elapsed > t0, "time runs after the pick");
            Expect(gm.SaveCurrentGame(out var msg), "save: " + msg);
            gm.QuitToMenu();
            Expect(gm.ContinueSavedGame(out msg), "load: " + msg);
            yield return null;
            Expect(!gm.doctrinePending && gm.doctrine == Doctrine.SteadyHands, "a load keeps the doctrine without asking");
            Expect(Mathf.Approximately(World.I.local.gatherMultiplier, gather * 1.1f), "and its effect");
            gm.QuitToMenu();
            // Dug In scales structures, including ones placed later
            gm.scenario = ScenarioId.Holdout;
            gm.StartGame();
            yield return null;
            var hq = World.I.MainBase(World.I.local);
            float before = hq.maxHp;
            gm.PickDoctrine(Doctrine.DugIn);
            Expect(Mathf.Approximately(hq.maxHp, before * 1.1f), "Dug In: +10% structure health");
            var f = World.I.local.faction;
            var later = World.I.SpawnBuilding(f.Building(f.supply), World.I.local, World.I.grid.NearestFree(hq.cell + new Vector2Int(0, 8), 10), true);
            Expect(Mathf.Approximately(later.maxHp, f.Building(f.supply).hp * 1.1f), "Dug In reaches structures placed later");
            gm.QuitToMenu();
            gm.askDoctrine = false;
            Debug.Log("RTS doctrine test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
