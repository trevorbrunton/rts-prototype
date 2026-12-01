using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The campaign's mission data: three missions, each teaching with hints in both control schemes.</summary>
    public class CampaignDefsTests
    {
        [Test]
        public void ThreeMissionsWithUniqueIds()
        {
            Assert.AreEqual(3, CampaignDefs.Missions.Count);
            var ids = new HashSet<string>();
            foreach (var m in CampaignDefs.Missions) Assert.IsTrue(ids.Add(m.id), "duplicate id " + m.id);
        }

        [Test]
        public void EveryMissionHasABriefingAndObjectives()
        {
            foreach (var m in CampaignDefs.Missions)
            {
                Assert.IsFalse(string.IsNullOrEmpty(m.title), m.id + " title");
                Assert.IsFalse(string.IsNullOrEmpty(m.story), m.id + " story");
                Assert.IsTrue(m.objectives.Exists(o => !o.bonus), m.id + " has a primary objective");
                var ids = new HashSet<string>();
                foreach (var o in m.objectives)
                {
                    Assert.IsTrue(ids.Add(o.id), m.id + " duplicate objective " + o.id);
                    Assert.IsFalse(string.IsNullOrEmpty(o.text), o.id + " text");
                }
            }
        }

        [Test]
        public void TeachingObjectivesHaveMouseAndTouchHints()
        {
            foreach (var m in CampaignDefs.Missions)
                foreach (var o in m.objectives)
                {
                    if (o.bonus) continue;
                    Assert.IsFalse(string.IsNullOrEmpty(o.hintMouse), o.id + " mouse hint");
                    Assert.IsFalse(string.IsNullOrEmpty(o.hintTouch), o.id + " touch hint");
                }
        }

        [Test]
        public void FinalMissionHasATimedBonus()
        {
            var last = CampaignDefs.Missions[CampaignDefs.Missions.Count - 1];
            Assert.IsTrue(last.objectives.Exists(o => o.bonus && o.timeLimit > 0f));
        }

        [Test]
        public void IndexOfFindsMissionsById()
        {
            for (int i = 0; i < CampaignDefs.Missions.Count; i++)
                Assert.AreEqual(i, CampaignDefs.IndexOf(CampaignDefs.Missions[i].id));
            Assert.AreEqual(-1, CampaignDefs.IndexOf("nope"));
        }
    }
}
