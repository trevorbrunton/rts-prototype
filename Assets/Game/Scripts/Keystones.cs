using System;
using System.Collections.Generic;

namespace RTS
{
    /// <summary>What a keystone does. Saved by name: add new ones at the end.</summary>
    public enum KeystoneEffect { None, TurretRange, Gather, Damage, Speed }

    /// <summary>One keystone: a faction's choice at a tier, dedicated at that tier's structure.</summary>
    public sealed class KeystoneDef
    {
        public string id, name, description, hotkey;
        public int tier, ore, flux;
        public float time = 30f;
        public KeystoneEffect effect;
    }

    /// <summary>
    /// Keystones (AoE report, idea 1; AoE IV landmarks, Age of Mythology minor gods): at tier 2 (the barracks) and
    /// tier 3 (the heavy production structure) a player dedicates one of two faction keystones. Each pushes the match
    /// a different way (a fortress or logistics, an arsenal or mobility) and closes the other for the match. Effects are
    /// modest (10% or less, turrets 1.5 range) and belong to the player who chose them. The computer picks by its own
    /// random numbers, so self-play rounds sample both.
    /// </summary>
    public static class Keystones
    {
        public const float GatherBonus = 1.1f, DamageBonus = 1.08f, SpeedBonus = 1.08f, TurretRangeBonus = 1.5f;

        public static KeystoneDef[] For(string faction, (string id, string name, string description)[] picks)
        {
            var effects = new[] { KeystoneEffect.TurretRange, KeystoneEffect.Gather, KeystoneEffect.Damage, KeystoneEffect.Speed };
            var list = new KeystoneDef[4];
            for (int i = 0; i < 4; i++)
                list[i] = new KeystoneDef
                {
                    id = picks[i].id, name = picks[i].name, description = picks[i].description, effect = effects[i],
                    tier = i < 2 ? 2 : 3, ore = i < 2 ? 150 : 175, flux = i < 2 ? 50 : 100, time = i < 2 ? 30f : 40f,
                    hotkey = i % 2 == 0 ? "K" : "I",
                };
            return list;
        }

        /// <summary>The structure that dedicates a tier's keystones: the barracks for tier 2, the heavy production structure for tier 3.</summary>
        public static BuildingDef TierBuilding(FactionDef f, int tier) => f.Building(tier == 2 ? f.barracks : f.foundry);

        static KeystoneDef ById(Player p, string id)
        {
            var all = p.faction.keystones;
            for (int i = 0; i < all.Length; i++) if (all[i].id == id) return all[i];
            return null;
        }

        public static KeystoneDef ChosenAt(Player p, int tier)
        {
            for (int i = 0; i < p.keystones.Count; i++) { var k = ById(p, p.keystones[i]); if (k != null && k.tier == tier) return k; }
            return null;
        }

        public static bool CanChoose(Player p, KeystoneDef k, out string why)
        {
            why = null;
            var chosen = ChosenAt(p, k.tier);
            if (chosen != null) { why = chosen.id == k.id ? k.name + " is already dedicated." : "Tier " + k.tier + " is " + chosen.name + " this match."; return false; }
            if (p.keystonePending.Contains(k.tier)) { why = "A tier " + k.tier + " keystone is being dedicated."; return false; }
            if (p.ore < k.ore) { why = "Not enough ore"; return false; }
            if (p.flux < k.flux) { why = "Not enough flux"; return false; }
            return true;
        }

        public static void Complete(Player p, KeystoneDef k)
        {
            p.keystonePending.Remove(k.tier);
            if (!p.keystones.Contains(k.id) && ChosenAt(p, k.tier) == null) p.keystones.Add(k.id);   // one per tier, always
            p.RefreshKeystones();
        }

        public static bool Has(Player p, KeystoneEffect e)
        {
            for (int i = 0; i < p.keystones.Count; i++) { var k = ById(p, p.keystones[i]); if (k != null && k.effect == e) return true; }
            return false;
        }

        public static KeystoneDef AIPick(FactionDef f, int tier, Random rng)
        {
            var two = Array.FindAll(f.keystones, k => k.tier == tier);
            return two[rng.Next(two.Length)];
        }
    }
}
