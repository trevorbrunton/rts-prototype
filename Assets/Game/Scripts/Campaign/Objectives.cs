using System;
using System.Collections.Generic;

namespace RTS
{
    public enum ObjectiveState { Locked, Active, Done, Failed }

    /// <summary>One mission objective. Primary objectives come one at a time; bonus objectives run alongside, some against a deadline.</summary>
    [Serializable]
    public class ObjectiveDef
    {
        public string id, text, hintMouse, hintTouch;
        public bool bonus;
        /// <summary>Bonus deadline in seconds of game time (0 = none).</summary>
        public float timeLimit;
        /// <summary>Amount the condition counts to, for objectives that count (ore gathered, units trained...).</summary>
        public int target;
    }

    /// <summary>One objective's saved state, by id and state name so saves survive objectives being added or reordered.</summary>
    [Serializable]
    public class ObjectiveSave
    {
        public string id, state;
    }

    /// <summary>
    /// Plain C# objective state machine. The mission code says whether an objective's condition is met;
    /// the tracker decides which objectives are being checked and what happens next.
    /// </summary>
    public class ObjectiveTracker
    {
        public readonly List<ObjectiveDef> defs;
        readonly ObjectiveState[] states;

        /// <summary>Raised for every state change, in order.</summary>
        public event Action<ObjectiveDef, ObjectiveState> Changed;

        public ObjectiveTracker(IList<ObjectiveDef> objectives)
        {
            defs = new List<ObjectiveDef>(objectives);
            states = new ObjectiveState[defs.Count];
            bool firstPrimary = true;
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].bonus) states[i] = ObjectiveState.Active;
                else if (firstPrimary) { states[i] = ObjectiveState.Active; firstPrimary = false; }
                else states[i] = ObjectiveState.Locked;
            }
        }

        public int Count => defs.Count;
        public ObjectiveState StateAt(int i) => states[i];

        public ObjectiveState StateOf(string id)
        {
            int i = IndexOf(id);
            return i < 0 ? ObjectiveState.Locked : states[i];
        }

        int IndexOf(string id) => defs.FindIndex(d => d.id == id);

        /// <summary>The active primary objective, or null when they are all done.</summary>
        public ObjectiveDef Current
        {
            get
            {
                for (int i = 0; i < defs.Count; i++) if (!defs[i].bonus && states[i] == ObjectiveState.Active) return defs[i];
                return null;
            }
        }

        public int PrimaryCount { get { int n = 0; foreach (var d in defs) if (!d.bonus) n++; return n; } }

        public int PrimaryDoneCount
        {
            get { int n = 0; for (int i = 0; i < defs.Count; i++) if (!defs[i].bonus && states[i] == ObjectiveState.Done) n++; return n; }
        }

        public bool AllPrimaryDone => PrimaryDoneCount == PrimaryCount;

        void Set(int i, ObjectiveState s)
        {
            if (states[i] == s) return;
            states[i] = s;
            Changed?.Invoke(defs[i], s);
        }

        /// <summary>Marks an active objective done; a primary one unlocks the next primary. False if it wasn't active.</summary>
        public bool Complete(string id)
        {
            int i = IndexOf(id);
            if (i < 0 || states[i] != ObjectiveState.Active) return false;
            Set(i, ObjectiveState.Done);
            if (!defs[i].bonus)
                for (int j = i + 1; j < defs.Count; j++)
                    if (!defs[j].bonus && states[j] == ObjectiveState.Locked) { Set(j, ObjectiveState.Active); break; }
            return true;
        }

        /// <summary>Checks the active objectives: met ones complete, bonuses past their deadline fail.</summary>
        public void Update(float elapsed, Func<string, bool> isMet)
        {
            for (int i = 0; i < defs.Count; i++)
            {
                if (states[i] != ObjectiveState.Active) continue;
                var d = defs[i];
                if (d.bonus && d.timeLimit > 0f && elapsed > d.timeLimit) { Set(i, ObjectiveState.Failed); continue; }
                if (isMet != null && isMet(d.id)) Complete(d.id);
            }
        }

        public float TimeLeft(string id, float elapsed)
        {
            int i = IndexOf(id);
            if (i < 0 || defs[i].timeLimit <= 0f) return 0f;
            return Math.Max(0f, defs[i].timeLimit - elapsed);
        }

        /// <summary>The mission is over: bonuses not yet earned are missed.</summary>
        public void Finish()
        {
            for (int i = 0; i < defs.Count; i++)
                if (defs[i].bonus && states[i] == ObjectiveState.Active) Set(i, ObjectiveState.Failed);
        }

        public List<ObjectiveSave> Snapshot()
        {
            var l = new List<ObjectiveSave>(states.Length);
            for (int i = 0; i < defs.Count; i++) l.Add(new ObjectiveSave { id = defs[i].id, state = states[i].ToString() });
            return l;
        }

        /// <summary>
        /// Restores states by objective id. Unknown ids are ignored. A missing primary counts as done when the save had
        /// already reached a primary after it (an objective added to the mission since); other missing ones keep their
        /// defaults. Then the primaries are tidied so exactly the first unfinished one is active. Returns false, changing nothing,
        /// for a null snapshot or an unknown state name.
        /// </summary>
        public bool Restore(List<ObjectiveSave> snapshot)
        {
            if (snapshot == null) return false;
            var next = (ObjectiveState[])states.Clone();
            foreach (var s in snapshot)
            {
                if (s == null || string.IsNullOrEmpty(s.state)) return false;
                if (int.TryParse(s.state, out _) || !Enum.TryParse(s.state, false, out ObjectiveState st) || !Enum.IsDefined(typeof(ObjectiveState), st)) return false;
                int i = IndexOf(s.id);
                if (i >= 0) next[i] = st;
            }
            // a primary the save doesn't know (added to the mission since) that sits before one the save had reached
            // is behind the player: count it as done rather than send them back to it
            var known = new HashSet<string>();
            foreach (var s in snapshot) known.Add(s.id);
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].bonus || known.Contains(defs[i].id)) continue;
                for (int j = i + 1; j < defs.Count; j++)
                    if (!defs[j].bonus && known.Contains(defs[j].id) && (next[j] == ObjectiveState.Done || next[j] == ObjectiveState.Active))
                    { next[i] = ObjectiveState.Done; break; }
            }
            bool activeGiven = false;
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].bonus) continue;
                if (next[i] == ObjectiveState.Done) continue;
                next[i] = activeGiven ? ObjectiveState.Locked : ObjectiveState.Active;
                activeGiven = true;
            }
            Array.Copy(next, states, states.Length);
            return true;
        }
    }
}
