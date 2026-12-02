using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Monthly drops (SC2-lessons report): the manifest's rules, checked in CI so a bad drop never ships.</summary>
    public class ContentDropTests
    {
        static MissionDef M(string id, string drop = null) => new MissionDef
        {
            id = id, title = id, story = "s", debrief = "d", defeat = "x", drop = drop, chapter = 4,
            objectives = new List<ObjectiveDef> { new ObjectiveDef { id = "o", text = "t" } },
        };

        static ContentDrop D(string id, int y, int mo, params string[] missions) =>
            new ContentDrop { id = id, release = new DateTime(y, mo, 1, 0, 0, 0, DateTimeKind.Utc), missions = missions };

        [Test]
        public void TheShippedManifestIsValid()
        {
            CollectionAssert.IsEmpty(ContentDrops.Validate(ContentDrops.All, CampaignDefs.Missions));
        }

        [Test]
        public void BaseMissionsAreAlwaysOut()
        {
            foreach (var m in CampaignDefs.Missions)
                if (m.drop == null) Assert.IsTrue(ContentDrops.IsReleased(m, new DateTime(2000, 1, 1)), m.id);
        }

        [Test]
        public void ADropMissionIsHiddenUntilItsDate()
        {
            var drops = new List<ContentDrop> { D("2027-01", 2027, 1, "m1", "m2") };
            var m = M("m1", "2027-01");
            Assert.IsFalse(ContentDrops.IsReleased(m, new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc), drops));
            Assert.IsTrue(ContentDrops.IsReleased(m, new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), drops));
        }

        static void One(List<string> errors, string word)
        {
            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors));
            StringAssert.Contains(word, errors[0]);
        }

        static List<MissionDef> Two(string drop) => new List<MissionDef> { M("base"), M("a", drop), M("b", drop) };

        [Test]
        public void AGoodManifestPasses()
        {
            var missions = new List<MissionDef> { M("base"), M("a", "2027-01"), M("b", "2027-01"), M("c", "2027-02"), M("d", "2027-02") };
            CollectionAssert.IsEmpty(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-02", 2027, 2, "c", "d") }, missions));
        }

        [Test] public void ADropListedTwice() =>
            Assert.That(string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-01", 2027, 1) }, Two("2027-01"))), Does.Contain("twice"));

        [Test] public void ADropNotOnTheFirst()
        {
            var d = D("2027-01", 2027, 1, "a", "b"); d.release = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);
            One(ContentDrops.Validate(new List<ContentDrop> { d }, Two("2027-01")), "1st");
        }

        [Test] public void ADropInLocalTime()
        {
            var d = D("2027-01", 2027, 1, "a", "b"); d.release = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Local);
            One(ContentDrops.Validate(new List<ContentDrop> { d }, Two("2027-01")), "UTC");
        }

        [Test] public void ADropNamedForAnotherMonth() =>
            One(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 2, "a", "b") }, Two("2027-01")), "different month");

        [Test] public void DropsOutOfDateOrder()
        {
            var missions = new List<MissionDef> { M("base"), M("c", "2027-02"), M("d", "2027-02"), M("a", "2027-01"), M("b", "2027-01") };
            var errors = ContentDrops.Validate(new List<ContentDrop> { D("2027-02", 2027, 2, "c", "d"), D("2027-01", 2027, 1, "a", "b") }, missions);
            One(errors, "date order");
        }

        [Test] public void MissionsOutOfPlayOrder()
        {
            var missions = new List<MissionDef> { M("base"), M("c", "2027-02"), M("d", "2027-02"), M("a", "2027-01"), M("b", "2027-01") };
            Assert.That(string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-02", 2027, 2, "c", "d") }, missions)), Does.Contain("out of order"));
        }

        [Test] public void AMissingMission() =>
            One(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "zzz") }, new List<MissionDef> { M("base"), M("a", "2027-01") }), "no mission");

        [Test] public void TooFewMissions() =>
            One(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a") }, new List<MissionDef> { M("base"), M("a", "2027-01") }), "2 to 3");

        [Test] public void AMissionInTwoDrops()
        {
            var missions = new List<MissionDef> { M("base"), M("a", "2027-01"), M("b", "2027-01"), M("c", "2027-02") };
            Assert.That(string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-02", 2027, 2, "b", "c") }, missions)), Does.Contain("in drops 2027-01 and 2027-02"));
        }

        [Test] public void AMissionNamingAnUnknownDrop() =>
            One(ContentDrops.Validate(new List<ContentDrop>(), new List<MissionDef> { M("base"), M("a", "2099-01") }), "isn't in the manifest");

        [Test] public void AMissionTheDropDoesntList() =>
            One(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b") }, new List<MissionDef> { M("base"), M("a", "2027-01"), M("b", "2027-01"), M("c", "2027-01") }), "doesn't list it");

        [Test] public void MissingWritingOrObjectives()
        {
            foreach (var (field, word) in new[] { ("story", "briefing"), ("debrief", "debrief"), ("defeat", "defeat"), ("objectives", "primary objective") })
            {
                var bare = M("a", "2027-01");
                if (field == "story") bare.story = ""; else if (field == "debrief") bare.debrief = ""; else if (field == "defeat") bare.defeat = " ";
                else bare.objectives = new List<ObjectiveDef> { new ObjectiveDef { id = "x", text = "y", bonus = true } };
                One(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b") }, new List<MissionDef> { M("base"), bare, M("b", "2027-01") }), word);
            }
        }

        [Test] public void DuplicateMissionIds() =>
            Assert.That(string.Join(" ", ContentDrops.Validate(new List<ContentDrop>(), new List<MissionDef> { M("base"), M("base") })), Does.Contain("share the id"));

        [Test] public void ADropMissionBeforeTheLastBaseChapter()
        {
            var early = M("a", "2027-01"); early.chapter = 2;
            One(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b") }, new List<MissionDef> { M("base"), early, M("b", "2027-01") }), "before the last base chapter");
        }

        [Test]
        public void ACommanderDropIsOneCommanderAndNoMissions()
        {
            var drop = new ContentDrop { id = "2027-03", release = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc), commanders = new[] { "varga_2" } };
            Assert.IsEmpty(ContentDrops.Validate(new List<ContentDrop> { drop }, new List<MissionDef> { M("base") }));
            drop.commanders = new[] { "a", "b" };
            StringAssert.Contains("one commander", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { drop }, new List<MissionDef> { M("base") })));
        }
    }
}
