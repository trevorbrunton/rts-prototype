using UnityEngine;

namespace RTS
{
    public enum ArmyPlan { Build, Attack, Retreat }
    public enum FoundationAction { Wait, SendWorker, Cancel }
    public enum NoBaseAction { WaitForBase, RebuildBase, AllIn }
    public enum ScoutProgress { Travelling, Arrived, Failed }

    /// <summary>
    /// The main army's cycle: build up, attack, retreat to regroup, build up again. Defending the base is a separate flag,
    /// so a threat at home never cancels a retreat or resets the attack timers.
    /// </summary>
    public sealed class ArmyPlanMachine
    {
        static readonly string[] Names = { "build", "attack", "retreat" };

        public ArmyPlan Plan { get; private set; } = ArmyPlan.Build;
        public bool Defending { get; private set; }
        public float NextAttackAllowed;
        public float RetreatStarted { get; private set; } = -1f;
        /// <summary>No attack of any kind before this (the profile's first attack time).</summary>
        public readonly float FirstAttackTime;
        /// <summary>After a retreat no attack, not even a push, before this.</summary>
        public float RetreatLockUntil { get; private set; } = -1f;
        /// <summary>When the last real defence of the base ended (-1: none yet). See ThreatLogic.IsReal.</summary>
        public float DefenceEndedAt { get; private set; } = -1f;
        int defencePeakSupply;   // the most enemy supply seen at home during the current defence
        public int Attacks { get; private set; }
        public int Retreats { get; private set; }
        public int Defences { get; private set; }

        public ArmyPlanMachine(float firstAttackTime) { NextAttackAllowed = firstAttackTime; FirstAttackTime = firstAttackTime; }

        /// <summary>
        /// Threat at home on or off, with the enemy supply in it. <paramref name="now"/> (when given) records when a
        /// defence ends, but only a real one (its peak passed ThreatLogic.IsReal): a lone passing fighter is no win to
        /// push on from.
        /// </summary>
        public void SetThreat(bool threat, float now = -1f, int threatSupply = 0)
        {
            if (threat && !Defending) { Defences++; defencePeakSupply = 0; }
            if (threat) defencePeakSupply = Mathf.Max(defencePeakSupply, threatSupply);
            if (!threat && Defending && now >= 0f && ThreatLogic.IsReal(defencePeakSupply)) DefenceEndedAt = now;
            Defending = threat;
        }

        /// <summary>
        /// Launch the attack. <paramref name="skipCooldown"/> (pressing on after a won fight, or moving out after idling
        /// longer than a cooldown) skips the attack cooldown, but never the first attack time or the lock after a retreat.
        /// </summary>
        public bool TryLaunch(float now, bool ready, float cooldown, bool skipCooldown = false)
        {
            if (Plan != ArmyPlan.Build || Defending || !ready || now < FirstAttackTime || now < RetreatLockUntil) return false;
            if (!skipCooldown && now < NextAttackAllowed) return false;
            Plan = ArmyPlan.Attack;
            Attacks++;
            NextAttackAllowed = now + cooldown;
            return true;
        }

        /// <summary>No launch of any kind now: before the first attack time, in the lock after a retreat, defending, or not building up.</summary>
        public bool Locked(float now) => Plan != ArmyPlan.Build || Defending || now < FirstAttackTime || now < RetreatLockUntil;

        public bool StartRetreat(float now, float reattackLock)
        {
            if (Plan != ArmyPlan.Attack) return false;
            Plan = ArmyPlan.Retreat;
            Retreats++;
            RetreatStarted = now;
            RetreatLockUntil = now + reattackLock;
            NextAttackAllowed = Mathf.Max(NextAttackAllowed, now + reattackLock);
            return true;
        }

        public bool FinishRetreat(float now, bool regrouped, float timeout)
        {
            if (Plan != ArmyPlan.Retreat || !regrouped && now - RetreatStarted <= timeout) return false;
            Plan = ArmyPlan.Build;
            return true;
        }

        /// <summary>
        /// Call the attack home to defend: home can't hold the threat on its own. Only a live attack is recalled;
        /// a retreating force is already heading home and keeps its retreat.
        /// </summary>
        public bool ShouldRecall(int attackers, float threatPower, float homePower) =>
            Plan == ArmyPlan.Attack && attackers > 0 && threatPower > homePower * 0.8f;

        /// <summary>The attack force was called home to defend. A retreat is left alone.</summary>
        public void Recall() { if (Plan == ArmyPlan.Attack) Plan = ArmyPlan.Build; }

