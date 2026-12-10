using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Read-only numbers about one computer player's match, for the HUD, logs and self-play checks.</summary>
    public sealed class AIStats
    {
        public string plan = "opening";
        public int attacksLaunched, retreats, expansions, raids, defences, scoutsSent, rebuilds, foundationsCancelled;
        /// <summary>Scouts killed before they finished their look.</summary>
        public int scoutsLost;
        /// <summary>Attacks launched because the army idled or grew big (moveOuts) or to press on after a won defence (pushes).</summary>
        public int moveOuts, pushes;
        /// <summary>New bases started while the last one was falling, and research levels started.</summary>
        public int evacuations, researchStarted;
        /// <summary>Main bases cast off and moved away from an attack (Moorings), and units sent through Gate Anchors.</summary>
        public int relocations, transits;
        public bool scouted;
        public float scoutedAt = -1f;
        /// <summary>The rival commander's id ("classic": none), when the first attack went out (-1: never), and why the last one did.</summary>
        public string rival = "classic";
        public float firstAttackAt = -1f;
        public string lastLaunch = "";
        /// <summary>A rival's mood at its last launch decision (AIKnobs.MoodName), attacks split across two targets, and mistakes made (mistakeRate).</summary>
        public string mood = "steady";
        public int flanks, slips;
        public float idleArmySeconds, supplyBlockedSeconds;
        /// <summary>Abilities used, by AbilityKind.</summary>
        public readonly int[] abilityUses = new int[System.Enum.GetValues(typeof(AbilityKind)).Length];

        public int AbilityUsesTotal { get { int n = 0; foreach (var k in abilityUses) n += k; return n; } }

        /// <summary>"overclock:3,anchor:1" (kinds in enum order, unused ones left out), or "none".</summary>
        public string AbilityMix()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < abilityUses.Length; i++)
            {
                if (abilityUses[i] == 0) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(((AbilityKind)i).ToString().ToLowerInvariant()).Append(':').Append(abilityUses[i]);
            }
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        public override string ToString() =>
            "plan=" + plan + " attacks=" + attacksLaunched + " retreats=" + retreats + " expansions=" + expansions +
            " raids=" + raids + " defences=" + defences + " scouts=" + scoutsSent +
            " scouted=" + (scouted ? scoutedAt.ToString("0") : "no") + " rebuilds=" + rebuilds + " evacuations=" + evacuations +
            " cancelled=" + foundationsCancelled +
            " idleArmy=" + idleArmySeconds.ToString("0") + " supplyBlocked=" + supplyBlockedSeconds.ToString("0") +
            " moveOuts=" + moveOuts + " pushes=" + pushes + " research=" + researchStarted +
            " abilities=" + AbilityUsesTotal + " abilityMix=" + AbilityMix() + " relocations=" + relocations + " transits=" + transits + " scoutsLost=" + scoutsLost +
            " rival=" + rival + " mood=" + mood + " flanks=" + flanks + " slips=" + slips + " firstAttack=" + (firstAttackAt >= 0f ? firstAttackAt.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "none");
    }

    /// <summary>
    /// Computer opponent for the skirmish. Works for either faction and either player slot, against any other player.
    /// It scouts, remembers only what its own units and structures have seen, picks units against the enemy army,
    /// expands when saturated and safe, defends, attacks when it has the edge and pulls back from lost fights.
    /// Thinking runs a few times a second (per the difficulty profile) and reuses its lists, so it does not allocate per think.
    /// This file holds the shared state and what the AI sees; economy, army and scouting are in AI/AIController.*.cs.
    /// </summary>
    public partial class AIController
    {
        readonly World w;
        readonly Player me;
        /// <summary>The opponent, for its keystones (a fortress keystone reaches further than its faction trait).</summary>
        readonly Player foePlayer;
        readonly FactionDef f;
        public readonly AIProfile profile;
        /// <summary>The rival commander making the utility choices (Rivals); null: the classic rules.</summary>
        readonly RivalDef rival;
        // mistakeRate: a separate stream, drawn only when the rate is above 0, so other choices keep their numbers
        readonly System.Random slipRng;
        enum Slip { None, Production, Launch }
        Slip slip;
        float threatSince;   // when the current attack at home began (reactionDelay)
        public readonly EnemyIntel intel = new EnemyIntel();
        public readonly AIStats stats = new AIStats();
        /// <summary>What this AI decided and why (H1: dev overlay, "RTS aitest brain:"). Off by default; recording changes nothing.</summary>
        public readonly BrainLog brain = new BrainLog();
        public Player Owner => me;
        /// <summary>The player it was set against (its keystones matter; it still fights every enemy it sees).</summary>
        public Player Foe => foePlayer;
        /// <summary>A mission foe with no base, only a camp (the Unsung, chapter 4): its known structures count as its home.</summary>
        public bool foeIsACamp;

        /// <summary>A mission tells the computer where the enemy's structures are (an ally briefed on the Unsung camp).</summary>
        public void KnowOf(Building b)
        {
            if (b != null && b.alive && me.IsEnemy(b.owner)) intel.SeeBuilding(b.uid, b.def, b.hp, b.Center, w.elapsed);
        }
        readonly System.Random rng, keystoneRng;
        float timer = 1f, sinceThink, now;

        // refreshed every think
        readonly List<Unit> workers = new List<Unit>(), army = new List<Unit>(), home = new List<Unit>();
        readonly List<Building> myBuildings = new List<Building>(), bases = new List<Building>();
        readonly List<Unit> seenUnits = new List<Unit>();
        readonly List<Building> seenBuildings = new List<Building>();
        readonly ArmyTally enemyArmy = new ArmyTally(), enemyDefences = new ArmyTally(), tallyA = new ArmyTally(), tallyB = new ArmyTally();
        readonly float foeTurretBonus;
        readonly System.Predicate<Vector3> inView;
        VisionMap vision;
        Building main;
        Vector3 homePos;
        int completeBases, pendingBases, queuedWorkers;
        bool threat; Vector3 threatAt; float threatPower; int threatSupply;
        float mainThreatPower; int mainThreatSupply;   // the part of the threat near the main base
        readonly ArmyTally tallyMain = new ArmyTally();
        bool overrun;            // our only base is being overrun (BaseRecovery.Overrun)
        /// <summary>Whether the last think kept a new main base's price in the bank (tests and logs).</summary>
        public bool KeepingRebuildFunds => keepRebuildFunds;
        bool keepRebuildFunds;   // ...(or an evacuation trip is under way) and no new base placed yet: keep a new main base's price in the bank
        float armySeenAt = -999f, enemyBaseSeenAt = -999f;   // last time we saw enemy fighters, and looked at their base

        // map knowledge: every base site is public, what is on it is not
        readonly List<Vector3> sites = new List<Vector3>();
        readonly List<Vector2Int> siteCells = new List<Vector2Int>();
        readonly List<bool> siteFree = new List<bool>();
        readonly float[] siteSeenAt, siteBlockedUntil;
        readonly bool[] siteHasOre;

        // human-like slips for self-play (OpponentNoise); the default has none and draws no random numbers
        readonly OpponentNoise noise;
        readonly System.Random noiseRng;

        public AIController(World w, Player me, Player foe, Difficulty diff, int seed = 0) : this(w, me, foe, AIProfile.For(diff), seed) { }

        /// <summary>A computer player with a profile already adjusted (self-play tuning, build orders, personality) and optional slips.</summary>
        public AIController(World w, Player me, Player foe, AIProfile profile, int seed, OpponentNoise noise = default)
        {
            this.w = w; this.me = me;
            f = me.faction;
            foeTurretBonus = foe != null ? foe.faction.turretRangeBonus : 0f;
            foePlayer = foe;
            this.profile = profile;
            rival = profile.rival;
            if (rival != null) stats.rival = rival.id;
            slipRng = new System.Random(seed * 197 + me.id * 31 + 3);
            this.noise = noise;
            noiseRng = new System.Random(seed * 131 + me.id * 17 + 5);
            me.gatherMultiplier = profile.gatherMultiplier;
            rng = new System.Random(seed * 31 + me.id * 7919 + 17);
            keystoneRng = new System.Random(seed * 53 + me.id * 4099 + 29);   // its own stream, so other random choices are as before
            plans = new ArmyPlanMachine(profile.firstAttackTime);
            attackSupply = profile.firstAttackSupply;
            nextRaid = profile.harassTime;
            nextRescout = profile.scoutTime + profile.rescoutInterval;
            inView = p => vision != null && vision.IsVisible(p);
            foreach (var c in w.expansionSites)
            {
                if (w.aiSkipsSites.Contains(c)) continue;
                siteCells.Add(c);
                sites.Add(new Vector3(c.x + 2f, 0f, c.y + 2f));
                siteFree.Add(false);
            }
            siteSeenAt = new float[sites.Count];
            siteBlockedUntil = new float[sites.Count];
            siteHasOre = new bool[sites.Count];
            for (int i = 0; i < sites.Count; i++) { siteSeenAt[i] = -999f; siteHasOre[i] = true; }
        }

        public void Tick(float dt)
        {
            sinceThink += dt;
            timer -= dt;
            if (timer > 0f) return;
            timer = profile.thinkInterval + noise.ThinkDelay(noiseRng);
            float step = sinceThink;
            sinceThink = 0f;
            Think(step);
        }

        readonly System.Collections.Generic.List<Vector3> powerTargets = new System.Collections.Generic.List<Vector3>();

        /// <summary>The faction power: on the densest group of four or more enemy units it can see, when it can afford it.</summary>
        void UsePowerIfWorthIt()
        {
            if (GameManager.I == null || me.power < FactionPowers.Cost(me.powerUses)) return;
            powerTargets.Clear();
            foreach (var u in w.units)
                if (u != null && u.alive && !u.IsWorker && me.IsEnemy(u.owner) && w.CanSee(me, u)) powerTargets.Add(u.Pos);
            // Easy waits for a big group, Normal and Hard strike at four or more
            int least = profile.abilityChance < 0.5f ? 6 : 4;
            if (FactionPowers.BestCluster(powerTargets, FactionPowers.For(f).radius, least, out var at)) GameManager.I.UsePower(me, at, out _);
        }

        void Think(float step)
        {
            now = w.elapsed;
            vision = w.VisionOf(me);
            Collect();
            UsePowerIfWorthIt();
            Scan();
            ManageFoundations();
            if (completeBases == 0)
            {
                // nothing of ours on the map yet: the scenario hasn't placed us. A controller made fresh after loading
                // a save has never seen a base but may own workers or foundations, so it goes on to rebuild.
                if (!BaseRecovery.Placed(startBases >= 0, workers.Count + army.Count + (scout != null ? 1 : 0) + (expandBuilder != null ? 1 : 0), myBuildings.Count)) return;
                if (startBases < 0 && workers.Count > 0) homePos = Centroid(workers);
                ScoutHome();
                ReleaseAnchors();   // nothing left to hold: anchored units must be free to rebuild or go all-in
                HandleNoBase();
                return;
            }
            if (startBases < 0) startBases = completeBases;
            stats.expansions = Mathf.Max(stats.expansions, completeBases - startBases);
            homePos = main.Center;
            rally = homePos + Toward(homePos, MapCenter()) * AIKnobs.RallyDistance(profile.mapControl, Unit.Dist2D(homePos, MapCenter()));
            if (profile.fieldFighting && f.fieldDamageBonus > 0f && !w.InField(me, rally)) rally = FieldRally(rally);
            slip = profile.mistakeRate > 0f && slipRng.NextDouble() < profile.mistakeRate ? (slipRng.Next(2) == 0 ? Slip.Production : Slip.Launch) : Slip.None;
            if (slip != Slip.None) stats.slips++;
            FindThreat();
            Bookkeep(step);
            if (profile.strategyLayer) Strategize();   // H2: off by default
            // judged at the main base itself: a fight at an outlying turret or a raid elsewhere is not the main base falling
            overrun = BaseRecovery.Overrun(completeBases, threat, main.hp / Mathf.Max(1f, main.maxHp), mainThreatPower, mainThreatSupply, DefenceNear(main.Center, profile.threatRadius + 6f));
            // Moorings: an overrun base that can cast off flies away now if it can; only then is there no new base to save
            // for. If it can't move (too soon after the last move, or nowhere to go) the price is kept for a worker evacuation.
            if (overrun && main.CanLift && relocating == null && !main.Adrift && expandSite < 0) TryRelocate();
            bool moving = relocating != null || main.Adrift;
            keepRebuildFunds = BaseRecovery.KeepRebuildFunds(overrun && !moving, pendingBases, evacuating: rebuildTrip && expandSite >= 0);
            // while the main base is adrift it trains nothing, and nothing new goes up around a moving hulk
            bool afloat = main.Adrift;

            bool workerLapse = OpponentNoise.Lapse(noiseRng, noise.workerLapse);
            if (!workerLapse) ManageWorkers();
            if (!keepRebuildFunds && !afloat) { if (!workerLapse) TrainWorkers(); ManageSupply(); }
            ManageExpansion();
            if (!keepRebuildFunds && !afloat) ManageStructures();
            ManageResearch();
            if (slip != Slip.Production) ManageProduction();
            ManageArmy();
            Scouting();
            if (profile.harass) ManageRaid();
            bool microLapse = OpponentNoise.Lapse(noiseRng, noise.microLapse);
            if ((profile.focusFire || profile.pullBackHurt) && !microLapse) Micro();
            if (!microLapse) UseAbilities();
            CopyPlanStats();
        }

        void CopyPlanStats()
        {
            stats.plan = plans.Label(saving);
            stats.attacksLaunched = plans.Attacks;
            stats.retreats = plans.Retreats;
            stats.defences = plans.Defences;
        }

        // ---------- Seeing ----------

        void Collect()
        {
            workers.Clear(); army.Clear(); myBuildings.Clear(); bases.Clear();
            queuedWorkers = 0; completeBases = 0; pendingBases = 0; main = null;
            foreach (var u in w.units)
            {
                if (u.owner != me || !u.alive) continue;
                if (u == scout || u == expandBuilder) continue;
                if (u.IsWorker) workers.Add(u); else army.Add(u);
            }
            foreach (var b in w.buildings)
            {
                if (b.owner != me || !b.alive) continue;
                myBuildings.Add(b);
                if (!b.def.dropOff) continue;
                bases.Add(b);
                if (b.complete) { completeBases++; if (main == null) main = b; }
                else pendingBases++;
                foreach (var q in b.queue) if (q.IsWorker) queuedWorkers++;
            }
        }

        /// <summary>Updates the memory from what our own units and structures can see right now. No map hack.</summary>
        void Scan()
        {
            seenUnits.Clear(); seenBuildings.Clear();
            if (vision == null) return;
            int fighters = 0;
            foreach (var u in w.units)
            {
                if (!me.IsEnemy(u.owner) || !u.alive || !u.Targetable || !vision.IsVisible(u.Pos)) continue;   // nothing seen of a unit in the Seam
                seenUnits.Add(u);
                intel.SeeUnit(u.uid, u.def, u.hp, u.Pos, now);
                if (!u.IsWorker) fighters++;
            }
            foreach (var b in w.buildings)
            {
                if (!me.IsEnemy(b.owner) || !b.alive || !vision.SeesRect(b.cell, b.def.size)) continue;
                seenBuildings.Add(b);
                intel.SeeBuilding(b.uid, b.def, b.hp, b.Center, now);
            }
            // a sighting counts as news of their army only if it is a real part of it, not a lone scout
            if (fighters >= 4 && fighters * 2 >= intel.KnownUnits) armySeenAt = now;
            intel.ForgetUnseen(inView, now);
            intel.Expire(now, profile.unitMemory);
            enemyArmy.Clear();
            intel.TallyArmy(enemyArmy);
            enemyDefences.Clear();
            intel.TallyDefences(enemyDefences, foeTurretBonus + (foePlayer != null ? foePlayer.KeystoneTurretRange : 0f));
            for (int i = 0; i < sites.Count; i++)
                if (vision.IsVisible(sites[i]))
                {
                    siteSeenAt[i] = now;
                    siteHasOre[i] = w.FindNearestResource(sites[i], ResourceType.Ore, 10f) != null;
                }
            if (intel.TryGetBase(homePos, out var eb) && vision.IsVisible(eb)) enemyBaseSeenAt = now;
            if (intel.baseFoundAt >= 0f && !stats.scouted) { stats.scouted = true; stats.scoutedAt = intel.baseFoundAt; }
        }

        void FindThreat()
        {
            tallyA.Clear(); tallyMain.Clear();
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var e in seenUnits)
            {
                if (e.IsWorker) continue;
                if (main != null && Unit.Dist2D(e.Pos, main.Center) < profile.threatRadius) tallyMain.Add(e.def, e.hp);
                foreach (var b in myBuildings)
                    if (Unit.Dist2D(e.Pos, b.Center) < profile.threatRadius) { tallyA.Add(e.def, e.hp); sum += e.Pos; n++; break; }
            }
            if (n > 0 && !threat) threatSince = now;
            threat = n > 0;
            threatPower = tallyA.power;
            threatSupply = tallyA.supply;
            mainThreatPower = tallyMain.power; mainThreatSupply = tallyMain.supply;
            if (threat) threatAt = sum / n;
        }

        void Bookkeep(float step)
        {
            if (me.SupplyLimit < Player.MaxSupply && me.supplyUsed >= me.SupplyLimit - 1) stats.supplyBlockedSeconds += step;
            if (army.Count > 0 && plans.Plan != ArmyPlan.Attack)
            {
                int idle = 0;
                foreach (var u in army) if (u.IsIdle) idle++;
                if (idle * 2 >= army.Count) stats.idleArmySeconds += step;
            }
        }

        // ---------- Helpers ----------

        /// <summary>fieldFighting: wait inside our nearest resonance field instead (the Seamkin), a little in from its edge.</summary>
        Vector3 FieldRally(Vector3 want)
        {
            Building best = null; float bestD = float.MaxValue;
            foreach (var b in myBuildings)
            {
                if (!b.complete || b.def.fieldRadius <= 0f) continue;
                float d = Unit.Dist2D(b.Center, want);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best == null ? want : best.Center + Toward(best.Center, want) * (best.def.fieldRadius * 0.6f);
        }

        /// <summary>Fighting power of our army within r of a point.</summary>
        float PowerNear(Vector3 p, float r)
        {
            float sum = 0f;
            foreach (var u in army) if (Unit.Dist2D(u.Pos, p) < r) sum += CombatMath.Power(u.def, u.hp);
            return sum;
        }

        /// <summary>What defends a point: our army within r of it plus our finished turrets there.</summary>
        float DefenceNear(Vector3 p, float r)
        {
            float sum = PowerNear(p, r);
            foreach (var b in myBuildings)
                if (b.complete && b.def.IsTurret && Unit.Dist2D(b.Center, p) < r) sum += CombatMath.TurretPower(b.def, b.hp, f.turretRangeBonus);
            return sum;
        }

        int BaseNear(Vector3 p, float r)
        {
            int best = -1; float bestD = r;
            for (int i = 0; i < bases.Count; i++)
            {
                float d = Unit.Dist2D(p, bases[i].Center);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        Unit NearestWorker(Vector3 p)
        {
            Unit best = null; float bestD = float.MaxValue;
            foreach (var u in workers)
            {
                // a loaded worker still builds: with no drop-off left it could never unload
                float d = ConstructionLogic.BuilderCost(Unit.Dist2D(u.Pos, p), u.order == OrderType.Build, u.carry > 0);
                if (d < bestD) { bestD = d; best = u; }
            }
            return best;
        }

        static void Prune(List<Unit> list, HashSet<Unit> set)
        {
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i] == null || !list[i].alive) { set.Remove(list[i]); list.RemoveAt(i); }
        }

        static Vector3 Centroid(List<Unit> list)
        {
            if (list.Count == 0) return Vector3.zero;
            Vector3 s = Vector3.zero;
            foreach (var u in list) s += u.Pos;
            return s / list.Count;
        }

        static Vector3 Toward(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; d.y = 0f;
            return d.sqrMagnitude < 0.01f ? Vector3.forward : d.normalized;
        }

        Vector3 MapCenter() => new Vector3(w.width * 0.5f, 0, w.height * 0.5f);

        /// <summary>A number for the brain log: no decimals at 10 or more, else one.</summary>
        static string N(float v) => v.ToString(Mathf.Abs(v) >= 10f ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture);
    }
}
