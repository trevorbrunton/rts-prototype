using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Touch gestures (SC2-lessons report: thumb-first controls). A drag pans the camera, but a finger held still for
    /// HoldToBox seconds before it first moves draws a selection box, so box select needs no button press first.
    /// A long press acts on lift (never while the finger is down), so holding to box can't turn into an attack-move.
    /// </summary>
    public static class TouchGestures
    {
        public const float HoldToBox = 0.3f;
        public const float LongPress = 0.55f;
        /// <summary>Movement under this share of the drag threshold still counts as holding still.</summary>
        public const float StillShare = 0.35f;
        public enum Drag { Pan, Box }
        public enum Lift { Tap, LongPress, None }

        /// <summary>The drag kind, from how long the finger was still before it first moved.</summary>
        public static Drag OnDragStart(float stillFor, bool boxArmed) => boxArmed || stillFor >= HoldToBox ? Drag.Box : Drag.Pan;

        /// <summary>What lifting a finger does: nothing after a drag, else a long press or a tap by how long it was down.</summary>
        public static Lift OnLift(float heldFor, bool dragged) => dragged ? Lift.None : heldFor >= LongPress ? Lift.LongPress : Lift.Tap;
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
