using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Holdout scenario: sends growing raider waves at the player's compound.</summary>
    public class WaveDirector
    {
        readonly World w;
        readonly Player raiders, target;
        readonly float sizeMultiplier;
        public int wave;
        public int totalWaves = 10;
        public float nextWaveAt = 75f;
        public float interval = 55f;
        /// <summary>Extra multiplier on wave sizes (the campaign uses smaller waves).</summary>
        public float sizeScale = 1f;
        /// <summary>When set, waves march here instead of the target player's main base.</summary>
        public Vector3? targetOverride;
        /// <summary>The last wave brings one extra heavy unit.</summary>
        public bool finalHeavy = true;
        float retarget;
        readonly List<Unit> alive = new List<Unit>();

        public string[] gateNames = { "west", "north", "east" };
        public Vector3[] spawns;

        public WaveDirector(World w, Player raiders, Player target, Difficulty diff)
        {
            this.w = w; this.raiders = raiders; this.target = target;
            sizeMultiplier = diff == Difficulty.Easy ? 0.65f : diff == Difficulty.Hard ? 1.25f : 1f;
            spawns = new[] { new Vector3(4, 0, 50), new Vector3(50, 0, 96), new Vector3(96, 0, 50) };
        }

        public float TimeToNext => Mathf.Max(0f, nextWaveAt - w.elapsed);
        public int Remaining { get { alive.RemoveAll(u => u == null || !u.alive); return alive.Count; } }
        public bool Finished => wave >= totalWaves && Remaining == 0;

        /// <summary>True if this unit belongs to a wave still being tracked.</summary>
        public bool IsWaveUnit(Unit u) => alive.Contains(u);

        /// <summary>Tracks a unit as part of the current wave (used when a saved game is restored).</summary>
        public void Adopt(Unit u) { if (u != null && !alive.Contains(u)) alive.Add(u); }

        public void Tick(float dt)
        {
            if (wave < totalWaves && w.elapsed >= nextWaveAt)
            {
                wave++;
                SpawnWave(wave);
                nextWaveAt += interval;
            }
            retarget -= dt;
            if (retarget <= 0f)
            {
                retarget = 4f;
                var t = TargetPoint();
                alive.RemoveAll(u => u == null || !u.alive);
                foreach (var u in alive) if (u.IsIdle) u.AttackMoveTo(t);
            }
        }

        Vector3 TargetPoint()
        {
            if (targetOverride.HasValue) return targetOverride.Value;
            var hq = w.MainBase(target);
            if (hq != null) return hq.Center;
            foreach (var b in w.buildings) if (b.owner == target) return b.Center;
            return new Vector3(50, 0, 50);
        }

        /// <summary>Name of a spawn point for messages; gateNames should have one entry per spawn.</summary>
        string GateName(int i)
        {
            Debug.Assert(gateNames != null && gateNames.Length == spawns.Length, "WaveDirector: gateNames and spawns differ in length");
            return gateNames != null && i < gateNames.Length ? gateNames[i] : "gate " + (i + 1);
        }

        void SpawnWave(int n)
        {
            var f = raiders.faction;
            UnitDef light = null, raider = null, heavy = null;
            foreach (var u in f.units.Values)
            {
                if (u.role == UnitRole.Light) light = u;
                else if (u.role == UnitRole.Raider) raider = u;
                else if (u.role == UnitRole.Heavy) heavy = u;
            }
            float scale = sizeMultiplier * sizeScale;
            int lights = Mathf.Max(1, Mathf.RoundToInt((2 + n * 1.5f) * scale));
            int raidersN = n >= 3 ? Mathf.RoundToInt((n - 2) * scale) : 0;
            int heavies = n >= 5 ? Mathf.RoundToInt(((n - 3) / 2) * scale) : 0;
            if (n == totalWaves && finalHeavy) heavies += 1;

            // early waves use one gate; later waves split across two
            int gateA = (n - 1) % spawns.Length, gateB = n % spawns.Length;
            bool split = n >= 6 && spawns.Length > 1;
            string from = split ? GateName(gateA) + " and " + GateName(gateB) : GateName(gateA);
            HUD.Message("Wave " + n + " of " + totalWaves + " incoming from the " + from + "!");
            Audio.Sting(Alert.WaveIncoming);
            w.lastAlertPos = spawns[gateA];

            int i = 0;
            Vector3 t = TargetPoint();
            void Spawn(UnitDef def)
            {
                Vector3 s = spawns[split && i % 2 == 1 ? gateB : gateA] + new Vector3(w.Rand(-3f, 3f), 0, w.Rand(-3f, 3f));
                var cell = w.grid.NearestFree(w.grid.WorldToCell(s), 6);
                var u = w.SpawnUnit(def, raiders, MapGrid.CellCenter(cell));
                u.AttackMoveTo(t);
                alive.Add(u);
                i++;
            }
            for (int k = 0; k < lights; k++) Spawn(light);
            for (int k = 0; k < raidersN; k++) Spawn(raider);
            for (int k = 0; k < heavies; k++) Spawn(heavy);
        }
    }
}
