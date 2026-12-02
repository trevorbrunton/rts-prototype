using System;

namespace RTS
{
    /// <summary>
    /// Lantern Tides (Stardew report, feature F): a monthly ring event when the Lantern flares, on the real calendar.
    /// Four tides take turns month by month, so each comes back every four months and in the same month each year:
    /// missing one costs nothing. A tide never blocks play and changes no mission. It only adds one bond point to a
    /// gift for that tide's crew member, so it stays out of self-play and balance rounds, and nothing is lost while away.
    /// </summary>
    public static class LanternTides
    {
        public struct Tide
        {
            public string id, name, blurb;
            /// <summary>The crew member whose gifts count one more this month; null means every crew member.</summary>
            public string crew;
        }

        public const int BonusPoints = 1;

        public static readonly Tide[] All =
        {
            new Tide { id = "vigil", name = "Quiet Hour Vigil", crew = "mbeki",
                blurb = "The ring keeps the 41 minutes of Quiet Hour in silence. Mbeki lights a lamp for each crew lost." },
            new Tide { id = "swap_meet", name = "Swap Meet", crew = "pike",
                blurb = "Drift boats raft up and trade whatever the wrecks gave them. Pike knows every stall." },
            new Tide { id = "chorus_night", name = "Chorus Night", crew = "ledger",
                blurb = "The Seam hums loud enough to hear through the hull. The Ledger records every note." },
            new Tide { id = "spindle_run", name = "Spindle Run", crew = null,
                blurb = "Pilots race the old route to the Spindle and back. The whole ship turns out to watch." },
        };

        /// <summary>The tide for the month containing <paramref name="now"/> (UTC): January, May and September share one.</summary>
        public static Tide For(DateTime now) => All[(now.ToUniversalTime().Month - 1) % All.Length];

        public static Tide Current => For(DateTime.UtcNow);

        /// <summary>Extra bond points this tide adds to a gift for <paramref name="crewId"/>.</summary>
        public static int GiftBonus(Tide t, string crewId) => t.crew == null || t.crew == crewId ? BonusPoints : 0;

        /// <summary>One line for the ring map.</summary>
        public static string Line(Tide t)
        {
            string who = t.crew == null ? "every crew member" : Array.Find(Crew.All, m => m.id == t.crew).name;
            return "This month's Lantern Tide: " + t.name + ". " + t.blurb + " Gifts to " + who + " count one more.";
        }
    }
}
