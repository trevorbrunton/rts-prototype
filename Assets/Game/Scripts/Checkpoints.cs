namespace RTS
{
    /// <summary>
    /// When to take a checkpoint (SC2-lessons report: retry from a checkpoint). A step is the number of primary
    /// objectives done in a mission, or the wave reached in the holdout; each new step reached is marked once.
    /// </summary>
    public sealed class CheckpointClock
    {
        int step;

        public CheckpointClock(int startAt = -1) { step = startAt; }

        /// <summary>True when <paramref name="now"/> is a step past every one seen (and not the first one seen).</summary>
        public bool Advanced(int now)
        {
            if (step < 0) { step = now; return false; }
            if (now <= step) return false;
            step = now;
            return true;
        }

        public static string MissionLabel(string objective) => "Checkpoint: " + objective;
        public static string HoldoutLabel(int wave) => "Checkpoint: wave " + wave;
    }
}
