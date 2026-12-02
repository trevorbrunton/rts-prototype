#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>Faction powers: earned the faction's way, spent at a point, landing after the delay, costing more next time.</summary>
        IEnumerator PowerTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS power test: FAILED " + what); } }
            int keepFaction = gm.factionIndex;
            foreach (int faction in new[] { 0, 1, 2 })
            {
                gm.factionIndex = faction;
                gm.scenario = ScenarioId.Skirmish;
                gm.StartGame();
                yield return null;
                var w = World.I; var me = w.local;
                var def = FactionPowers.For(me.faction);
                var hq = w.MainBase(me);
                Expect(me.power == 0f, me.faction.id + ": no power at the start");
                if (faction == 0)
                {
                    // the Compact earn by defending: an enemy killed by their own unit next to their base
                    var foeDef = gm.enemy.faction.Unit(gm.enemy.faction.Building(gm.enemy.faction.barracks).trains[0]);
                    var raider = w.SpawnUnit(foeDef, gm.enemy, hq.Center + new Vector3(4, 0, 4));
                    var guard = w.SpawnUnit(me.faction.Unit(me.faction.Building(me.faction.barracks).trains[0]), me, hq.Center + new Vector3(5, 0, 4));
                    raider.TakeDamage(100000f, guard);
                    Expect(Mathf.Approximately(me.power, FactionPowers.KillEarn(me.faction, true, 0f)), "Mandate for a kill by the base (" + me.power + ")");
                }
                // spend it on a cluster of five enemy units
                me.power = FactionPowers.Cap;
                var target = hq.Center + new Vector3(10, 0, 10);
                if (w.grid.IsBlockedWorld(target)) target = MapGrid.CellCenter(w.grid.NearestFree(w.grid.WorldToCell(target), 8));
                var foe = gm.enemy.faction.Unit(gm.enemy.faction.Building(gm.enemy.faction.barracks).trains[0]);
                var group = new System.Collections.Generic.List<Unit>();
                for (int i = 0; i < 5; i++) group.Add(w.SpawnUnit(foe, gm.enemy, target + new Vector3((i % 3) * 0.8f, 0, (i / 3) * 0.8f)));
                float hp0 = group[0].hp;
                // one of the player's own units in the blast: never touched
                var own = w.SpawnUnit(me.faction.Unit(me.faction.Building(me.faction.barracks).trains[0]), me, target + new Vector3(0.4f, 0, -0.6f));
                float ownHp = own.hp;
                Expect(gm.UsePower(me, target, out var why), def.name + ": " + why);
                Expect(Mathf.Approximately(me.power, FactionPowers.Cap - FactionPowers.Cost(0)) && me.powerUses == 1, "it cost " + FactionPowers.Cost(0));
                Time.timeScale = 4f;
                yield return new WaitForSecondsRealtime(def.delay / 4f + 0.3f);
                if (def.damage > 0f) Expect(group.TrueForAll(u => u == null || !u.alive || u.hp < hp0), def.name + " hurt the group");
                if (def.stun > 0f) Expect(group.TrueForAll(u => u == null || !u.alive || u.Stunned), def.name + " stunned the group");
                if (def.slow > 0f) Expect(group.TrueForAll(u => u == null || !u.alive || u.Slowed), def.name + " slowed the group");
                Expect(own.alive && Mathf.Approximately(own.hp, ownHp) && !own.Stunned, def.name + " leaves the player's own unit alone");
                // the currency and its uses survive a save and load
                float power = me.power; int uses = me.powerUses;
                UseTempSaves();
                Expect(gm.SaveCurrentGame(out var msg), "save: " + msg);
                gm.QuitToMenu();
                Expect(gm.ContinueSavedGame(out msg), "load: " + msg);
                yield return null;
                Expect(Mathf.Abs(World.I.local.power - power) < 1f && World.I.local.powerUses == uses, "a load keeps " + def.currency + " and its uses");
                Expect(FactionPowers.Cost(me.powerUses) == FactionPowers.Cost(1), "the next use costs more");
                Time.timeScale = 1f;
                gm.QuitToMenu();
                yield return null;
            }
            gm.factionIndex = keepFaction;
            Debug.Log("RTS power test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
