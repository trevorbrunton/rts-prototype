using System;

namespace RTS
{
    /// <summary>The opening doctrine cards (Civ report, feature E). Saved by name: add new ones at the end.</summary>
    public enum Doctrine { None, SteadyHands, Outriders, DugIn }

    /// <summary>
    /// One card picked before each match (skirmish, holdout, mission or mutation), each worth about 10% and right in
    /// some matches and wrong in others: an economy, scouting or a defence. Human players only; self-play never picks.
    /// </summary>
    public static class Doctrines
    {
        public static readonly Doctrine[] Cards = { Doctrine.SteadyHands, Doctrine.Outriders, Doctrine.DugIn };

        public static float GatherScale(Doctrine d) => d == Doctrine.SteadyHands ? 1.1f : 1f;
        public static float VisionScale(Doctrine d) => d == Doctrine.Outriders ? 1.1f : 1f;
        public static float StructureHealthScale(Doctrine d) => d == Doctrine.DugIn ? 1.1f : 1f;

        public static string Name(Doctrine d) => d switch
        {
            Doctrine.SteadyHands => "Steady Hands",
            Doctrine.Outriders => "Outriders",
            Doctrine.DugIn => "Dug In",
            _ => "No doctrine",
        };

        public static string Describe(Doctrine d) => d switch
        {
            Doctrine.SteadyHands => "Workers bring back 10% more. Best when you have time to build up.",
            Doctrine.Outriders => "Every unit sees 10% further. Best on open maps and against raiders.",
            Doctrine.DugIn => "Structures have 10% more health. Best when you must hold ground.",
            _ => "",
        };

        public static Doctrine Parse(string s) => s != null && Enum.TryParse(s, out Doctrine d) && Enum.IsDefined(typeof(Doctrine), d) ? d : Doctrine.None;
    }
}
