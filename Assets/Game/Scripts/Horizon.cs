using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>One thing about to finish: a unit, a structure, a research level, a wave, a returning commander.</summary>
    public struct HorizonItem
    {
        public string what;
        public float secondsLeft, total;
        public float Done => total > 0f ? Mathf.Clamp01(1f - secondsLeft / total) : 1f;
    }

    /// <summary>
    /// The horizon tray (Civ report, feature A: "there's always something on the horizon"): a strip at the screen's
    /// left edge that always shows the next few things about to finish, soonest first, each pulsing as it lands.
    /// </summary>
    public static class Horizon
    {
        public const int Shown = 3;
        public const float PulseUnder = 2f;

        public static List<HorizonItem> Pick(List<HorizonItem> items, int max)
        {
            var list = items.FindAll(i => i.secondsLeft > 0f && !float.IsInfinity(i.secondsLeft) && !float.IsNaN(i.secondsLeft));
            list.Sort((a, b) => a.secondsLeft.CompareTo(b.secondsLeft));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        public static string Line(HorizonItem i)
        {
            int s = Mathf.CeilToInt(i.secondsLeft);
            return i.what + "  " + (s >= 60 ? s / 60 + ":" + (s % 60).ToString("00") : s + "s");
        }

        public static bool Pulses(HorizonItem i) => i.secondsLeft <= PulseUnder;

        /// <summary>Everything of the player's that is under way (allocates; called a few times a second at most).</summary>
        public static List<HorizonItem> Collect(GameManager gm, World w)
        {
            var items = new List<HorizonItem>();
            var me = w.local;
            if (me == null) return items;
            foreach (var b in w.buildings)
            {
                if (b == null || !b.alive || b.owner != me) continue;
                if (!b.complete)
                {
                    // construction moves only while workers build it, each adding its own share: no builders, no countdown
                    int builders = 0;
                    foreach (var u in w.units) if (u != null && u.alive && u.owner == me && u.order == OrderType.Build && u.buildTarget == b) builders++;
                    if (builders > 0)
                        items.Add(new HorizonItem { what = b.def.name, secondsLeft = (1f - b.progress) * b.def.buildTime / builders, total = b.def.buildTime / builders });
                }
                else if (b.Working)   // a hulk adrift or settling (Moorings) has its queue and research on hold
                {
                    if (b.queue.Count > 0)
                        items.Add(new HorizonItem { what = b.queue[0].name, secondsLeft = b.queue[0].buildTime - b.prodTimer, total = b.queue[0].buildTime });
                    if (b.research != null)
                        items.Add(new HorizonItem { what = b.research.name + " " + (b.owner.Level(b.research.type) + 1), secondsLeft = b.researchTime - b.researchTimer, total = b.researchTime });
                }
            }
            var waves = gm.waves;
            if (waves != null && waves.wave < waves.totalWaves)
                items.Add(new HorizonItem { what = "Wave " + (waves.wave + 1), secondsLeft = waves.TimeToNext, total = waves.interval });
            if (gm.commanders != null && me.faction.commander != null)
            {
                float back = gm.commanders.RespawnLeft(me);
                if (back > 0f) items.Add(new HorizonItem { what = me.faction.commander.name.Split(' ')[^1] + " returns", secondsLeft = back, total = CommanderRules.RespawnTime });
            }
            return items;
        }
    }
}
