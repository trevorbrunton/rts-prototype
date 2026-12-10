using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Army: defending, the attack and retreat cycle, raids on workers and unit micro.</summary>
    public partial class AIController
    {
        readonly ArmyPlanMachine plans;
        readonly List<Unit> attackers = new List<Unit>(), raiders = new List<Unit>();
        readonly HashSet<Unit> attackerSet = new HashSet<Unit>(), raiderSet = new HashSet<Unit>();
        // units pulled out of a fight, and when
        readonly List<Unit> pulled = new List<Unit>();
        readonly List<float> pulledAt = new List<float>();
        readonly HashSet<Unit> pulledSet = new HashSet<Unit>();
        int attackSupply;
        float nextRaid, raidStarted;
        readonly IdleClock homeIdle = new IdleClock();
        readonly List<EnemyIntel.KnownStructure> knownStructures = new List<EnemyIntel.KnownStructure>();
        Vector3 attackTarget, raidPoint;
        Vector3 attackAim;   // the target picked, before any misclick noise moved it
        readonly List<Unit> flankers = new List<Unit>();   // flankShare: the group sent at a second target
        readonly HashSet<Unit> flankerSet = new HashSet<Unit>();
        Vector3 flankAt;
        Vector3 hurtAt; float hurtTime = -999f;   // grudge: where an attack last failed, and when

        void AddAttacker(Unit u) { if (attackerSet.Add(u)) attackers.Add(u); }
        void ClearAttackers() { attackers.Clear(); attackerSet.Clear(); }
        void ClearRaiders() { raiders.Clear(); raiderSet.Clear(); }

        void ManageArmy()
        {
            Prune(attackers, attackerSet); Prune(raiders, raiderSet); Prune(flankers, flankerSet);
            home.Clear();
            foreach (var u in army) if (!attackerSet.Contains(u) && !raiderSet.Contains(u) && !pulledSet.Contains(u) && !flankerSet.Contains(u)) home.Add(u);

            // reactionDelay: an attack at home goes unanswered for a moment (with no delay this is just 'threat')
            bool respond = AIKnobs.Responds(threat, threatSince, now, profile.reactionDelay);
            if (brain.Enabled && respond && !plans.Defending)
                brain.Record(now, "defend", "defend home", 0f, "enemy supply " + threatSupply + ", power " + N(threatPower) + (profile.reactionDelay > 0f ? ", after " + N(now - threatSince) + "s" : ""));
            plans.SetThreat(respond, now, threatSupply);
            // the attack force fights (or retreats from) its own battle wherever it is, even while home is under attack
            if (plans.Plan == ArmyPlan.Attack) AttackTick();
            else if (plans.Plan == ArmyPlan.Retreat) RetreatTick();
            if (flankers.Count > 0) FlankTick();

            if (respond) { Defend(); homeIdle.Reset(); return; }
            // reactionDelay: the attack at home goes unanswered for now, but nobody leaves while it lasts
            if (threat) { homeIdle.Reset(); return; }

            // building up: gather at the rally point, attack when ready
            tallyB.Clear();
            int supply = 0, idle = 0;
            foreach (var u in home) { tallyB.Add(u.def, u.hp); supply += u.def.supply; if (u.IsIdle || u.order == OrderType.Hold) idle++; }
            // homeGuardShare: the guard stays home, so only the rest counts toward the launch (no change at 0)
            float homePower = tallyB.power;   // before the guard's share comes off (the Seam Surge check uses the whole army)
            if (profile.homeGuardShare > 0f) tallyB.power *= 1f - Mathf.Min(profile.homeGuardShare, 0.5f);
            // known turrets count too, at part weight: the attack may meet them or may hit an outlying base
            float enemyKnown = enemyArmy.power + enemyDefences.power * profile.defenceWeight;
            // the Seam Surge node (objective.seamSurge, off by default): once it has opened, the home army waits by it
            // instead of the rally point (closed between captures too, so it doesn't march home and back). Not straight
            // after a retreat, not when clearly ahead (the leader keeps to its attack plan), and the guard stays home.
            var surge = GameManager.I != null ? GameManager.I.surge : null;
            var rules = surge != null ? surge.Rules : SeamSurgeRules.Current;   // the numbers this match plays (a loaded save keeps its own)
            bool holdSurge = surge != null && surge.Live && now >= plans.RetreatLockUntil && rules.Contest(true, threat, supply, homePower, enemyKnown);
            if (holdSurge)
            {
                // waiting by the node counts as waiting: units on it skirmish and get shoved about, but the idle
                // timer must still run, or the army would sit there and never move out
                idle = 0;
                foreach (var u in home) if (u.IsIdle || u.order == OrderType.Hold || Unit.Dist2D(u.Pos, surge.Position) <= rules.radius * 1.5f) idle++;
            }
            float idleFor = homeIdle.Update(now, plans.Plan == ArmyPlan.Build && home.Count > 0 && idle * 2 >= home.Count);
            bool maxed = me.supplyUsed >= Player.MaxSupply - 4 || me.ArmyCapped;
            // H5 (fightPredictor): ready on the predicted odds instead of the power ratio
            bool ready = maxed && supply >= 10 ||
                         (profile.fightPredictor ? supply >= attackSupply && FightPredictor.WinChance(tallyB.power, enemyKnown, IntelUncertainty()) >= profile.predictCommit
                                                 : RetreatLogic.ReadyToAttack(tallyB.power, enemyKnown, supply, attackSupply, profile.attackPowerRatio));
            // or move out anyway once the army is big or has idled too long, or press on after beating off a real attack
            bool moveOut = MoveOutLogic.ShouldMoveOut(supply, profile.moveOutSupply, idleFor, profile.idleMoveOut, profile.moveOutMinSupply, tallyB.power, enemyKnown, profile.moveOutRatio);
            bool push = profile.pushWindow > 0f &&
                        MoveOutLogic.PushOn(now, plans.DefenceEndedAt, profile.pushWindow, supply, profile.moveOutMinSupply, tallyB.power, enemyArmy.power);
            // never launch on old news: look at their base first (unless maxed out, or on Easy); a look that arrived or
            // failed lately lets the launch go on what we know (ScoutLogic.HoldAttackForLook)
            bool needLook = !maxed && profile.intelFreshness > 0f &&
                            ScoutLogic.HoldAttackForLook(RetreatLogic.IntelFresh(now, armySeenAt, enemyBaseSeenAt, profile.intelFreshness), looks.At(EnemyHome(), now));
            var kind = home.Count == 0 ? LaunchKind.None
                     : profile.strategyLayer ? StrategyLaunch(needLook)   // H2: the stance decides
                     : rival == null ? MoveOutLogic.Launch(plans.Locked(now), ready, now >= plans.NextAttackAllowed, moveOut, push, needLook)
                     : RivalLaunch(tallyB.power, enemyKnown, supply, idleFor, maxed, push, needLook);
            if (slip == Slip.Launch) kind = LaunchKind.None;   // mistakeRate: the moment passes unnoticed
            if (brain.Enabled) BoardLaunch(kind, tallyB.power, enemyKnown, supply, idleFor, ready, moveOut, push, needLook);
            if (kind == LaunchKind.HoldForLook) RequestLook();
            else if (kind != LaunchKind.None && plans.TryLaunch(now, true, profile.attackCooldown, kind != LaunchKind.Attack))
            {
                holdSince = -1f;
                if (kind == LaunchKind.MoveOut) stats.moveOuts++;
                if (kind == LaunchKind.Push) stats.pushes++;
                if (stats.firstAttackAt < 0f) stats.firstAttackAt = now;
                if (pendingLaunch != null) stats.lastLaunch = pendingLaunch;
                homeIdle.Reset();
                tallyA.Clear();
                int going = home.Count - AIKnobs.ShareOf(home.Count, profile.homeGuardShare), k = 0;
                foreach (var u in home) if (k++ >= home.Count - going) tallyA.Add(u.def, u.hp);   // the units that leave (the guard stays)
                attackAim = PickAttackTarget(Centroid(home), tallyA.power);
                attackTarget = noise.Misclick(noiseRng, attackAim);
                if (brain.Enabled) RecordLaunch(kind, tallyB.power, enemyKnown, supply, idleFor, ready, moveOut, push);
                // homeGuardShare stays home; flankShare goes at a second target (both 0 by default: everyone goes)
                int guard = AIKnobs.ShareOf(home.Count, profile.homeGuardShare);
                int flank = AIKnobs.ShareOf(home.Count - guard, profile.flankShare);
                Vector3? second = flank > 0 ? SecondTarget(attackAim, Centroid(home)) : null;
                if (second.HasValue) { flankAt = second.Value; stats.flanks++; } else flank = 0;
                int n = 0;
                foreach (var u in home)
                {
                    if (n++ < guard) continue;
                    // the flank is its own group (FlankTick), so the main attack is judged on its own fight
                    bool flanker = flank-- > 0;
                    if (flanker) { if (flankerSet.Add(u)) flankers.Add(u); } else AddAttacker(u);
                    var to = flanker ? flankAt : attackTarget;
                    if (profile.gateOffense && SendThroughGate(u, to)) continue;
                    u.AttackMoveTo(to);
                }
                home.Clear();
                attackSupply = Mathf.Min(attackSupply + profile.attackSupplyStep, profile.maxAttackSupply);
                return;
            }
            if (holdSurge)
            {
                if (!contestingSurge && brain.Enabled) brain.Record(now, "surge", "hold the Seam Surge", 0f, "home army " + supply + " supply, power " + N(homePower) + " vs " + N(enemyKnown));
                contestingSurge = true;
                int guard = AIKnobs.ShareOf(home.Count, profile.homeGuardShare), n = 0;
                foreach (var u in home)
                {
                    bool guarding = n++ < guard;
                    var to = guarding ? rally : surge.Position;
                    // the capture radius as slack: crowding spreads a big army, and anyone inside it already holds the node
                    float slack = guarding ? 12f : rules.radius;
                    if (u.IsIdle && Unit.Dist2D(u.Pos, to) > slack) u.AttackMoveTo(to);
                }
                return;
            }
            contestingSurge = false;
            foreach (var u in home)
                if (u.IsIdle && Unit.Dist2D(u.Pos, rally) > 12f) u.AttackMoveTo(rally);
        }

        bool contestingSurge;

        /// <summary>
        /// A rival's launch decision (RivalLogic): the same locks, cooldown and look-first rule as the classic AI, but
        /// attack, move out and push are scored on curves instead of fixed thresholds. Records the scores of a launch.
        /// </summary>
        string pendingLaunch;

        LaunchKind RivalLaunch(float power, float enemyKnown, int supply, float idleFor, bool maxed, bool pushOpen, bool needLook)
        {
            bool locked = plans.Locked(now);
            if (locked) return LaunchKind.None;
            float ratio = Mathf.Max(0.01f, profile.attackPowerRatio);
            float edge = enemyKnown > 0f ? power / enemyKnown / ratio : 2f;
            var s = RivalLogic.Score(rival, edge, supply / (float)Mathf.Max(1, attackSupply), idleFor / Mathf.Max(1f, profile.idleMoveOut),
                                     supply >= profile.moveOutSupply, supply >= profile.moveOutMinSupply, pushOpen, profile.moveOutRatio / ratio,
                                     Jitter(), Jitter(), Jitter());
            // moodSwing: desperate or cocky, it accepts worse odds
            int armySupply = 0;
            foreach (var u in army) armySupply += u.def.supply;
            float mood = AIKnobs.Mood(armySupply, enemyArmy.supply, completeBases, intel.KnownBases);
            stats.mood = AIKnobs.MoodName(mood);
            s.hold = Mathf.Max(0f, s.hold - AIKnobs.MoodHoldDrop(mood, profile.moodSwing));
            var kind = RivalLogic.Decide(s, false, now >= plans.NextAttackAllowed, maxed && supply >= 10, needLook);
            // the scores behind it, logged once the launch really happens (a slip or the plan can still stop it)
            pendingLaunch = kind != LaunchKind.None && kind != LaunchKind.HoldForLook ? kind.ToString().ToLowerInvariant() + " at " + now.ToString("0") + ": " + s : null;
            return kind;
        }

        float Jitter() => (float)(rng.NextDouble() * 2.0 - 1.0);

        /// <summary>
        /// Where an attack goes. The classic AI takes PickTarget (the nearest known structure). A rival scores every
        /// known enemy structure (RivalLogic.TargetScore): bases over production over turrets, outlying bases more for an
        /// economy raider, guarded ones less, near ones more. With nothing known it searches like the classic AI.
        /// </summary>
        Vector3 PickAttackTarget(Vector3 from, float ours)
        {
            if (rival == null) return PickTarget(from);
            intel.CopyStructures(knownStructures);
            if (knownStructures.Count == 0) return PickTarget(from);
            // their main: the known base farthest from ours; any other base counts as outlying
            Vector3 theirMain = default; float farthest = -1f;
            foreach (var k in knownStructures)
                if (k.def.dropOff) { float d = Unit.Dist2D(k.pos, homePos); if (d > farthest) { farthest = d; theirMain = k.pos; } }
            // ours: the power of the group going (the units leaving home at launch, the attack force once out)
            bool attacking = plans.Plan == ArmyPlan.Attack && attackers.Count > 0;
            int best = -1, second = -1; float bestScore = float.MinValue, secondScore = float.MinValue;
            for (int i = 0; i < knownStructures.Count; i++)
            {
                var k = knownStructures[i];
                bool outlying = k.def.dropOff && farthest >= 0f && Unit.Dist2D(k.pos, theirMain) > 10f;
                float guard = intel.DefenceNear(k.pos, profile.enemyFightRadius, 10f, foeTurretBonus);
                float score = RivalLogic.TargetScore(rival, k.def.dropOff, outlying, k.def.IsTurret, Unit.Dist2D(from, k.pos), guard, ours,
                                                     attacking && Unit.Dist2D(k.pos, attackAim) < 3f)
                              * AIKnobs.GrudgeFactor(profile.grudge, Unit.Dist2D(k.pos, hurtAt), now - hurtTime);
                if (score > bestScore) { second = best; secondScore = bestScore; bestScore = score; best = i; }
                else if (score > secondScore) { secondScore = score; second = i; }
            }
            if (brain.Enabled)
                brain.Board("target", knownStructures[best].def.name + " " + bestScore.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                                      (second >= 0 ? " over " + knownStructures[second].def.name + " " + secondScore.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : ""));
            return knownStructures[best].pos;
        }

        /// <summary>
        /// flankShare: a second known enemy structure at least 15 away from the main target, the nearest such to the army;
        /// else none (no flank: a flank never walks to an empty site).
        /// </summary>
        Vector3? SecondTarget(Vector3 aim, Vector3 from)
        {
            intel.CopyStructures(knownStructures);
            int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < knownStructures.Count; i++)
            {
                var p = knownStructures[i].pos;
                if (Unit.Dist2D(p, aim) < 15f) continue;
                float d = Unit.Dist2D(p, from);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best >= 0 ? knownStructures[best].pos : (Vector3?)null;
        }

        /// <summary>
        /// gateOffense: an attacker whose walk to the fight is long goes in at our near Gate Anchor and out at the far
        /// one when that saves enough of the walk (GatePlanner). Once out it is idle, and AttackTick sends it on.
        /// </summary>
        bool SendThroughGate(Unit u, Vector3 to)
        {
            if (f.gate == null || u.InGate || u.Anchored || u.order == OrderType.Transit) return false;
            Building a = null;
            foreach (var b in myBuildings) if (b.IsGate && b.Working && b.GatePartner != null) { a = b; break; }
            if (a == null) return false;
            Building entry = a, exit = a.GatePartner;
            if (Unit.Dist2D(entry.Center, to) < Unit.Dist2D(exit.Center, to)) (entry, exit) = (exit, entry);
            float walk = Unit.Dist2D(u.Pos, to);
            float via = Unit.Dist2D(u.Pos, entry.Center) + Unit.Dist2D(exit.Center, to);
            if (!GatePlanner.ShouldTransit(walk, via)) return false;
            u.Transit(entry);
            stats.transits++;
            return true;
        }

        /// <summary>
        /// The flank (flankShare): its own small fight at the second target. It joins the main attack when its fight is
        /// lost or over (no enemy near and mostly idle), and comes home when the main attack ends.
        /// </summary>
        void FlankTick()
        {
            if (plans.Plan != ArmyPlan.Attack)
            {
                foreach (var u in flankers) u.MoveTo(rally);
                flankers.Clear(); flankerSet.Clear();
                return;
            }
            Vector3 c = Centroid(flankers);
            tallyA.Clear(); tallyB.Clear();
            int idle = 0;
            // a unit inside a gate reads idle; only those idle near the flank target have finished
            foreach (var u in flankers) { tallyA.Add(u.def, u.hp); if (u.IsIdle && !u.InGate && Unit.Dist2D(u.Pos, flankAt) < 8f) idle++; }
            AddSeenEnemies(tallyB, c, profile.enemyFightRadius);
            bool lost = profile.fightPredictor ? Predict(tallyA.power, tallyB.power, out _) == FightCall.Retreat
                                               : RetreatLogic.ShouldRetreat(tallyA.power, tallyB.power, AIKnobs.RetreatRatio(profile.retreatRatio, profile.salvageTrades, f.salvageShare));
            bool done = tallyB.power <= 0f && idle * 2 >= flankers.Count;   // idle: arrived at flankAt (see the count above)
            if (!lost && !done)
            {
                foreach (var u in flankers) if (u.IsIdle) u.AttackMoveTo(flankAt);
                return;
            }
            foreach (var u in flankers) { AddAttacker(u); u.AttackMoveTo(attackTarget); }
            flankers.Clear(); flankerSet.Clear();
        }

        void Defend()
        {
            tallyB.Clear();
            foreach (var u in home) tallyB.Add(u.def, u.hp);
            // call the attack home if the base can't hold on its own
            if (plans.ShouldRecall(attackers.Count, threatPower, tallyB.power))
            {
                if (brain.Enabled) brain.Record(now, "defend", "recall the attack", 0f, "home " + N(tallyB.power) + " vs threat " + N(threatPower));
                foreach (var u in attackers) { u.AttackMoveTo(threatAt); home.Add(u); }
                ClearAttackers();
                plans.Recall();
            }
            ReinforceThroughGate();
            foreach (var u in home)
                if (u.IsIdle || u.order == OrderType.Move || u.order == OrderType.AttackMove && u.target == null && Unit.Dist2D(u.destination, threatAt) > 10f)
                    u.AttackMoveTo(threatAt);
        }

        /// <summary>
        /// Gate Anchors: with a linked pair and the fight near one of them, units far from it go in at the other anchor
        /// when that saves a long walk (GatePlanner). Once out they are idle, and Defend sends them at the threat.
        /// </summary>
        void ReinforceThroughGate()
        {
            if (f.gate == null) return;
            Building entry = null, exit = null;
            foreach (var b in myBuildings)
            {
                if (!b.IsGate || !b.Working || b.GatePartner == null) continue;
                exit = b; entry = b.GatePartner;
                break;
            }
            if (exit == null) return;
            if (Unit.Dist2D(entry.Center, threatAt) < Unit.Dist2D(exit.Center, threatAt)) (entry, exit) = (exit, entry);
            if (Unit.Dist2D(exit.Center, threatAt) > 18f) return;   // the fight isn't at an anchor
            foreach (var u in home)
            {
                // only units free to go: idle or walking. Not braced Gantries (Brace keeps them on Hold), units on Hold,
                // fighting or using an ability, and never one already on a trip, so each trip is ordered and counted once
                if (u.InGate || u.Anchored || u.order != OrderType.Idle && u.order != OrderType.Move) continue;
                float walk = Unit.Dist2D(u.Pos, threatAt);
                float via = Unit.Dist2D(u.Pos, entry.Center) + Unit.Dist2D(exit.Center, threatAt);
                if (GatePlanner.ShouldTransit(walk, via)) { u.Transit(entry); stats.transits++; }
            }
        }

        // H5: when the attack started holding ground (-1: not holding), and the longest a stand-off lasts
        float holdSince = -1f;
        const float HoldLimit = 20f;

        void AttackTick()
        {
            if (attackers.Count == 0) { hurtAt = attackAim; hurtTime = now; plans.AttackSpent(now, profile.attackCooldown); return; }
            Vector3 c = Centroid(attackers);
            tallyA.Clear(); tallyB.Clear();
            foreach (var u in attackers) if (Unit.Dist2D(u.Pos, c) < profile.fightRadius) tallyA.Add(u.def, u.hp);
            AddSeenEnemies(tallyB, c, profile.enemyFightRadius);
            // faction know-how: inside our resonance field we hit harder; salvage pays back what a trade costs
            float ourPower = AIKnobs.FieldPower(tallyA.power, profile.fieldFighting, profile.fieldFighting && w.InField(me, c), f.fieldDamageBonus);
            float retreatRatio = AIKnobs.RetreatRatio(profile.retreatRatio, profile.salvageTrades, f.salvageShare);
            // H5 (fightPredictor): retreat on the predicted odds, and hold ground (no new target) while the odds are only even
            float odds = 0f;
            // nothing of theirs near the attack: press on (the group may just be strung out after a gate)
            var call = profile.fightPredictor && tallyB.power > 0f ? Predict(ourPower, tallyB.power, out odds) : FightCall.Commit;
            if (call != FightCall.Hold) holdSince = -1f;
            else if (holdSince < 0f) holdSince = now;
            else if (now - holdSince > HoldLimit) call = odds < 0.5f ? FightCall.Retreat : FightCall.Commit;   // a stand-off ends one way or the other
            bool beaten = profile.fightPredictor ? call == FightCall.Retreat : RetreatLogic.ShouldRetreat(ourPower, tallyB.power, retreatRatio);
            if (brain.Enabled && profile.fightPredictor)
                brain.Board("fight", call.ToString().ToLowerInvariant() + ": win " + Pct(odds) + ", keep " + Pct(FightPredictor.Survivors(ourPower, tallyB.power)) + " (power " + N(ourPower) + " vs " + N(tallyB.power) + ")");
            if (beaten && plans.StartRetreat(now, profile.reattackLock))
            {
                if (brain.Enabled)
                    brain.Record(now, "retreat", "pull back", 0f,
                                 profile.fightPredictor ? "win " + Pct(odds) + " < " + Pct(FightPredictor.RetreatBar(profile.predictRetreat, profile.salvageTrades, f.salvageShare))
                                                        : "power " + N(ourPower) + " < enemy " + N(tallyB.power) + " x " + N(retreatRatio),
                                 new[] { new BrainOption("fight on", profile.fightPredictor ? odds : ourPower / Mathf.Max(0.01f, tallyB.power),
                                                         profile.fightPredictor ? "power " + N(ourPower) + " vs " + N(tallyB.power) : "needs power ratio " + N(retreatRatio)) });
                hurtAt = attackAim; hurtTime = now;   // grudge: remember where it went wrong
                foreach (var u in attackers) u.MoveTo(rally);
                return;
            }
            if (call != FightCall.Hold)   // always Commit with the predictor off
            {
                attackAim = PickAttackTarget(c, ourPower);
                attackTarget = noise.Misclick(noiseRng, attackAim);
                foreach (var u in attackers) if (u.IsIdle) u.AttackMoveTo(attackTarget);
            }
            else foreach (var u in attackers) if (u.IsIdle && Unit.Dist2D(u.Pos, c) > profile.fightRadius) u.AttackMoveTo(c);   // holding: stragglers close up
            // reinforcements gathered at home join the push (all but the home guard, if any)
            int keep = AIKnobs.ShareOf(army.Count, profile.homeGuardShare);
            if (profile.difficulty != Difficulty.Easy && !threat && home.Count - keep >= 4)
            {
                int n = 0;
                foreach (var u in home)
                {
                    if (n++ < keep) continue;
                    AddAttacker(u);
                    if (!(profile.gateOffense && SendThroughGate(u, c))) u.AttackMoveTo(c);
                }
                if (keep == 0) home.Clear(); else home.RemoveRange(keep, home.Count - keep);
            }
        }

        void RetreatTick()
        {
            bool regrouped = attackers.Count == 0 || Unit.Dist2D(Centroid(attackers), rally) < 12f;
            if (plans.FinishRetreat(now, regrouped, profile.retreatTimeout))
            {
                foreach (var u in attackers) home.Add(u);
                ClearAttackers();
                return;
            }
            foreach (var u in attackers) if (u.IsIdle) u.MoveTo(rally);
        }

        void AddSeenEnemies(ArmyTally t, Vector3 c, float radius)
        {
            foreach (var e in seenUnits) if (!e.IsWorker && Unit.Dist2D(e.Pos, c) < radius) t.Add(e.def, e.hp);
            foreach (var b in seenBuildings) if (b.def.IsTurret && b.complete && Unit.Dist2D(b.Center, c) < radius) t.AddTurret(b.def, b.hp, b.Range - b.def.range);   // the faction's reach plus a fortress keystone
        }

        // ---------- Brain log (H1) ----------

        /// <summary>Why the home army is or isn't going out right now: the live board's "launch" line.</summary>
        void BoardLaunch(LaunchKind kind, float power, float enemyKnown, int supply, float idleFor, bool ready, bool moveOut, bool push, bool needLook)
        {
            string why = kind == LaunchKind.HoldForLook ? "looking first" : plans.Locked(now) ? LockReason() : LaunchWhy(power, enemyKnown, supply, idleFor);
            brain.Board("launch", (kind == LaunchKind.None ? "hold" : kind.ToString().ToLowerInvariant()) + ": " + why);
        }

        string LockReason() =>
            plans.Defending ? "defending" : plans.Plan != ArmyPlan.Build ? plans.Plan.ToString().ToLowerInvariant() + " under way"
            : now < plans.FirstAttackTime ? "first attack at " + BrainDecision.Clock(plans.FirstAttackTime)
            : "regrouping until " + BrainDecision.Clock(plans.RetreatLockUntil);

        string LaunchWhy(float power, float enemyKnown, int supply, float idleFor) =>
            "power " + N(power) + " vs known " + N(enemyKnown) + ", supply " + supply + "/" + attackSupply + ", idle " + N(idleFor) + "/" + N(profile.idleMoveOut) + "s";

        /// <summary>A launch, with the launch kinds that didn't apply and why (the rival's scores when a rival decided).</summary>
        void RecordLaunch(LaunchKind kind, float power, float enemyKnown, int supply, float idleFor, bool ready, bool moveOut, bool push)
        {
            var others = new List<BrainOption>(3);
            float need = enemyKnown * profile.attackPowerRatio;
            if (kind != LaunchKind.Attack) others.Add(new BrainOption("attack", ready ? 1f : 0f, ready ? "ready" : supply < attackSupply ? "supply " + supply + "/" + attackSupply : "power " + N(power) + " < " + N(need)));
            if (kind != LaunchKind.MoveOut) others.Add(new BrainOption("move out", moveOut ? 1f : 0f, moveOut ? "due" : "idle " + N(idleFor) + "/" + N(profile.idleMoveOut) + "s"));
            if (kind != LaunchKind.Push) others.Add(new BrainOption("push", push ? 1f : 0f, push ? "open" : "no won defence lately"));
            string why = profile.strategyLayer ? "attack stance [" + stance.Confidence + "], " + LaunchWhy(power, enemyKnown, supply, idleFor)
                       : rival != null && pendingLaunch != null ? pendingLaunch : LaunchWhy(power, enemyKnown, supply, idleFor);
            brain.Record(now, "launch", kind.ToString().ToLowerInvariant() + " at " + TargetName(attackAim), 0f, why, others.ToArray());
        }

        readonly List<EnemyIntel.KnownStructure> nameScratch = new List<EnemyIntel.KnownStructure>();

        /// <summary>A known enemy structure at a point, by name ("their Hub"), or the grid cell searched.</summary>
        string TargetName(Vector3 p)
        {
            intel.CopyStructures(nameScratch);   // its own list: logging leaves knownStructures alone
            foreach (var k in nameScratch) if (Unit.Dist2D(k.pos, p) < 1f) return k.def.name;
            return "(" + Mathf.RoundToInt(p.x) + "," + Mathf.RoundToInt(p.z) + ")";
        }

        // ---------- Raids ----------

        void ManageRaid()
        {
            if (raiders.Count == 0)
            {
                // H2: with the strategy layer the raid stance sends it, not the timer
                if ((profile.strategyLayer ? stance.Current != Stance.Raid : now < nextRaid) || plans.Defending || threat || !intel.TryGetBase(homePos, out var enemyBase)) return;
                foreach (var u in home) if (u.def.role == UnitRole.Raider && raiders.Count < profile.raidSize && raiderSet.Add(u)) raiders.Add(u);
                if (raiders.Count < profile.raidMin) { ClearRaiders(); return; }
                foreach (var u in raiders) home.Remove(u);
                var node = w.FindNearestResource(enemyBase, ResourceType.Ore, 14f);
                raidPoint = node != null ? node.Pos : enemyBase;
                foreach (var u in raiders) u.AttackMoveTo(raidPoint);
                if (brain.Enabled) brain.Record(now, "raid", "raid with " + raiders.Count, 0f, node != null ? "their ore line" : "their base");
                stats.raids++;
                raidStarted = now;
                lastRaidAt = now;
                nextRaid = now + profile.harassInterval;
                return;
            }
            Vector3 c = Centroid(raiders);
            tallyA.Clear(); tallyB.Clear();
            foreach (var u in raiders) tallyA.Add(u.def, u.hp);
            AddSeenEnemies(tallyB, c, profile.raidRadius);
            if (raiders.Count < 2 || now - raidStarted > profile.raidTimeLimit || RetreatLogic.ShouldRetreat(tallyA.power, tallyB.power, 1f))
            {
                if (brain.Enabled)
                    brain.Record(now, "raid", "raiders home", 0f, raiders.Count < 2 ? "too few left" : now - raidStarted > profile.raidTimeLimit ? "time up" : "power " + N(tallyA.power) + " < " + N(tallyB.power));
                foreach (var u in raiders) u.MoveTo(rally);
                ClearRaiders();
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

        // ---------- Micro ----------

        bool EnemyNear(Vector3 p, float r)
        {
            foreach (var e in seenUnits) if (e.alive && !e.IsWorker && Unit.Dist2D(p, e.Pos) < r) return true;
            return false;
        }

        void Micro()
        {
            // hurt units stay home until healed or the fight near them is over
            for (int i = pulled.Count - 1; i >= 0; i--)
            {
                var u = pulled[i];
                if (u == null || !u.alive) { pulledSet.Remove(u); pulled.RemoveAt(i); pulledAt.RemoveAt(i); continue; }
                if (MicroLogic.ReleasePulledBack(u.hp, u.maxHp, now - pulledAt[i], EnemyNear(u.Pos, profile.raidRadius), profile.pullBackMinSeconds))
                { pulledSet.Remove(u); pulled.RemoveAt(i); pulledAt.RemoveAt(i); continue; }
                if (u.IsIdle && Unit.Dist2D(u.Pos, rally) > 6f) u.MoveTo(rally);
            }
            if (seenUnits.Count == 0) return;
            foreach (var u in army)
            {
                // a unit on its way to (or inside) a Gate Anchor keeps its trip: gate dispatch and pull-back agree
                if (pulledSet.Contains(u) || raiderSet.Contains(u) || u.order == OrderType.Move || u.order == OrderType.Transit || u.InGate) continue;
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
                if (profile.pullBackHurt && MicroLogic.ShouldPullBack(u.hp, u.maxHp, threatened, profile.pullBackHp))
                {
                    if (attackerSet.Remove(u)) attackers.Remove(u);
                    if (flankerSet.Remove(u)) flankers.Remove(u);   // pulled back: no longer the flank's to send on
                    u.MoveTo(rally);
                    pulled.Add(u); pulledAt.Add(now); pulledSet.Add(u);
                    continue;
                }
                if (profile.focusFire && best != null && u.target != best) u.Attack(best);
            }
        }

        void AllIn()
        {
            Vector3 from = homePos;
            foreach (var u in w.units) if (u.owner == me && u.alive) { from = u.Pos; break; }
            var t = PickTarget(from);
            foreach (var u in w.units) if (u.owner == me && u.alive && BaseRecovery.AllInTakes(u.order, u.Anchored)) u.AttackMoveTo(t);
        }

        /// <summary>
        /// The nearest enemy structure we know of; else a far base site we haven't looked at lately; else the last enemy
        /// units we saw; else the site we have gone longest without seeing.
        /// </summary>
        Vector3 PickTarget(Vector3 from)
        {
            if (intel.TryNearestStructure(from, out var s)) return s;
            int pick = -1; float best = -1f;
            for (int i = 0; i < sites.Count; i++)
            {
                if (now - siteSeenAt[i] < profile.siteStaleness) continue;
                float d = Unit.Dist2D(sites[i], homePos);
                if (d > best) { best = d; pick = i; }
            }
            if (pick >= 0) return sites[pick];
            if (intel.TryNearestUnit(from, out var u)) return u;
            float oldest = float.MaxValue;
            for (int i = 0; i < sites.Count; i++) if (siteSeenAt[i] < oldest) { oldest = siteSeenAt[i]; pick = i; }
            return pick >= 0 ? sites[pick] : MapCenter();
        }

        /// <summary>Where we think the enemy lives: a base we have seen, else the base site farthest from ours.</summary>
        Vector3? EnemyHome()
        {
            if (intel.TryGetBase(homePos, out var b)) return b;
            if (foeIsACamp && intel.TryNearestStructure(homePos, out var camp)) return camp;
            int far = -1; float farD = -1f;
            for (int i = 0; i < sites.Count; i++)
            {
                float d = Unit.Dist2D(sites[i], homePos);
                if (d > farD) { farD = d; far = i; }
            }
            return far >= 0 ? sites[far] : (Vector3?)null;
        }
    }
}
