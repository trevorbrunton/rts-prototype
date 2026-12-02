using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Faction power (AoE report, idea 2; Age of Mythology favor, Retold's reusable god powers at rising cost). Each
    /// faction earns a second currency its own way and spends it on one point-targeted power, which costs half as
    /// much again each use in a match, so using it is a choice rather than a once-a-match button.
    /// The Compact earn Mandate by holding ground: kills near their own structures count most. The Drift earn Plunder
    /// from salvage. The Seamkin earn Resonance from their fields standing.
    /// </summary>
    public static class FactionPowers
    {
        public struct PowerDef { public string currency, name, description; public float radius, damage, stun, slow, slowFor, delay; }

        public const int BaseCost = 100;
        public const float Cap = 300f, CostGrowth = 1.5f;
        public const float DefenceRadius = 12f;

        public static PowerDef For(FactionDef f) => f.id switch
        {
            "drift" => new PowerDef { currency = "Plunder", name = "Scuttle Charge", radius = 4f, damage = 45f, slow = 0.5f, slowFor = 5f, delay = 0.5f,
                                      description = "Charges blow under the target: 45 damage and half speed for 5 s within 4." },
            "seamkin" => new PowerDef { currency = "Resonance", name = "Hush", radius = 4f, stun = 3.5f, delay = 0.3f,
                                        description = "The Seam goes quiet: enemy units within 4 are stunned for 3.5 s." },
            _ => new PowerDef { currency = "Mandate", name = "Barrage", radius = 4.5f, damage = 70f, delay = 1.5f,
                                description = "The gate battery fires: 70 damage within 4.5 after a 1.5 s warning." },
        };

        /// <summary>100, 150, 225, then the cap (300) from the fourth use on: always affordable again, never cheap.</summary>
        public static int Cost(int uses) => Mathf.Min((int)Cap, Mathf.RoundToInt(BaseCost * Mathf.Pow(CostGrowth, Mathf.Min(uses, 8))));

        /// <summary>Power a kill earns its killer: the Compact most when defending, the Drift from the salvage it brings.</summary>
        public static float KillEarn(FactionDef f, bool nearOwnStructure, float salvage) => f.id switch
        {
            "compact" => nearOwnStructure ? 6f : 2f,
            "drift" => 1f + salvage * 0.6f,
            _ => 0f,
        };

        /// <summary>The Seamkin's trickle: per field structure standing, per second.</summary>
        public static float FieldEarn(FactionDef f, int fields, float dt) => f.id == "seamkin" ? fields * 0.5f * dt : 0f;

        public static void Earn(Player p, float amount) { if (amount > 0f) p.power = Mathf.Min(Cap, p.power + amount); }

        public static bool TrySpend(Player p, out string why)
        {
            int cost = Cost(p.powerUses);
            if (p.power < cost) { why = "Needs " + cost + " " + For(p.faction).currency + " (you have " + Mathf.FloorToInt(p.power) + ")"; return false; }
            p.power -= cost; p.powerUses++;
            why = null;
            return true;
        }

        /// <summary>The centre of the densest group of at least <paramref name="min"/> points within <paramref name="radius"/> of one of them.</summary>
        public static bool BestCluster(List<Vector3> pts, float radius, int min, out Vector3 at)
        {
            at = default; int best = 0;
            float r2 = radius * radius;
            foreach (var c in pts)
            {
                int n = 0; Vector3 sum = Vector3.zero;
                foreach (var q in pts) { var d = q - c; d.y = 0; if (d.sqrMagnitude <= r2) { n++; sum += q; } }
                if (n > best) { best = n; at = sum / n; }
            }
            return best >= min;
        }
    }
}
