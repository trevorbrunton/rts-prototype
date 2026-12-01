using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// What a computer player knows about its enemy: only things its own units and structures have seen.
    /// Structures are remembered until seen gone; units are forgotten a while after they were last seen.
    /// </summary>
    public sealed class EnemyIntel
    {
        struct Sighting
        {
            public UnitDef unit;
            public BuildingDef building;
            public float hp;
            public Vector3 pos;
            public float time;
        }

        readonly Dictionary<int, Sighting> known = new Dictionary<int, Sighting>();
        readonly List<int> scratch = new List<int>();

        /// <summary>Game time the enemy's main base (any drop-off) was first seen, or -1.</summary>
        public float baseFoundAt = -1f;

        public int KnownStructures { get { int n = 0; foreach (var s in known.Values) if (s.building != null) n++; return n; } }
        public int KnownUnits { get { int n = 0; foreach (var s in known.Values) if (s.unit != null && !s.unit.IsWorker) n++; return n; } }
        public int KnownWorkers { get { int n = 0; foreach (var s in known.Values) if (s.unit != null && s.unit.IsWorker) n++; return n; } }

        public void SeeUnit(int id, UnitDef def, float hp, Vector3 pos, float now) =>
            known[id] = new Sighting { unit = def, hp = hp, pos = pos, time = now };

        public void SeeBuilding(int id, BuildingDef def, float hp, Vector3 pos, float now)
        {
            known[id] = new Sighting { building = def, hp = hp, pos = pos, time = now };
            if (def.dropOff && baseFoundAt < 0f) baseFoundAt = now;
        }


        /// <summary>Drops units not seen for 'unitMemory' seconds.</summary>
        public void Expire(float now, float unitMemory)
        {
            scratch.Clear();
            foreach (var kv in known) if (kv.Value.unit != null && now - kv.Value.time > unitMemory) scratch.Add(kv.Key);
            foreach (var id in scratch) known.Remove(id);
        }

        /// <summary>Drops anything whose last known spot is in view now but which was not seen this scan.</summary>
        public void ForgetUnseen(System.Predicate<Vector3> inView, float now)
        {
            scratch.Clear();
            foreach (var kv in known) if (kv.Value.time < now && inView(kv.Value.pos)) scratch.Add(kv.Key);
            foreach (var id in scratch) known.Remove(id);
        }

        public void TallyArmy(ArmyTally t)
        {
            foreach (var s in known.Values) if (s.unit != null && !s.unit.IsWorker) t.Add(s.unit, s.hp);
        }

        /// <summary>Remembered turrets, which an attack on the enemy's base will have to face.</summary>
        public void TallyDefences(ArmyTally t, float turretRangeBonus)
        {
            foreach (var s in known.Values) if (s.building != null && s.building.IsTurret) t.AddTurret(s.building, s.hp, turretRangeBonus);
        }

        public bool TryGetBase(Vector3 from, out Vector3 pos) => Nearest(from, true, out pos);
        public bool TryNearestStructure(Vector3 from, out Vector3 pos) => Nearest(from, false, out pos);

        /// <summary>The nearest remembered enemy unit of any kind.</summary>
        public bool TryNearestUnit(Vector3 from, out Vector3 pos)
        {
            pos = default; float bestD = float.MaxValue; bool found = false;
            foreach (var s in known.Values)
            {
                if (s.unit == null) continue;
                float d = Unit.Dist2D(from, s.pos);
                if (d < bestD) { bestD = d; pos = s.pos; found = true; }
            }
            return found;
        }

        public bool AnyStructureNear(Vector3 p, float radius)
        {
            foreach (var s in known.Values)
                if (s.building != null && Unit.Dist2D(s.pos, p) < radius) return true;
            return false;
        }

        bool Nearest(Vector3 from, bool dropOffOnly, out Vector3 pos)
        {
            pos = default; float bestD = float.MaxValue; bool found = false;
            foreach (var s in known.Values)
            {
                if (s.building == null || dropOffOnly && !s.building.dropOff) continue;
                float d = Unit.Dist2D(from, s.pos);
                if (d < bestD) { bestD = d; pos = s.pos; found = true; }
            }
            return found;
        }

    }
}
