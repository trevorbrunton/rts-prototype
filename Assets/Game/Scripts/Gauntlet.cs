using System;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>What a node on the Gauntlet map holds. New kinds go at the end: they are saved by number.</summary>
    public enum GauntletNodeKind { Skirmish, Holdout, Rest, Elite }

    /// <summary>A lasting edge picked during a run. Three can be held at once. New boons go at the end: they are saved by number.</summary>
    public enum Boon { DeepSeams, Plating, Muster, WarChest, KeenEyes, QuickHands }

    /// <summary>One stop on the map: a fight (with an optional twist) or a rest where a boon is picked.</summary>
    [Serializable]
    public struct GauntletNode
    {
        public GauntletNodeKind kind;
        /// <summary>The twist on this fight (a weekly mutator), or -1 for none.</summary>
        public int twist;
        /// <summary>Holdout waves; unused for the other kinds.</summary>
        public int waves;
        public Difficulty difficulty;

        public bool HasTwist => twist >= 0;
        public Mutator Twist => (Mutator)twist;
        public bool IsFight => kind != GauntletNodeKind.Rest;
    }

    /// <summary>
    /// A Gauntlet run (AoE-lessons report, idea 6): a branching map of short fights with boons between them and twists
    /// on some fights. One map column per step; the player picks one of two nodes each step, and the last is an elite
    /// fight. A lost fight ends the run. The run is saved between nodes, never mid-fight.
    /// </summary>
    [Serializable]
    public sealed class GauntletRun
    {
        public const int Steps = 6, MaxBoons = 3;
        public int version = 1;
        public int seed;
        public int playerFaction, enemyFaction;
        /// <summary>The map: Steps columns of two nodes each (the last column's two are the same elite fight).</summary>
        public List<GauntletNode> nodes = new List<GauntletNode>();
        /// <summary>How many steps are cleared; the next fight is in column <c>step</c>.</summary>
        public int step;
        /// <summary>The node picked in each cleared column (0 or 1).</summary>
        public List<int> path = new List<int>();
        public List<Boon> boons = new List<Boon>();
        /// <summary>Boons on offer right now (after a won fight or at a rest), empty when none are.</summary>
        public List<Boon> offer = new List<Boon>();
        public bool over, won;
        /// <summary>The lane of a fight started but not yet over (saved before it starts), or -1. A run read back with one
        /// set was left mid-fight (the app closed or crashed): that fight counts as lost.</summary>
        public int fighting = -1;

        public GauntletNode Node(int column, int lane) => nodes[column * 2 + Mathf.Clamp(lane, 0, 1)];
        public bool Finished => over || step >= Steps;
        public bool Has(Boon b) => boons.Contains(b);
    }

    /// <summary>Builds runs and plays their rules out (pure, so it can be tested; GameManager does the fights).</summary>
    public static class Gauntlet
    {
        static readonly Mutator[] FightTwists = { Mutator.ThinAir, Mutator.GlassHulls, Mutator.RichSeams };
        static readonly Mutator[] HoldoutTwists = { Mutator.ThinAir, Mutator.GlassHulls, Mutator.RichSeams, Mutator.SwarmTide, Mutator.ShortFuse };

        /// <summary>A new run from a seed: the same seed always makes the same map.</summary>
        public static GauntletRun NewRun(int seed, int playerFaction, int enemyFaction)
        {
            var rng = new System.Random(seed);
            var run = new GauntletRun { seed = seed, playerFaction = playerFaction, enemyFaction = enemyFaction };
            for (int col = 0; col < GauntletRun.Steps; col++)
            {
                var diff = col < 2 ? Difficulty.Easy : col < 4 ? Difficulty.Normal : Difficulty.Hard;
                if (col == GauntletRun.Steps - 1)
                {
                    var elite = new GauntletNode { kind = GauntletNodeKind.Elite, twist = (int)FightTwists[rng.Next(FightTwists.Length)], difficulty = Difficulty.Hard };
                    run.nodes.Add(elite); run.nodes.Add(elite);
                    continue;
                }
                for (int lane = 0; lane < 2; lane++)
                {
                    GauntletNodeKind kind;
                    // the first column is always a fight, and a rest never fills both lanes
                    bool restOk = col > 0 && col < GauntletRun.Steps - 2 && !(lane == 1 && run.nodes[col * 2].kind == GauntletNodeKind.Rest);
                    int roll = rng.Next(10);
                    kind = restOk && roll < 2 ? GauntletNodeKind.Rest : roll < 6 ? GauntletNodeKind.Skirmish : GauntletNodeKind.Holdout;
                    var n = new GauntletNode { kind = kind, twist = -1, difficulty = diff, waves = kind == GauntletNodeKind.Holdout ? 3 + col / 2 : 0 };
                    // twists start in the second column and get likelier deeper in
                    if (n.IsFight && col > 0 && rng.Next(10) < 3 + col)
                    {
                        var pool = kind == GauntletNodeKind.Holdout ? HoldoutTwists : FightTwists;
                        n.twist = (int)pool[rng.Next(pool.Length)];
                    }
                    run.nodes.Add(n);
                }
            }
            return run;
        }

        /// <summary>Three different boons to choose from, none already held, seeded by the run and the step.</summary>
        public static List<Boon> Offer(GauntletRun run)
        {
            var pool = new List<Boon>();
            foreach (Boon b in Enum.GetValues(typeof(Boon))) if (!run.Has(b)) pool.Add(b);
            var rng = new System.Random(run.seed * 31 + run.step * 7 + run.boons.Count);
            var picks = new List<Boon>();
            while (picks.Count < 3 && pool.Count > 0)
            {
                int i = rng.Next(pool.Count);
                picks.Add(pool[i]); pool.RemoveAt(i);
            }
            return picks;
        }

        /// <summary>Starts the node in the current column's lane: a rest offers boons at once and clears the step.</summary>
        public static bool Choose(GauntletRun run, int lane, out GauntletNode node)
        {
            node = default;
            if (run.Finished || run.offer.Count > 0) return false;
            node = run.Node(run.step, lane);
            if (node.kind == GauntletNodeKind.Rest)
            {
                run.path.Add(lane);
                run.step++;
                run.offer = Offer(run);
            }
            return true;
        }

        /// <summary>The fight in this lane ended. A win clears the step and offers boons (none after the last); a loss ends the run.</summary>
        public static void FightOver(GauntletRun run, int lane, bool victory)
        {
            if (run.Finished) return;
            run.fighting = -1;
            if (!victory) { run.over = true; run.offer.Clear(); return; }
            run.path.Add(lane);
            run.step++;
            if (run.step >= GauntletRun.Steps) { run.over = true; run.won = true; run.offer.Clear(); return; }
            run.offer = Offer(run);
        }

        /// <summary>
        /// Takes an offered boon. With three held, <paramref name="replace"/> names the one to give up (or the pick is refused).
        /// A pick of -1 skips the offer.
        /// </summary>
        public static bool Take(GauntletRun run, int pick, int replace, out string why)
        {
            why = null;
            if (run.offer.Count == 0) { why = "Nothing on offer"; return false; }
            if (pick < 0) { run.offer.Clear(); return true; }
            if (pick >= run.offer.Count) { why = "Not on offer"; return false; }
            var b = run.offer[pick];
            if (run.boons.Count >= GauntletRun.MaxBoons)
            {
                if (replace < 0 || replace >= run.boons.Count) { why = "You hold three: pick one to give up"; return false; }
                run.boons[replace] = b;
            }
            else run.boons.Add(b);
            run.offer.Clear();
            return true;
        }

        // what boons do, as numbers the game applies
        public static float GatherScale(GauntletRun r) => r != null && r.Has(Boon.DeepSeams) ? 1.1f : 1f;
        public static float HealthScale(GauntletRun r) => r != null && r.Has(Boon.Plating) ? 1.1f : 1f;
        public static float VisionScale(GauntletRun r) => r != null && r.Has(Boon.KeenEyes) ? 1.15f : 1f;
        public static float TrainSpeed(GauntletRun r) => r != null && r.Has(Boon.QuickHands) ? 1.1f : 1f;
        public static int ExtraOre(GauntletRun r) => r != null && r.Has(Boon.WarChest) ? 150 : 0;
        public static int ExtraSoldiers(GauntletRun r) => r != null && r.Has(Boon.Muster) ? 3 : 0;

        public static string Name(Boon b) =>
            b == Boon.DeepSeams ? "Deep Seams" : b == Boon.Plating ? "Plating" : b == Boon.Muster ? "Muster" :
            b == Boon.WarChest ? "War Chest" : b == Boon.KeenEyes ? "Keen Eyes" : "Quick Hands";

        public static string Describe(Boon b) =>
            b == Boon.DeepSeams ? "Workers bring back 10% more." :
            b == Boon.Plating ? "Your units have 10% more health." :
            b == Boon.Muster ? "Each fight starts with 3 extra soldiers." :
            b == Boon.WarChest ? "Each fight starts with 150 more ore." :
            b == Boon.KeenEyes ? "Your units see 15% further." :
            "Your buildings train 10% faster.";

        public static string NodeName(GauntletNode n) =>
            n.kind == GauntletNodeKind.Rest ? "Rest" :
            n.kind == GauntletNodeKind.Elite ? "Elite fight" :
            n.kind == GauntletNodeKind.Holdout ? "Holdout, " + n.waves + " waves" : "Skirmish";

        public static string NodeLine(GauntletNode n) =>
            NodeName(n) + (n.IsFight ? " (" + n.difficulty + ")" : "") + (n.HasTwist ? ", twist: " + Mutators.Name(n.Twist) : "");

        public static string ToJson(GauntletRun r) => JsonUtility.ToJson(r);

        /// <summary>Reads a saved run; null with an error for blank, damaged or newer files.</summary>
        public static GauntletRun FromJson(string text, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(text)) { error = "empty"; return null; }
            GauntletRun r;
            try { r = JsonUtility.FromJson<GauntletRun>(text); }
            catch (Exception e) { error = e.Message; return null; }
            if (r == null || r.nodes == null || r.nodes.Count != GauntletRun.Steps * 2) { error = "not a run"; return null; }
            if (r.version > 1) { error = "made by a newer version"; return null; }
            r.path ??= new List<int>(); r.boons ??= new List<Boon>(); r.offer ??= new List<Boon>();
            // a hand-edited or damaged file: keep what makes sense, drop the rest
            int factions = Factions.All.Length;
            if (r.playerFaction < 0 || r.playerFaction >= factions || r.enemyFaction < 0 || r.enemyFaction >= factions) { error = "unknown faction"; return null; }
            for (int i = 0; i < r.nodes.Count; i++)
            {
                var n = r.nodes[i];
                if (!Enum.IsDefined(typeof(GauntletNodeKind), n.kind) || !Enum.IsDefined(typeof(Difficulty), n.difficulty)) { error = "unknown node"; return null; }
                if (n.twist >= 0 && !Enum.IsDefined(typeof(Mutator), n.twist)) n.twist = -1;
                if (n.kind == GauntletNodeKind.Holdout) n.waves = Mathf.Clamp(n.waves, 1, 10);
                r.nodes[i] = n;
            }
            r.step = Mathf.Clamp(r.step, 0, GauntletRun.Steps);
            r.boons = Distinct(r.boons, null);
            if (r.boons.Count > GauntletRun.MaxBoons) r.boons.RemoveRange(GauntletRun.MaxBoons, r.boons.Count - GauntletRun.MaxBoons);
            r.offer = Distinct(r.offer, r.boons);
            if (r.offer.Count > 3) r.offer.RemoveRange(3, r.offer.Count - 3);
            r.path.RemoveAll(l => l < 0 || l > 1);
            if (r.path.Count > r.step) r.path.RemoveRange(r.step, r.path.Count - r.step);
            while (r.path.Count < r.step) r.path.Add(0);
            if (r.fighting > 1) r.fighting = -1;
            return r;
        }

        static List<Boon> Distinct(List<Boon> list, List<Boon> except)
        {
            var o = new List<Boon>();
            foreach (var b in list) if (Enum.IsDefined(typeof(Boon), b) && !o.Contains(b) && (except == null || !except.Contains(b))) o.Add(b);
            return o;
        }
    }
}
