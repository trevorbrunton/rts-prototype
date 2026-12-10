using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Unit abilities: Overclock in a fight, Anchor while holding ground, strikes (Barbed Volley, Pounce) on the best
    /// or nearest target, Surge Dash to close on prey, Quake Stomp into a crowd, and heals for units hurt in a fight
    /// that is over. Decided every profile.abilityInterval seconds, through the same API the player's orders use.
    /// </summary>
    public partial class AIController
    {
        float nextAbilityCheck;
        // a stomp this check, so two Rambarges side by side don't stun the same crowd twice
        Vector3 lastStomp; bool stompedThisCheck;
        /// <summary>Support casts made this check (kind, where), so two casters side by side don't both fire.</summary>
        readonly System.Collections.Generic.List<(AbilityKind kind, Vector3 at)> boostedAt = new System.Collections.Generic.List<(AbilityKind, Vector3)>();

        void UseAbilities()
        {
            bool check = now >= nextAbilityCheck;
            if (check) nextAbilityCheck = now + profile.abilityInterval;
            bool retreating = plans.Plan == ArmyPlan.Retreat;
            Vector3 attackCentre = attackers.Count > 0 ? Centroid(attackers) : homePos;
            // anchored (braced) Gantries are checked every think whatever the difficulty: one left anchored can't follow the army
            if (!check)
            {
                foreach (var u in army) if (u.alive && u.Anchored) ManageAnchor(u, u.Ability, retreating, attackCentre);
                return;
            }
            stompedThisCheck = false;
            boostedAt.Clear();
            foreach (var u in army)
            {
                var a = u.Ability;
                if (a == null || !u.alive) continue;
                if (a.kind == AbilityKind.Anchor) { ManageAnchor(u, a, retreating, attackCentre); continue; }
                // Phase also gets hurt units that are being pulled back out of the fight
                if (a.kind == AbilityKind.Phase) { if (u.AbilityReady) TryPhase(u, a, retreating && attackerSet.Contains(u)); continue; }
                if (!u.AbilityReady || pulledSet.Contains(u)) continue;
                if (a.flux > 0 && me.flux - a.flux < profile.abilityFluxReserve) continue;
                bool fleeing = retreating && attackerSet.Contains(u);
                switch (a.kind)
                {
                    case AbilityKind.Overclock:
                    {
                        var t = u.target;
                        bool inRange = t != null && t.alive && me.IsEnemy(t.owner) && t.EdgeDistance(u.Pos) - u.radius <= u.Range + 0.5f;
                        if (AbilityAI.ShouldOverclock(u.hp, u.maxHp, a.hpCost, inRange) && Roll()) Used(u.TryUseAbility(out _), a);
                        break;
                    }
                    case AbilityKind.Volley:
                    case AbilityKind.Pounce:
                    {
                        if (fleeing) break;
                        var t = StrikeTarget(u, a);
                        if (t != null && Roll()) Used(u.TryUseAbility(t, out _), a);
                        break;
                    }
                    case AbilityKind.Dash:
                        if (!fleeing) TryDash(u, a);
                        break;
                    case AbilityKind.Stomp:
                    {
                        if (stompedThisCheck && Unit.Dist2D(lastStomp, u.Pos) < a.radius * 1.5f) break;
                        int n = 0;
                        foreach (var e in seenUnits) if (e.alive && Unit.Dist2D(e.Pos, u.Pos) - e.radius <= a.radius) n++;
                        if (AbilityAI.ShouldStomp(n, 3) && Roll() && Used(u.TryUseAbility(out _), a)) { stompedThisCheck = true; lastStomp = u.Pos; }
                        break;
                    }
                    case AbilityKind.Overhaul:
                    case AbilityKind.Rally:
                    case AbilityKind.Swell:
                    {
                        // one support cast per spot per check: a second Overhaul or Swell on the same units adds nothing
                        bool covered = false;
                        foreach (var (kind, at) in boostedAt) if (kind == a.kind && Unit.Dist2D(at, u.Pos) < a.radius) { covered = true; break; }
                        if (covered) break;
                        int hurt = 0, near = 0, foes = 0;
                        foreach (var o in army)
                        {
                            if (!o.alive || o == u || Unit.Dist2D(o.Pos, u.Pos) - o.radius > a.radius) continue;
                            near++;
                            if (o.hp < o.maxHp * 0.7f) hurt++;
                        }
                        foreach (var e in seenUnits) if (e.alive && !e.IsWorker && Unit.Dist2D(e.Pos, u.Pos) <= 10f) foes++;
                        if (AbilityAI.ShouldBoost(a.kind, near, hurt, foes, fleeing) && Roll() && Used(u.TryUseAbility(out _), a)) boostedAt.Add((a.kind, u.Pos));
                        break;
                    }
                }
            }
            HealAfterFights();
        }

        /// <summary>With no base left nothing holds ground: unanchor every anchored unit (it can then move with AllIn).</summary>
        void ReleaseAnchors()
        {
            foreach (var u in army)
                if (u.alive && u.Anchored && u.AbilityReady && AbilityAI.Anchor(true, 0, false, true) == AnchorAction.Unanchor)
                    Used(u.TryUseAbility(out _), u.Ability);
        }

        bool Roll() => profile.abilityChance >= 1f || rng.NextDouble() < profile.abilityChance;

        bool Used(bool ok, AbilityDef a)
        {
            if (ok) stats.abilityUses[(int)a.kind]++;
            return ok;
        }

        /// <summary>
        /// Anchor (Brace) a Gantry that is holding ground (at home, or with the attack stalled in a fight around it) with
        /// enemies within anchored reach; unanchor once none are left in reach or the army moves on or retreats.
        /// </summary>
        void ManageAnchor(Unit u, AbilityDef a, bool retreating, Vector3 attackCentre)
        {
            if (!u.AbilityReady) return;
            float reach = AbilityRules.AttackRange(u.def, true);
            int inReach = 0;
            foreach (var e in seenUnits) if (e.alive && AbilityAI.InAnchorReach(e.IsWorker, e.EdgeDistance(u.Pos) - u.radius, reach)) inReach++;
            foreach (var b in seenBuildings) if (b.alive && b.def.IsTurret && b.EdgeDistance(u.Pos) - u.radius <= reach) inReach++;
            bool attacking = attackerSet.Contains(u), raiding = raiderSet.Contains(u), pulledBack = pulledSet.Contains(u);
            bool moving = pulledBack || raiding || attacking && (retreating || Unit.Dist2D(u.Pos, attackCentre) > 7f);
            bool holding = !attacking || inReach >= 2;
            var act = AbilityAI.Anchor(u.Anchored, inReach, holding, moving);
            if (act == AnchorAction.Unanchor) Used(u.TryUseAbility(out _), a);
            else if (act == AnchorAction.Anchor && profile.anchors && Roll()) Used(u.TryUseAbility(out _), a);
        }

        /// <summary>A target within the strike's reach: the best one (Hard) or the nearest. Only units, never workers when fighters are near.</summary>
        Unit StrikeTarget(Unit u, AbilityDef a)
        {
            Unit best = null; float bestScore = float.MaxValue;
            bool fightersNear = false;
            foreach (var e in seenUnits)
                if (e.alive && !e.IsWorker && e.EdgeDistance(u.Pos) - u.radius <= a.range) { fightersNear = true; break; }
            foreach (var e in seenUnits)
            {
                if (!e.alive || fightersNear && e.IsWorker) continue;
                float d = e.EdgeDistance(u.Pos) - u.radius;
                if (d > a.range) continue;
                float s = profile.smartAbilityTargets ? AbilityAI.StrikeScore(e.def, e.hp, a.amount, d, a.kind != AbilityKind.Pounce) : d;
                if (s < bestScore) { bestScore = s; best = e; }
            }
            return best;
        }

        /// <summary>Surge Dash: raiders onto the nearest worker, others onto the target they are chasing or the nearest fighter.</summary>
        void TryDash(Unit u, AbilityDef a)
        {
            Unit prey = null; float best = float.MaxValue;
            bool raider = raiderSet.Contains(u);
            if (u.target is Unit tu && tu.alive && me.IsEnemy(tu.owner)) { prey = tu; best = tu.EdgeDistance(u.Pos) - u.radius; }
            else
                foreach (var e in seenUnits)
                {
                    if (!e.alive || raider && !e.IsWorker) continue;   // raiders want workers
                    float d = e.EdgeDistance(u.Pos) - u.radius;
                    if (d < best) { best = d; prey = e; }
                }
            if (prey == null || !AbilityAI.ShouldDash(best, u.Range, a.range) || !Roll()) return;
            if (Used(u.TryUseAbility(prey.Pos, out _), a)) u.Attack(prey);
        }

        /// <summary>
        /// Phase: a badly hurt unit with enemies near slips away toward home (escape); otherwise, unless the army is
        /// falling back, it phases onto the ranged enemy it can reach (dive) and attacks it on re-emerging.
        /// </summary>
        void TryPhase(Unit u, AbilityDef a, bool fleeing)
        {
            int near = 0;
            Unit prey = null; float best = float.MaxValue;
            foreach (var e in seenUnits)
            {
                if (!e.alive) continue;
                float d = e.EdgeDistance(u.Pos) - u.radius;
                if (!e.IsWorker && d <= 7f) near++;
                if (fleeing || pulledSet.Contains(u) || e.IsWorker || !AbilityAI.ShouldPhaseDive(d, u.Range, a.range, e.def.range >= 4f)) continue;
                // the hurt and the nearest first, so a dive ends a ranged unit quickly
                float score = d + e.hp * 0.05f;
                if (score < best) { best = score; prey = e; }
            }
            if (AbilityAI.ShouldPhaseEscape(u.hp, u.maxHp, near))
            {
                Vector3 away = u.Pos + Toward(u.Pos, homePos) * a.range;
                if (Roll()) Used(u.TryUseAbility(away, out _), a);
                return;
            }
            if (prey == null || !Roll()) return;
            if (Used(u.TryUseAbility(prey.Pos, out _), a)) u.Attack(prey);
        }

        readonly List<Unit> hurtUnits = new List<Unit>();
        readonly List<Vector2> hurtHp = new List<Vector2>();

        /// <summary>Workers mend or repair one of our units that came out of a fight hurt, once the fight near it is over.</summary>
        void HealAfterFights()
        {
            // our workers share one heal (the faction's): pick the patient it is worth using on
            AbilityDef heal = null;
            foreach (var wk in workers) if (wk.Ability != null) { heal = wk.Ability; break; }
            if (heal == null || me.flux - heal.flux < profile.abilityFluxReserve) return;
            hurtUnits.Clear(); hurtHp.Clear();
            foreach (var u in army)
            {
                if (!u.alive || !AbilityAI.CanTreat(u.hp, u.maxHp, u.Targetable) || attackerSet.Contains(u) && plans.Plan == ArmyPlan.Attack) continue;
                if (Unit.Dist2D(u.Pos, homePos) > 30f || EnemyNear(u.Pos, 12f)) continue;
                hurtUnits.Add(u); hurtHp.Add(new Vector2(u.hp, u.maxHp));
            }
            int pick = AbilityAI.BestPatient(hurtHp, heal.amount);
            if (pick < 0) return;
            var patient = hurtUnits[pick];
            Unit healer = null; float bestD = 25f;
            foreach (var wk in workers)
            {
                if (wk.Ability != heal || !wk.AbilityReady || wk.order == OrderType.Build || wk.order == OrderType.Ability) continue;
                float d = Unit.Dist2D(wk.Pos, patient.Pos);
                if (d < bestD) { bestD = d; healer = wk; }
            }
            if (healer != null && Roll()) Used(healer.TryUseAbility(patient, out _), heal);
        }
    }
}
