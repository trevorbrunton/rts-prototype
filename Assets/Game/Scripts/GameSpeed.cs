namespace RTS
{
    /// <summary>
    /// Tactical pause and slow motion. Unlike the pause screen, the match stays in play: the player can look around,
    /// select and give orders while time is held or slowed, and they take effect when time moves again.
    /// Offered at every difficulty (single player only, so it gives nobody an unfair edge).
    /// </summary>
    public sealed class GameSpeed
    {
        /// <summary>The speeds a player can pick, fastest first.</summary>
        public static readonly float[] Steps = { 1f, 0.5f, 0.25f };
        static readonly string[] StepNames = { "Full speed", "1/2 speed", "1/4 speed" };

        public const UnityEngine.KeyCode PauseKey = UnityEngine.KeyCode.P;
        public const UnityEngine.KeyCode SlowerKey = UnityEngine.KeyCode.Minus;
        public const UnityEngine.KeyCode FasterKey = UnityEngine.KeyCode.Equals;

        int step;

        /// <summary>True while time is held (tactical pause).</summary>
        public bool Held { get; private set; }
        /// <summary>The index into <see cref="Steps"/> the match runs at when not held.</summary>
        public int Step => step;
        /// <summary>The time scale to run the match at.</summary>
        public float Scale => Held ? 0f : Steps[step];
        /// <summary>A short status line for the HUD; empty at full speed.</summary>
        public string Label => Held ? "Paused: give orders, they start when you resume" : step == 0 ? "" : StepNames[step];
        public string StepName => StepNames[step];

        public static bool AllowedAt(Difficulty d) => true;

        public void TogglePause() => Held = !Held;
        public void Slower() { if (step < Steps.Length - 1) step++; }
        public void Faster() { if (step > 0) step--; }
        /// <summary>Full, half, quarter, then back to full (the one touch button).</summary>
        public void Cycle() => step = (step + 1) % Steps.Length;
        public void Reset() { step = 0; Held = false; }
    }
}
