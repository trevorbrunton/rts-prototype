using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Bays, relight manifests and the chapter 1 sector map (Stardew report B and C, Civ report H).</summary>
    public class ShipRulesTests
    {
        [Test]
        public void ABayIsRepairedOnceWithSalvage()
        {
            var log = new ShipLog { salvage = 1000 };
            var bay = ShipRules.Bays[0];
            Assert.IsTrue(ShipRules.RepairBay(log, bay.id, out _));
            Assert.AreEqual(1000 - bay.cost, log.salvage);
            Assert.IsFalse(ShipRules.RepairBay(log, bay.id, out var why), "already repaired");
            StringAssert.Contains("already", why);
        }

        [Test]
        public void NoRepairWithoutTheSalvage()
        {
            var log = new ShipLog { salvage = 5 };
            Assert.IsFalse(ShipRules.RepairBay(log, ShipRules.Bays[0].id, out var why));
            StringAssert.Contains("salvage", why);
            Assert.AreEqual(5, log.salvage);
        }

        [Test]
        public void TwoBaysWithSmallEdges()
        {
            Assert.AreEqual(2, ShipRules.Bays.Length);
            Assert.That(ShipRules.MedBayHealth, Is.InRange(1.05f, 1.10f));
            Assert.AreEqual(1, ShipRules.HangarExtraSoldiers);
        }

        [Test]
        public void HandingInTheManifestTakesTheItemsAndRelightsTheService()
        {
            var log = new ShipLog();
            var m = ShipRules.Gate7;
            Assert.IsFalse(ShipRules.HandIn(log, m, out _), "nothing to hand in yet");
            foreach (var (id, n) in m.needs) log.Add(id, n + 1);
            Assert.IsTrue(ShipRules.HandIn(log, m, out _));
            foreach (var (id, _) in m.needs) Assert.AreEqual(1, log.Count(id), "exactly the needed items are taken");
            Assert.IsTrue(ShipRules.Relit(log, m));
            Assert.AreEqual(0, log.seamDamage, "the honest way costs no Seam Damage");
            Assert.IsFalse(ShipRules.HandIn(log, m, out _), "once");
        }

        [Test]
        public void TheAuthorityShortcutBuysItButAddsSeamDamage()
        {
            var log = new ShipLog { salvage = ShipRules.AuthorityPrice };
            Assert.IsTrue(ShipRules.BuyWithAuthority(log, ShipRules.Gate7, out _));
            Assert.AreEqual(0, log.salvage);
            Assert.AreEqual(1, log.seamDamage);
            Assert.IsTrue(ShipRules.Relit(log, ShipRules.Gate7));
            CollectionAssert.Contains(log.bought, ShipRules.Gate7.id);
            var poor = new ShipLog { salvage = ShipRules.AuthorityPrice - 1 };
            Assert.IsFalse(ShipRules.BuyWithAuthority(poor, ShipRules.Gate7, out _));
        }

        [Test]
        public void TheManifestAsksForFourToSixItems()
        {
            int total = 0;
            foreach (var (id, n) in ShipRules.Gate7.needs) { Assert.IsTrue(ShipItems.Exists(id), id); total += n; }
            Assert.That(total, Is.InRange(4, 6));
        }

        [Test]
        public void ChapterOneHasASectorPerMissionClaimedByWinning()
        {
            var p = CampaignProgress.New();
            var sectors = ShipRules.SectorsFor(1);
            Assert.AreEqual(CampaignDefs.PlaceInChapter(0).count, sectors.Count);
            Assert.IsFalse(ShipRules.Claimed(p, sectors[0]));
            p.RecordVictory(sectors[0].mission, 300f, false);
            Assert.IsTrue(ShipRules.Claimed(p, sectors[0]));
            foreach (var s in sectors) Assert.IsFalse(string.IsNullOrEmpty(s.bonus), s.name);
        }

        [Test]
        public void StartingPerksAddUpFromWhatIsDone()
        {
            var log = new ShipLog();
            var p = CampaignProgress.New();
            var none = ShipRules.PerksFor(log, p);
            Assert.AreEqual(1f, none.health); Assert.AreEqual(0, none.extraSoldiers); Assert.AreEqual(1f, none.oreShare); Assert.AreEqual(1f, none.gather);
            log.bays.Add("med_bay"); log.bays.Add("hangar"); log.manifests.Add(ShipRules.Gate7.id);
            p.RecordVictory(0, 300f, false);
            var all = ShipRules.PerksFor(log, p);
            Assert.AreEqual(ShipRules.MedBayHealth, all.health);
            Assert.AreEqual(1, all.extraSoldiers);
            Assert.That(all.oreShare, Is.InRange(1.01f, 1.10f));
            Assert.That(all.gather, Is.InRange(1.05f, 1.10f));
        }

        [Test]
        public void EveryPercentagePerkStaysWithinTenPercent()
        {
            var log = new ShipLog();
            log.bays.Add("med_bay"); log.bays.Add("hangar"); log.manifests.Add(ShipRules.Gate7.id);
            var p = CampaignProgress.New();
            for (int i = 0; i < CampaignDefs.Missions.Count; i++) p.RecordVictory(i, 300f, false);
            var k = ShipRules.PerksFor(log, p);
            foreach (var x in new[] { k.health, k.gather, k.sight, k.oreShare, k.fluxShare }) Assert.That(x, Is.InRange(1f, 1.1f));
        }

        [Test]
        public void StackedFluxStaysWithinTenPercent()
        {
            var log = new ShipLog();
            var p = CampaignProgress.New();
            for (int i = 0; i < CampaignDefs.Missions.Count; i++) p.RecordVictory(i, 300f, false);
            var ship = ShipRules.PerksFor(log, p);
            var crew = new Crew.Perks { structureHealth = 1f, salvage = 1f, fluxShare = 1.05f };   // the Ledger at bond 2
            Assert.That(ship.fluxShare * crew.fluxShare, Is.GreaterThan(ShipRules.MaxPerk), "the two stack past 10% unheld");
            Assert.AreEqual(ShipRules.MaxPerk, ShipRules.StartingFlux(ship, crew), 1e-5);
            Assert.AreEqual(1.05f, ShipRules.StartingFlux(ShipRules.PerksFor(new ShipLog(), CampaignProgress.New()), crew), 1e-5, "alone it is untouched");
        }

        [Test]
        public void TheRingLoopEndsWhenEverySectorIsClaimed()
        {
            var p = CampaignProgress.New();
            var sectors = ShipRules.SectorsFor(1);
            Assert.IsFalse(ShipRules.LoopComplete(p, 1));
            for (int i = 0; i < sectors.Count - 1; i++) p.RecordVictory(sectors[i].mission, 300f, false);
            Assert.IsFalse(ShipRules.LoopComplete(p, 1), "one sector still held by the enemy");
            p.RecordVictory(sectors[sectors.Count - 1].mission, 300f, false);
            Assert.IsTrue(ShipRules.LoopComplete(p, 1));
            Assert.IsFalse(ShipRules.LoopComplete(p, 2), "no map for chapter 2 yet");
        }

        [Test]
        public void ChapterOnesFirstWinsBringHomeEnoughForTheManifest()
        {
            var log = new ShipLog();
            for (int i = 0; i < CampaignDefs.Missions.Count; i++)
                if (CampaignDefs.Missions[i].chapter == 1) Homecoming.Apply(log, Homecoming.For(CampaignDefs.Missions[i], true, 0));
            Assert.IsTrue(ShipRules.CanHandIn(log, ShipRules.Gate7), "the drop tables cover the Gate 7 manifest");
        }
    }
}
