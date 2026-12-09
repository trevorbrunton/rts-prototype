using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The Seam Surge node in a skirmish (SeamSurgeRules): finds a free spot mid-map, counts each side's fighting units on
    /// it, pays the burst in ore and shows a ring in the capturer's colour. Made by GameManager only when the rule is on,
    /// so a normal match never builds it or spends a frame on it. Saved with the match (SurgeSave): a loaded skirmish puts the
    /// node back where it was, in the state it was in, with the rule numbers it started with.
    /// </summary>
    public sealed class SeamSurge
    {
        readonly World w;
        readonly Player p0, p1;
        readonly SeamSurgeRules rules;
        public readonly SeamSurgeNode node;
        /// <summary>The rule numbers this match plays (a copy, kept in its saves).</summary>
        public SeamSurgeRules Rules => rules;
        public Vector3 Position { get; }
        readonly ArmyTally tally0 = new ArmyTally(), tally1 = new ArmyTally();
        // one material for every match's ring (self-play plays thousands of matches in one process)
        static Material ringMat;
        Color shown = Color.clear;

        static readonly Color Waiting = new Color(0.5f, 0.55f, 0.6f, 0.25f);
        static readonly Color OpenColor = new Color(0.75f, 0.45f, 1f, 0.55f);

        /// <summary><paramref name="at"/>: where a saved node stood; null finds the spot nearest the centre.</summary>
        public SeamSurge(World w, Player p0, Player p1, SeamSurgeRules rules, Vector3? at = null)
        {
            this.w = w; this.p0 = p0; this.p1 = p1; this.rules = rules;
            node = new SeamSurgeNode(rules);
            if (at.HasValue) Position = at.Value;
            else
            {
                var centre = new Vector3(w.width * 0.5f, 0f, w.height * 0.5f);
                var cell = w.grid.WorldToCell(centre);
                Position = w.grid.IsBlocked(cell) ? MapGrid.CellCenter(w.grid.NearestFree(cell, 12)) : centre;
            }
            // a flat ring the size of the capture area, parented to the world so it goes when the match ends
            if (ringMat == null) ringMat = Visuals.NewUnlit(Waiting);
            var ring = Visuals.Prim(PrimitiveType.Cylinder, w.transform, Position + new Vector3(0f, 0.04f, 0f),
                                new Vector3(rules.radius * 2f, 0.01f, rules.radius * 2f), ringMat, false);
            ring.name = "SeamSurge";
            Paint(Waiting);
        }

        /// <summary>Open now: a computer player may send its home army to <see cref="Position"/>.</summary>
        public bool Open => node.Open;

        /// <summary>Opened at least once (open now, or closed between captures): the AI keeps its home army by it.</summary>
        public bool Live => node.State != SeamSurgeNode.Phase.Waiting;

        public void Tick(float dt)
        {
            int near0 = 0, near1 = 0;
            tally0.Clear(); tally1.Clear();
            float r2 = rules.radius * rules.radius;
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.IsWorker) continue;
                var t = u.owner == p0 ? tally0 : u.owner == p1 ? tally1 : null;
                if (t == null) continue;
                t.Add(u.def, u.hp);
                if (!node.Open || u.Phased || u.InGate) continue;
                float dx = u.Pos.x - Position.x, dz = u.Pos.z - Position.z;
                if (dx * dx + dz * dz > r2) continue;
                if (u.owner == p0) near0++; else near1++;
            }
            int side = node.Step(w.elapsed, dt, p0.unitsLost + p1.unitsLost, near0, near1, FunMeter.Lead(tally0.power, tally1.power), out float burst);
            if (side >= 0)
            {
                var who = side == 0 ? p0 : p1;
                who.ore += burst;
                Fx.Play(FxType.Sparkle, Position, OpenColor, rules.radius * 0.5f);
            }
            Refresh();
        }

        /// <summary>Colours the ring for the node's state; also called after a saved node is put back, so it is right during a pause.</summary>
        public void Refresh() =>
            Paint(node.State == SeamSurgeNode.Phase.Open
                  ? node.Holder == 0 ? Tint(p0.color) : node.Holder == 1 ? Tint(p1.color) : OpenColor
                  : Waiting);

        static Color Tint(Color c) => new Color(c.r, c.g, c.b, 0.6f);

        void Paint(Color c)
        {
            if (c == shown || ringMat == null) return;
            shown = c;
            ringMat.color = c;
        }
    }
}
