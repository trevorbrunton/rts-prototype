using UnityEngine;

namespace RTS
{
    /// <summary>Dedicating a keystone at a tier structure (Keystones): paid up front, ready after its time, one per tier a match.</summary>
    public partial class Building
    {
        [System.NonSerialized] public KeystoneDef keystone;
        public float keystoneTimer;

        /// <summary>The keystones this structure can dedicate (its tier's two), or none.</summary>
        public KeystoneDef[] KeystoneChoices
        {
            get
            {
                if (owner == null || owner.faction.keystones == null) return new KeystoneDef[0];
                int tier = def.id == owner.faction.barracks ? 2 : def.id == owner.faction.foundry ? 3 : 0;
                return tier == 0 ? new KeystoneDef[0] : System.Array.FindAll(owner.faction.keystones, k => k.tier == tier);
            }
        }

        public bool TryKeystone(KeystoneDef k, out string why)
        {
            why = null;
            if (!Working) { why = complete ? "Not while adrift" : "Still under construction"; return false; }
            if (System.Array.IndexOf(KeystoneChoices, k) < 0) { why = "Dedicated at another structure"; return false; }
            if (!Keystones.CanChoose(owner, k, out why)) return false;
            owner.Spend(k.ore, k.flux);
            owner.keystonePending.Add(k.tier);
            keystone = k; keystoneTimer = 0f;
            return true;
        }

        void TickKeystone(float dt)
        {
            if (keystone == null) return;
            keystoneTimer += dt;
            if (keystoneTimer < keystone.time) return;
            var done = keystone;
            keystone = null; keystoneTimer = 0f;
            Keystones.Complete(owner, done);
            Fx.Play(FxType.Sparkle, Center + Vector3.up * def.height, owner.color, def.size, 24);
            if (owner == World.I.local) { HUD.Message("Keystone dedicated: " + done.name); Audio.Sting(Alert.UnitReady); }
        }

        /// <summary>A structure lost mid-dedication gives the cost back and reopens the tier.</summary>
        void AbortKeystone()
        {
            if (keystone == null) return;
            owner.Refund(keystone.ore, keystone.flux);
            owner.keystonePending.Remove(keystone.tier);
            keystone = null; keystoneTimer = 0f;
        }
    }
}