        /// <summary>Everyone in the attack died.</summary>
        public void AttackSpent(float now, float cooldown)
        {
            Plan = ArmyPlan.Build;
            NextAttackAllowed = Mathf.Max(NextAttackAllowed, now + cooldown * 0.5f);
        }

        public string Label(bool saving) => Defending ? "defend" : Plan == ArmyPlan.Build && saving ? "expand" : Names[(int)Plan];
    }

    public static class ConstructionLogic
    {
        /// <summary>What to do with one of our unfinished structures this think.</summary>
        public static FoundationAction ForFoundation(bool hasBuilder, bool workerFree, float stalledFor, float giveUpAfter)
        {
            if (stalledFor >= giveUpAfter) return FoundationAction.Cancel;
            return !hasBuilder && workerFree ? FoundationAction.SendWorker : FoundationAction.Wait;
        }

        /// <summary>
        /// How suitable a worker is to build: its distance, with workers carrying cargo used only when nobody
        /// empty-handed is free (with no drop-off left they could never unload). Infinity: already building.
        /// </summary>
        public static float BuilderCost(float distance, bool building, bool loaded) =>
            building ? float.PositiveInfinity : loaded ? distance + 10000f : distance;
    }

    /// <summary>When enemies near our structures add up to an attack rather than a scout or a passing raider.</summary>
    public static class ThreatLogic
    {
        /// <summary>Enemy supply at home that counts as a real attack (one heavy is 3).</summary>
        public const int RealSupply = 4;

        public static bool IsReal(int threatSupply) => threatSupply >= RealSupply;
    }

    public static class BaseRecovery
    {
        /// <summary>No finished main base left: wait for one going up, rebuild one, or throw everything at the enemy.</summary>
        public static NoBaseAction WhenNoBase(int pendingBases, int workers, float ore, float flux, BuildingDef hq)
        {
            if (workers <= 0) return NoBaseAction.AllIn;
            if (pendingBases > 0) return NoBaseAction.WaitForBase;
            return ore >= hq.ore && flux >= hq.flux ? NoBaseAction.RebuildBase : NoBaseAction.AllIn;
        }

        /// <summary>
        /// True once the scenario has put us on the map: we had a base, or we own anything at all. A controller
        /// made afresh after loading a save never saw a base, but may still have workers or foundations to act with.
        /// </summary>
        public static bool Placed(bool started, int units, int buildings) => started || units > 0 || buildings > 0;

        /// <summary>
        /// Our only base is being overrun: a real attack (ThreatLogic.IsReal) and the base badly hurt, or facing more
        /// than twice what defends it (<paramref name="homePower"/>: our army near the fight plus our turrets there).
        /// </summary>
        public static bool Overrun(int completeBases, bool threat, float mainHpFraction, float threatPower, int threatSupply, float homePower) =>
            completeBases == 1 && threat && ThreatLogic.IsReal(threatSupply) && (mainHpFraction < 0.6f || threatPower > homePower * 2f);

        /// <summary>
        /// Units the all-in (re)orders on each think: idle ones, and unanchored ones left on Hold (an anchor's Hold that
        /// survived unanchoring, or an old save's). Anchored units wait for ReleaseAnchors; busy ones keep their orders.
        /// </summary>
        public static bool AllInTakes(OrderType order, bool anchored) =>
            order == OrderType.Idle || order == OrderType.Hold && !anchored;

        /// <summary>
        /// Overrun and no new main base placed yet: keep the price of one in the bank instead of spending it on units
        /// that won't save this one. That includes the walk to the site (saving for a trip gives way under attack, see
        /// ExpansionPlanner.MaySpend); once the foundation is down the money is spent. An evacuation trip under way
        /// (<paramref name="evacuating"/>) keeps it even if the base stops counting as overrun (defenders came back):
        /// the attack may go on, and the trip still has the HQ to pay for. Ordinary expansions are unaffected.
        /// </summary>
        public static bool KeepRebuildFunds(bool overrun, int pendingBases, bool evacuating = false) =>
            (overrun || evacuating) && pendingBases == 0;

        /// <summary>
        /// Our only base is overrun and we can pay for another: send a worker to start one elsewhere now, while there
        /// are still workers alive to get away. Asked only while no worker is already walking to a site.
        /// </summary>
        public static bool EvacuateNow(int pendingBases, bool overrun, float ore, BuildingDef hq, int workers) =>
            overrun && pendingBases == 0 && ore >= hq.ore && workers > 0;

