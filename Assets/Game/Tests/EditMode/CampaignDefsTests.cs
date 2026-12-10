using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// The campaign's data: Season One's chapters (docs/story/outline.md), their missions, factions and teaching hints.
    /// Chapter 1 has three missions, chapters 2 and 3 one shell mission each, chapter 4 three, and 5 to 8 are story only.
    /// </summary>
    public class CampaignDefsTests
    {
        static IEnumerable<MissionDef> InChapter(int n) => CampaignDefs.Missions.FindAll(m => m.chapter == n);

        [Test]
        public void MissionIdsAreUniqueAndChapterOneKeepsItsIds()
        {
            var ids = new HashSet<string>();
            foreach (var m in CampaignDefs.Missions) Assert.IsTrue(ids.Add(m.id), "duplicate id " + m.id);
            // mission ids are keys in campaign.json and savegame.json: chapter 1's must not change
            Assert.AreEqual("landfall", CampaignDefs.Missions[0].id);
            Assert.AreEqual("hold_the_line", CampaignDefs.Missions[1].id);
            Assert.AreEqual("first_light", CampaignDefs.Missions[2].id);
            Assert.AreEqual(8, CampaignDefs.Missions.Count, "three in chapter 1, one shell each in chapters 2 and 3, three in chapter 4");
        }

        [Test]
        public void ChapterOneKeepsItsObjectiveIdsInOrder()
        {
            // objective ids are save keys: old saves restore by them
            CollectionAssert.AreEqual(new[] { "select", "beacon", "ore", "flux", "habitat", "barracks", "troopers" }, CampaignDefs.Missions[0].objectives.ConvertAll(o => o.id));
            var hold = CampaignDefs.Missions[1].objectives.ConvertAll(o => o.id);
            foreach (var id in new[] { "group", "sentry", "waves", "nest" }) CollectionAssert.Contains(hold, id);
            Assert.Less(hold.IndexOf("group"), hold.IndexOf("sentry"));
            Assert.Less(hold.IndexOf("sentry"), hold.IndexOf("waves"));
            Assert.Less(hold.IndexOf("waves"), hold.IndexOf("nest"));
            CollectionAssert.AreEqual(new[] { "capture", "charge", "fast" }, CampaignDefs.Missions[2].objectives.ConvertAll(o => o.id));
        }

        [Test]
        public void SeasonOneHasTheOutlinesEightChapters()
        {
            CollectionAssert.AreEqual(new[] { "First Light", "Salt and Ledger", "Nine Silences", "Crossed Wires", "The Bleed", "Vey", "The Chancellor's Hand", "Meridian" },
                CampaignDefs.Chapters.ConvertAll(c => c.title));
            for (int i = 0; i < CampaignDefs.Chapters.Count; i++) Assert.AreEqual(i + 1, CampaignDefs.Chapters[i].number);
        }

        [Test]
        public void ChaptersOneToFourArePlayableAndFiveToEightAreStoryOnly()
        {
            foreach (var c in CampaignDefs.Chapters)
            {
                bool playable = c.number <= 4;
                Assert.AreEqual(playable, c.Playable, "chapter " + c.number);
                Assert.AreEqual(playable, new List<MissionDef>(InChapter(c.number)).Count > 0, "chapter " + c.number + " missions");
                Assert.IsFalse(string.IsNullOrEmpty(c.summary), "chapter " + c.number + " summary");
            }
            Assert.AreEqual(3, new List<MissionDef>(InChapter(1)).Count);
            Assert.AreEqual(1, new List<MissionDef>(InChapter(2)).Count);
            Assert.AreEqual(1, new List<MissionDef>(InChapter(3)).Count);
            Assert.AreEqual(3, new List<MissionDef>(InChapter(4)).Count, "Handshake, Borrowed Hulls, Crossed Wires");
        }

        [Test]
        public void MissionsAreInChapterOrderSoTheyUnlockInOrder()
        {
            for (int i = 1; i < CampaignDefs.Missions.Count; i++)
                Assert.LessOrEqual(CampaignDefs.Missions[i - 1].chapter, CampaignDefs.Missions[i].chapter, CampaignDefs.Missions[i].id);
        }

        [Test]
        public void EveryMissionHasAPlayerAndAnEnemyFaction()
        {
            foreach (var m in CampaignDefs.Missions)
            {
                Assert.IsNotNull(m.PlayerFaction, m.id + " player faction " + m.playerFaction);
                Assert.IsNotNull(m.EnemyFaction, m.id + " enemy faction " + m.enemyFaction);
                Assert.AreNotSame(m.PlayerFaction, m.EnemyFaction, m.id);
                // a chapter is played by one faction, except Crossed Wires: the truce, played from both sides
                if (m.chapter == 4) Assert.That(m.playerFaction, Is.EqualTo("compact").Or.EqualTo("drift"), m.id);
                else Assert.AreEqual(CampaignDefs.Chapter(m.chapter).faction, m.playerFaction, m.id + ": a chapter is played by one faction");
            }
        }

        [Test]
        public void EachChapterIsPlayedByTheOutlinesFaction()
        {
            Assert.AreEqual("compact", CampaignDefs.Chapter(1).faction);
            Assert.AreEqual("drift", CampaignDefs.Chapter(2).faction);
            Assert.AreEqual("seamkin", CampaignDefs.Chapter(3).faction);
            Assert.AreEqual("compact", CampaignDefs.Chapter(4).faction, "Crossed Wires opens with the Compact, the Drift beside them");
            for (int n = 5; n <= 8; n++) Assert.IsNull(CampaignDefs.Chapter(n).faction, "chapter " + n + " is story only");
        }

        [Test]
        public void ChapterOneAttackerIsOneSwitch()
        {
            Assert.That(CampaignDefs.ChapterOneAttacker, Is.EqualTo("seamkin").Or.EqualTo("drift"));
            foreach (var m in InChapter(1)) Assert.AreEqual(CampaignDefs.ChapterOneAttacker, m.enemyFaction, m.id);
            // the briefings name the attackers the switch picks, never the other faction
            string other = CampaignDefs.ChapterOneAttacker == "seamkin" ? "Drift" : "Seamkin";
            foreach (var m in InChapter(1))
                foreach (var text in Text(m))
                    if (text != null) StringAssert.DoesNotContain(other, text, m.id);
        }

        [TestCase("seamkin", "Drift")]
        [TestCase("drift", "Seamkin")]
        public void ChapterOneTextFollowsEitherAttacker(string attacker, string other)
        {
            var defs = CampaignDefs.ChapterOne(attacker);
            Assert.AreEqual(3, defs.Count);
            for (int i = 0; i < 3; i++)
            {
                var m = defs[i];
                Assert.AreEqual(CampaignDefs.Missions[i].id, m.id, "same mission ids whoever attacks");
                CollectionAssert.AreEqual(CampaignDefs.Missions[i].objectives.ConvertAll(o => o.id), m.objectives.ConvertAll(o => o.id), m.id + ": same objective ids");
                Assert.AreEqual(attacker, m.enemyFaction, m.id);
                foreach (var text in Text(m)) if (text != null) StringAssert.DoesNotContain(other, text, m.id + " (" + attacker + ")");
            }
        }

        [Test]
        public void AMatchGetsTheTextForTheEnemyItActuallyHas()
        {
            // an old chapter 1 save is rebuilt against the Drift whatever the switch says: its text must say Drift
            foreach (var attacker in new[] { "seamkin", "drift" })
                for (int i = 0; i < 3; i++)
                {
                    var m = CampaignDefs.MissionFor(i, attacker);
                    Assert.AreEqual(attacker, m.enemyFaction);
                    Assert.AreEqual(CampaignDefs.Missions[i].id, m.id);
                }
            Assert.AreSame(CampaignDefs.Missions[1], CampaignDefs.MissionFor(1, CampaignDefs.ChapterOneAttacker), "the switch's own side is the listed mission");
            int salt = CampaignDefs.IndexOf("cold_salvage");
            Assert.AreSame(CampaignDefs.Missions[salt], CampaignDefs.MissionFor(salt, "compact"));
        }

        [Test]
        public void ChapterOneTeachesTheGateAnchor()
        {
            var hold = CampaignDefs.Missions[1].objectives.ConvertAll(o => o.id);
            CollectionAssert.Contains(hold, "anchors");
            CollectionAssert.Contains(hold, "transit");
            Assert.Less(hold.IndexOf("anchors"), hold.IndexOf("transit"));
        }

        [Test]
        public void NewChaptersTeachTheirSignatures()
        {
            var salt = new List<MissionDef>(InChapter(2))[0].objectives.ConvertAll(o => o.id);
            CollectionAssert.Contains(salt, "moor", "chapter 2 teaches Moorings");
            CollectionAssert.Contains(salt, "salvage", "chapter 2 teaches salvage");
            var nine = new List<MissionDef>(InChapter(3))[0].objectives.ConvertAll(o => o.id);
            CollectionAssert.Contains(nine, "phase", "chapter 3 teaches Phasing");
            CollectionAssert.Contains(nine, "field", "chapter 3 grows a resonance field (a Sounding Post) near the core");
        }

        [Test]
        public void ShellMissionsHaveTwoOrThreeObjectivesAndAWinCondition()
        {
            foreach (int n in new[] { 2, 3, 4 })
                foreach (var m in InChapter(n))
                {
                    int primaries = m.objectives.FindAll(o => !o.bonus).Count;
                    Assert.That(primaries, Is.InRange(2, 3), m.id);
                }
        }

        [Test]
        public void EveryMissionHasABriefingDebriefDefeatAndObjectives()
        {
            foreach (var m in CampaignDefs.Missions)
            {
                Assert.IsFalse(string.IsNullOrEmpty(m.title), m.id + " title");
                Assert.IsFalse(string.IsNullOrEmpty(m.subtitle), m.id + " subtitle");
                Assert.IsFalse(string.IsNullOrEmpty(m.story), m.id + " story");
                Assert.IsFalse(string.IsNullOrEmpty(m.debrief), m.id + " debrief");
                Assert.IsFalse(string.IsNullOrEmpty(m.defeat), m.id + " defeat");
                Assert.IsNotNull(m.build, m.id + " map");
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
                    Assert.IsFalse(string.IsNullOrEmpty(o.hintMouse), m.id + "/" + o.id + " mouse hint");
                    Assert.IsFalse(string.IsNullOrEmpty(o.hintTouch), m.id + "/" + o.id + " touch hint");
                }
        }

        [Test]
        public void FirstLightHasATimedBonus()
        {
            Assert.IsTrue(CampaignDefs.Missions[2].objectives.Exists(o => o.bonus && o.timeLimit > 0f));
        }

        [Test]
        public void TheChaptersNameTheOutlinesPeopleAndPlaces()
        {
            AssertMentions(1, "Varga", "Mbeki", "Ashfall", "Gate 7");
            AssertMentions(2, "Aldana", "Long Tally", "Ledger", "Pike", "Graveyard Belt", "Gate 12", "Spindle");
            AssertMentions(3, "Cantor", "Vey", "Seam", "Gate 3", "Quiet Hour");
            AssertMentions(4, "Unsung", "Aldana", "Varga", "Long Tally", "Ledger", "Mbeki");
        }

        static void AssertMentions(int chapter, params string[] words)
        {
            var all = string.Join(" | ", CampaignDefs.Chapter(chapter).summary, string.Join(" | ", new List<MissionDef>(InChapter(chapter)).ConvertAll(m => string.Join(" | ", Text(m)))));
            foreach (var w in words) StringAssert.Contains(w, all, "chapter " + chapter);
        }

        static IEnumerable<string> Text(MissionDef m)
        {
            yield return m.title; yield return m.subtitle; yield return m.story; yield return m.debrief; yield return m.defeat;
            foreach (var o in m.objectives) { yield return o.text; yield return o.hintMouse; yield return o.hintTouch; }
        }

        [Test]
        public void CampaignTextAvoidsBorrowedSeamkinTerms()
        {
            // the outline's originality rule: no hive, swarm or psionic language, and nothing from well-known games
            var texts = new List<string> { CampaignDefs.CampaignTitle };
            foreach (var c in CampaignDefs.Chapters) { texts.Add(c.title); texts.Add(c.place); texts.Add(c.summary); }
            foreach (var m in CampaignDefs.Missions) texts.AddRange(Text(m));
            foreach (var text in texts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                foreach (var word in SeamkinTests.Banned)
                    Assert.IsFalse(Regex.IsMatch(text, @"\b" + word + @"\w*", RegexOptions.IgnoreCase), "\"" + text + "\" uses \"" + word + "\"");
            }
        }

        [Test]
        public void TheCampaignNoteNamesTheLastChapterFinished()
        {
            var p = CampaignProgress.New();
            Assert.AreEqual("", CampaignDefs.ProgressNote(p));
            for (int i = 0; i < 3; i++) p.RecordVictory(i, 100f, false);
            StringAssert.Contains("Chapter 1 complete", CampaignDefs.ProgressNote(p));
            p.RecordVictory(CampaignDefs.IndexOf("cold_salvage"), 100f, false);
            StringAssert.Contains("Chapter 2 complete", CampaignDefs.ProgressNote(p), "chapters 1 and 2 done, 3 to play");
            p.RecordVictory(CampaignDefs.IndexOf("under_gate_3"), 100f, false);
            StringAssert.Contains("Chapter 3 complete", CampaignDefs.ProgressNote(p));
            p.RecordVictory(CampaignDefs.IndexOf("handshake"), 100f, false);
            StringAssert.Contains("Chapter 3 complete", CampaignDefs.ProgressNote(p), "chapter 4 is half played");
            p.RecordVictory(CampaignDefs.IndexOf("borrowed_hulls"), 100f, false);
            StringAssert.Contains("Chapter 3 complete", CampaignDefs.ProgressNote(p));
            p.RecordVictory(CampaignDefs.IndexOf("crossed_wires"), 100f, false);
            StringAssert.Contains("Every chapter", CampaignDefs.ProgressNote(p));
        }

        [Test]
        public void IndexOfFindsMissionsById()
        {
            for (int i = 0; i < CampaignDefs.Missions.Count; i++)
                Assert.AreEqual(i, CampaignDefs.IndexOf(CampaignDefs.Missions[i].id));
            Assert.AreEqual(-1, CampaignDefs.IndexOf("nope"));
        }

        [Test]
        public void LastMissionOfEachChapterIsKnown()
        {
            Assert.IsFalse(CampaignDefs.IsLastInChapter(0));
            Assert.IsFalse(CampaignDefs.IsLastInChapter(1));
            Assert.IsTrue(CampaignDefs.IsLastInChapter(2));
            Assert.IsTrue(CampaignDefs.IsLastInChapter(3));
            Assert.IsTrue(CampaignDefs.IsLastInChapter(4));
            Assert.IsFalse(CampaignDefs.IsLastInChapter(5));
            Assert.IsFalse(CampaignDefs.IsLastInChapter(6));
            Assert.IsTrue(CampaignDefs.IsLastInChapter(7));
        }

        [Test]
        public void CrossedWiresBreaksThePostsThenTheFold()
        {
            var m = CampaignDefs.Missions[CampaignDefs.IndexOf("crossed_wires")];
            Assert.AreEqual(4, m.chapter);
            Assert.AreSame(Factions.Compact, m.PlayerFaction);
            Assert.AreSame(Factions.Drift, m.AllyFaction);
            CollectionAssert.AreEqual(new[] { "posts", "stronghold", "ally" }, m.objectives.ConvertAll(o => o.id));
            Assert.AreEqual(Scenarios.UnsungPosts.Length, m.objectives[0].target);
            Assert.AreEqual("sounding_post", Factions.Seamkin.supply, "the posts objective counts the Seamkin supply structure");
            StringAssert.Contains("Questions", m.debrief, "the truce cracks at the end");
        }

        [Test]
        public void HandshakePutsTheDriftOnThePlayersSide()
        {
            var m = CampaignDefs.Missions[CampaignDefs.IndexOf("handshake")];
            Assert.AreEqual(4, m.chapter);
            Assert.AreSame(Factions.Compact, m.PlayerFaction);
            Assert.AreSame(Factions.Seamkin, m.EnemyFaction, "the Unsung are a Seamkin splinter");
            Assert.AreSame(Factions.Drift, m.AllyFaction);
            Assert.AreEqual("The Unsung", m.enemyName);
            CollectionAssert.AreEqual(new[] { "meet", "waves", "ally" }, m.objectives.ConvertAll(o => o.id));
            Assert.IsTrue(m.objectives.Find(o => o.id == "ally").bonus, "losing the ally never loses the mission");
            foreach (var other in CampaignDefs.Missions) if (other.chapter != 4) Assert.IsNull(other.AllyFaction, other.id + " has no ally");
        }

        [Test]
        public void BorrowedHullsLendsTheDriftTheColonysAnchors()
        {
            var m = CampaignDefs.Missions[CampaignDefs.IndexOf("borrowed_hulls")];
            Assert.AreEqual(4, m.chapter);
            Assert.AreSame(Factions.Drift, m.PlayerFaction);
            Assert.AreSame(Factions.Compact, m.AllyFaction, "the anchors' owner is the ally");
            Assert.IsNull(Factions.Drift.gate, "the Drift have no Gate Anchors of their own");
            Assert.IsNotNull(Factions.Compact.gate);
            CollectionAssert.AreEqual(new[] { "transit", "moor", "waves", "ally" }, m.objectives.ConvertAll(o => o.id));
        }
    }
}
