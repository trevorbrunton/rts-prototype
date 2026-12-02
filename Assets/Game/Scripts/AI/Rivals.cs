using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// A rival commander: a named computer opponent with one habit a player can learn and counter. A rival sits on top
    /// of a difficulty (AIProfile.For), changes a few of its numbers, and makes three choices by utility scoring instead
    /// of fixed rules: when the army at home goes out (attack, move out or push on), which unit each structure trains,
    /// and which known enemy structure an attack goes for. No rival (null) is the classic AI, decision for decision.
    /// Everything here is plain numbers, so self-play search can tune a rival without changing its code.
    /// </summary>
    public sealed class RivalDef
    {
        public string id, name, style;
        /// <summary>The habit in one sentence, as the player would be told it before a match.</summary>
        public string habit;

        // ---- when to go out (inputs: our home army's power over the known enemy's, divided by the profile's
        // attackPowerRatio; our supply over the attack supply we are waiting for; seconds idle over idleMoveOut)
        public UtilityCurve edge, size, boredom;
        /// <summary>The score an attack must beat to launch: higher waits for better odds.</summary>
        public float holdBar = 0.5f;
        /// <summary>Desire to press on after beating off a real attack (inside the profile's push window).</summary>
        public float pushDesire = 0.6f;
        /// <summary>Each score moves by up to this much at random every think, so timing is never to the second.</summary>
        public float jitter = 0.05f;

        // ---- what to train: role weights times (the unit's counter value over the best option's) ^ counterWeight
        public float lightWeight = 1f, raiderWeight = 1f, heavyWeight = 1f;
        public float counterWeight = 1f;
        /// <summary>0 always trains the top score; higher mixes in the others more often (see Utility.SoftPick).</summary>
        public float pickTemperature = 0.1f;

        // ---- where to attack
        /// <summary>How much more an outlying base is worth than other targets (0: no preference).</summary>
        public float economyBias;
        /// <summary>How strongly known defences near a target (turrets and seen army) put it off.</summary>
        public float defenceAversion = 1f;

        /// <summary>Target values by kind: a base, other structures (production, supply), a turret.</summary>
        public float baseValue = 1f, productionValue = 0.6f, turretValue = 0.25f;

        /// <summary>Signature units (ids, any faction): each counts this much more when choosing what to train.</summary>
        public string[] signatureUnits = new string[0];
        public float signatureBonus = 0.3f;

        // ---- personality dials (-1..1; grudge and mood 0..1). Aggression, risk and patience scale the profile the
        // same way the self-play Personality does; greed sets expansion (AIKnobs.ApplyGreed).
        public float aggression, risk, patience, greed, grudge, moodSwing;

        /// <summary>Style-specific changes to the difficulty's profile (turrets, raids, research), after the dials.</summary>
        public System.Action<AIProfile> adjust;

        public float SignatureWeight(string unitId)
        {
            foreach (var id in signatureUnits) if (id == unitId) return 1f + signatureBonus;
            return 1f;
        }

        public float RoleWeight(UnitRole r) => r == UnitRole.Light ? lightWeight : r == UnitRole.Raider ? raiderWeight : r == UnitRole.Heavy ? heavyWeight : 1f;

        /// <summary>Makes this rival's changes to a difficulty's profile, which then remembers the rival.</summary>
        public void Apply(AIProfile p)
        {
            new Personality(aggression, risk, patience).Apply(p);
            AIKnobs.ApplyGreed(p, greed);
            p.grudge = Mathf.Clamp01(grudge);
            p.moodSwing = Mathf.Clamp01(moodSwing);
            // every rival knows its faction's tricks (each switch does nothing for a faction without the mechanic)
            p.gateOffense = p.fieldFighting = p.salvageTrades = true;
            adjust?.Invoke(p);
            p.rival = this;
        }

        /// <summary>A copy to tune for one match (self-play rival0.* / rival1.* lines) without touching the shared rival.
        /// Curves are copied by value; the signature list and the adjust step are shared, and never changed.</summary>
        public RivalDef Clone() => (RivalDef)MemberwiseClone();

        public override string ToString() => id;
    }

    /// <summary>The rival commanders. Names and habits are proposals until the story and the habits are approved.</summary>
    public static class Rivals
    {
        /// <summary>
        /// The Unsung (Seamkin splinter): early and often with whatever it has, rarely retreats, presses on after any
        /// won fight. Counter: wall in, hold the ramp, then punish its thin economy.
        /// </summary>
        public static readonly RivalDef Unsung = new RivalDef
        {
            id = "unsung", name = "The Unsung", style = "Rusher",
            habit = "Attacks early and often with whatever it has, and rarely retreats.",
            edge = UtilityCurve.Logistic(0.45f, 1.1f), size = UtilityCurve.Linear(0.45f, 1f), boredom = UtilityCurve.Linear(0.25f, 0.8f),
            holdBar = 0.35f, pushDesire = 0.9f, jitter = 0.08f,
            lightWeight = 1.35f, raiderWeight = 1f, heavyWeight = 0.6f, counterWeight = 0.6f, pickTemperature = 0.15f,
            economyBias = 0f, defenceAversion = 0.35f, productionValue = 0.8f,
            signatureUnits = new[] { "picket", "deckhand", "thrum" },
            aggression = 1f, risk = 0.8f, patience = -1f, greed = -0.4f, grudge = 0.3f, moodSwing = 0.8f,
            adjust = p =>
            {
                p.firstAttackTime *= 0.85f;   // with aggression 1: about 65% of the difficulty's
                p.firstAttackSupply = Mathf.Max(6, Mathf.RoundToInt(p.firstAttackSupply * 0.85f));
                p.maxBases = Mathf.Min(p.maxBases, 2);
                p.pushWindow = Mathf.Max(p.pushWindow, 30f);
                p.flankShare = 0f;
                p.reactionDelay = 0f;
            },
        };

        /// <summary>
        /// Chancellor Aurel Dane (Compact): turrets at every base, research first, heavies, then one big push when the
        /// army is large. Counter: expand and out-mine it, harass, and don't attack into the turrets.
        /// </summary>
        public static readonly RivalDef Dane = new RivalDef
        {
            id = "dane", name = "Chancellor Aurel Dane", style = "Fortress",
            habit = "Builds turrets, researches and saves up heavies, then makes one big push.",
            edge = UtilityCurve.Smooth(0.9f, 1.4f), size = UtilityCurve.Smooth(0.8f, 1.2f), boredom = UtilityCurve.Linear(0.8f, 1.6f),
            holdBar = 0.55f, pushDesire = 0.3f, jitter = 0.05f,
            lightWeight = 0.8f, raiderWeight = 0.4f, heavyWeight = 1.5f, counterWeight = 1.2f, pickTemperature = 0.08f,
            economyBias = 0f, defenceAversion = 1f, baseValue = 1.2f, turretValue = 0.4f,
            signatureUnits = new[] { "gantry", "rambarge", "bourdon" },
            aggression = -0.6f, risk = -0.6f, patience = 1f, greed = 0.2f, grudge = 0f, moodSwing = 0.3f,
            adjust = p =>
            {
                p.turretsPerBase += 1;
                p.prioritiseResearch = p.researchMaxLevel > 0;
                p.armorFirst = true;
                p.firstAttackTime += 60f;     // with the dials: about 2 minutes later than the difficulty's
                p.firstAttackSupply = Mathf.RoundToInt(p.firstAttackSupply * 1.25f);
                p.maxAttackSupply = Mathf.Max(p.maxAttackSupply, p.firstAttackSupply);
                p.pushWindow = 0f;
                p.moveOutSupply += 8;
                p.harass = false;
                p.homeGuardShare = 0.2f;
                p.mapControl = 0f;
            },
        };

        /// <summary>
        /// Captain Rhee Aldana (Drift): fast raiders on workers and outlying bases, takes bases early, backs off from even
        /// fights. Counter: turrets at the mineral line, and attack her main while the raiders are away.
        /// </summary>
        public static readonly RivalDef Rhee = new RivalDef
        {
            id = "rhee", name = "Captain Rhee Aldana", style = "Raider",
            habit = "Raids your workers and outlying bases with fast units, and backs off from even fights.",
            edge = UtilityCurve.Logistic(0.8f, 1.3f), size = UtilityCurve.Linear(0.6f, 1.1f), boredom = UtilityCurve.Linear(0.5f, 1.2f),
            holdBar = 0.45f, pushDesire = 0.5f, jitter = 0.1f,
            lightWeight = 0.9f, raiderWeight = 1.6f, heavyWeight = 0.7f, counterWeight = 0.8f, pickTemperature = 0.2f,
            economyBias = 1f, defenceAversion = 1.5f, turretValue = 0.15f,
            signatureUnits = new[] { "ringrunner", "scrapjack", "purl" },
            aggression = 0.3f, risk = -0.4f, patience = 0f, greed = 0.8f, grudge = 0.6f, moodSwing = 0.5f,
            adjust = p =>
            {
                p.harass = true;
                p.harassTime = p.harassTime > 0f ? Mathf.Min(p.harassTime, 200f) : 200f;
                p.harassInterval = p.harassInterval > 0f ? Mathf.Min(p.harassInterval, 70f) : 70f;
                p.raidSize = 5;
                p.maxBases = Mathf.Min(p.maxBases, 3);
                p.flankShare = 0.3f;
                p.mapControl = 0.5f;
            },
        };

        public static readonly RivalDef[] All = { Unsung, Dane, Rhee };

        /// <summary>A rival by id; null for "classic", "none" or empty (the classic AI). Unknown ids throw.</summary>
        public static RivalDef ById(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "classic" || id == "none") return null;
            foreach (var r in All) if (r.id == id) return r;
            throw new System.ArgumentException("unknown rival '" + id + "' (classic, " + string.Join(", ", Ids()) + ")");
        }

        public static IEnumerable<string> Ids() { foreach (var r in All) yield return r.id; }
    }

    /// <summary>The scores a rival weighs when its army is at home, for logs and tests.</summary>
    public struct LaunchScores
    {
        public float attack, moveOut, push, hold;

        public override string ToString() =>
            "attack=" + F(attack) + " moveOut=" + F(moveOut) + " push=" + F(push) + " hold=" + F(hold);

        static string F(float x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Utility scoring for rivals. Pure rules, no scene: the controller supplies what it knows.</summary>
    public static class RivalLogic
    {
        /// <summary>
        /// Scores for going out now. <paramref name="edge"/> is our home army's power over the known enemy's (with
        /// nothing known, 2), already divided by the profile's attackPowerRatio; <paramref name="sizeShare"/> our supply
        /// over the attack supply we wait for; <paramref name="idleShare"/> seconds idle over idleMoveOut.
        /// <paramref name="big"/>: at the profile's moveOutSupply, which goes out whatever the odds, as in the classic AI.
        /// <paramref name="canMoveOut"/>: at least moveOutMinSupply. <paramref name="pushOpen"/>: MoveOutLogic.PushOn.
        /// <paramref name="moveOutEdge"/>: the profile's moveOutRatio over its attackPowerRatio (the share of the
        /// enemy's power a bored army still needs). <paramref name="jitter"/> holds three numbers in -1..1.
        /// </summary>
        public static LaunchScores Score(RivalDef r, float edge, float sizeShare, float idleShare, bool big, bool canMoveOut,
                                         bool pushOpen, float moveOutEdge, float j0 = 0f, float j1 = 0f, float j2 = 0f)
        {
            var s = new LaunchScores { hold = r.holdBar };
            s.attack = Mathf.Clamp01(Utility.Combine(r.edge.Eval(edge), r.size.Eval(sizeShare)) + j0 * r.jitter);
            if (canMoveOut)
            {
                // a bored army goes out if it isn't hopelessly behind: from 60% of the needed share up to all of it
                float notHopeless = UtilityCurve.Linear(moveOutEdge * 0.6f, Mathf.Max(moveOutEdge, 0.01f)).Eval(edge);
                s.moveOut = Mathf.Clamp01(Utility.Combine(r.boredom.Eval(idleShare), notHopeless) + j1 * r.jitter);
                if (big) s.moveOut = Mathf.Max(s.moveOut, 0.95f);
            }
            if (pushOpen) s.push = Mathf.Clamp01(Utility.Combine(r.pushDesire, r.edge.Eval(edge * 1.25f)) + j2 * r.jitter);
            return s;
        }

        /// <summary>
        /// What the home army does, the way MoveOutLogic.Launch does for the classic AI: nothing while locked; else the
        /// best of attack (only once the cooldown is over), move out and push, if it beats the hold bar; a maxed-out army
        /// always attacks. Any launch on old news becomes a look at the enemy first.
        /// </summary>
        public static LaunchKind Decide(LaunchScores s, bool locked, bool cooldownOver, bool maxedReady, bool needLook)
        {
            if (locked) return LaunchKind.None;
            var kind = LaunchKind.None; float best = s.hold;
            if (cooldownOver && s.attack > best) { kind = LaunchKind.Attack; best = s.attack; }
            if (s.moveOut > best) { kind = LaunchKind.MoveOut; best = s.moveOut; }
            if (s.push > best) { kind = LaunchKind.Push; }
            if (maxedReady && cooldownOver) kind = LaunchKind.Attack;
            return kind != LaunchKind.None && needLook ? LaunchKind.HoldForLook : kind;
        }

        /// <summary>How much a rival wants a unit: its role weight times (its counter value over the best option's) ^ counterWeight.</summary>
        public static float UnitScore(RivalDef r, UnitRole role, float counterShare, string unitId = null) =>
            r.RoleWeight(role) * Mathf.Pow(Mathf.Clamp01(counterShare), r.counterWeight) * (unitId != null ? r.SignatureWeight(unitId) : 1f);

        /// <summary>
        /// How much a rival wants to attack a known structure. Bases are worth most (an outlying one more, by economyBias),
        /// turrets least; known defences near it, against our army's power, put it off by defenceAversion; and a near
        /// target beats a far one. <paramref name="current"/>: it is what the attack is already going for (a small bonus,
        /// so the target doesn't flip back and forth between two close calls).
        /// </summary>
        public static float TargetScore(RivalDef r, bool isBase, bool outlying, bool isTurret, float distance, float defence, float ourPower, bool current)
        {
            float value = isBase ? r.baseValue + (outlying ? r.economyBias : 0f) : isTurret ? r.turretValue : r.productionValue;
            float guard = 1f / (1f + r.defenceAversion * defence / Mathf.Max(1f, ourPower));
            float near = 1f / (1f + distance / 40f);
            return value * guard * near * (current ? 1.2f : 1f);
        }
    }
}
