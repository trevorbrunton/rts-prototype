#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>Every weekly mutation: its mutators reach the match, a wave obeys them, and the end is scored.</summary>
        IEnumerator MutationTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS mutation test: FAILED " + what); } }
            const string week = "TEST-W00";
            foreach (var d in WeeklyMutations.Rotation) WeeklyMutations.ForgetBest(WeeklyMutations.BestSlot(week, d));
            foreach (var def in WeeklyMutations.Rotation)
            {
                gm.StartMutation(def, week);
                yield return null;
                var w = World.I;
                var m = def.mutators;
                Expect(gm.mutation == def && gm.waves != null && gm.waves.totalWaves == def.waves, def.id + ": waves " + def.waves);
                Expect(Mathf.Approximately(w.local.gatherMultiplier, Mutators.GatherScale(m)), def.id + ": gathering");
                var u0 = w.units.Find(u => u.owner == w.local);
                Expect(u0 != null && Mathf.Approximately(u0.maxHp, u0.def.hp * Mutators.HealthScale(m)), def.id + ": health");
                Expect(u0 != null && Mathf.Approximately(u0.vision, u0.def.vision * Mutators.VisionScale(m)), def.id + ": vision");
                // bring the first wave in now; its raiders are scaled too
                gm.waves.nextWaveAt = w.elapsed;
                Time.timeScale = 4f;
                yield return new WaitForSecondsRealtime(0.5f);
                var raider = w.units.Find(u => u.owner == gm.enemy && gm.waves.IsWaveUnit(u));
                Expect(raider != null && Mathf.Approximately(raider.maxHp, raider.def.hp * Mutators.HealthScale(m)), def.id + ": raiders scaled");
                foreach (var b in w.buildings.ToArray()) if (b.owner == w.local) b.Die();
                float until = Time.realtimeSinceStartup + 10f;
                while (gm.state != GameState.Ended && Time.realtimeSinceStartup < until) yield return null;
                Expect(gm.state == GameState.Ended && gm.endDetail.Contains("score"), def.id + ": the end is scored (" + gm.endDetail + ")");
                Expect(WeeklyMutations.Best(WeeklyMutations.BestSlot(week, def)) >= 0, def.id + ": a best is kept");
                gm.QuitToMenu();
                Expect(gm.mutation == null, def.id + ": back at the menu, no mutation");
                yield return null;
            }
            foreach (var d in WeeklyMutations.Rotation) WeeklyMutations.ForgetBest(WeeklyMutations.BestSlot(week, d));
            Time.timeScale = 1f;
            Debug.Log("RTS mutation test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")") + " (" + WeeklyMutations.Rotation.Count + " mutations)");
            Application.Quit();
        }
    }
}
#endif
