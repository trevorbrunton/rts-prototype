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

        [Test]
        public void TheValidatorCatchesEachBrokenRule()
        {
            var missions = new List<MissionDef> { M("base"), M("a", "2027-01"), M("b", "2027-01"), M("c", "2027-02"), M("d", "2027-02") };
            Assert.IsEmpty(ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-02", 2027, 2, "c", "d") }, missions));

            StringAssert.Contains("twice", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-01", 2027, 2, "c", "d") }, missions)));
            var midMonth = D("2027-01", 2027, 1, "a", "b"); midMonth.release = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);
            StringAssert.Contains("1st", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { midMonth }, missions.GetRange(0, 3))));
            StringAssert.Contains("no mission", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "zzz") }, missions.GetRange(0, 3))));
            StringAssert.Contains("2 to 3", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a") }, missions.GetRange(0, 2))));
            var outOfOrder = new List<MissionDef> { M("base"), M("c", "2027-02"), M("d", "2027-02"), M("a", "2027-01"), M("b", "2027-01") };
            StringAssert.Contains("order", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b"), D("2027-02", 2027, 2, "c", "d") }, outOfOrder)));
            var bare = M("a", "2027-01"); bare.debrief = "";
            StringAssert.Contains("debrief", string.Join(" ", ContentDrops.Validate(new List<ContentDrop> { D("2027-01", 2027, 1, "a", "b") }, new List<MissionDef> { M("base"), bare, M("b", "2027-01") })));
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
