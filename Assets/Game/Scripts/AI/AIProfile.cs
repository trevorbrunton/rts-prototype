namespace RTS
{
    /// <summary>
    /// Everything that makes one difficulty play differently from another. No difficulty sees more or mines faster
    /// than the player except Easy, which mines slower; Hard wins on decisions only.
    /// </summary>
    public sealed class AIProfile
    {
        public Difficulty difficulty;

        // thinking
        public float thinkInterval;          // seconds between decisions

        // economy
        public int maxWorkers, workersPerBase;
        public int maxBases;                 // including the starting base
        public float expandAfter;            // earliest game time for a new base
        public float gatherMultiplier = 1f;
        public int maxPendingSupply = 1;     // supply structures under construction at once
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

        // micro
        public bool focusFire, pullBackHurt;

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
                        firstAttackTime = 420f, attackCooldown = 150f, firstAttackSupply = 16, attackSupplyStep = 6, maxAttackSupply = 40,
                        attackPowerRatio = 0.8f, retreatRatio = 0.4f, counterPick = false, bestPickChance = 0.6f,
                        scoutTime = 150f, rescoutInterval = 0f,
                    };
                case Difficulty.Hard:
                    return new AIProfile
                    {
                        difficulty = d, thinkInterval = 0.5f,
                        maxWorkers = 44, workersPerBase = 16, maxBases = 3, expandAfter = 200f, maxPendingSupply = 2, queueDepth = 2,
                        barracksAtWorkers = 9, secondBarracksAtWorkers = 13, foundryAtWorkers = 13, maxBarracks = 4, maxFoundries = 3, turretsPerBase = 2,
                        firstAttackTime = 240f, attackCooldown = 60f, firstAttackSupply = 14, attackSupplyStep = 4, maxAttackSupply = 50,
                        attackPowerRatio = 1.15f, retreatRatio = 0.8f, counterPick = true, bestPickChance = 0.85f,
                        scoutTime = 35f, rescoutInterval = 90f,
                        harass = true, harassTime = 270f, harassInterval = 100f,
                        focusFire = true, pullBackHurt = true,
                    };
                default:
                    return new AIProfile
                    {
                        difficulty = Difficulty.Normal, thinkInterval = 1.2f,
                        maxWorkers = 30, workersPerBase = 16, maxBases = 2, expandAfter = 300f,
                        barracksAtWorkers = 10, secondBarracksAtWorkers = 15, foundryAtWorkers = 14, maxBarracks = 3, maxFoundries = 2, turretsPerBase = 2,
                        firstAttackTime = 300f, attackCooldown = 90f, firstAttackSupply = 12, attackSupplyStep = 6, maxAttackSupply = 40,
                        attackPowerRatio = 1.25f, retreatRatio = 0.7f, counterPick = true, bestPickChance = 0.75f,
                        scoutTime = 75f, rescoutInterval = 120f,
                    };
            }
        }
    }
}
