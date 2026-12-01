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

        public List<int> Snapshot()
        {
            var l = new List<int>(states.Length);
            foreach (var s in states) l.Add((int)s);
            return l;
        }

        /// <summary>Restores states from a snapshot of the same mission. Leaves everything unchanged and returns false if it doesn't fit.</summary>
        public bool Restore(List<int> snapshot)
        {
            if (snapshot == null || snapshot.Count != states.Length) return false;
            foreach (var v in snapshot) if (v < 0 || v > (int)ObjectiveState.Failed) return false;
            for (int i = 0; i < states.Length; i++) states[i] = (ObjectiveState)snapshot[i];
            return true;
        }
    }
}