        /// <summary>
        /// Moorings: our only base is overrun and it can cast off, so fly it to a safer site instead of sending a worker
        /// to build a new one. Not while it is already moving, with nowhere to go, or again within MooringTuning.RelocateGap.
        /// </summary>
        public static bool RelocateNow(bool canLift, bool overrun, bool relocating, bool siteFound, float now, float lastRelocation) =>
            canLift && overrun && !relocating && siteFound && now - lastRelocation >= MooringTuning.RelocateGap;

        /// <summary>
        /// Where to rebuild: the site the strict pass found, else, only with no base left at all, the relaxed pass
        /// (sites ruled out by recent failures or enemies nearby). An evacuation never walks into those.
        /// </summary>
        public static int RebuildSite(int strictPick, bool noBaseLeft, System.Func<int> relaxedPick) =>
            strictPick >= 0 ? strictPick : noBaseLeft ? relaxedPick() : -1;

        /// <summary>
        /// With no base left, cancel queued units and research (refunded in full) for a new one: only when someone can
        /// build it, none is underway, the bank is short, cancelling covers it and there is a site to build on.
        /// </summary>
        public static bool ShouldRaiseFunds(int builders, bool rebuildUnderway, float ore, float queued, BuildingDef hq, bool siteFound) =>
            siteFound && builders > 0 && !rebuildUnderway && ore < hq.ore && CanRaise(ore, queued, hq);

        /// <summary>With no base left, cancelling queued units (refunded in full) would pay for a new one.</summary>
        public static bool CanRaise(float banked, float queued, BuildingDef hq) => banked + queued >= hq.ore;

        /// <summary>Workers that could rebuild: those at work, the one walking to a site and a worker out scouting.</summary>
        public static int Builders(int workers, bool expandBuilder, bool workerScout) =>
            workers + (expandBuilder ? 1 : 0) + (workerScout ? 1 : 0);
    }

    /// <summary>When the computer sends a unit through its Gate Anchors.</summary>
    public static class GatePlanner
    {
        /// <summary>A walk shorter than this is walked.</summary>
        public const float MinWalk = 30f;

        /// <summary>
        /// Send a unit through the anchors when its walk to the fight is long (<paramref name="walk"/>) and the way through
        /// them (to the near anchor, then from the far one to the fight: <paramref name="viaGate"/>) is under 60% of it.
        /// </summary>
        public static bool ShouldTransit(float walk, float viaGate) => walk >= MinWalk && viaGate < walk * 0.6f;
    }

    public static class ScoutLogic
    {
        /// <summary>A point a scout failed to reach is left alone for this long.</summary>
        public const float FailedLookSeconds = 45f;

        /// <summary>
        /// A scout killed on its way counts as a look that failed, for longer than one that stopped short: something
        /// out there kills lone scouts, so a held attack goes on what we know (the army itself is the next look) instead
        /// of feeding it another single unit.
        /// </summary>
        public const float LostLookSeconds = 120f;

        /// <summary>Units at least this share of the fastest one's speed count as fast enough; the cheapest of those scouts.</summary>
        public const float ScoutSpeedShare = 0.9f;

        /// <summary>
        /// Whether a unit of this speed is fast enough to scout, given the fastest unit available. The scout is then the
        /// cheapest of those (a lone slow unit dies on the way to a faster enemy's base; the old rule took the cheapest only).
        /// </summary>
        public static bool FastEnough(float speed, float maxSpeed) => speed >= maxSpeed * ScoutSpeedShare;

        /// <summary>Among fast-enough units: the cheaper, then the faster; a full tie keeps the first.</summary>
        public static bool BetterScout(float speed, float cost, float bestSpeed, float bestCost) =>
            cost < bestCost || cost == bestCost && speed > bestSpeed;

        /// <summary>
        /// How long a scout's death keeps the look at its destination marked failed: the full
        /// <see cref="LostLookSeconds"/> once it was killed past halfway there, else only <see cref="FailedLookSeconds"/>
        /// (killed near home, by a raid say, tells us little about the far point).
        /// </summary>
        public static float LostHoldSeconds(float distFromHome, float homeToTarget) =>
            homeToTarget > 0f && distFromHome >= homeToTarget * 0.5f ? LostLookSeconds : FailedLookSeconds;

        /// <summary>Where a scout is with its current waypoint. Stopping short of it means the point can't be reached.</summary>
        public static ScoutProgress Check(float distance, bool idle, float arriveRadius) =>
            distance < arriveRadius ? ScoutProgress.Arrived : idle ? ScoutProgress.Failed : ScoutProgress.Travelling;

