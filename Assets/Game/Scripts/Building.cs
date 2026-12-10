using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public partial class Building : Entity
    {
        public BuildingDef def;
        public Vector2Int cell;
        public bool complete;
        public float progress;               // construction 0..1
        public readonly List<UnitDef> queue = new List<UnitDef>();
        public float prodTimer;
        public bool hasRally;
        public Vector3 rallyPoint;
        public ResourceNode rallyNode;

        Transform model;
        GameObject fieldDisc;
        bool modelIsArt;
        ModelMotion motion;
        Vector3 fullScale, fullPos;
        float cooldown, scanTimer;
        Entity target;

        public override string DisplayName => def.name;
        public override string Description => def.description;
        public override float SalvageValue => SalvageRules.Value(def, complete, progress);
        public int Size => def.size;
        /// <summary>Middle of the footprint; while adrift (Moorings), wherever the hulk is.</summary>
        public Vector3 Center => adrift ? new Vector3(transform.position.x, 0f, transform.position.z) : new Vector3(cell.x + def.size * 0.5f, 0f, cell.y + def.size * 0.5f);
        public float Range => def.range + (owner != null ? owner.faction.turretRangeBonus + owner.KeystoneTurretRange : 0f);
        public bool Producing => queue.Count > 0;
        public float ProductionFraction => queue.Count > 0 ? Mathf.Clamp01(prodTimer / queue[0].buildTime) : 0f;

        /// <summary>
        /// Makes a structure. <paramref name="claimCells"/> false leaves the grid alone: for a hulk restored adrift
        /// (Moorings), which then gets RestoreAdrift.
        /// </summary>
        public static Building Create(BuildingDef def, Player owner, Vector2Int cell, bool complete, bool claimCells = true)
        {
            var go = new GameObject(def.name);
            go.transform.SetParent(World.Root, false);
            var b = go.AddComponent<Building>();
            b.def = def; b.owner = owner; b.cell = cell;
            go.transform.position = b.Center;
            b.maxHp = def.hp; b.armor = def.armor; b.armorType = ArmorType.Structure;
            b.vision = def.vision; b.radius = def.size * 0.5f;

            float s = def.size * 0.9f, h = def.height;
            Color body = Color.Lerp(new Color(0.55f, 0.55f, 0.6f), owner.color, 0.55f);
            Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, 0.05f, 0), new Vector3(def.size * 0.98f, 0.1f, def.size * 0.98f), Visuals.Lit(Visuals.Darken(body, 0.5f)));
            b.motion = go.AddComponent<ModelMotion>();
            var modelT = Art.Spawn(def.model, go.transform, new Vector2(def.size * 0.92f, def.size * 0.92f), h * 1.6f, def.modelYaw, owner.color, 0.85f, true, def.modelTint);
            if (modelT != null)
            {
                b.model = modelT;
                b.modelIsArt = true;
                Art.AddPickCollider(go, new Vector3(def.size * 0.95f, h, def.size * 0.95f), new Vector3(0, h * 0.5f, 0));
                // owner-coloured trim around the pad
                Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, 0.11f, 0), new Vector3(def.size * 1.0f, 0.02f, def.size * 1.0f), Visuals.Unlit(new Color(owner.color.r, owner.color.g, owner.color.b, 0.22f)), false);
                b.motion.Init(null, def.IsTurret ? Art.FindChild(modelT, "turret", "head", "cannon", "spire") : null, null);
            }
            else
            {
                GameObject m;
                switch (def.shape)
                {
                    case Shape.Sphere:
                        m = Visuals.Prim(PrimitiveType.Sphere, go.transform, new Vector3(0, 0, 0), new Vector3(s, h * 2f, s), Visuals.Lit(body));
                        break;
                    case Shape.Cylinder:
                        m = Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, h * 0.5f, 0), new Vector3(s, h * 0.5f, s), Visuals.Lit(body));
                        break;
                    default:
                        m = Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, h * 0.5f, 0), new Vector3(s, h, s), Visuals.Lit(body));
                        break;
                }
                b.model = m.transform;
                // owner-coloured stripe on top so ownership reads from far away
                Visuals.Prim(PrimitiveType.Cube, m.transform, new Vector3(0, 0.5f, 0), new Vector3(0.5f, 0.06f, 0.5f), Visuals.Lit(owner.color), false);
                Transform head = null;
                if (def.IsTurret)
                    head = Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, h + 0.3f, 0.3f), new Vector3(0.35f, 0.35f, 1.1f), Visuals.Lit(Visuals.Darken(owner.color, 0.6f)), false).transform;
                b.motion.Init(null, head, null);
            }
            b.fullScale = b.model.localScale;
            b.fullPos = b.model.localPosition;

            b.selectionRing = Visuals.SelectionRing(go.transform, def.size * 0.55f, new Color(0.3f, 1f, 0.4f));
            if (def.fieldRadius > 0f)
            {
                // the resonance field: a faint disc on the ground once the structure is complete
                b.fieldDisc = Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.012f, 0), new Vector3(def.fieldRadius * 2f, 0.004f, def.fieldRadius * 2f), Visuals.Unlit(new Color(owner.color.r, owner.color.g, owner.color.b, 0.07f)), false);
                b.fieldDisc.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (claimCells) World.I.grid.SetRect(cell.x, cell.y, def.size, def.size, 2);

            if (complete) { b.complete = true; b.progress = 1f; b.hp = b.maxHp; }
            else { b.complete = false; b.progress = 0f; b.hp = b.maxHp * 0.1f; }
            if (b.fieldDisc != null) b.fieldDisc.SetActive(b.complete);
            b.UpdateModel();
            b.CacheRenderers();
            World.I.buildings.Add(b);
            return b;
        }

        public override Vector3 ClosestPoint(Vector3 from)
        {
            Vector3 c = Center; float h = def.size * 0.5f;
            return new Vector3(Mathf.Clamp(from.x, c.x - h, c.x + h), 0f, Mathf.Clamp(from.z, c.z - h, c.z + h));
        }

        void UpdateModel()
        {
            if (model == null) return;
            float k = complete ? 1f : Mathf.Lerp(0.15f, 1f, progress);
            model.localScale = new Vector3(fullScale.x, fullScale.y * k, fullScale.z);
            var p = def.shape == Shape.Sphere || modelIsArt ? fullPos : new Vector3(fullPos.x, fullPos.y * k, fullPos.z);
            if (adrift) p.y += MooringTuning.LiftHeight;   // a hulk floats
            model.localPosition = p;
        }

        public void AddBuildProgress(float dt)
        {
            if (complete) return;
            progress += dt / def.buildTime;
            hp = Mathf.Min(maxHp, hp + maxHp * 0.9f * dt / def.buildTime);
            if (progress >= 1f)
            {
                progress = 1f; complete = true;
                if (fieldDisc != null) fieldDisc.SetActive(true);
                World.I.OnBuildingComplete(this);
                Fx.Play(FxType.Dust, Center, Color.white, def.size * 0.6f, 12);
            }
            UpdateModel();
        }

        /// <summary>Sets construction progress directly (restoring a saved game).</summary>
        public void SetConstructionProgress(float p)
        {
            if (complete) return;
            progress = Mathf.Clamp(p, 0f, 0.999f);
            UpdateModel();
        }

        /// <summary>Cancels a building that is still under construction and refunds 75%.</summary>
        public void CancelConstruction()
        {
            if (complete) return;
            owner.Refund(Mathf.RoundToInt(def.ore * 0.75f), Mathf.RoundToInt(def.flux * 0.75f));
            Die();
        }

        // ---------- Production ----------

        public bool CanTrain(UnitDef u, out string reason)
        {
            reason = null;
            if (!complete) { reason = "Still under construction"; return false; }
            if (adrift) { reason = "Adrift: moor it first"; return false; }
            if (!string.IsNullOrEmpty(u.requires) && World.I != null && !World.I.HasComplete(owner, u.requires))
            {
                reason = "Requires " + owner.faction.Building(u.requires).name;
                return false;
            }
            if (queue.Count >= 5) { reason = "Queue is full"; return false; }
            if (owner.ore < u.ore) { reason = "Not enough ore"; return false; }
            if (owner.flux < u.flux) { reason = "Not enough flux"; return false; }
            if (!owner.HasSupplyFor(u.supply))
            {
                reason = owner.SupplyLimit >= Player.MaxSupply ? "Supply limit reached" : "Need more supply. Build a " + owner.faction.Building(owner.faction.supply).name;
                return false;
            }
            if (!owner.HasArmyRoomFor(u)) { reason = "Army cap reached (" + owner.armyCap + " units)"; return false; }
            return true;
        }

        public bool Enqueue(UnitDef u, out string reason)
        {
            if (!CanTrain(u, out reason)) return false;
            owner.Spend(u.ore, u.flux);
            queue.Add(u);
            owner.supplyUsed += u.supply; // reserved until the world recounts
            if (ArmyRules.Counts(u)) owner.armyCount++;
            return true;
        }

        public void CancelLast()
        {
            if (queue.Count == 0) return;
            var u = queue[queue.Count - 1];
            queue.RemoveAt(queue.Count - 1);
            owner.Refund(u.ore, u.flux);
            if (queue.Count == 0) prodTimer = 0f;
        }

        public void SetRally(Vector3 p, ResourceNode node)
        {
            hasRally = true; rallyPoint = p; rallyNode = node;
        }

        /// <summary>Ore this structure has turned out of its debris pile so far (Sounding Posts; saved).</summary>
        public float debrisUsed;
        /// <summary>Ore left in its debris pile.</summary>
        public float DebrisLeft => Mathf.Max(0f, def.debrisPool - debrisUsed);

        void Update() => Step(Time.deltaTime);

        /// <summary>One frame of a structure's own work (also driven by hand in edit-mode tests).</summary>
        public void Step(float dt)
        {
            if (!alive) return;
            if (dt <= 0f || !complete) return;
            Regenerate(dt);
            // Moorings: a hulk only drifts; once moored it settles before anything else works (queue and research pause)
            if (adrift) { TickDrift(dt); return; }
            if (settleLeft > 0f)
            {
                settleLeft -= dt;
                if (settleLeft > 0f) return;
                settleLeft = 0f;
            }
            TickGate(dt);
            TickDebris(dt);   // a hulk never gets here, so it turns out no debris

            if (queue.Count > 0)
            {
                prodTimer += dt * (owner != null ? owner.trainSpeed : 1f);
                if (prodTimer >= queue[0].buildTime) SpawnFromQueue();
            }
            TickResearch(dt);
            TickKeystone(dt);

            if (def.IsTurret) UpdateTurret(dt);
            motion.Tick(false, target != null && World.I.IsValidTarget(this, target) ? target.Pos : (Vector3?)null, dt);
        }

        /// <summary>
        /// A Sounding Post slowly turns lattice debris into ore until its own pile runs out, so extra posts can't be
        /// farmed without end. Counted in oreFromDebris, never as mined ore (self-play stats, campaign ore goals).
        /// </summary>
        void TickDebris(float dt)
        {
            if (def.resonanceOre <= 0f) return;
            float ore = Mathf.Min(def.resonanceOre * dt, DebrisLeft);
            if (ore <= 0f) return;
            debrisUsed += ore;
            owner.ore += ore; owner.oreFromDebris += ore;
        }

        void SpawnFromQueue()
        {
            var def0 = queue[0];
            Vector3 toward = hasRally ? rallyPoint : Center + new Vector3(0, 0, -def.size);
            Vector3 spawn = World.I.FreeSpotNear(this, toward);
            queue.RemoveAt(0);
            prodTimer = 0f;
            var u = World.I.SpawnUnit(def0, owner, spawn, true);
            if (owner == World.I.local) Audio.Sting(Alert.UnitReady);
            if (u.IsWorker)
            {
                var auto = GameManager.I != null && owner == World.I.local && owner.isHuman ? GameManager.I.workers : null;   // the player's: spread over the nodes
                var node = rallyNode != null && !rallyNode.depleted ? rallyNode
                         : hasRally ? null
                         : auto != null ? auto.PickFor(owner, Center) : World.I.FindNearestResource(Center, ResourceType.Ore, 14f);
                if (node != null) u.Gather(node);
                else if (hasRally) u.MoveTo(rallyPoint);
            }
            else if (GameManager.I != null && GameManager.I.commanders != null && owner == World.I.local && !hasRally) u.followsCommander = true;   // squad games: joins the commander
            else if (hasRally) u.MoveTo(rallyPoint);
        }

        void UpdateTurret(float dt)
        {
            cooldown -= dt; scanTimer -= dt;
            if (!World.I.IsValidTarget(this, target) || Vector3.Distance(Center, target.ClosestPoint(Center)) > Range + radius) target = null;
            if (target == null && scanTimer <= 0f)
            {
                scanTimer = 0.3f;
                target = World.I.FindNearestEnemy(this, Range + radius);
            }
            if (target != null && cooldown <= 0f)
            {
                cooldown = def.cooldown;
                Vector3 hit = target.ClosestPoint(Center) + Vector3.up * 0.6f;
                Vector3 muzzle = Center + Vector3.up * (def.height + 0.3f);
                Effect.Tracer(muzzle, hit, Color.Lerp(owner.color, Color.white, 0.6f));
                Fx.Play(FxType.Muzzle, muzzle, owner.color, 1.4f);
                Fx.Play(FxType.Sparks, hit, owner.color, 1f, 6);
                motion.Fire();
                Audio.Play(Sfx.Turret, muzzle);
                target.TakeDamage(ComputeDamage(def.damage, false, 0f, ArmorType.Light, target), this);
            }
        }

        public override void Die()
        {
            if (!alive) return;
            if (!adrift) World.I.grid.SetRect(cell.x, cell.y, def.size, def.size, 0);   // a hulk holds no cells
            AbortResearch();
            AbortKeystone();
            base.Die();
        }
    }
}
