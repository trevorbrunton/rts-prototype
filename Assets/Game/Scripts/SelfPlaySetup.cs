using System.Collections.Generic;

namespace RTS
{
    /// <summary>
    /// Which faction plays which side in a match, by faction index (Factions.All). Used by the skirmish menu, the
    /// AI-vs-AI hooks (-rts-faction, -rts-faction1) and tools/selfplay.sh, so every pairing of the three factions can be played.
    /// </summary>
    public static class SelfPlaySetup
    {
        public static int FactionCount => Factions.All.Length;

        /// <summary>A faction index forced into range (an unknown one becomes the nearest valid one).</summary>
        public static int ClampFaction(int i) => i < 0 ? 0 : i >= FactionCount ? FactionCount - 1 : i;

        /// <summary>
        /// The opponent when only one side's faction is given: the Compact meets the Drift and everyone else meets the
        /// Compact. Matches the old two-faction rule (the other one) for the Compact and the Drift.
        /// </summary>
        public static int DefaultOpponent(int faction0) => faction0 == 0 ? 1 : 0;

        /// <summary>Slot 0's and slot 1's factions for match number <paramref name="match"/> of a run: sides swap every other match.</summary>
        public static (int, int) Sides(int faction0, int faction1, int match) => match % 2 == 1 ? (faction1, faction0) : (faction0, faction1);

        /// <summary>Every pairing of two factions (lower index first), with or without mirror matches.</summary>
        public static List<(int, int)> Pairings(bool mirrors)
        {
            var list = new List<(int, int)>();
            for (int a = 0; a < FactionCount; a++)
                for (int b = mirrors ? a : a + 1; b < FactionCount; b++) list.Add((a, b));
            return list;
        }
    }
}