        /// <summary>
        /// How long a finished look at a point lets a held attack go: as long as a look at their base counts as fresh
        /// news (RetreatLogic.IntelFresh), so an empty site counts for no more than a seen base would.
        /// </summary>
        public static float LookedHoldSeconds(float intelFreshness) => intelFreshness * 0.5f;

        /// <summary>
        /// Hold a ready attack to look at the enemy first only while the news is old and nobody has looked there lately.
        /// A look that arrived (even at an empty site) or failed lets the attack go on what we know, rather than wait
        /// for the same look again.
        /// </summary>
        public static bool HoldAttackForLook(bool intelFresh, LookState look) => !intelFresh && look == LookState.NotLooked;
    }

    public enum LookState { NotLooked, Arrived, Unreachable }

    /// <summary>
    /// The last look a scout finished at a point and the last one that failed, each remembered for a while.
    /// Kept apart so "arrived, nothing there", "unreachable" and "not yet looked" stay separate answers.
    /// </summary>
    public sealed class LookMemory
    {
        /// <summary>Points this close count as the same place.</summary>
        public const float SamePlace = 6f;
        /// <summary>Most looks remembered at once; the oldest is dropped first.</summary>
        public const int Capacity = 16;

        struct Look { public Vector3 at; public bool arrived; public float when, until; }

        // one entry per place, so a look somewhere else (a rescouted expansion) never erases the enemy-home look
        readonly System.Collections.Generic.List<Look> looks = new System.Collections.Generic.List<Look>(Capacity);

        public void RecordArrived(Vector3 p, float now, float holdFor) => Record(p, true, now, holdFor);
        public void RecordFailed(Vector3 p, float now, float holdFor) => Record(p, false, now, holdFor);

        void Record(Vector3 p, bool arrived, float now, float holdFor)
        {
            // the newest result at a place replaces older ones there; expired entries are dropped
            for (int i = looks.Count - 1; i >= 0; i--)
                if (now >= looks[i].until || Unit.Dist2D(looks[i].at, p) < SamePlace) looks.RemoveAt(i);
            if (looks.Count >= Capacity) looks.RemoveAt(0);
            looks.Add(new Look { at = p, arrived = arrived, when = now, until = now + holdFor });
        }

        public LookState At(Vector3? p, float now)
        {
            if (!p.HasValue) return LookState.NotLooked;
            bool found = false; Look best = default;
            foreach (var l in looks)
            {
                if (now >= l.until || Unit.Dist2D(p.Value, l.at) >= SamePlace) continue;
                if (!found || l.when > best.when) { best = l; found = true; }
            }
            return !found ? LookState.NotLooked : best.arrived ? LookState.Arrived : LookState.Unreachable;
        }
    }

    /// <summary>
    /// What one player can see right now, cell by cell. Rebuilt a few times a second from that player's units and
    /// structures, with the same circles the fog of war uses, so every player's units see by the same rules.
    /// </summary>
    public sealed class VisionMap
    {
        readonly bool[] visible;
        readonly int w, h;

        public VisionMap(int w, int h) { this.w = w; this.h = h; visible = new bool[w * h]; }

        public void Clear() => System.Array.Clear(visible, 0, visible.Length);

        public void Reveal(Vector3 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x), cy = Mathf.FloorToInt(p.z);
            int ir = Mathf.CeilToInt(r);
            float r2 = r * r;
            int y0 = Mathf.Max(0, cy - ir), y1 = Mathf.Min(h - 1, cy + ir), x0 = Mathf.Max(0, cx - ir), x1 = Mathf.Min(w - 1, cx + ir);
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - p.z;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - p.x;
                    if (dx * dx + dy * dy <= r2) visible[y * w + x] = true;
                }
            }
        }

        internal void UpdateExplored(byte[] state)
        {
            for (int i = 0; i < visible.Length; i++)
                if (visible[i]) state[i] = 2;
                else if (state[i] == 2) state[i] = 1;
        }

        public bool IsVisible(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && visible[y * w + x];
        public bool IsVisible(Vector3 p) => IsVisible(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));

        /// <summary>True when any cell of a size x size footprint is in view.</summary>
        public bool SeesRect(Vector2Int cell, int size)
        {
            for (int y = cell.y; y < cell.y + size; y++)
                for (int x = cell.x; x < cell.x + size; x++)
                    if (IsVisible(x, y)) return true;
            return false;
        }
    }
}
