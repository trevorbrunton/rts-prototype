using UnityEngine;

namespace RTS
{
    /// <summary>Trial: chapter 1 of the campaign plus skirmish and holdout. Full: everything (one subscription, no item sales).</summary>
    public enum Entitlement { Trial = 0, Full = 1 }

    /// <summary>Where an entitlement is kept. PlayerPrefs in the game; a dictionary in tests.</summary>
    public interface IEntitlementStore
    {
        int Get(string key, int fallback);
        void Set(string key, int value);
    }

    /// <summary>What the player may play. A store's receipt check replaces StubEntitlements later; the rules stay here.</summary>
    public interface IEntitlementSource
    {
        Entitlement Current { get; }
        /// <summary>Unlocks the full game, or says why not. The stub always succeeds and takes no payment.</summary>
        bool Unlock(out string message);
    }

    /// <summary>The gate (SC2-lessons report: the first chapter free as the trial). Rules only; see the source for state.</summary>
    public static class Entitlements
    {
        public const int TrialChapter = 1;

        /// <summary>The game's source. A stub that keeps its state in PlayerPrefs until real payments exist.</summary>
        public static IEntitlementSource Source { get; set; } = new StubEntitlements(new PrefsStore());
        public static Entitlement Current => Source.Current;

        public static bool CanPlay(Entitlement e, MissionDef m) => e == Entitlement.Full || m != null && m.chapter <= TrialChapter;
        /// <summary>Skirmish and holdout are in the trial; campaign missions are checked one by one.</summary>
        public static bool CanPlay(Entitlement e, ScenarioId s) => s != ScenarioId.Campaign || e == Entitlement.Full || TrialChapter > 0;
        public static bool CanPlay(MissionDef m) => CanPlay(Current, m);

        public static string LockedReason(MissionDef m) =>
            "Chapter " + m.chapter + " is in the full game. The trial is chapter " + TrialChapter + ", skirmish and holdout.";

        sealed class PrefsStore : IEntitlementStore
        {
            public int Get(string key, int fallback) => PlayerPrefs.GetInt(key, fallback);
            public void Set(string key, int value) { PlayerPrefs.SetInt(key, value); PlayerPrefs.Save(); }
        }
    }

    /// <summary>A stand-in for the store: Unlock flips the entitlement at once, with no payment, and it is remembered.</summary>
    public sealed class StubEntitlements : IEntitlementSource
    {
        const string Key = "entitlement";
        readonly IEntitlementStore store;

        public StubEntitlements(IEntitlementStore store) { this.store = store; }

        public Entitlement Current => store.Get(Key, (int)Entitlement.Trial) == (int)Entitlement.Full ? Entitlement.Full : Entitlement.Trial;

        public bool Unlock(out string message)
        {
            store.Set(Key, (int)Entitlement.Full);
            message = "Full game unlocked (test stub: no payment was taken).";
            return true;
        }

        /// <summary>Back to the trial, for testing the gate.</summary>
        public void ResetToTrial() => store.Set(Key, (int)Entitlement.Trial);
    }
}
