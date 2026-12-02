using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RTS
{
    /// <summary>One option an AI weighed: what it was, its score, and why it scored that way (or why it was ruled out).</summary>
    public struct BrainOption
    {
        public string label;
        public float score;
        public string why;

        public BrainOption(string label, float score, string why = null) { this.label = label; this.score = score; this.why = why; }

        public override string ToString() =>
            label + " " + score.ToString("0.00", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")");
    }

    /// <summary>One decision: when, about what, what was chosen and why, and the options it beat.</summary>
    public sealed class BrainDecision
    {
        public float time;
        public string topic, chosen, why, confidence;
        public float score;
        public BrainOption[] rejected;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(Clock(time)).Append(' ').Append(topic).Append(": ").Append(chosen);
            if (!string.IsNullOrEmpty(why)) sb.Append(" (").Append(why).Append(')');
            if (!string.IsNullOrEmpty(confidence)) sb.Append(" [").Append(confidence).Append(']');
            if (rejected != null && rejected.Length > 0)
            {
                sb.Append("; beat ");
                for (int i = 0; i < rejected.Length; i++) { if (i > 0) sb.Append(", "); sb.Append(rejected[i]); }
            }
            return sb.ToString();
        }

        public static string Clock(float t)
        {
            int s = (int)t;
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// What one computer player decided and why, for the dev overlay (H1) and the "RTS aitest brain:" line.
    /// It keeps the last few decisions with the options each one beat (a ring buffer, so a long match never grows it),
    /// a live board of what the AI is weighing right now (one line per topic, overwritten each think), and a count of
    /// decisions by topic.
    /// Off by default. Recording only ever reads the AI's state: it draws no random numbers and changes nothing, so a
    /// match plays the same with it on or off. Callers check <see cref="Enabled"/> before building any text, so a
    /// disabled log costs nothing.
    /// </summary>
    public sealed class BrainLog
    {
        public bool Enabled;
        readonly BrainDecision[] ring;
        int next, count;
        public int Total { get; private set; }
        readonly SortedDictionary<string, int> byTopic = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        readonly SortedDictionary<string, string> board = new SortedDictionary<string, string>(System.StringComparer.Ordinal);

        public BrainLog(int capacity = 48)
        {
            ring = new BrainDecision[System.Math.Max(1, capacity)];
        }

        public int Capacity => ring.Length;
        public int Count => count;

        /// <summary>Records a decision (nothing when disabled). <paramref name="rejected"/> may be null.</summary>
        public void Record(float time, string topic, string chosen, float score = 0f, string why = null, BrainOption[] rejected = null, string confidence = null)
        {
            if (!Enabled) return;
            var d = ring[next] ?? (ring[next] = new BrainDecision());
            d.time = time; d.topic = topic; d.chosen = chosen; d.score = score; d.why = why; d.rejected = rejected; d.confidence = confidence;
            next = (next + 1) % ring.Length;
            if (count < ring.Length) count++;
            Total++;
            byTopic.TryGetValue(topic, out int n);
            byTopic[topic] = n + 1;
        }

        /// <summary>What the AI is weighing on a topic right now (overwrites the last line for it).</summary>
        public void Board(string topic, string line)
        {
            if (!Enabled) return;
            board[topic] = line;
        }

        /// <summary>The live board, sorted by topic.</summary>
        public IEnumerable<KeyValuePair<string, string>> BoardLines => board;

        public int CountOf(string topic) => byTopic.TryGetValue(topic, out int n) ? n : 0;

        /// <summary>The i-th most recent decision (0: the latest), or null.</summary>
        public BrainDecision Recent(int i)
        {
            if (i < 0 || i >= count) return null;
            int at = (next - 1 - i + ring.Length * 2) % ring.Length;
            return ring[at];
        }

        /// <summary>The latest decision on a topic still held, or null.</summary>
        public BrainDecision Latest(string topic)
        {
            for (int i = 0; i < count; i++) { var d = Recent(i); if (d.topic == topic) return d; }
            return null;
        }

        public void Clear()
        {
            for (int i = 0; i < ring.Length; i++) ring[i] = null;
            next = count = 0; Total = 0;
            byTopic.Clear(); board.Clear();
        }

        /// <summary>"decisions=12 launch:3 retreat:1 strategy:8 last=4:10_launch:_attack" (or "off" when never enabled).</summary>
        public string Summary()
        {
            if (!Enabled && Total == 0) return "off";
            var sb = new StringBuilder("decisions=").Append(Total);
            foreach (var kv in byTopic) sb.Append(' ').Append(kv.Key).Append(':').Append(kv.Value);
            var last = Recent(0);
            if (last != null) sb.Append(" last=").Append((BrainDecision.Clock(last.time) + " " + last.topic + ": " + last.chosen).Replace(' ', '_'));
            return sb.ToString();
        }
    }
}
