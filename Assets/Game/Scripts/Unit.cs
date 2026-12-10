using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public enum OrderType { Idle, Move, AttackMove, Attack, Gather, ReturnCargo, Build, Hold, Ability, Transit }

    public partial class Unit : Entity
    {
        public UnitDef def;
        public OrderType order = OrderType.Idle;
        public Vector3 destination;
        public Entity target;
        public ResourceNode gatherNode;
        public ResourceType lastGatherType = ResourceType.Ore;
        public Building buildTarget;
        public int carry;
        public ResourceType carryType;
        public bool moving;
        /// <summary>Started a campaign mission with the ship's perks (health, sight), so a load can give them back.</summary>
        public bool shipBoosted;
        /// <summary>Squad games: keeps a slot behind the commander and fights near it (CommanderDirector).</summary>
        public bool followsCommander;

        List<Vector3> path;
        int pathIdx;
        Vector3 pathGoal;
        float repathTimer, cooldown, scanTimer, mineTimer, stuckTimer;
        Vector3 stuckCheckPos;
        Transform model;
        ModelMotion motion;
        GameObject carryVisual;
        float dustTimer;

        public override string DisplayName => def.name;
        public override string Description => def.description;
        public override float SalvageValue => SalvageRules.Value(def);
        public bool IsWorker => def.IsWorker;
        public bool IsIdle => order == OrderType.Idle;
        /// <summary>Workers mining or returning ignore crowding so they don't jam at the crystals.</summary>
        public bool IgnoresCrowding => order == OrderType.Gather || order == OrderType.ReturnCargo;

        public static Unit Create(UnitDef def, Player owner, Vector3 pos)
        {
            var go = new GameObject(def.name);
            go.transform.SetParent(World.Root, false);
            go.transform.position = new Vector3(pos.x, 0f, pos.z);
            var u = go.AddComponent<Unit>();
            u.def = def; u.owner = owner;
            u.hp = u.maxHp = def.hp; u.armor = UpgradeRules.Armor(def, owner.faction.armor, owner.ArmorLevel); u.armorType = def.armorType;
            u.vision = def.vision; u.radius = def.radius;

            float topY = def.shape == Shape.Capsule || def.shape == Shape.Cylinder ? def.scale.y * 1.6f : def.scale.y * 0.75f;
            u.motion = go.AddComponent<ModelMotion>();
            var modelT = Art.Spawn(def.model, go.transform, new Vector2(def.radius * 2.4f, def.radius * 2.4f), def.Height, def.modelYaw, owner.color, 0.85f, true, def.modelTint);
            if (modelT != null)
            {
                u.model = modelT;
                Art.AddPickCollider(go, new Vector3(def.radius * 2f, def.Height, def.radius * 2f), new Vector3(0, def.Height * 0.5f, 0));
                // owner colour disc under the model so ownership reads at a glance
                u.ownerDisc = Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.02f, 0), new Vector3(def.radius * 1.6f, 0.01f, def.radius * 1.6f), Visuals.Unlit(new Color(owner.color.r, owner.color.g, owner.color.b, 0.3f)), false);
                topY = def.Height;
                u.motion.Init(modelT, null, def.model);
            }
            else
            {
                var prim = Visuals.ToPrimitive(def.shape);
                float y;
                switch (def.shape)
                {
                    case Shape.Capsule: case Shape.Cylinder: y = def.scale.y; break;
                    default: y = def.scale.y * 0.5f; break;
                }
                var holder = new GameObject("Body").transform;
                holder.SetParent(go.transform, false);
                Visuals.Prim(prim, holder, new Vector3(0, y, 0), def.scale, Visuals.Lit(owner.color));
                // a darker "visor" shows which way the unit faces
                Visuals.Prim(PrimitiveType.Cube, holder, new Vector3(0, topY, def.scale.z * 0.4f), new Vector3(def.scale.x * 0.5f, def.scale.y * 0.2f, def.scale.z * 0.3f), Visuals.Lit(Visuals.Darken(owner.color, 0.4f)), false);
                u.model = holder;
                u.motion.Init(holder, null, null);
            }
            if (def.IsWorker)
            {
                u.carryVisual = Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, topY + 0.35f, -0.1f), Vector3.one * 0.3f, Visuals.Lit(Color.white), false);
                u.carryVisual.SetActive(false);
            }
            u.selectionRing = Visuals.SelectionRing(go.transform, def.radius, new Color(0.3f, 1f, 0.4f));
            if (def.ability != null && def.ability.kind == AbilityKind.Phase)
            {
                // while phased the model is hidden and its owner sees only this faint shimmer (enemies see nothing)
                u.phaseWisp = Visuals.Prim(PrimitiveType.Sphere, go.transform, new Vector3(0, def.Height * 0.5f, 0), Vector3.one * def.radius * 1.8f, Visuals.Unlit(new Color(owner.color.r, owner.color.g, owner.color.b, 0.25f)), false);
                u.phaseWisp.SetActive(false);
            }
            u.stuckCheckPos = go.transform.position;
            u.CacheRenderers();
            World.I.units.Add(u);
            return u;
        }

        // ---------- Orders ----------

        /// <summary>Counts every new order, so automation can tell a unit that stayed idle from one given a quick order meanwhile.</summary>
        public int orderVersion;
        /// <summary>A worker the player moved or stopped on purpose: automation waits much longer before taking it back.</summary>
        public bool parkedByPlayer;

        void ClearOrder()
        {
            orderVersion++;
            waitingClear = false; resumeTo = null;
            target = null; buildTarget = null; path = null; mineTimer = 0f; moving = false; abilityTarget = null; transitAnchor = null;
        }

        public void Stop() { ClearOrder(); gatherNode = null; order = OrderType.Idle; }

        public void HoldPosition() { ClearOrder(); gatherNode = null; order = OrderType.Hold; }

        public void MoveTo(Vector3 p)
        {
            ClearOrder(); gatherNode = null;
            order = OrderType.Move; destination = p; SetPath(p);
        }

        public void AttackMoveTo(Vector3 p)
        {
            ClearOrder(); gatherNode = null;
            order = OrderType.AttackMove; destination = p; SetPath(p);
        }

        public void Attack(Entity e)
        {
            if (e == null || e == this || !def.CanFight) return;
            ClearOrder(); gatherNode = null;
            order = OrderType.Attack; target = e;
        }

        public void Gather(ResourceNode node)
        {
            parkedByPlayer = false;
            if (!IsWorker) { MoveTo(node.Pos); return; }
            ClearOrder();
            gatherNode = node; lastGatherType = node.type;
            order = carry > 0 && carryType != node.type ? OrderType.ReturnCargo : OrderType.Gather;
        }

        public void ReturnCargo()
        {
            if (!IsWorker || carry <= 0) return;
            ClearOrder(); order = OrderType.ReturnCargo;
        }

        public void Build(Building b)
        {
            if (!IsWorker) return;
            var keepNode = gatherNode;
            ClearOrder();
            gatherNode = keepNode;       // go back to mining afterwards
            buildTarget = b; order = OrderType.Build;
        }

        // ---------- Update ----------

        void Update() => Step(Time.deltaTime);

        /// <summary>Advances this unit by <paramref name="dt"/> seconds. Called every frame; tests call it directly.</summary>
        public void Step(float dt)
        {
            if (!alive) return;
            if (dt <= 0f) return;
            cooldown -= dt;
            scanTimer -= dt;
            repathTimer -= dt;
            Regenerate(dt);
            TickField(dt);
            TickSupport(dt);
            if (TickAbilities(dt))
            {
                motion.Tick(moving, null, dt);
                return;
            }

            switch (order)
            {
                case OrderType.Idle:
                    moving = false;
                    if (!IsWorker && !def.CanFight && scanTimer <= 0f) { scanTimer = 0.3f; if (resumeTo != null) ResumeIfClear(); else KeepClear(); }
                    else if (!IsWorker && scanTimer <= 0f)
                    {
                        scanTimer = 0.3f;
                        var e = World.I.FindNearestEnemy(this, vision);
                        if (e != null) { order = OrderType.AttackMove; destination = Pos; target = e; }
                    }
                    break;
                case OrderType.Move:
                    if (MoveAlongPath(dt, 0.15f)) { order = OrderType.Idle; moving = false; }
                    break;
                case OrderType.AttackMove: UpdateAttackMove(dt); break;
                case OrderType.Attack:
                    if (!World.I.IsValidTarget(this, target)) { target = null; order = OrderType.Idle; path = null; moving = false; }
                    else DoAttack(dt, true);
                    break;
                case OrderType.Hold:
                    moving = false;
                    if (!def.CanFight) break;
                    if (!World.I.IsValidTarget(this, target) || target.EdgeDistance(Pos) - radius > Range) target = null;
                    if (target == null && scanTimer <= 0f) { scanTimer = 0.3f; target = World.I.FindNearestEnemy(this, Range + radius); }
                    if (target != null) DoAttack(dt, false);
                    break;
                case OrderType.Gather: UpdateGather(dt); break;
                case OrderType.ReturnCargo: UpdateReturn(dt); break;
                case OrderType.Build: UpdateBuild(dt); break;
                case OrderType.Ability: UpdateAbilityApproach(dt); break;
                case OrderType.Transit: UpdateTransit(dt); break;
            }

            CheckStuck(dt);
            motion.Tick(moving, target != null && World.I.IsValidTarget(this, target) ? target.Pos : (Vector3?)null, dt);
            if (carryVisual != null)
            {
                bool show = carry > 0 && !inGate;   // the gate hides it for the whole trip (EnterGate may run earlier in this Step)
                if (carryVisual.activeSelf != show) carryVisual.SetActive(show);
                if (show) carryVisual.GetComponent<Renderer>().sharedMaterial = Visuals.Lit(carryType == ResourceType.Ore ? Visuals.OreColor : Visuals.FluxColor);
            }
        }

        void UpdateAttackMove(float dt)
        {
            if (!def.CanFight)
            {
                // unarmed: goes along with the others but stops short of a fight, and backs off from one that comes close
                if (scanTimer <= 0f) { scanTimer = 0.25f; waitingClear = KeepClear(); if (order != OrderType.AttackMove) return; }
                if (waitingClear) return;
                if (path == null) SetPath(destination);
                if (MoveAlongPath(dt, 0.3f)) { order = OrderType.Idle; moving = false; }
                return;
            }
            if (World.I.IsValidTarget(this, target))
            {
                // give up a chase that drags us too far from the route
                if (target.EdgeDistance(Pos) > vision + 4f) { target = null; SetPath(destination); }
                else { DoAttack(dt, true); return; }
            }
            target = null;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.25f;
                var e = World.I.FindNearestEnemy(this, vision);
                if (e != null) { target = e; path = null; return; }
            }
            if (path == null) SetPath(destination);
            if (MoveAlongPath(dt, 0.3f)) { order = OrderType.Idle; moving = false; }
        }

        void DoAttack(float dt, bool chase)
        {
            float dist = target.EdgeDistance(Pos) - radius;
            if (dist <= Range)
            {
                moving = false; path = null;
                Face(target.Pos);
                if (cooldown <= 0f && anchorLock <= 0f) Fire();
            }
            else if (chase) ChaseTo(target, dt);
        }

        /// <summary>Walks toward an entity, re-planning the path every so often or when it moves away.</summary>
        void ChaseTo(Entity e, float dt)
        {
            Vector3 goal = e.ClosestPoint(Pos);
            if (path == null || repathTimer <= 0f || (pathGoal - goal).sqrMagnitude > 2.25f)
            {
                SetPath(goal);
                repathTimer = AbilityTuning.RepathInterval;
            }
            MoveAlongPath(dt, 0.05f);
        }

        void Fire()
        {
            cooldown = AbilityRules.FireInterval(def, Overclocked, anchored) * SupportFireFactor;
            float baseDmg = Damage;
            // a field boosts the whole shot: Damage and BonusDamage both carry its factor, and armour comes off after
            float dmg = ComputeDamage(baseDmg, def.hasBonus, BonusDamage, def.bonusVs, target);
            Vector3 hit = target.ClosestPoint(Pos) + Vector3.up * 0.6f;
            motion.Fire();
            Vector3 muzzle = Pos + Vector3.up * (def.Height * 0.6f) + transform.forward * def.radius;
            if (def.range > 2f)
            {
                Effect.Tracer(muzzle, hit, Color.Lerp(owner.color, Color.white, 0.5f));
                Fx.Play(FxType.Muzzle, muzzle, owner.color, def.radius * 1.5f);
                Audio.Play(def.role == UnitRole.Heavy ? Sfx.ShotHeavy : Sfx.Shot, muzzle);
            }
            else Audio.Play(Sfx.Melee, hit);
            Fx.Play(FxType.Sparks, hit, owner.color, 1f, def.role == UnitRole.Heavy ? 10 : 5);
            Splash(target, baseDmg);
            target.TakeDamage(dmg, this);
        }

        protected override void OnAttacked(Entity source)
        {
            if (source == null || !source.alive || owner == null || !owner.IsEnemy(source.owner)) return;
            if (!def.CanFight && !IsWorker) { if (order == OrderType.Idle || order == OrderType.AttackMove) FleeFrom(source.Pos); return; }
            if (order == OrderType.Idle && !IsWorker)
            {
                order = OrderType.AttackMove; destination = Pos; target = source;
            }
        }

        // ---------- Economy ----------

        void UpdateGather(float dt)
        {
            if (gatherNode == null || gatherNode.depleted)
            {
                gatherNode = World.I.FindNearestResource(Pos, lastGatherType, 16f);
                path = null;
                if (gatherNode == null)
                {
                    order = carry > 0 ? OrderType.ReturnCargo : OrderType.Idle;
                    return;
                }
            }
            lastGatherType = gatherNode.type;
            if (carry > 0 && (carryType != gatherNode.type || carry >= gatherNode.TripAmount))
            {
                order = OrderType.ReturnCargo; path = null; return;
            }

            float d = Dist2D(Pos, gatherNode.Pos) - gatherNode.radius - radius;
            if (d <= 0.65f)
            {
                moving = false; path = null;
                Face(gatherNode.Pos);
                mineTimer += dt;
                if (mineTimer >= gatherNode.MineTime)
                {
                    mineTimer = 0f;
                    carryType = gatherNode.type;
                    var nodePos = gatherNode.Pos;
                    carry = gatherNode.Take();
                    if (carry > 0)
                    {
                        Fx.Play(FxType.Sparkle, nodePos + Vector3.up * 0.6f, carryType == ResourceType.Ore ? Visuals.OreColor : Visuals.FluxColor);
                        if (owner == World.I.local) Audio.Play(Sfx.Mine, nodePos);
                    }
                    if (carry > 0) { order = OrderType.ReturnCargo; path = null; }
                }
            }
            else
            {
                mineTimer = 0f;
                ApproachPoint(gatherNode.Pos, dt, d);
            }
        }

        void UpdateReturn(float dt)
        {
            if (carry <= 0) { order = gatherNode != null ? OrderType.Gather : OrderType.Idle; return; }
            var drop = World.I.FindNearestDropOff(owner, Pos);
            if (drop == null)
            {
                // the base is adrift (Moorings): wait with the cargo until it moors again
                moving = false; path = null;
                if (!World.I.HasDropOffAdriftOrSettling(owner)) order = OrderType.Idle;
                return;
            }
            float d = drop.EdgeDistance(Pos) - radius;
            if (d <= 0.6f)
            {
                float amount = carry * owner.gatherMultiplier * owner.KeystoneGather;
                if (carryType == ResourceType.Ore) { owner.ore += amount; owner.oreGathered += amount; }
                else { owner.flux += amount; owner.fluxGathered += amount; }
                carry = 0; path = null; moving = false;
                Fx.Play(FxType.Sparkle, Pos + Vector3.up * 0.8f, carryType == ResourceType.Ore ? Visuals.OreColor : Visuals.FluxColor, 1f, 4);
                if (gatherNode == null || gatherNode.depleted) gatherNode = World.I.FindNearestResource(Pos, lastGatherType, 16f);
                order = gatherNode != null ? OrderType.Gather : OrderType.Idle;
            }
            else ApproachPoint(drop.ClosestPoint(Pos), dt, d);
        }

        void UpdateBuild(float dt)
        {
            if (buildTarget == null || !buildTarget.alive || buildTarget.complete)
            {
                buildTarget = null; path = null;
                order = gatherNode != null && !gatherNode.depleted ? OrderType.Gather : OrderType.Idle;
                return;
            }
            float d = buildTarget.EdgeDistance(Pos) - radius;
            if (d <= 0.7f)
            {
                moving = false; path = null;
                Face(buildTarget.Pos);
                buildTarget.AddBuildProgress(dt);
                dustTimer -= dt;
                if (dustTimer <= 0f)
                {
                    dustTimer = 0.6f;
                    Fx.Play(FxType.Dust, buildTarget.ClosestPoint(Pos), Color.white, 1f);
                    if (owner == World.I.local) Audio.Play(Sfx.Construct, buildTarget.Center);
                }
            }
            else ApproachPoint(buildTarget.ClosestPoint(Pos), dt, d);
        }

        /// <summary>Walk toward a point that may sit inside a blocked cell; finishes with a straight nudge.</summary>
        void ApproachPoint(Vector3 goal, float dt, float remaining)
        {
            if (remaining < 1.6f)
            {
                path = null;
                StepToward(goal, dt);
                return;
            }
            if (path == null || repathTimer <= 0f || (pathGoal - goal).sqrMagnitude > 1f)
            {
                SetPath(goal);
                repathTimer = 1.5f;
            }
            if (MoveAlongPath(dt, 0.05f)) path = null;
        }

        // ---------- Movement ----------

        void SetPath(Vector3 goal)
        {
            path = World.I.grid.FindPath(Pos, goal);
            pathIdx = 0;
            pathGoal = goal;
            stuckTimer = 0f;
            stuckCheckPos = Pos;
        }

        /// <summary>Returns true once the final waypoint is reached.</summary>
        bool MoveAlongPath(float dt, float stopDistance)
        {
            if (path == null || pathIdx >= path.Count) { moving = false; return true; }
            Vector3 wp = path[pathIdx];
            Vector3 to = wp - Pos; to.y = 0;
            float d = to.magnitude;
            bool last = pathIdx == path.Count - 1;
            float thresh = last ? Mathf.Max(0.1f, stopDistance) : 0.45f;
            if (d <= thresh)
            {
                pathIdx++;
                if (pathIdx >= path.Count) { moving = false; return true; }
                return false;
            }
            StepToward(wp, dt);
            return false;
        }

        void StepToward(Vector3 goal, float dt)
        {
            Vector3 to = goal - Pos; to.y = 0;
            float d = to.magnitude;
            if (d < 0.001f || anchored) { moving = false; return; }
            float step = Mathf.Min(d, Speed * dt);
            transform.position += to / d * step;
            Face(goal);
            moving = true;
        }

        void CheckStuck(float dt)
        {
            if (!moving) { stuckTimer = 0f; stuckCheckPos = Pos; return; }
            stuckTimer += dt;
            if (stuckTimer < 1.2f) return;
            float moved = Dist2D(Pos, stuckCheckPos);
            stuckTimer = 0f; stuckCheckPos = Pos;
            if (moved > 0.4f) return;
            // barely moved: re-plan, or accept arrival if we're already close to a plain move target
            if ((order == OrderType.Move || order == OrderType.AttackMove) && Dist2D(Pos, destination) < 2.5f)
            {
                if (order == OrderType.Move || target == null) { order = OrderType.Idle; path = null; moving = false; }
                return;
            }
            if (path != null) SetPath(pathGoal);
        }

        void Face(Vector3 p)
        {
            Vector3 d = p - Pos; d.y = 0;
            if (d.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 0.35f);
        }

        public static float Dist2D(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public override void Die()
        {
            if (!alive) return;
            owner.unitsLost++;
            base.Die();
        }
    }
}
