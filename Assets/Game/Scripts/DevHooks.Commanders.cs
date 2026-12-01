#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>
        /// Squad games end to end: both sides get a commander, the squad follows it, a player order releases a unit and
        /// Follow brings it back, the cap ignores the commander, and a fallen commander returns after RespawnTime.
        /// </summary>
        IEnumerator CommanderTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS commander test: FAILED " + what); } }

            gm.armySize = ArmySize.Squad;
            gm.scenario = ScenarioId.Skirmish;
            gm.StartGame();
            Time.timeScale = 4f;
            yield return null;
            var w = World.I;
            Expect(gm.commanders != null, "a squad skirmish has commanders");
            if (gm.commanders == null) { Finish(fails); yield break; }
            var mine = gm.commanders.For(w.local);
            Expect(mine != null && mine.def == w.local.faction.commander, "the player has a commander");
            Expect(gm.commanders.For(gm.enemy) != null, "the computer has a commander");
            w.RecountSupply();
            int army = 0;
            foreach (var u in w.units) if (u.owner == w.local && ArmyRules.Counts(u.def)) army++;
            Expect(w.local.armyCount == army, "the commander is outside the army count");

            // trained soldiers join the squad (a structure without a rally point); the skirmish starts with workers only
            var f = w.local.faction;
            var hqCell = w.MainBase(w.local).cell;
            var rax = w.SpawnBuilding(f.Building(f.barracks), w.local, w.grid.NearestFree(hqCell + new Vector2Int(6, 0), 10), true);
            w.local.ore += 2000; w.local.flux += 2000;
            w.SpawnBuilding(f.Building(f.supply), w.local, w.grid.NearestFree(hqCell + new Vector2Int(0, 7), 10), true);
            w.RecountSupply();
            var light = f.Unit(rax.def.trains[0]);
            for (int i = 0; i < 3; i++) Expect(rax.Enqueue(light, out var why), "queue a soldier: " + why);
            yield return new WaitForSecondsRealtime(3f * light.buildTime / 4f + 2f);
            var followers = w.units.FindAll(u => u.owner == w.local && u.followsCommander);
            Expect(followers.Count >= 3, "trained soldiers join the squad (" + followers.Count + ")");
            if (mine == null || followers.Count == 0) { Finish(fails); yield break; }
            var start = mine.Pos;
            var goal = new Vector3(w.width * 0.5f, 0f, w.height * 0.5f);
            if (w.grid.IsBlockedWorld(goal)) goal = MapGrid.CellCenter(w.grid.NearestFree(w.grid.WorldToCell(goal), 8));
            mine.MoveTo(Vector3.Lerp(start, goal, 0.4f));
            yield return new WaitForSecondsRealtime(4f);   // 16 game seconds
            float near = 0f; int n = 0;
            foreach (var u in followers) if (u != null && u.alive) { near += Unit.Dist2D(u.Pos, mine.Pos); n++; }
            near = n > 0 ? near / n : 99f;
            Expect(near < 8f, "followers keep close to the commander (mean " + near.ToString("0.0") + ")");
            Expect(Unit.Dist2D(mine.Pos, start) > 5f, "the commander moved");

            // a fight near the squad keeps it a squad: units that engage on their own stay members
            int before = followers.FindAll(u => u != null && u.alive && u.followsCommander).Count;
            var foeDef = gm.enemy.faction.Unit(gm.enemy.faction.Building(gm.enemy.faction.barracks).trains[0]);
            for (int i = 0; i < 2; i++) w.SpawnUnit(foeDef, gm.enemy, mine.Pos + new Vector3(5f + i, 0f, 3f));
            yield return new WaitForSecondsRealtime(3f);
            var alive = followers.FindAll(u => u != null && u.alive);
            Expect(alive.TrueForAll(u => u.followsCommander), "followers that fought on their own are still in the squad (" + alive.FindAll(u => u.followsCommander).Count + " of " + alive.Count + ", " + before + " before)");

            // a player order releases a follower; Follow takes it back
            var f0 = followers.Find(u => u != null && u.alive);
            if (f0 == null) { Expect(false, "a follower is still alive to release"); Finish(fails); yield break; }
            InputController.I.Select(f0);
            InputController.I.MoveOrderToWorld(f0.Pos + new Vector3(4f, 0f, 0f), false);   // as a right-click on the ground
            yield return new WaitForSecondsRealtime(1f);
            Expect(!f0.followsCommander, "a move order releases a follower");
            InputController.I.Select(f0);
            var follow = CommandCard.Build().Find(b => b.label == "Follow");
            Expect(follow != null, "the card offers Follow for a released unit");
            if (follow != null) CommandCard.Press(follow);
            yield return new WaitForSecondsRealtime(3f);
            Expect(f0.followsCommander && Unit.Dist2D(f0.Pos, mine.Pos) < 8f, "Follow brings it back (" + Unit.Dist2D(f0.Pos, mine.Pos).ToString("0.0") + " away)");

            // a fallen commander comes back at the main base after RespawnTime
            mine.TakeDamage(100000f, null);
            yield return new WaitForSecondsRealtime(0.5f);
            Expect(gm.commanders.For(w.local) == null, "the commander fell");
            float waitReal = CommanderRules.RespawnTime / 4f + 2f;
            yield return new WaitForSecondsRealtime(waitReal);
            var back = gm.commanders.For(w.local);
            var hq = w.MainBase(w.local);
            Expect(back != null, "the commander came back");
            if (back != null && hq != null) Expect(Unit.Dist2D(back.Pos, hq.Center) < 8f, "at the main base");
            Finish(fails);
        }

        void Finish(int fails)
        {
            Time.timeScale = 1f;
            Debug.Log("RTS commander test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
