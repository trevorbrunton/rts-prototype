using UnityEngine;

namespace RTS
{
    /// <summary>Watches the player's match for opening milestones and the decisive moment. Ticked by GameManager.</summary>
    public sealed class MatchPacing
    {
        readonly World w;
        readonly GameManager gm;
        readonly OpeningMilestones milestones = new OpeningMilestones();
        public readonly DecisiveMoment decisive = new DecisiveMoment();
        float timer;
        /// <summary>The claim-victory card is up.</summary>
        public bool offering;

        /// <summary>Times a milestone has paid this match (for checks).</summary>
        public int paidCount;
        bool silent;

        /// <param name="restored">A loaded save or checkpoint: milestones already met are marked without paying again.</param>
        public MatchPacing(GameManager gm, World w, bool restored = false) { this.gm = gm; this.w = w; silent = restored; }

        /// <summary>Skirmish and the plain holdout: missions and weekly mutations keep their tuned economies and scores.</summary>
        bool MilestonesHere => gm.drill == null && (gm.scenario == ScenarioId.Skirmish || gm.scenario == ScenarioId.Holdout && gm.mutation == null);   // a drill's clock is its own

        public void Tick(float dt)
        {
            var me = w.local;
            if (me == null || !me.isHuman) return;
            timer -= dt;
            if (timer > 0f) return;
            float step = 0.5f - timer;
            timer = 0.5f;
            if (w.elapsed <= OpeningMilestones.Window && MilestonesHere) CheckMilestones(me);
            silent = false;
            if (gm.scenario == ScenarioId.Skirmish && gm.mission == null && gm.drill == null && gm.enemy != null)
            {
                var mine = new ArmyTally(); var theirs = new ArmyTally();
                foreach (var u in w.units)
                {
                    if (u == null || !u.alive || u.IsWorker) continue;
                    if (u.owner == me) mine.Add(u.def, u.hp); else if (u.owner == gm.enemy) theirs.Add(u.def, u.hp);
                }
                bool offer = decisive.Update(step, w.MainBase(gm.enemy) != null, theirs.power, mine.power);
                if (offer && !offering) HUD.Message("The enemy is broken. Claim victory, or call a final twist.");
                if (!offer && offering) HUD.Message("The enemy has recovered: the offer is withdrawn.");
                offering = offer;   // withdrawn if they rebuild a base or an army
            }
        }

        void CheckMilestones(Player me)
        {
            var f = me.faction;
            bool supply = false, barracks = false, secondBase = false;
            foreach (var b in w.buildings)
            {
                if (b == null || !b.alive || b.owner != me || !b.complete || !b.paid) continue;   // structures the player built
                if (b.def.id == f.supply) supply = true;
                if (b.def.id == f.barracks) barracks = true;
                if (b.def.dropOff) secondBase = true;
            }
            int workers = 0;
            foreach (var u in w.units) if (u != null && u.alive && u.owner == me && u.IsWorker) workers++;
            bool soldier = false;
            foreach (var kv in me.builtByType) if (kv.Key != f.worker && kv.Value > 0) { soldier = true; break; }
            bool research = me.WeaponLevel > 0 || me.ArmorLevel > 0;   // finished research (a cancelled one is refunded)
            Pay(me, Milestone.FirstSupply, supply);
            Pay(me, Milestone.FirstBarracks, barracks);
            Pay(me, Milestone.FirstSoldier, soldier);
            Pay(me, Milestone.EightWorkers, workers >= 8);
            Pay(me, Milestone.FirstResearch, research);
            Pay(me, Milestone.SecondBase, secondBase);
        }

        void Pay(Player me, Milestone m, bool reached)
        {
            if (!reached) return;
            if (silent) { milestones.MarkReached(m); return; }
            int ore = milestones.Reach(m, w.elapsed);
            if (ore <= 0) return;
            me.ore += ore;
            paidCount++;
            HUD.Message("Milestone: " + OpeningMilestones.Name(m) + "  +" + ore + " ore");
            Audio.Sting(Alert.UnitReady);
        }

        /// <summary>The final twist: a relief column for the enemy (four of its heaviest and four light units) marches on your base.</summary>
        public void FinalTwist()
        {
            offering = false;
            decisive.Answered();
            var foe = gm.enemy;
            if (foe == null) return;
            UnitDef heavy = null, light = null;
            foreach (var u in foe.faction.units.Values) { if (u.role == UnitRole.Heavy) heavy = u; else if (u.role == UnitRole.Light) light = u; }
            var hq = w.MainBase(w.local);
            var to = hq != null ? hq.Center : new Vector3(w.width * 0.5f, 0, w.height * 0.5f);
            // from their structure farthest from your base (never a forward turret on your doorstep), else the far corner
            Vector3 from = new Vector3(w.width - 8, 0, w.height - 8);
            float far = -1f;
            foreach (var b in w.buildings)
                if (b != null && b.alive && b.owner == foe && b.Working && Unit.Dist2D(b.Center, to) > far) { far = Unit.Dist2D(b.Center, to); from = b.Center; }
            for (int i = 0; i < 8; i++)
            {
                var def = i < 4 ? heavy : light;
                if (def == null) continue;
                var at = from + new Vector3((i % 4) * 1.6f - 2.4f, 0, (i / 4) * 1.6f + 3f);
                if (w.grid.IsBlockedWorld(at)) at = MapGrid.CellCenter(w.grid.NearestFree(w.grid.WorldToCell(at), 8));
                if (w.grid.IsBlockedWorld(at)) continue;   // no open ground near: one fewer, never one inside rock or a structure
                w.SpawnUnit(def, foe, at).AttackMoveTo(to);
            }
            HUD.Message("Final twist: a relief column marches on your base!");
        }

        public void ClaimVictory()
        {
            offering = false;
            decisive.Answered();
        }
    }
}
