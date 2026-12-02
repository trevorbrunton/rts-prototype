#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>Keystones end to end: dedicate one per tier at its structure, the other closes, effects apply, a load keeps them.</summary>
        IEnumerator KeystoneTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS keystone test: FAILED " + what); } }
            UseTempSaves();
            gm.scenario = ScenarioId.Skirmish;
            gm.StartGame();
            yield return null;
            var w = World.I; var me = w.local; var f = me.faction;
            var hq = w.MainBase(me);
            var rax = w.SpawnBuilding(f.Building(f.barracks), me, w.grid.NearestFree(hq.cell + new Vector2Int(7, 0), 10), true);
            var works = w.SpawnBuilding(f.Building(f.foundry), me, w.grid.NearestFree(hq.cell + new Vector2Int(0, 8), 10), true);
            me.ore += 2000; me.flux += 2000;
            var t2 = rax.KeystoneChoices; var t3 = works.KeystoneChoices;
            Expect(t2.Length == 2 && t3.Length == 2, "the barracks offers tier 2 and the heavy structure tier 3");
            Expect(rax.TryKeystone(t2[1], out var why), "dedicate " + t2[1].name + ": " + why);
            Expect(!rax.TryKeystone(t2[0], out why), "a second tier 2 keystone is refused while one is dedicated: " + why);
            var unit = w.units.Find(u => u.owner == me && !u.IsWorker) ?? w.SpawnUnit(f.Unit(rax.def.trains[0]), me, hq.Center + new Vector3(5, 0, 5));
            float baseDamage = unit.Damage;
            var arsenal = System.Array.Find(t3, k => k.effect == KeystoneEffect.Damage);
            Expect(works.TryKeystone(arsenal, out why), "dedicate " + arsenal.name + ": " + why);
            Time.timeScale = 8f;
            yield return new WaitForSecondsRealtime(Mathf.Max(t2[1].time, arsenal.time) / 8f + 1f);
            Expect(Keystones.ChosenAt(me, 2) == t2[1] && Keystones.ChosenAt(me, 3) == arsenal, "both tiers are dedicated");
            Expect(!Keystones.CanChoose(me, t2[0], out why), "the other tier 2 keystone is closed: " + why);
            Expect(Mathf.Approximately(unit.Damage, baseDamage * Keystones.DamageBonus), "the arsenal keystone: +8% damage (" + baseDamage + " -> " + unit.Damage + ")");
            Expect(Mathf.Approximately(me.KeystoneGather, t2[1].effect == KeystoneEffect.Gather ? Keystones.GatherBonus : 1f), "the logistics keystone's gathering");
            Time.timeScale = 1f;
            Expect(gm.SaveCurrentGame(out var msg), "save: " + msg);
            gm.QuitToMenu();
            Expect(gm.ContinueSavedGame(out msg), "load: " + msg);
            yield return null;
            Expect(Keystones.ChosenAt(World.I.local, 2) == t2[1] && Keystones.ChosenAt(World.I.local, 3) == arsenal, "a load keeps the keystones");
            gm.QuitToMenu();
            Debug.Log("RTS keystone test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
