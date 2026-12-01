namespace RTS
{
    /// <summary>
    /// Everything that makes one difficulty play differently from another. No difficulty sees more or mines faster
    /// than the player except Easy, which mines slower; Hard wins on decisions only.
    /// </summary>
    public sealed class AIProfile
    {
        public Difficulty difficulty;
        /// <summary>The rival commander playing on this profile (Rivals); null: the classic AI.</summary>
        public RivalDef rival;

        // thinking
        public float thinkInterval;          // seconds between decisions

        // economy
        public int maxWorkers, workersPerBase;
        public int maxBases;                 // including the starting base
        public float expandAfter;            // earliest game time for a new base
        public float gatherMultiplier = 1f;
        public int maxPendingSupply = 1;     // supply structures under construction at once
        public bool workersAhead;            // train workers for a base that is still on its way
        public int queueDepth = 1;           // units kept queued per production structure

        // build order
        public int barracksAtWorkers, secondBarracksAtWorkers, foundryAtWorkers;
        public int maxBarracks, maxFoundries, turretsPerBase;

        // army
        public float firstAttackTime, attackCooldown;
        public int firstAttackSupply, attackSupplyStep, maxAttackSupply;
        public float attackPowerRatio;       // attack only with this much more power than the enemy army it knows about
        public float retreatRatio;           // pull back when local power drops below enemy power times this
        public bool counterPick;             // choose units against what scouting found
        public float bestPickChance;         // how often the best counter is trained (the rest adds variety)

        // scouting and raids
        public float scoutTime, rescoutInterval;
        public bool harass;
        public float harassTime, harassInterval;

        // moving out instead of idling at home
        public float idleMoveOut = 75f;      // an army idle at home this long moves out unless hopelessly outmatched
        public int moveOutSupply = 40;       // an army at home this big moves out whatever the odds
        public int moveOutMinSupply = 10;    // smallest army that moves out on its own
        public float moveOutRatio = 0.7f;    // after idling, go only with at least this share of the known enemy's power
        public float pushWindow;             // seconds after a won defence in which the army presses on (0: never)

        // research
        public int researchMaxLevel = 2;     // highest level of each line researched (0: none)
        public float researchAfter;          // earliest game time for research
        public float researchReserve = 50f;  // ore and flux kept after paying for a level 1 (level 2s keep more)
        public bool prioritiseResearch;      // build the research structure early and hold production back to pay for research

        // abilities
        public float abilityInterval = 2f;   // seconds between ability decisions (never every frame)
        public float abilityChance = 0.6f;   // chance to take each good chance to use one
        public bool smartAbilityTargets;     // pick the best target for strikes, not just the nearest
        public bool anchors = true;          // braces Gantries with the Anchor ability (needs quick decisions: an anchored unit can't follow the army)
        public float abilityFluxReserve = 75f; // flux kept for production and research when using abilities

        // micro
        public bool focusFire, pullBackHurt;
        public float pullBackHp = 0.3f;            // share of max hit points that sends a unit home
        public float pullBackMinSeconds = 3f;      // shortest time home before rejoining

        // shared tuning (the same for every difficulty unless set above)
        public float unitMemory = 120f;            // seconds an unseen enemy unit stays in memory
        public float defenceWeight = 1f;           // share of known enemy turret power weighed against an attack
        public float fluxBank = 500f;
        public float intelFreshness = 60f;         // attack only on news of the enemy this recent (0: don't check)              // above this much flux, only one worker per base stays on flux
        public float threatRadius = 16f;           // enemies this close to any of our structures are a threat
        public float fightRadius = 14f;            // our units this close to the attack's centre count in its fight
        public float enemyFightRadius = 16f;       // enemies this close to the attack's centre count against it
        public float raidRadius = 12f;             // the same for a raid group
        public float siteStaleness = 45f;          // a base site not seen for this long may hide something
        public float retreatTimeout = 25f;         // a retreat ends after this long even if not regrouped
        public float reattackLock = 20f;           // no new attack for this long after a retreat starts
        public float raidTimeLimit = 70f;          // raiders come home after this long
        public float expandOreBank = 800f;         // expand anyway with this much ore banked
        public float extraBarracksOre = 450f;      // ore in the bank that justifies another barracks
        public float foundryFlux = 100f;           // flux needed before an extra foundry
        public int fluxWorkersPerBase = 3;
        public float foundationGiveUp = 45f;       // cancel a foundation with no progress for this long
        public float workerSearchRadius = 40f;     // idle workers look this far for ore
        public float expansionTrip = 60f;          // give up walking to a base site after this long

        public static AIProfile For(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy:
                    return new AIProfile
                    {
                        difficulty = d, thinkInterval = 2.5f,
                        maxWorkers = 14, workersPerBase = 14, maxBases = 2, expandAfter = 600f, gatherMultiplier = 0.8f,
                        barracksAtWorkers = 10, secondBarracksAtWorkers = 99, foundryAtWorkers = 14, maxBarracks = 2, maxFoundries = 1, turretsPerBase = 1,
                        firstAttackTime = 360f, attackCooldown = 150f, firstAttackSupply = 16, attackSupplyStep = 6, maxAttackSupply = 40,
                        attackPowerRatio = 0.8f, retreatRatio = 0.4f, counterPick = false, bestPickChance = 0.6f,
                        scoutTime = 70f, rescoutInterval = 0f, intelFreshness = 0f,
                        idleMoveOut = 90f, moveOutSupply = 34, moveOutMinSupply = 10, moveOutRatio = 0.6f, pushWindow = 0f,
                        researchMaxLevel = 1, researchAfter = 600f, researchReserve = 150f,
                        abilityInterval = 5f, abilityChance = 0.25f, smartAbilityTargets = false, anchors = false,
                    };
                case Difficulty.Hard:
                    return new AIProfile
                    {
                        difficulty = d, thinkInterval = 0.5f,
                        maxWorkers = 44, workersPerBase = 16, maxBases = 3, expandAfter = 150f, maxPendingSupply = 2, workersAhead = true,
                        barracksAtWorkers = 9, secondBarracksAtWorkers = 13, foundryAtWorkers = 13, maxBarracks = 4, maxFoundries = 3, turretsPerBase = 2,
                        firstAttackTime = 300f, attackCooldown = 60f, firstAttackSupply = 30, attackSupplyStep = 4, maxAttackSupply = 50,
                        attackPowerRatio = 1.3f, retreatRatio = 0.8f, counterPick = true, bestPickChance = 0.85f,
                        scoutTime = 35f, rescoutInterval = 90f,
                        harass = true, harassTime = 270f, harassInterval = 100f,
                        idleMoveOut = 60f, moveOutSupply = 46, moveOutMinSupply = 12, moveOutRatio = 0.8f, pushWindow = 25f,
                        researchMaxLevel = 2, researchAfter = 0f, researchReserve = 0f, prioritiseResearch = true,
                        abilityInterval = 1f, abilityChance = 1f, smartAbilityTargets = true,
                        focusFire = true, pullBackHurt = true,
                    };
                default:
                    return new AIProfile
                    {
                        difficulty = Difficulty.Normal, thinkInterval = 1.2f,
                        maxWorkers = 30, workersPerBase = 16, maxBases = 2, expandAfter = 300f,
                        barracksAtWorkers = 10, secondBarracksAtWorkers = 15, foundryAtWorkers = 14, maxBarracks = 3, maxFoundries = 2, turretsPerBase = 2,
                        firstAttackTime = 260f, attackCooldown = 90f, firstAttackSupply = 12, attackSupplyStep = 6, maxAttackSupply = 40,
                        attackPowerRatio = 1.25f, retreatRatio = 0.7f, counterPick = true, bestPickChance = 0.75f,
                        scoutTime = 75f, rescoutInterval = 120f,
                        idleMoveOut = 75f, moveOutSupply = 40, moveOutMinSupply = 10, moveOutRatio = 0.7f, pushWindow = 20f,
                        researchMaxLevel = 2, researchAfter = 0f, researchReserve = 50f,
                        abilityInterval = 1.2f, abilityChance = 0.7f, smartAbilityTargets = false,
                    };
            }
        }
    }
}
