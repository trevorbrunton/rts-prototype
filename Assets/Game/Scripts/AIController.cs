using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Read-only numbers about one computer player's match, for the HUD, logs and self-play checks.</summary>
    public sealed class AIStats
    {
        public string plan = "opening";
        public int attacksLaunched, retreats, expansions, raids, defences, scoutsSent;
        public bool scouted;
        public float scoutedAt = -1f;
        public float idleArmySeconds, supplyBlockedSeconds;

        public override string ToString() =>
            "plan=" + plan + " attacks=" + attacksLaunched + " retreats=" + retreats + " expansions=" + expansions +
            " raids=" + raids + " defences=" + defences + " scouts=" + scoutsSent +
            " scouted=" + (scouted ? scoutedAt.ToString("0") : "no") +
            " idleArmy=" + idleArmySeconds.ToString("0") + " supplyBlocked=" + supplyBlockedSeconds.ToString("0");
    }

    /// <summary>
    /// Computer opponent for the skirmish. Works for either faction and either player slot, against any other player.
    /// It scouts, remembers only what its own units and structures have seen, picks units against the enemy army,
    /// expands when saturated and safe, defends, attacks when it has the edge and pulls back from lost fights.
    /// Thinking runs a few times a second (per the difficulty profile) and reuses its lists, so it does not allocate per think.
    /// </summary>
    public class AIController
    {
        enum Plan { Build, Attack, Retreat, Defend }
        static readonly string[] PlanNames = { "build", "attack", "retreat", "defend" };

        readonly World w;
        readonly Player me;
        readonly FactionDef f;
        public readonly AIProfile profile;
        public readonly EnemyIntel intel = new EnemyIntel();
        public readonly AIStats stats = new AIStats();
        public Player Owner => me;
        readonly System.Random rng;
        float timer = 1f, sinceThink, now;

        // refreshed every think
        readonly List<Unit> workers = new List<Unit>(), army = new List<Unit>(), mine = new List<Unit>(), home = new List<Unit>();
        readonly List<Building> myBuildings = new List<Building>(), bases = new List<Building>();
        readonly List<Unit> seenUnits = new List<Unit>();
        readonly List<Building> seenBuildings = new List<Building>();
        readonly ArmyTally enemyArmy = new ArmyTally(), tallyA = new ArmyTally(), tallyB = new ArmyTally();
        readonly System.Predicate<Vector3> inView;
        Building main;
        int completeBases, pendingBases, queuedWorkers;
        bool threat; Vector3 threatAt; float threatPower;

        // army
        Plan plan = Plan.Build;
        readonly List<Unit> attackers = new List<Unit>(), raiders = new List<Unit>();
        readonly Dictionary<Unit, float> pulledBack = new Dictionary<Unit, float>();
        readonly List<Unit> scratchUnits = new List<Unit>();
        int attackSupply;
        float nextAttackAllowed, retreatStarted, nextRaid, raidStarted, nextRescout;
        Vector3 attackTarget, raidPoint, rally;

        // scouting
        Unit scout; bool scoutIsSoldier, scoutSent; int scoutStep;
        readonly List<Vector3> scoutRoute = new List<Vector3>();

        // map knowledge: every base site is public, what is on it is not
        readonly List<Vector3> sites = new List<Vector3>();
        readonly List<Vector2Int> siteCells = new List<Vector2Int>();
        readonly List<bool> siteFree = new List<bool>();
        float[] siteSeenAt, siteBlockedUntil;
        int[] oreAt = new int[4], fluxAt = new int[4];
        int startBases = -1;
        bool saving;

        public AIController(World w, Player me, Player foe, Difficulty diff, int seed = 0)
        {
            this.w = w; this.me = me;
            f = me.faction;
            profile = AIProfile.For(diff);
            me.gatherMultiplier = profile.gatherMultiplier;
            rng = new System.Random(seed * 31 + me.id * 7919 + 17);
            attackSupply = profile.firstAttackSupply;
            nextAttackAllowed = profile.firstAttackTime;
            nextRaid = profile.harassTime;
            nextRescout = profile.scoutTime + profile.rescoutInterval;
            inView = InMyView;
            foreach (var c in w.expansionSites)
            {
                siteCells.Add(c);
                sites.Add(new Vector3(c.x + 2f, 0f, c.y + 2f));
                siteFree.Add(false);
            }
            siteSeenAt = new float[sites.Count];
            siteBlockedUntil = new float[sites.Count];
            for (int i = 0; i < siteSeenAt.Length; i++) siteSeenAt[i] = -999f;
        }

        public void Tick(float dt)
        {
            sinceThink += dt;
            timer -= dt;
            if (timer > 0f) return;
            timer = profile.thinkInterval;
            float step = sinceThink;
            sinceThink = 0f;
            Think(step);
        }

        void Think(float step)
        {
            now = w.elapsed;
            Collect();
            Scan();
            if (bases.Count == 0) { stats.plan = "all-in"; AllIn(); return; }
            if (startBases < 0) startBases = completeBases;
            stats.expansions = Mathf.Max(stats.expansions, completeBases - startBases);
            rally = main.Center + Toward(main.Center, MapCenter()) * 9f;
            FindThreat();
            Bookkeep(step);

            ManageWorkers();
            TrainWorkers();
            ManageSupply();
            ManageExpansion();
            ManageStructures();
            ManageProduction();
            Scouting();
            ManageArmy();
            if (profile.harass) ManageRaid();
            if (profile.focusFire || profile.pullBackHurt) Micro();
            stats.plan = plan == Plan.Build && saving ? "expand" : PlanNames[(int)plan];
        }

        // ---------- Seeing ----------

        void Collect()
        {
            workers.Clear(); army.Clear(); mine.Clear(); myBuildings.Clear(); bases.Clear();
            queuedWorkers = 0; completeBases = 0; pendingBases = 0; main = null;
            foreach (var u in w.units)
            {
                if (u.owner != me || !u.alive) continue;
                mine.Add(u);
                if (u == scout) continue;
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
            if (main == null && bases.Count > 0) main = bases[0];
        }

        bool InMyView(Vector3 p)
        {
            foreach (var u in mine)
            {
                float dx = u.Pos.x - p.x, dz = u.Pos.z - p.z;
                if (dx * dx + dz * dz <= u.vision * u.vision) return true;
            }
            foreach (var b in myBuildings)
            {
                float r = b.vision + b.radius * 0.5f;
                float dx = b.Center.x - p.x, dz = b.Center.z - p.z;
                if (dx * dx + dz * dz <= r * r) return true;
            }
            return false;
        }

        /// <summary>Updates the memory from what our own units and structures can see right now. No map hack.</summary>
        void Scan()
        {
            seenUnits.Clear(); seenBuildings.Clear();
            foreach (var u in w.units)
            {
                if (u.owner == me || u.owner == null || !u.alive || !InMyView(u.Pos)) continue;
                seenUnits.Add(u);
                intel.SeeUnit(u.uid, u.def, u.hp, u.Pos, now);
            }
            foreach (var b in w.buildings)
            {
                if (b.owner == me || b.owner == null || !b.alive || !InMyView(b.Center)) continue;
                seenBuildings.Add(b);
                intel.SeeBuilding(b.uid, b.def, b.hp, b.Center, now);
            }
            intel.ForgetUnseen(inView, now);
            intel.Expire(now, 75f);
            enemyArmy.Clear();
            intel.TallyArmy(enemyArmy);
            for (int i = 0; i < sites.Count; i++) if (InMyView(sites[i])) siteSeenAt[i] = now;
            if (intel.baseFoundAt >= 0f && !stats.scouted) { stats.scouted = true; stats.scoutedAt = intel.baseFoundAt; }
        }

        void FindThreat()
        {
            tallyA.Clear();
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var e in seenUnits)
            {
                if (e.IsWorker) continue;
                foreach (var b in myBuildings)
                    if (Unit.Dist2D(e.Pos, b.Center) < 16f) { tallyA.Add(e.def, e.hp); sum += e.Pos; n++; break; }
            }
            threat = n > 0;
            threatPower = tallyA.power;
            if (threat) threatAt = sum / n;
        }

        void Bookkeep(float step)
        {
            if (me.SupplyLimit < Player.MaxSupply && me.supplyUsed >= me.SupplyLimit - 1) stats.supplyBlockedSeconds += step;
            if (army.Count > 0 && plan != Plan.Attack)
            {
                int idle = 0;
                foreach (var u in army) if (u.IsIdle) idle++;
                if (idle * 2 >= army.Count) stats.idleArmySeconds += step;
            }
        }

        // ---------- Economy ----------

        void ManageWorkers()
        {
            bool wantFlux = w.HasComplete(me, f.barracks);
            if (oreAt.Length < bases.Count) { oreAt = new int[bases.Count * 2]; fluxAt = new int[bases.Count * 2]; }
            for (int i = 0; i < bases.Count; i++) { oreAt[i] = 0; fluxAt[i] = 0; }
            foreach (var u in workers)
            {
                if (u.gatherNode == null || u.order != OrderType.Gather && u.order != OrderType.ReturnCargo) continue;
                int bi = BaseNear(u.gatherNode.Pos, 14f);
                if (bi < 0) continue;
                if (u.gatherNode.type == ResourceType.Flux) fluxAt[bi]++; else oreAt[bi]++;
            }

            foreach (var u in workers)
            {
                if (!u.IsIdle) continue;
                ResourceNode node = null;
                int pick = -1; int best = int.MaxValue;
                for (int i = 0; i < bases.Count; i++)
                {
                    if (!bases[i].complete) continue;
                    if (wantFlux && fluxAt[i] < 3 && w.FindNearestResource(bases[i].Center, ResourceType.Flux, 12f) is ResourceNode vent)
                    { node = vent; fluxAt[i]++; break; }
                    if (oreAt[i] < best && w.FindNearestResource(bases[i].Center, ResourceType.Ore, 12f) != null) { best = oreAt[i]; pick = i; }
                }
                if (node == null && pick >= 0) { node = w.FindNearestResource(bases[pick].Center, ResourceType.Ore, 12f); oreAt[pick]++; }
                if (node == null) node = w.FindNearestResource(u.Pos, ResourceType.Ore, 200f);
                if (node != null) u.Gather(node);
            }

            // move miners from an oversaturated base to an undersaturated one, and keep flux vents worked
            for (int i = 0; i < bases.Count; i++)
            {
                if (!bases[i].complete) continue;
                int moveTo = -1;
                if (oreAt[i] > profile.workersPerBase)
                    for (int j = 0; j < bases.Count; j++)
                        if (j != i && bases[j].complete && oreAt[j] < profile.workersPerBase - 4 && w.FindNearestResource(bases[j].Center, ResourceType.Ore, 12f) != null) { moveTo = j; break; }
                ResourceNode vent = wantFlux && fluxAt[i] < 3 ? w.FindNearestResource(bases[i].Center, ResourceType.Flux, 12f) : null;
                if (moveTo < 0 && vent == null) continue;
                int moved = 0;
                foreach (var u in workers)
                {
                    if (u.order != OrderType.Gather || u.carry > 0 || u.gatherNode == null || u.gatherNode.type != ResourceType.Ore) continue;
                    if (BaseNear(u.gatherNode.Pos, 14f) != i) continue;
                    if (vent != null && fluxAt[i] < 3) { u.Gather(vent); fluxAt[i]++; oreAt[i]--; continue; }
                    if (moveTo >= 0 && moved < 3)
                    {
                        var node = w.FindNearestResource(bases[moveTo].Center, ResourceType.Ore, 12f);
                        if (node == null) break;
                        u.Gather(node); moved++; oreAt[i]--; oreAt[moveTo]++;
                    }
                    if ((vent == null || fluxAt[i] >= 3) && (moveTo < 0 || moved >= 3)) break;
                }
            }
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

        void TrainWorkers()
        {
            int mining = 0;
            foreach (var b in bases) if (b.complete && w.FindNearestResource(b.Center, ResourceType.Ore, 12f) != null) mining++;
            int target = Mathf.Min(profile.maxWorkers, Mathf.Max(1, mining) * (profile.workersPerBase + 3) + 2);
            int have = workers.Count + queuedWorkers + (scout != null && !scoutIsSoldier ? 1 : 0);
            foreach (var b in bases)
            {
                if (have >= target) return;
                if (!b.complete || b.queue.Count >= profile.queueDepth) continue;
                if (b.Enqueue(f.WorkerDef, out _)) have++;
            }
        }

        void ManageSupply()
        {
            if (me.supplyCap >= Player.MaxSupply) return;
            int free = me.SupplyLimit - me.supplyUsed;
            int pending = 0, producers = 0;
            foreach (var b in myBuildings)
            {
                if (!b.complete && b.def.supplyProvided > 0) pending++;
                if (b.complete && b.def.trains.Count > 0) producers++;
            }
            int want = 2 + 2 * producers * profile.queueDepth;   // deeper queues use supply faster
            if (free <= want && pending < profile.maxPendingSupply) TryBuild(f.Building(f.supply), main);
        }

        void ManageExpansion()
        {
            saving = false;
            var hqDef = f.Building(f.hq);
            if (!ExpansionPlanner.ShouldExpand(workers.Count, completeBases, pendingBases, profile, now, me.ore, threat)) return;
            for (int i = 0; i < sites.Count; i++)
            {
                bool free = now >= siteBlockedUntil[i] && !intel.AnyStructureNear(sites[i], 7f) && w.FindNearestResource(sites[i], ResourceType.Ore, 10f) != null;
                if (free) foreach (var b in myBuildings) if (Unit.Dist2D(b.Center, sites[i]) < 7f) { free = false; break; }
                if (free) foreach (var e in seenUnits) if (!e.IsWorker && Unit.Dist2D(e.Pos, sites[i]) < 14f) { free = false; break; }
                siteFree[i] = free;
            }
            int pick = ExpansionPlanner.ChooseSite(sites, siteFree, main.Center, EnemyHome());
            if (pick < 0) return;
            if (!me.CanAfford(hqDef.ore, hqDef.flux)) { saving = true; return; }
            if (!w.CanPlace(hqDef, siteCells[pick], me, out _)) { siteBlockedUntil[pick] = now + 60f; return; }
            var builder = NearestWorker(sites[pick]);
            if (builder != null && w.TryStartBuilding(builder, hqDef, siteCells[pick], out _)) siteBlockedUntil[pick] = now + 30f;
        }

        void ManageStructures()
        {
            int rax = w.CountBuildings(me, f.barracks), foundry = w.CountBuildings(me, f.foundry);
            bool raxDone = w.HasComplete(me, f.barracks);
            int n = workers.Count;
            if (rax == 0) { if (n >= profile.barracksAtWorkers) TryBuild(f.Building(f.barracks), main); return; }
            if (foundry == 0 && raxDone && n >= profile.foundryAtWorkers) { TryBuild(f.Building(f.foundry), main); return; }
            if (rax == 1 && n >= profile.secondBarracksAtWorkers && rax < profile.maxBarracks) { TryBuild(f.Building(f.barracks), main); return; }
            if (saving) return;
            if (foundry > 0 && foundry < CounterPicker.DesiredFoundries(enemyArmy, profile, completeBases) && raxDone && me.flux >= 100) { TryBuild(f.Building(f.foundry), main); return; }
            if (army.Count >= 4 || threat)
            {
                var turret = f.Building(f.turret);
                foreach (var b in bases)
                {
                    if (!b.complete) continue;
                    int want = b == main ? profile.turretsPerBase : profile.turretsPerBase - 1;
                    if (CountNear(turret.id, b.Center, 12f) < want) { TryBuild(turret, b); return; }
                }
            }
            if (rax < profile.maxBarracks && me.ore > 450 && rax + foundry < 2 + 2 * completeBases) TryBuild(f.Building(f.barracks), main);
        }

        int CountNear(string id, Vector3 p, float r)
        {
            int c = 0;
            foreach (var b in myBuildings) if (b.def.id == id && Unit.Dist2D(b.Center, p) < r) c++;
            return c;
        }

        void ManageProduction()
        {
            float heavyShare = profile.counterPick ? CounterPicker.HeavyShare(enemyArmy) : 0.3f;
            UnitDef heavy = null;
            int raidersHave = 0;
            foreach (var u in army) if (u.def.role == UnitRole.Raider) raidersHave++;
            foreach (var b in myBuildings)
                if (b.complete && b.def.id == f.foundry && b.queue.Count == 0 && b.def.trains.Count > 0) { heavy = f.Unit(b.def.trains[0]); break; }

            foreach (var b in myBuildings)
            {
                if (!b.complete || b.def.trains.Count == 0 || b.def.dropOff) continue;
                if (!b.hasRally) b.SetRally(rally, null);
                while (b.queue.Count < profile.queueDepth)
                {
                    var pick = Choose(b.def, raidersHave);
                    // keep resources for heavy units when the enemy fields armour and the foundry is waiting
                    if (heavy != null && b.def.id != f.foundry && heavyShare >= 0.5f && me.flux >= heavy.flux && me.ore - pick.ore < heavy.ore && !threat) break;
                    if (saving && !threat && me.ore - pick.ore < f.Building(f.hq).ore) break;
                    if (!b.Enqueue(pick, out _)) break;
                    if (pick.role == UnitRole.Raider) raidersHave++;
                }
            }
        }

        UnitDef Choose(BuildingDef b, int raidersHave)
        {
            if (b.trains.Count == 1) return f.Unit(b.trains[0]);
            if (profile.harass && raidersHave < 4)
                foreach (var id in b.trains) if (f.Unit(id).role == UnitRole.Raider) return f.Unit(id);
            if (profile.counterPick && rng.NextDouble() < profile.bestPickChance) return CounterPicker.Best(f, b, enemyArmy);
            if (!profile.counterPick) return f.Unit(b.trains[rng.NextDouble() < profile.bestPickChance ? 0 : 1]);
            return f.Unit(b.trains[rng.Next(b.trains.Count)]);
        }

        // ---------- Scouting ----------

        void Scouting()
        {
            if (scout != null)
            {
                if (!scout.alive) { scout = null; }
                else if (scoutStep < scoutRoute.Count && Unit.Dist2D(scout.Pos, scoutRoute[scoutStep]) < 5f || scout.IsIdle)
                {
                    scoutStep++;
                    bool enough = scoutStep >= scoutRoute.Count || scoutIsSoldier || intel.baseFoundAt >= 0f && scoutStep >= 2;
                    if (enough) { ReleaseScout(); }
                    else scout.MoveTo(scoutRoute[scoutStep]);
                }
            }

            if (!scoutSent && now >= profile.scoutTime && main != null)
            {
                var u = NearestWorker(main.Center);
                if (u == null) return;
                scoutSent = true;
                scoutRoute.Clear();
                // the farthest sites first: the enemy's main is the most likely
                for (int k = 0; k < 3 && k < sites.Count; k++)
                {
                    int far = -1; float farD = -1f;
                    for (int i = 0; i < sites.Count; i++)
                    {
                        float d = Unit.Dist2D(sites[i], main.Center);
                        if (d > farD && !scoutRoute.Contains(sites[i])) { farD = d; far = i; }
                    }
                    if (far >= 0) scoutRoute.Add(sites[far]);
                }
                StartScout(u, false);
                return;
            }

            if (scout == null && profile.rescoutInterval > 0f && now >= nextRescout)
            {
                nextRescout = now + profile.rescoutInterval;
                var enemy = EnemyHome();
                int pick = -1; float oldest = float.MaxValue;
                for (int i = 0; i < sites.Count; i++)
                {
                    if (enemy.HasValue && Unit.Dist2D(sites[i], enemy.Value) > Unit.Dist2D(sites[i], main.Center)) continue;
                    if (siteSeenAt[i] < oldest) { oldest = siteSeenAt[i]; pick = i; }
                }
                if (pick < 0) return;
                Unit cheapest = null;
                foreach (var u in army)
                    if (!attackers.Contains(u) && !raiders.Contains(u) && (cheapest == null || u.def.ore + u.def.flux < cheapest.def.ore + cheapest.def.flux)) cheapest = u;
                if (cheapest == null) return;
                scoutRoute.Clear();
                scoutRoute.Add(sites[pick]);
                StartScout(cheapest, true);
            }
        }

        void StartScout(Unit u, bool soldier)
        {
            scout = u; scoutIsSoldier = soldier; scoutStep = 0;
            workers.Remove(u); army.Remove(u);
            u.MoveTo(scoutRoute[0]);
            stats.scoutsSent++;
        }

        void ReleaseScout()
        {
            if (scout == null) return;
            if (scoutIsSoldier) scout.AttackMoveTo(rally);
            else
            {
                var node = w.FindNearestResource(main.Center, ResourceType.Ore, 14f);
                if (node != null) scout.Gather(node); else scout.MoveTo(main.Center);
            }
            scout = null;
        }

        // ---------- Army ----------

        void ManageArmy()
        {
            Prune(attackers); Prune(raiders);
            home.Clear();
            foreach (var u in army) if (!attackers.Contains(u) && !raiders.Contains(u)) home.Add(u);

            if (threat)
            {
                if (plan != Plan.Defend) stats.defences++;
                var prev = plan;
                plan = Plan.Defend;
                tallyB.Clear();
                foreach (var u in home) tallyB.Add(u.def, u.hp);
                // call the attack home if the base can't hold on its own
                if (attackers.Count > 0 && (prev == Plan.Attack || prev == Plan.Retreat) && threatPower > tallyB.power * 0.8f)
                {
                    foreach (var u in attackers) { u.AttackMoveTo(threatAt); home.Add(u); }
                    attackers.Clear();
                }
                foreach (var u in home)
                    if (!pulledBack.ContainsKey(u) && (u.IsIdle || u.order == OrderType.Move || Unit.Dist2D(u.destination, threatAt) > 10f && u.order == OrderType.AttackMove && u.target == null))
                        u.AttackMoveTo(threatAt);
                return;
            }
            if (plan == Plan.Defend) { plan = attackers.Count > 0 ? Plan.Attack : Plan.Build; foreach (var u in home) if (u.IsIdle) u.AttackMoveTo(rally); }

            if (plan == Plan.Retreat)
            {
                Vector3 c = Centroid(attackers);
                if (attackers.Count == 0 || Unit.Dist2D(c, rally) < 12f || now - retreatStarted > 25f) { plan = Plan.Build; attackers.Clear(); }
                else foreach (var u in attackers) if (u.IsIdle) u.MoveTo(rally);
                return;
            }

            if (plan == Plan.Attack)
            {
                if (attackers.Count == 0)
                {
                    plan = Plan.Build;
                    nextAttackAllowed = Mathf.Max(nextAttackAllowed, now + profile.attackCooldown * 0.5f);
                    return;
                }
                Vector3 c = Centroid(attackers);
                tallyA.Clear(); tallyB.Clear();
                foreach (var u in attackers) if (Unit.Dist2D(u.Pos, c) < 14f) tallyA.Add(u.def, u.hp);
                foreach (var e in seenUnits) if (!e.IsWorker && Unit.Dist2D(e.Pos, c) < 16f) tallyB.Add(e.def, e.hp);
                foreach (var b in seenBuildings) if (b.def.IsTurret && b.complete && Unit.Dist2D(b.Center, c) < 16f) tallyB.AddTurret(b.def, b.hp, b.owner.faction.turretRangeBonus);
                if (RetreatLogic.ShouldRetreat(tallyA.power, tallyB.power, profile.retreatRatio))
                {
                    plan = Plan.Retreat; stats.retreats++;
                    retreatStarted = now;
                    nextAttackAllowed = Mathf.Max(nextAttackAllowed, now + 20f);
                    foreach (var u in attackers) u.MoveTo(rally);
                    return;
                }
                attackTarget = PickTarget(c);
                foreach (var u in attackers) if (u.IsIdle) u.AttackMoveTo(attackTarget);
                // reinforcements gathered at home join the push
                if (profile.difficulty != Difficulty.Easy && home.Count >= 4)
                {
                    foreach (var u in home) { attackers.Add(u); u.AttackMoveTo(c); }
                    home.Clear();
                }
                return;
            }

            // building up: gather at the rally point, attack when ready
            tallyB.Clear();
            int supply = 0;
            foreach (var u in home) { tallyB.Add(u.def, u.hp); supply += u.def.supply; }
            bool maxed = me.supplyUsed >= Player.MaxSupply - 4;
            if (now >= nextAttackAllowed && (maxed && supply >= 10 || RetreatLogic.ReadyToAttack(tallyB.power, enemyArmy.power, supply, attackSupply, profile.attackPowerRatio)))
            {
                plan = Plan.Attack; stats.attacksLaunched++;
                attackTarget = PickTarget(Centroid(home));
                foreach (var u in home) { attackers.Add(u); u.AttackMoveTo(attackTarget); }
                attackSupply = Mathf.Min(attackSupply + profile.attackSupplyStep, profile.maxAttackSupply);
                nextAttackAllowed = now + profile.attackCooldown;
                return;
            }
            foreach (var u in home)
                if (u.IsIdle && Unit.Dist2D(u.Pos, rally) > 12f && !pulledBack.ContainsKey(u)) u.AttackMoveTo(rally);
        }

        void ManageRaid()
        {
            if (raiders.Count == 0)
            {
                if (now < nextRaid || plan == Plan.Defend || !intel.TryGetBase(main.Center, out var enemyBase)) return;
                foreach (var u in home) if (u.def.role == UnitRole.Raider && raiders.Count < 4) raiders.Add(u);
                if (raiders.Count < 3) { raiders.Clear(); return; }
                foreach (var u in raiders) home.Remove(u);
                var node = w.FindNearestResource(enemyBase, ResourceType.Ore, 14f);
                raidPoint = node != null ? node.Pos : enemyBase;
                foreach (var u in raiders) u.AttackMoveTo(raidPoint);
                stats.raids++;
                raidStarted = now;
                nextRaid = now + profile.harassInterval;
                return;
            }
            Vector3 c = Centroid(raiders);
            tallyA.Clear(); tallyB.Clear();
            foreach (var u in raiders) tallyA.Add(u.def, u.hp);
            foreach (var e in seenUnits) if (!e.IsWorker && Unit.Dist2D(e.Pos, c) < 12f) tallyB.Add(e.def, e.hp);
            foreach (var b in seenBuildings) if (b.def.IsTurret && b.complete && Unit.Dist2D(b.Center, c) < 12f) tallyB.AddTurret(b.def, b.hp, b.owner.faction.turretRangeBonus);
            if (raiders.Count < 2 || now - raidStarted > 70f || RetreatLogic.ShouldRetreat(tallyA.power, tallyB.power, 1f))
            {
                foreach (var u in raiders) u.MoveTo(rally);
                raiders.Clear();
                return;
            }
            // go for the workers
            foreach (var u in raiders)
            {
                Unit prey = null; float best = 10f;
                foreach (var e in seenUnits)
                {
                    if (!e.IsWorker) continue;
                    float d = Unit.Dist2D(u.Pos, e.Pos);
                    if (d < best) { best = d; prey = e; }
                }
                if (prey != null) { if (u.target != prey) u.Attack(prey); }
                else if (u.IsIdle) u.AttackMoveTo(raidPoint);
            }
        }

        void Micro()
        {
            scratchUnits.Clear();
            foreach (var kv in pulledBack) if (kv.Key == null || !kv.Key.alive || now >= kv.Value) scratchUnits.Add(kv.Key);
            foreach (var u in scratchUnits)
            {
                pulledBack.Remove(u);
                if (u != null && u.alive) u.AttackMoveTo(plan == Plan.Attack && attackers.Contains(u) ? attackTarget : rally);
            }
            if (seenUnits.Count == 0) return;
            foreach (var u in army)
            {
                if (pulledBack.ContainsKey(u) || raiders.Contains(u) || u.order == OrderType.Move) continue;
                bool threatened = false;
                Unit best = null; float bestScore = float.MaxValue;
                float reach = u.def.range + 2.5f;
                foreach (var e in seenUnits)
                {
                    if (!e.alive) continue;
                    float d = Unit.Dist2D(u.Pos, e.Pos) - e.radius;
                    if (!e.IsWorker && d < 7f) threatened = true;
                    if (d > reach) continue;
                    float s = MicroLogic.FocusScore(u.def, e.def, e.hp, d) + (e.IsWorker ? 5f : 0f);
                    if (s < bestScore) { bestScore = s; best = e; }
                }
                if (profile.pullBackHurt && MicroLogic.ShouldPullBack(u.hp, u.maxHp, threatened))
                {
                    u.MoveTo(u.Pos + Toward(u.Pos, rally) * 8f);
                    pulledBack[u] = now + 3f;
                    continue;
                }
                if (profile.focusFire && best != null && u.target != best) u.Attack(best);
            }
        }

        void AllIn()
        {
            Vector3 from = mine.Count > 0 ? mine[0].Pos : MapCenter();
            var t = PickTarget(from);
            foreach (var u in w.units) if (u.owner == me && u.alive && u.IsIdle) u.AttackMoveTo(t);
        }

        /// <summary>The nearest enemy structure we know of, otherwise the far base sites we haven't looked at lately.</summary>
        Vector3 PickTarget(Vector3 from)
        {
            if (intel.TryNearestStructure(from, out var s)) return s;
            Vector3 homeP = main != null ? main.Center : from;
            int pick = -1; float best = -1f;
            for (int i = 0; i < sites.Count; i++)
            {
                if (now - siteSeenAt[i] < 45f) continue;
                float d = Unit.Dist2D(sites[i], homeP);
                if (d > best) { best = d; pick = i; }
            }
            return pick >= 0 ? sites[pick] : MapCenter();
        }

        /// <summary>Where we think the enemy lives: a base we have seen, else the base site farthest from ours.</summary>
        Vector3? EnemyHome()
        {
            if (main == null) return null;
            if (intel.TryGetBase(main.Center, out var b)) return b;
            int far = -1; float farD = -1f;
            for (int i = 0; i < sites.Count; i++)
            {
                float d = Unit.Dist2D(sites[i], main.Center);
                if (d > farD) { farD = d; far = i; }
            }
            return far >= 0 ? sites[far] : (Vector3?)null;
        }

        // ---------- Construction ----------

        bool TryBuild(BuildingDef def, Building near)
        {
            if (near == null || !me.CanAfford(def.ore, def.flux)) return false;
            if (!string.IsNullOrEmpty(def.requires) && !w.HasComplete(me, def.requires)) return false;
            var spot = FindSpot(def, near);
            if (spot == null) return false;
            var builder = NearestWorker(new Vector3(spot.Value.x + def.size * 0.5f, 0, spot.Value.y + def.size * 0.5f));
            return builder != null && w.TryStartBuilding(builder, def, spot.Value, out _);
        }

        Unit NearestWorker(Vector3 p)
        {
            Unit best = null; float bestD = float.MaxValue;
            foreach (var u in workers)
            {
                if (u.order == OrderType.Build || u.carry > 0) continue;
                float d = Unit.Dist2D(u.Pos, p);
                if (d < bestD) { bestD = d; best = u; }
            }
            return best;
        }

        Vector2Int? FindSpot(BuildingDef def, Building near)
        {
            Vector3 c = near.Center;
            Vector3 away = Toward(c, MapCenter());
            int s = def.size;
            for (int r = 5; r < 20; r++)
            {
                for (int k = 0; k < 24; k++)
                {
                    float a = Mathf.Atan2(away.z, away.x) + (k % 2 == 0 ? 1 : -1) * (k / 2) * 0.26f;
                    int x = Mathf.RoundToInt(c.x + Mathf.Cos(a) * r - s * 0.5f);
                    int y = Mathf.RoundToInt(c.z + Mathf.Sin(a) * r - s * 0.5f);
                    var cell = new Vector2Int(x, y);
                    if (!w.CanPlace(def, cell, me, out _)) continue;
                    if (!w.grid.IsRectFree(x - 1, y - 1, s + 2, s + 2)) continue;   // leave walking room
                    if (NearResources(x - 2, y - 2, s + 4)) continue;               // keep mining lines clear
                    if (NearSite(x, y, s)) continue;                                // keep base sites open
                    return cell;
                }
            }
            return null;
        }

        bool NearResources(int x0, int y0, int size)
        {
            for (int y = y0; y < y0 + size; y++)
                for (int x = x0; x < x0 + size; x++)
                    if (w.grid.Kind(x, y) == 3) return true;
            return false;
        }

        bool NearSite(int x, int y, int s)
        {
            foreach (var c in siteCells)
                if (x < c.x + 5 && x + s > c.x - 1 && y < c.y + 5 && y + s > c.y - 1 && w.grid.IsRectFree(c.x, c.y, 4, 4)) return true;
            return false;
        }

        // ---------- Helpers ----------

        static void Prune(List<Unit> list)
        {
            for (int i = list.Count - 1; i >= 0; i--) if (list[i] == null || !list[i].alive) list.RemoveAt(i);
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
    }
}
