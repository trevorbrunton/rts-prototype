#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>
        /// The Gauntlet: a fight starts from the run's map with small armies and no saves; a win clears the step, offers
        /// boons and is saved to disk; boons and twists apply in the next fight; a holdout node has its own wave count;
        /// leaving a fight before it ends loses the run.
        /// </summary>
        IEnumerator GauntletTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS gauntlet test: FAILED " + what); } }
            UseTempSaves();
            int keepBest = PlayerPrefs.GetInt("gauntlet_best", 0);
            var keepArmy = gm.armySize;
            gm.armySize = ArmySize.Full;

            // 1. a skirmish fight, won
            gm.NewGauntletRun(1234);
            var run = gm.GauntletNow;
            run.nodes[0] = new GauntletNode { kind = GauntletNodeKind.Skirmish, twist = -1, difficulty = Difficulty.Easy };
            Expect(gm.StartGauntletNode(0, out var why), "start the first fight: " + why);
            yield return null;
            var w = World.I;
            gm.ReloadGauntletForTests();
            Expect(gm.GauntletNow.fighting == 0, "the fight is marked on disk before it starts");
            gm.ReloadGauntletForTests();   // (reading it back resolves the mark; restore the live run below)
            run = gm.GauntletNow;
            Expect(run.over && !run.won && run.fighting < 0, "a run read back mid-fight has lost that fight");
            run.over = false; run.step = 0; run.path.Clear(); run.fighting = 0;   // undo for the rest of the test
            var baseSoldier = w.local.faction.Unit(w.local.faction.Building(w.local.faction.barracks).trains[0]);
            int baseSoldiers = w.units.FindAll(u => u.owner == w.local && u.def == baseSoldier).Count;
            float baseOre = w.local.ore;
            Expect(gm.InGauntletFight && gm.state == GameState.Playing && gm.scenario == ScenarioId.Skirmish && gm.armySize == ArmySize.Squad, "a small skirmish is running");
            Expect(!gm.SaveCurrentGame(out _), "Gauntlet fights aren't saved");
            foreach (var b in w.buildings.ToArray()) if (b.owner == gm.enemy) b.Die();
            float until = Time.realtimeSinceStartup + 4f;
            while (gm.state != GameState.Ended && Time.realtimeSinceStartup < until) yield return null;
            Expect(gm.state == GameState.Ended && gm.won && gm.endDetail.Contains("Step 1 of"), "the win clears step 1 (" + gm.endDetail + ")");
            Expect(run.step == 1 && run.offer.Count == 3, "boons are on offer");
            gm.ReloadGauntletForTests();
            run = gm.GauntletNow;
            Expect(run != null && run.step == 1 && run.offer.Count == 3, "the run on disk has the win");
            gm.QuitToMenu();
            yield return null;
            Expect(!gm.InGauntletFight && HUD.MenuPage == HUD.MenuScreen.Gauntlet, "back to the Gauntlet page");
            Expect(gm.armySize == ArmySize.Full, "the menu's army size is back");

            // 2. boons and a twist apply in the next fight
            Expect(gm.TakeGauntletBoon(0, -1, out why), "take a boon: " + why);
            run.boons.Clear();
            run.boons.AddRange(new[] { Boon.Muster, Boon.WarChest, Boon.QuickHands });
            run.nodes[2] = new GauntletNode { kind = GauntletNodeKind.Skirmish, twist = (int)Mutator.GlassHulls, difficulty = Difficulty.Normal };
            Expect(gm.StartGauntletNode(0, out why), "start the second fight: " + why);
            yield return null;
            w = World.I;
            var me = w.local;
            Expect(Mathf.Approximately(me.ore, baseOre + Gauntlet.ExtraOre(run)), "War Chest ore (" + me.ore + " against " + baseOre + ")");
            Expect(Mathf.Approximately(me.trainSpeed, 1.1f), "Quick Hands (" + me.trainSpeed + ")");
            var foe = w.units.Find(u => u.owner == gm.enemy);
            Expect(foe != null && Mathf.Approximately(foe.maxHp, foe.def.hp * 0.7f), "Glass Hulls on the other side too");
            var soldier = me.faction.Unit(me.faction.Building(me.faction.barracks).trains[0]);
            int soldiers = w.units.FindAll(u => u.owner == me && u.def == soldier).Count;
            Expect(soldiers == baseSoldiers + Gauntlet.ExtraSoldiers(run), "Muster soldiers (" + soldiers + " against " + baseSoldiers + ")");

            // 3. leaving the fight loses the run
            gm.QuitToMenu();
            yield return null;
            Expect(run.over && !run.won, "leaving a fight ends the run");
            gm.ReloadGauntletForTests();
            Expect(gm.GauntletNow != null && gm.GauntletNow.over, "and that is saved");
            Expect(!gm.StartGauntletNode(0, out _), "a finished run doesn't go on");

            // 4. a holdout node has its own waves
            gm.NewGauntletRun(99);
            run = gm.GauntletNow;
            run.nodes[0] = new GauntletNode { kind = GauntletNodeKind.Holdout, twist = -1, waves = 3, difficulty = Difficulty.Easy };
            Expect(gm.StartGauntletNode(0, out why), "start a holdout: " + why);
            yield return null;
            Expect(gm.scenario == ScenarioId.Holdout && gm.waves != null && gm.waves.totalWaves == 3, "three waves");
            gm.StartGame();   // starting anything else loses the fight too
            yield return null;
            Expect(run.over && !gm.InGauntletFight, "starting another match ends the fight as lost");
            gm.QuitToMenu();
            yield return null;

            // 5. a rest clears its step at once
            gm.NewGauntletRun(5);
            run = gm.GauntletNow;
            run.step = 1;
            run.nodes[2] = new GauntletNode { kind = GauntletNodeKind.Rest, twist = -1 };
            Expect(gm.StartGauntletNode(0, out why) && gm.state == GameState.Menu && run.step == 2 && run.offer.Count == 3, "a rest offers boons without a fight");

            // 6. the elite: winning it wins the run, and the end screen still knows the fight
            gm.NewGauntletRun(77);
            run = gm.GauntletNow;
            run.step = GauntletRun.Steps - 1;
            for (int i = 0; i < run.step; i++) run.path.Add(0);
            Expect(gm.StartGauntletNode(0, out why), "start the elite: " + why);
            yield return null;
            foreach (var b in World.I.buildings.ToArray()) if (b.owner == gm.enemy) b.Die();
            until = Time.realtimeSinceStartup + 4f;
            while (gm.state != GameState.Ended && Time.realtimeSinceStartup < until) yield return null;
            yield return null;   // a frame of the end screen
            Expect(run.won && gm.endDetail.Contains("The Gauntlet is yours") && gm.GauntletFightStep == GauntletRun.Steps, "the elite win wins the run (" + gm.endDetail + ")");
            Expect(GameManager.GauntletBest == GauntletRun.Steps, "the best is a won run");
            gm.QuitToMenu();
            yield return null;

            gm.AbandonGauntlet();
            Expect(gm.GauntletNow == null, "abandoned");
            PlayerPrefs.SetInt("gauntlet_best", keepBest);
            gm.armySize = keepArmy;
            HUD.ShowMainMenu();
            Debug.Log("RTS gauntlet test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
            Application.Quit();
        }
    }
}
#endif
