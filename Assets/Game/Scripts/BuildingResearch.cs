using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Weapons and armour research: one research slot per structure, separate from the unit queue.
    /// AI-facing API: CanResearch(type, out reason), TryResearch(type, out reason), CancelResearch().
    /// </summary>
    public partial class Building
    {
        /// <summary>The upgrade being researched here, or null.</summary>
        [System.NonSerialized] public UpgradeDef research;
        public float researchTimer, researchTime;
        int researchLevel;

        public bool Researching => research != null;
        public bool IsResearchBuilding => owner != null && def.id == owner.faction.researchAt;
        public float ResearchFraction => research != null && researchTime > 0f ? Mathf.Clamp01(researchTimer / researchTime) : 0f;
        /// <summary>Level being researched (1-based), 0 when idle.</summary>
        public int ResearchLevel => research != null ? researchLevel : 0;

        public bool CanResearch(UpgradeType t, out string reason)
        {
            if (!alive || owner == null) { reason = "Dead"; return false; }
            reason = !IsResearchBuilding ? "Research happens at the " + owner.faction.Building(owner.faction.researchAt).name
                                         : UpgradeRules.CheckResearch(owner, t, complete, Researching);
            if (reason == null && adrift) reason = "Adrift: moor it first";
            return reason == null;
        }

        public bool TryResearch(UpgradeType t, out string reason)
        {
            if (!CanResearch(t, out reason)) return false;
            var u = owner.faction.Upgrade(t);
            researchLevel = owner.Level(t) + 1;
            UpgradeRules.Cost(u, researchLevel, out int ore, out int flux, out float time);
            owner.Spend(ore, flux);
            owner.researching[(int)t] = true;
            research = u; researchTimer = 0f; researchTime = time;
            return true;
        }

        /// <summary>Stops the research here and refunds it in full.</summary>
        public void CancelResearch()
        {
            if (research == null) return;
            UpgradeRules.Cost(research, researchLevel, out int ore, out int flux, out _);
            owner.Refund(ore, flux);
            owner.researching[(int)research.type] = false;
            research = null; researchTimer = 0f;
        }

        void TickResearch(float dt)
        {
            if (research == null) return;
            researchTimer += dt;
            if (researchTimer < researchTime) return;
            var done = research;
            research = null; researchTimer = 0f;
            owner.researching[(int)done.type] = false;
            owner.upgradeLevel[(int)done.type] = Mathf.Max(owner.upgradeLevel[(int)done.type], researchLevel);
            Fx.Play(FxType.Sparkle, Center + Vector3.up * def.height, owner.color, def.size, 16);
            if (owner == World.I.local)
            {
                Audio.Sting(Alert.UnitReady);
                HUD.Message(done.name + " " + researchLevel + " complete");
            }
        }

        /// <summary>A destroyed structure loses its research (no refund) and frees the upgrade for another structure.</summary>
        void AbortResearch()
        {
            if (research == null) return;
            owner.researching[(int)research.type] = false;
            research = null;
        }
    }
}
