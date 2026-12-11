using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The AI brain upgrade (phase H, docs/ai/brain.md): the strategy layer (H2) and the fight predictor (H5).
    /// Both are off by default, and nothing here runs or draws random numbers unless the profile turns them on.
    /// </summary>
    public partial class AIController
    {
        readonly StanceKeeper stance = new StanceKeeper();
        readonly float[] stanceScores = new float[StrategyLayer.Count];
        readonly string[] stanceWhy = new string[StrategyLayer.Count];
        StrategyPreset preset;
        float lastRaidAt = -999f;

        bool Holds(Stance s) => profile.strategyLayer && stance.Current == s;

        // ---------- H2: strategy layer ----------

        /// <summary>Scores the six stances from what we know and keeps or changes the held one (StanceKeeper).</summary>
        void Strategize()
        {
            if (preset == null)
            {
                preset = StrategyPreset.For(stats.rival).Tilted(profile);   // tilts at 1 (default): the preset as is
                stance.switchMargin = profile.stanceSwitchMargin;
                stance.commitSeconds = profile.stanceCommitSeconds;
            }
            var s = ReadStrategy();
            StrategyLayer.Score(s, preset, stanceScores, stanceWhy);
            bool changed = stance.Choose(stanceScores, now);
            if (!brain.Enabled) return;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < StrategyLayer.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(StrategyLayer.Name((Stance)i)).Append(' ').Append(stanceScores[i].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            }
            brain.Board("strategy", StrategyLayer.Name(stance.Current) + " [" + stance.Confidence + "]: " + sb);
            if (!changed) return;
            int c = (int)stance.Current;
            var others = new BrainOption[StrategyLayer.Count - 1];
            for (int i = 0, k = 0; i < StrategyLayer.Count; i++)
                if (i != c) others[k++] = new BrainOption(StrategyLayer.Name((Stance)i), stanceScores[i], stanceWhy[i]);
            System.Array.Sort(others, (a, b) => b.score.CompareTo(a.score));
            brain.Record(now, "strategy", StrategyLayer.Name(stance.Current), stanceScores[c], stanceWhy[c], others, stance.Confidence);
        }

        StrategyInputs ReadStrategy()
        {
            var s = new StrategyInputs();
            // the home army, as ManageArmy will count it
            tallyB.Clear();
            int supply = 0;
            foreach (var u in army)
                if (!attackerSet.Contains(u) && !raiderSet.Contains(u) && !pulledSet.Contains(u) && !flankerSet.Contains(u)) { tallyB.Add(u.def, u.hp); supply += u.def.supply; }
            float enemyKnown = enemyArmy.power + enemyDefences.power * profile.defenceWeight;
            float ratio = Mathf.Max(0.01f, profile.attackPowerRatio);
            s.edge = enemyKnown > 0f ? tallyB.power / enemyKnown / ratio : 2f;
            s.winChance = profile.fightPredictor ? FightPredictor.WinChance(tallyB.power, enemyKnown, IntelUncertainty()) : -1f;
            s.armySupply = supply;
            s.mustMoveOut = (me.supplyUsed >= Player.MaxSupply - 4 || me.ArmyCapped) && supply >= 10 || supply >= profile.moveOutSupply;
            s.minArmySupply = profile.moveOutMinSupply;
            s.armyFill = supply / (float)Mathf.Max(1, attackSupply);
            s.idle = homeIdle.Peek(now) / Mathf.Max(1f, profile.idleMoveOut);
            // boredMoveOut (off by default): the classic idle move-out, so an evenly matched army doesn't sit forever
            s.boredOut = profile.boredMoveOut && supply >= profile.moveOutMinSupply && s.idle >= 1f &&
                         (enemyKnown <= 0f || tallyB.power * (1f - Mathf.Clamp(profile.homeGuardShare, 0f, 0.5f)) >= enemyKnown * profile.moveOutRatio);   // the guard stays home, as the classic launch counts it

            s.threat = threat;
            s.threatShare = threat ? threatPower / Mathf.Max(1f, DefenceNear(threatAt, profile.threatRadius)) : 0f;
            s.attackOpen = !threat && !plans.Locked(now) && now >= plans.NextAttackAllowed;
            if (!s.attackOpen) s.attackLock = threat ? "attacked at home" : plans.Locked(now) ? LockReason() : "cooldown until " + BrainDecision.Clock(plans.NextAttackAllowed);

            s.saturation = workers.Count / (float)Mathf.Max(1, completeBases * profile.workersPerBase);
            s.bank = me.ore / Mathf.Max(1f, profile.expandOreBank);
            s.expandLock = threat ? "attacked at home" : pendingBases > 0 || expandSite >= 0 ? "a base is on the way"
                         : relocating != null || main.Adrift ? "main base adrift" : completeBases >= profile.maxBases ? "at the base cap"
                         : now < profile.expandAfter ? "too early" : null;
            if (s.expandLock == null)
            {
                MarkFreeSites();
                if (ExpansionPlanner.ChooseSite(sites, siteFree, homePos, EnemyHome()) < 0) s.expandLock = "no free site";
            }
            s.canExpand = s.expandLock == null;

            s.researchLock = profile.researchMaxLevel <= 0 ? "no research" : now < profile.researchAfter ? "too early" : null;
            if (s.researchLock == null &&
                ResearchPlanner.Next(me.WeaponLevel, me.ArmorLevel, me.researching[(int)UpgradeType.Weapons], me.researching[(int)UpgradeType.Armor], profile.researchMaxLevel, profile.armorFirst) == null)
                s.researchLock = "nothing left to research";
            if (s.researchLock == null)
            {
                bool free = false;
                foreach (var b in myBuildings) if (b.complete && b.IsResearchBuilding && !b.Researching) { free = true; break; }
                if (!free) s.researchLock = "no free research structure";
            }
            s.canResearch = s.researchLock == null;

            int raidersHome = 0;
            foreach (var u in army) if (u.def.role == UnitRole.Raider && !attackerSet.Contains(u) && !raiderSet.Contains(u) && !pulledSet.Contains(u) && !flankerSet.Contains(u)) raidersHome++;
            s.raidLock = !profile.harass ? "doesn't raid" : raiders.Count > 0 ? "a raid is out" : now < profile.harassTime ? "too early"
                       : raidersHome < profile.raidMin ? "raiders " + raidersHome + " < " + profile.raidMin
                       : !intel.TryGetBase(homePos, out _) ? "enemy base unknown" : null;
            s.canRaid = s.raidLock == null;
            s.sinceRaid = (now - Mathf.Max(lastRaidAt, profile.harassTime - profile.harassInterval)) / Mathf.Max(1f, profile.harassInterval);
            return s;
        }

        /// <summary>The strategy layer's launch: attack while it holds the attack stance (looking first on old news).</summary>
        LaunchKind StrategyLaunch(bool needLook)
        {
            if (stance.Current != Stance.Attack || plans.Locked(now) || now < plans.NextAttackAllowed) return LaunchKind.None;
            return needLook ? LaunchKind.HoldForLook : LaunchKind.Attack;
        }

        // ---------- H5: fight predictor ----------

        /// <summary>How stale our news of the enemy army is, as extra enemy power (FightPredictor.Uncertainty).</summary>
        float IntelUncertainty() => FightPredictor.Uncertainty(now - armySeenAt, profile.intelFreshness);

        /// <summary>The predictor's call for a fight between our power and theirs, with the profile's bars.</summary>
        FightCall Predict(float ours, float theirs, out float chance, float uncertainty = 0f)
        {
            chance = FightPredictor.WinChance(ours, theirs, uncertainty);
            return FightPredictor.Call(chance, profile.predictCommit, FightPredictor.RetreatBar(profile.predictRetreat, profile.salvageTrades, f.salvageShare));
        }

        static string Pct(float p) => Mathf.RoundToInt(p * 100f) + "%";
    }
}
