using UnityEngine;

namespace RTS
{
    /// <summary>How long an anchor recharges after a unit steps in: bigger units take longer (GateTuning).</summary>
    public static class GateRules
    {
        public static float Cooldown(UnitDef u) => Mathf.Max(1, u.supply) * GateTuning.CooldownPerSupply;
    }

    /// <summary>
    /// Gate Anchors, the Compact's signature: a player may have two (BuildingDef.maxCount). Once both are finished they
    /// link, and a unit of theirs that steps into one comes out at the other after GateTuning.TransitDelay. Each unit
    /// recharges the anchor it entered by GateRules.Cooldown, which limits how fast an army can cross. Destroying either
    /// anchor breaks the link. AI-facing API: GatePartner, GateCooldownLeft, TryAccept (and Unit.Transit).
    /// </summary>
    public partial class Building
    {
        float gateCooldown;

        public bool IsGate => def.gateLink;
        /// <summary>The anchor this one is linked to, or null (only one, unfinished, destroyed, or not an anchor).</summary>
        public Building GatePartner => def.gateLink && World.I != null ? World.I.GatePartner(this) : null;
        public float GateCooldownLeft => gateCooldown;

        /// <summary>Takes a unit into the gate now, or says why not (no link, recharging, someone else's unit...).</summary>
        public bool TryAccept(Unit u, out string reason)
        {
            reason = null;
            var to = GatePartner;
            if (!IsGate) reason = "Not a Gate Anchor";
            else if (u == null || !u.alive) reason = "No unit";
            else if (u.owner == null || !u.owner.IsAlly(owner)) reason = "Not your anchor";   // an ally's anchors take your units too
            else if (!Working) reason = "Still under construction";
            else if (to == null) reason = "Needs a second finished " + def.name;
            else if (u.InGate || u.Phased) reason = "Busy";
            else if (gateCooldown > 0f) reason = "Recharging";
            if (reason != null) return false;
            gateCooldown = GateRules.Cooldown(u.def);
            u.EnterGate(this, to, GateTuning.TransitDelay);
            if (owner == World.I.local || u.owner == World.I.local) Audio.Play(Sfx.Mine, Center);
            return true;
        }

        void TickGate(float dt)
        {
            if (gateCooldown > 0f) gateCooldown = Mathf.Max(0f, gateCooldown - dt);
        }

        /// <summary>Puts a saved recharge back (never more than the biggest unit's).</summary>
        public void RestoreGateCooldown(float seconds)
        {
            if (!IsGate || !(seconds > 0f)) return;
            gateCooldown = Mathf.Min(seconds, 3f * GateTuning.CooldownPerSupply);
        }
    }
}
