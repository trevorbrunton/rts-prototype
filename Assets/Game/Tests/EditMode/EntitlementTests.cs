using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The trial: chapter 1 free, the rest with the full game (one subscription covers everything; no payments yet).</summary>
    public class EntitlementTests
    {
        sealed class MemoryStore : IEntitlementStore
        {
            public readonly Dictionary<string, int> values = new Dictionary<string, int>();
            public int Get(string key, int fallback) => values.TryGetValue(key, out var v) ? v : fallback;
            public void Set(string key, int value) => values[key] = value;
        }

        [Test]
        public void TheTrialPlaysChapterOneOnly()
        {
            var e = new StubEntitlements(new MemoryStore());
            Assert.AreEqual(Entitlement.Trial, e.Current);
            foreach (var m in CampaignDefs.Missions)
                Assert.AreEqual(m.chapter == Entitlements.TrialChapter, Entitlements.CanPlay(e.Current, m), m.id);
        }

        [Test]
        public void TheFullGamePlaysEveryMission()
        {
            foreach (var m in CampaignDefs.Missions) Assert.IsTrue(Entitlements.CanPlay(Entitlement.Full, m), m.id);
        }

        [Test]
        public void SkirmishAndHoldoutAreInTheTrial()
        {
            Assert.IsTrue(Entitlements.CanPlay(Entitlement.Trial, ScenarioId.Skirmish));
            Assert.IsTrue(Entitlements.CanPlay(Entitlement.Trial, ScenarioId.Holdout));
        }

        [Test]
        public void TheStubUnlocksWithoutPaymentAndRemembers()
        {
            var store = new MemoryStore();
            var e = new StubEntitlements(store);
            Assert.IsTrue(e.Unlock(out var msg));
            StringAssert.Contains("test", msg.ToLowerInvariant(), "says it is a stand-in, not a purchase");
            Assert.AreEqual(Entitlement.Full, new StubEntitlements(store).Current, "kept between sessions");
            e.ResetToTrial();
            Assert.AreEqual(Entitlement.Trial, new StubEntitlements(store).Current);
        }

        [Test]
        public void ALockedMissionSaysHowToOpenIt()
        {
            var m = CampaignDefs.Missions.Find(x => x.chapter > Entitlements.TrialChapter);
            Assert.IsNotNull(m, "a mission past the trial exists");
            StringAssert.Contains("full game", Entitlements.LockedReason(m).ToLowerInvariant());
        }
    }
}
