using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Touch gestures (SC2-lessons report: thumb-first controls). A drag pans the camera, but a finger held still for
    /// HoldToBox seconds and then dragged draws a selection box, so box select needs no button press first.
    /// </summary>
    public static class TouchGestures
    {
        public const float HoldToBox = 0.3f;
        public const float LongPress = 0.55f;
        public enum Drag { Pan, Box }

        public static Drag OnDragStart(float heldFor, bool boxArmed, bool longPressFired) =>
            boxArmed || !longPressFired && heldFor >= HoldToBox ? Drag.Box : Drag.Pan;
    }

    /// <summary>The select-by-type buttons: one per combat unit type the player has, lightest role first.</summary>
    public static class UnitTypeRow
    {
        public struct Entry { public UnitDef def; public int count; }

        public static List<Entry> Build(IEnumerable<UnitDef> have, int max)
        {
            var counts = new Dictionary<UnitDef, int>();
            var order = new List<UnitDef>();
            foreach (var d in have)
            {
                if (d == null || d.IsWorker) continue;
                if (!counts.ContainsKey(d)) { counts[d] = 0; order.Add(d); }
                counts[d]++;
            }
            order.Sort((a, b) => a.role != b.role ? Rank(a).CompareTo(Rank(b)) : string.CompareOrdinal(a.id, b.id));
            var row = new List<Entry>();
            for (int i = 0; i < order.Count && i < max; i++) row.Add(new Entry { def = order[i], count = counts[order[i]] });
            return row;
        }

        static int Rank(UnitDef d) => d.role == UnitRole.Light ? 0 : d.role == UnitRole.Raider ? 1 : d.role == UnitRole.Heavy ? 2 : 3;
    }
}
