namespace RTS
{
    /// <summary>Full: the desktop game, capped only by supply. Squad: the phone game, a small army per side.</summary>
    public enum ArmySize { Full = 0, Squad = 1 }

    /// <summary>
    /// The phone army cap (SC2-lessons report, section 6): about 15 to 20 combat units a side, so a phone screen stays
    /// readable and every unit matters. Workers don't count. It limits training only: scripted spawns, raid waves and
    /// mission reinforcements are not refused.
    /// </summary>
    public static class ArmyRules
    {
        public const int SquadCap = 18;

        /// <summary>The cap for a match setting; 0 means no cap.</summary>
        public static int CapFor(ArmySize s) => s == ArmySize.Squad ? SquadCap : 0;

        public static ArmySize DefaultFor(bool mobile) => mobile ? ArmySize.Squad : ArmySize.Full;

        /// <summary>Whether a unit of this type counts toward the cap.</summary>
        public static bool Counts(UnitDef u) => u != null && !u.IsWorker && !u.isCommander;
    }
}
