using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The mid-mission save format: JSON round trip, version check, fog encoding and the files on disk.</summary>
    public class SaveFormatTests
    {
        static SaveGame Sample()
        {
            var s = new SaveGame
            {
                scenario = "Campaign", missionId = "hold_the_line", factionIndex = 0, difficulty = 1, fog = true, elapsed = 123.5f, savedAt = "2026-12-01 10:00",
                fogExplored = FogCodec.Encode(new byte[] { 0, 0, 1, 1, 1, 0 }),
            };
            s.players.Add(new PlayerSave { ore = 250.5f, flux = 40f, unitsBuilt = 9, unitsLost = 2, kills = 3, oreGathered = 500f, fluxGathered = 60f });
            s.players.Add(new PlayerSave { ore = 10f });
            s.units.Add(new UnitSave { def = "picket", owner = 0, x = 10.5f, z = 20.25f, hp = 33f, order = nameof(OrderType.AttackMove), destX = 40f, destZ = 41f });
            s.units.Add(new UnitSave { def = "rigger", owner = 0, x = 3f, z = 4f, hp = 40f, order = nameof(OrderType.Gather), carry = 5, carryType = (int)ResourceType.Ore, nodeX = 7, nodeY = 8 });
            var b = new BuildingSave { def = "muster_yard", owner = 0, cellX = 30, cellY = 31, hp = 700f, complete = true, progress = 1f, prodTimer = 3.5f, seen = true, hasRally = true, rallyX = 33f, rallyZ = 36f };
            b.queue.Add("picket"); b.queue.Add("ringrunner");
            s.buildings.Add(b);
            s.resources.Add(new ResourceSave { type = (int)ResourceType.Flux, cellX = 12, cellY = 13, amount = 1500, seen = true });
            s.waves = new WaveSave { present = true, wave = 2, nextWaveAt = 180f };
            s.mission = new MissionSave { counter = 42.5f };
            s.mission.objectives.Add(new ObjectiveSave { id = "group", state = "Done" });
            s.mission.objectives.Add(new ObjectiveSave { id = "sentry", state = "Active" });
            return s;
        }

        [Test]
        public void JsonRoundTripKeepsTheMatch()
        {
            var s = Sample();
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(SaveCodec.CurrentVersion, back.version);
            Assert.AreEqual("Campaign", back.scenario);
            Assert.AreEqual("hold_the_line", back.missionId);
            Assert.AreEqual(123.5f, back.elapsed, 1e-4);
            Assert.AreEqual(2, back.players.Count);
            Assert.AreEqual(250.5f, back.players[0].ore, 1e-4);
            Assert.AreEqual(9, back.players[0].unitsBuilt);
            Assert.AreEqual(2, back.units.Count);
            Assert.AreEqual("rigger", back.units[1].def);
            Assert.AreEqual("Gather", back.units[1].order);
            Assert.AreEqual(5, back.units[1].carry);
            Assert.AreEqual(1, back.buildings.Count);
            CollectionAssert.AreEqual(new[] { "picket", "ringrunner" }, back.buildings[0].queue);
            Assert.IsTrue(back.buildings[0].hasRally);
            Assert.AreEqual(1500, back.resources[0].amount);
            Assert.AreEqual(2, back.waves.wave);
            Assert.AreEqual(2, back.mission.objectives.Count);
            Assert.AreEqual("sentry", back.mission.objectives[1].id);
            Assert.AreEqual("Active", back.mission.objectives[1].state);
            Assert.AreEqual(42.5f, back.mission.counter, 1e-4);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 1, 1, 1, 0 }, FogCodec.Decode(back.fogExplored, 6));
        }

        [Test]
        public void EmptyOrBrokenTextIsRejectedWithoutThrowing()
        {
            foreach (var text in new[] { null, "", "   ", "{ not json", "[1,2,3]", "{}" })
            {
                bool ok = true; SaveGame g = null; string error = null;
                Assert.DoesNotThrow(() => ok = SaveCodec.TryParse(text, out g, out error), "input: " + text);
                Assert.IsFalse(ok, "input: " + text);
                Assert.IsNull(g);
                Assert.IsFalse(string.IsNullOrEmpty(error));
            }
        }

        [Test]
        public void OtherVersionsAreRejected()
        {
            var s = Sample();
            s.version = SaveCodec.CurrentVersion + 1;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out var error));
            StringAssert.Contains("version", error);
            s.version = 0;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
            s.version = 1;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out error));
            StringAssert.Contains("version", error);
        }

        [Test]
        public void TheFormatVersionWasBumpedForCampaignFactions()
        {
            Assert.AreEqual(6, SaveCodec.CurrentVersion, "6: a campaign save records the factions its mission was built with");
            Assert.AreEqual(2, SaveMigration.OldestReadable, "version 2 and 3 saves still load");
        }

        [Test]
        public void BothSidesFactionsRoundTripAndTheSeamkinAreAllowed()
        {
            var s = Sample();
            s.scenario = "Skirmish"; s.missionId = "";
            s.factionIndex = 2; s.enemyFactionIndex = 0;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(2, back.factionIndex);
            Assert.AreEqual(0, back.enemyFactionIndex);
            s.enemyFactionIndex = 2;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out error), "mirror matches are allowed: " + error);
        }

        [Test]
        public void UnknownFactionsAreRejected()
        {
            foreach (var (mine, theirs) in new[] { (3, 0), (-1, 0), (0, 3), (0, -1) })
            {
                var s = Sample();
                s.factionIndex = mine; s.enemyFactionIndex = theirs;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out var error), mine + " vs " + theirs);
                StringAssert.Contains("faction", error);
            }
        }

        [Test]
        public void VersionThreeSavesFaceTheOtherOfTheFirstTwoFactions()
        {
            foreach (int f in new[] { 0, 1 })
            {
                var s = Sample();
                s.scenario = "Skirmish"; s.missionId = "";   // campaign saves before version 6 are always the Compact against the Drift
                s.version = 3; s.factionIndex = f; s.enemyFactionIndex = 2;   // version 3 had no such field: it is ignored
                Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
                Assert.AreEqual(SaveCodec.CurrentVersion, back.version);
                Assert.AreEqual(1 - f, back.enemyFactionIndex);
            }
            var bad = Sample();
            bad.version = 3; bad.factionIndex = 2;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(bad), out _, out var why), "version 3 knew only two factions");
            StringAssert.Contains("faction", why);
        }

        [Test]
        public void PhaseAndRechargeStateRoundTrip()
        {
            var s = Sample();
            s.units[0].phaseLeft = 1.25f; s.units[0].phaseX = 14f; s.units[0].phaseZ = 22f; s.units[0].abilityCd = 9.5f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(1.25f, back.units[0].phaseLeft, 1e-4);
            Assert.AreEqual(14f, back.units[0].phaseX, 1e-4);
            Assert.AreEqual(22f, back.units[0].phaseZ, 1e-4);
            Assert.AreEqual(9.5f, back.units[0].abilityCd, 1e-4);
            Assert.AreEqual(0f, back.units[1].phaseLeft, 1e-4, "units that never phased");
        }

        [Test]
        public void BrokenPhaseStateIsRejectedCleanly()
        {
            foreach (var bad in new[] { float.NaN, float.PositiveInfinity, -1f })
            {
                var s = Sample();
                s.units[0].phaseLeft = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out var g, out var error), "phaseLeft " + bad);
                Assert.IsNull(g);
                if (bad < 0f) StringAssert.Contains("unit", error);   // NaN and infinity may already fail as JSON
                s = Sample();
                s.units[0].abilityCd = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "abilityCd " + bad);
            }
        }

        [Test]
        public void MooringAndGateStateRoundTrip()
        {
            var s = Sample();
            var b = s.buildings[0];
            b.def = "slipway";   // a Drift structure that could cast off before only the Mooring could: an older save may have it adrift
            b.adrift = true; b.x = 18.5f; b.z = 19.25f; b.driftX = 30f; b.driftZ = 31f; b.moorX = 28; b.moorY = 29; b.settle = 0f; b.gateCd = 2.5f;
            s.units[0].gateLeft = 1.5f; s.units[0].gateX = 4; s.units[0].gateY = 5; s.units[0].anchorX = 6; s.units[0].anchorY = 7;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            var bb = back.buildings[0];
            Assert.IsTrue(bb.adrift);
            Assert.AreEqual(18.5f, bb.x, 1e-4); Assert.AreEqual(19.25f, bb.z, 1e-4);
            Assert.AreEqual(30f, bb.driftX, 1e-4); Assert.AreEqual(31f, bb.driftZ, 1e-4);
            Assert.AreEqual(28, bb.moorX); Assert.AreEqual(29, bb.moorY);
            Assert.AreEqual(2.5f, bb.gateCd, 1e-4);
            Assert.AreEqual(1.5f, back.units[0].gateLeft, 1e-4);
            Assert.AreEqual(4, back.units[0].gateX); Assert.AreEqual(7, back.units[0].anchorY);
            Assert.AreEqual(-1, back.units[1].gateX, "a unit not in a gate");
            Assert.AreEqual(-1, back.units[1].anchorX);
        }

        [Test]
        public void BrokenMooringOrGateStateIsRejectedCleanly()
        {
            foreach (var bad in new[] { -1f, float.PositiveInfinity })
            {
                var s = Sample(); s.buildings[0].settle = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out var g, out _), "settle " + bad);
                Assert.IsNull(g);
                s = Sample(); s.buildings[0].gateCd = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "gateCd " + bad);
                s = Sample(); s.units[0].gateLeft = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "gateLeft " + bad);
                s = Sample(); s.buildings[0].def = "slipway"; s.buildings[0].adrift = true; s.buildings[0].x = bad == -1f ? float.NaN : bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "adrift x " + bad);
            }
        }

        [Test]
        public void VersionFourSavesLoadWithEverythingMooredAndNobodyInAGate()
        {
            var s = Sample();
            s.version = 4;
            // version 4 had none of these fields; whatever a writer left there is ignored
            s.buildings[0].adrift = true; s.buildings[0].settle = 3f; s.buildings[0].gateCd = 4f; s.buildings[0].moorX = 3;
            s.units[0].gateLeft = 1f; s.units[0].gateX = 2; s.units[0].anchorX = 2;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(SaveCodec.CurrentVersion, back.version);
            Assert.IsFalse(back.buildings[0].adrift);
            Assert.AreEqual(0f, back.buildings[0].settle);
            Assert.AreEqual(0f, back.buildings[0].gateCd);
            Assert.AreEqual(-1, back.buildings[0].moorX);
            Assert.AreEqual(0f, back.units[0].gateLeft);
            Assert.AreEqual(-1, back.units[0].gateX);
            Assert.AreEqual(-1, back.units[0].anchorX);
        }

        [Test]
        public void AdriftOnlyForFinishedStructuresThatCanLift()
        {
            var s = Sample();
            s.buildings[0].def = "slipway"; s.buildings[0].adrift = true; s.buildings[0].x = 10f; s.buildings[0].z = 10f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out var error), error);
            s.buildings[0].complete = false;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out error), "an unfinished structure can't be adrift");
            StringAssert.Contains("adrift", error);
            s = Sample();
            s.buildings[0].adrift = true; s.buildings[0].x = 10f; s.buildings[0].z = 10f;   // a Muster Yard: the Compact's don't lift
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out error), "a structure that can't cast off can't be adrift");
            StringAssert.Contains("adrift", error);
        }

        [Test]
        public void TheComputersLastRelocationRoundTripsAndOlderSavesHaveNone()
        {
            var s = Sample();
            s.players[1].lastRelocation = 321f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(321f, back.players[1].lastRelocation, 1e-4);
            Assert.Less(back.players[0].lastRelocation, -100f, "never moved");
            s.version = 4;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out back, out error), error);
            Assert.Less(back.players[1].lastRelocation, -100f, "version 4 had no relocations");
            s = Sample(); s.players[0].lastRelocation = float.PositiveInfinity;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
        }

        [Test]
        public void WhereAUnitEnteredTheSeamRoundTripsAndBrokenValuesAreRejected()
        {
            var s = Sample();
            s.units[0].phaseLeft = 1.25f; s.units[0].hasPhaseFrom = true; s.units[0].phaseFromX = 6.5f; s.units[0].phaseFromZ = 20.5f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.IsTrue(back.units[0].hasPhaseFrom);
            Assert.AreEqual(6.5f, back.units[0].phaseFromX, 1e-4);
            Assert.AreEqual(20.5f, back.units[0].phaseFromZ, 1e-4);
            Assert.IsFalse(back.units[1].hasPhaseFrom, "units that never phased");
            foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                s = Sample();
                s.units[0].phaseLeft = 1f; s.units[0].hasPhaseFrom = true; s.units[0].phaseFromX = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out var g, out _), "phaseFromX " + bad);
                Assert.IsNull(g);
                s = Sample();
                s.units[0].phaseLeft = 1f; s.units[0].hasPhaseFrom = true; s.units[0].phaseFromZ = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "phaseFromZ " + bad);
            }
        }

        /// <summary>A version 2 save, from before the Compact and the Drift, with the old unit and structure ids.</summary>
        static SaveGame OldSave()
        {
            var s = Sample();
            s.version = 2;
            s.units.Clear();
            s.buildings.Clear();
            foreach (var id in new[] { "rigger", "trooper", "lancer", "bastion", "tender", "spiner", "ravager", "behemoth" })
                s.units.Add(new UnitSave { def = id, owner = 0, x = 5f, z = 5f, hp = 30f, order = "Idle" });
            foreach (var id in new[] { "command_hub", "habitat", "barracks", "foundry", "sentry", "heartmound", "spore_sac", "brood_pit", "sinew_den", "thornspire" })
                s.buildings.Add(new BuildingSave { def = id, owner = 0, cellX = 10, cellY = 10, hp = 100f, complete = true, progress = 1f });
            s.buildings[2].queue.Add("trooper"); s.buildings[2].queue.Add("lancer");
            s.buildings[8].queue.Add("behemoth");
            return s;
        }

        [Test]
        public void VersionTwoSavesAreMigratedToTheNewIds()
        {
            var old = OldSave();
            old.units[1].wave = true;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(old), out var back, out var error), error);
            Assert.AreEqual(SaveCodec.CurrentVersion, back.version);
            CollectionAssert.AreEqual(new[] { "rigger", "picket", "ringrunner", "gantry", "diver", "deckhand", "scrapjack", "rambarge" },
                back.units.ConvertAll(u => u.def));
            CollectionAssert.AreEqual(new[] { "gatehouse", "bunkhouse", "muster_yard", "machine_works", "redoubt", "mooring", "berth", "slipway", "wreckyard", "gun_mast" },
                back.buildings.ConvertAll(b => b.def));
            CollectionAssert.AreEqual(new[] { "picket", "ringrunner" }, back.buildings[2].queue);
            CollectionAssert.AreEqual(new[] { "rambarge" }, back.buildings[8].queue);
            // objective ids are mission data, not unit ids: "sentry" stays an objective
            Assert.AreEqual("sentry", back.mission.objectives[1].id);
            Assert.AreEqual(0, back.factionIndex, "faction slot 0 was the Directorate and is now the Compact");
            // version 2 saves didn't record who paid for what: everything but raid waves counts as paid for (salvage)
            Assert.IsFalse(back.units[1].paid, "a raid wave unit");
            back.units.RemoveAt(1);
            Assert.IsTrue(back.units.TrueForAll(u => u.paid));
            Assert.IsTrue(back.buildings.TrueForAll(b => b.paid));
        }

        [Test]
        public void VersionTwoSavesGetTheEnemyFactionTheyPlayed()
        {
            for (int f = 0; f < 2; f++)
            {
                var old = OldSave();
                old.scenario = "Skirmish"; old.missionId = "";   // campaign saves before version 6 are always the Compact against the Drift
                old.factionIndex = f;
                // a real version 2 file has no enemyFactionIndex at all
                string json = System.Text.RegularExpressions.Regex.Replace(SaveCodec.ToJson(old), @"""enemyFactionIndex"":\d+,?", "");
                StringAssert.DoesNotContain("enemyFactionIndex", json);
                Assert.IsTrue(SaveCodec.TryParse(json, out var back, out var error), error);
                Assert.AreEqual(SaveCodec.CurrentVersion, back.version, "2 -> 3 -> 4");
                Assert.AreEqual(f, back.factionIndex);
                Assert.AreEqual(1 - f, back.enemyFactionIndex, "a version 2 save played the other of the first two factions");
                Assert.IsTrue(back.units.TrueForAll(u => u.phaseLeft == 0f && u.abilityCd == 0f));
            }
        }

        [Test]
        public void SoundingPostDebrisIsSavedAndOlderSavesStartWithAFullPile()
        {
            var s = Sample();
            s.buildings.Add(new BuildingSave { def = "sounding_post", owner = 0, cellX = 4, cellY = 4, hp = 100f, complete = true, progress = 1f, debrisUsed = 120f });
            s.players[0].oreFromDebris = 120f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(120f, back.buildings[back.buildings.Count - 1].debrisUsed, 1e-4);
            Assert.AreEqual(120f, back.players[0].oreFromDebris, 1e-4);
            // a save from before the pile existed has no field: nothing used yet
            string json = System.Text.RegularExpressions.Regex.Replace(SaveCodec.ToJson(s), @",?""debrisUsed"":120(\.0)?", "");
            StringAssert.DoesNotContain("120", json.Substring(json.LastIndexOf("sounding_post", System.StringComparison.Ordinal)));
            Assert.IsTrue(SaveCodec.TryParse(json, out back, out error), error);
            Assert.AreEqual(0f, back.buildings[back.buildings.Count - 1].debrisUsed);
            foreach (var bad in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                s.buildings[s.buildings.Count - 1].debrisUsed = bad;
                Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "debrisUsed " + bad);
            }
        }

        [Test]
        public void EveryMigratedIdExistsInAFaction()
        {
            foreach (var pair in SaveMigration.RenamedIds)
            {
                bool found = false;
                foreach (var f in Factions.All) found |= f.units.ContainsKey(pair.Value) || f.buildings.ContainsKey(pair.Value);
                Assert.IsTrue(found, pair.Key + " -> " + pair.Value);
            }
        }

        [Test]
        public void MigrationLeavesUnknownIdsForTheLoaderToSkip()
        {
            var s = OldSave();
            s.units[0].def = "mystery_beast";
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual("mystery_beast", back.units[0].def);
        }

        [Test]
        public void CurrentSavesAreNotRemapped()
        {
            // only version 2 saves have their ids remapped: an old id in a version 3 save is left for the loader to skip
            // (version 3 still migrates to the current format, which only adds the enemy's faction)
            var s = Sample();
            s.version = 3;
            s.units[0].def = "trooper";
            s.buildings[0].def = "barracks";
            s.buildings[0].queue[0] = "lancer";
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(SaveCodec.CurrentVersion, back.version);
            CollectionAssert.AreEqual(new[] { "trooper", "rigger" }, back.units.ConvertAll(u => u.def));
            Assert.AreEqual("barracks", back.buildings[0].def);
            CollectionAssert.AreEqual(new[] { "lancer", "ringrunner" }, back.buildings[0].queue);
        }

        [Test]
        public void UnknownScenarioIsRejected()
        {
            var s = Sample();
            s.scenario = "Moonbase";
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out var error));
            StringAssert.Contains("scenario", error);
        }

        [Test]
        public void ImpossibleValuesAreRejected()
        {
            var s = Sample();
            s.elapsed = -5f;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
            s = Sample();
            s.players.Clear();
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
            s = Sample();
            s.units[0].owner = 5;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
            s = Sample();
            s.missionId = "chapter9_unknown";
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out var error));
            StringAssert.Contains("mission", error);
        }

        [Test]
        public void FogCodecRoundTrips()
        {
            var cases = new List<byte[]> { new byte[0], new byte[100], new byte[] { 1 } };
            var mixed = new byte[1000];
            for (int i = 0; i < mixed.Length; i++) mixed[i] = (byte)((i / 7 + i / 13) % 2);
            cases.Add(mixed);
            var full = new byte[300];
            for (int i = 0; i < full.Length; i++) full[i] = 1;
            cases.Add(full);
            foreach (var c in cases) CollectionAssert.AreEqual(c, FogCodec.Decode(FogCodec.Encode(c), c.Length));
        }

        [Test]
        public void FogCodecRejectsBadData()
        {
            Assert.IsNull(FogCodec.Decode("zzz", 10));
            Assert.IsNull(FogCodec.Decode(FogCodec.Encode(new byte[10]), 12), "length mismatch");
            Assert.IsNull(FogCodec.Decode(null, 10));
        }

        [Test]
        public void FogCodecRejectsRunsThatWouldOverflowWithoutThrowing()
        {
            Assert.IsNull(FogCodec.Decode("1,2147483647", 14400), "pos + run overflows int");
            Assert.IsNull(FogCodec.Decode("2147483647,1", 14400));
            Assert.IsNull(FogCodec.Decode("100,2147483600,0", 14400));
            Assert.IsNull(FogCodec.Decode("-1,14401", 14400), "negative run");
        }

        string dir;

        [SetUp]
        public void UseTempDir()
        {
            dir = Path.Combine(Path.GetTempPath(), "rts-save-tests-" + System.Guid.NewGuid().ToString("N"));
            SaveStore.Directory = dir;
        }

        [TearDown]
        public void RemoveTempDir()
        {
            SaveStore.Directory = null;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        [Test]
        public void SaveSlotWritesReadsAndDeletes()
        {
            Assert.IsFalse(SaveStore.HasSave);
            Assert.IsTrue(SaveStore.WriteSave(Sample(), out var werr), werr);
            Assert.IsTrue(SaveStore.HasSave);
            Assert.IsTrue(SaveStore.TryReadSave(out var back, out var error), error);
            Assert.AreEqual(2, back.units.Count);
            SaveStore.DeleteSave();
            Assert.IsFalse(SaveStore.HasSave);
            Assert.IsFalse(SaveStore.TryReadSave(out _, out _));
        }

        [Test]
        public void DeletingGauntletClearsTheInterruptedWriteToo()
        {
            Directory.CreateDirectory(dir);
            var json = Gauntlet.ToJson(Gauntlet.NewRun(5, 0, 1));
            File.WriteAllText(SaveStore.GauntletPath, json);
            File.WriteAllText(SaveStore.GauntletPath + ".tmp", json);
            Assert.IsNotNull(SaveStore.LoadGauntlet(out _));
            SaveStore.DeleteGauntlet();
            Assert.IsNull(SaveStore.LoadGauntlet(out var error));
            Assert.IsNull(error);
        }

        [Test]
        public void BlankFilesOnDiskFollowTheCorruptFileRecoveryRules()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(SaveStore.ShipPath, " ");
            File.WriteAllText(SaveStore.ProgressPath, "");
            SaveStore.LoadShip(out var shipError);
            Assert.IsNotNull(shipError);
            Assert.IsTrue(SaveStore.ShipUnwritable);
            SaveStore.LoadProgress(out var progressError);
            Assert.IsNotNull(progressError);
            Assert.IsTrue(File.Exists(SaveStore.BadProgressPath));
            File.Delete(SaveStore.ShipPath);
            SaveStore.LoadShip(out _);
        }

        [Test]
        public void InvalidNumbersCannotReachTheSimulation()
        {
            var s = Sample();
            s.units[0].destX = float.PositiveInfinity;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
            s = Sample();
            s.players[0].ore = float.NaN;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
            s = Sample();
            s.buildings[0].hp = float.NegativeInfinity;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _));
        }

        [Test]
        public void CorruptSaveFileIsReportedNotThrown()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(SaveStore.SavePath, "{\"version\":1, \"scen");
            Assert.IsFalse(SaveStore.TryReadSave(out var g, out var error));
            Assert.IsNull(g);
            Assert.IsFalse(string.IsNullOrEmpty(error));
        }

        [Test]
        public void SavingTwiceReplacesTheSlot()
        {
            var s = Sample();
            Assert.IsTrue(SaveStore.WriteSave(s, out _));
            s.elapsed = 999f;
            Assert.IsTrue(SaveStore.WriteSave(s, out var err), err);
            Assert.IsTrue(SaveStore.TryReadSave(out var back, out _));
            Assert.AreEqual(999f, back.elapsed, 1e-3);
            Assert.IsFalse(File.Exists(SaveStore.SavePath + ".tmp"), "no temporary file left behind");
        }

        [Test]
        public void InterruptedWriteIsRecoveredFromTheTemporaryFile()
        {
            // a crash after the temporary file was written but before it replaced the slot
            Directory.CreateDirectory(dir);
            File.WriteAllText(SaveStore.SavePath + ".tmp", SaveCodec.ToJson(Sample()));
            Assert.IsTrue(SaveStore.HasSave);
            Assert.IsTrue(SaveStore.TryReadSave(out var back, out var error), error);
            Assert.AreEqual(2, back.units.Count);
            Assert.IsTrue(File.Exists(SaveStore.SavePath));
        }

        [Test]
        public void PartialTemporaryFileIsNotOfferedOrPromoted()
        {
            // a write that died half way: the temporary file holds the start of a save
            Directory.CreateDirectory(dir);
            File.WriteAllText(SaveStore.SavePath + ".tmp", SaveCodec.ToJson(Sample()).Substring(0, 40));
            Assert.IsFalse(SaveStore.HasSave, "Continue is not offered for half a save");
            Assert.IsFalse(SaveStore.TryReadSave(out _, out _));
            Assert.IsFalse(File.Exists(SaveStore.SavePath), "the partial file is not promoted to the slot");
            Assert.IsFalse(File.Exists(SaveStore.SavePath + ".tmp"), "the partial file is cleared");
        }

        [Test]
        public void PartialTemporaryProgressFileIsIgnored()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(SaveStore.ProgressPath + ".tmp", "{\"version\":1,\"miss");
            var p = SaveStore.LoadProgress(out var error);
            Assert.IsNull(error, "never-finished progress is not an unreadable progress file");
            Assert.IsNull(SaveStore.ProgressNotice);
            Assert.IsTrue(p.IsUnlocked(0));
            Assert.IsFalse(File.Exists(SaveStore.ProgressPath));
            Assert.IsFalse(File.Exists(SaveStore.ProgressPath + ".tmp"));
        }

        [Test]
        public void FailedWriteLeavesNoTemporaryFile()
        {
            // a folder where the save file should go makes the final move fail after the temporary file is written
            Directory.CreateDirectory(SaveStore.SavePath);
            Assert.IsFalse(SaveStore.WriteSave(Sample(), out var error));
            Assert.IsNotNull(error);
            Assert.IsFalse(File.Exists(SaveStore.SavePath + ".tmp"), "the temporary file is removed");
            Assert.IsFalse(SaveStore.HasSave);
        }

        [Test]
        public void MissionWinKeepsTheSaveWhenProgressCantBeWritten()
        {
            Assert.IsTrue(SaveStore.WriteSave(Sample(), out _));   // a save of Hold the Line
            Directory.CreateDirectory(SaveStore.ProgressPath);      // progress can't be written
            var p = CampaignProgress.New();
            p.RecordVictory(0, 100f, false);
            Assert.IsFalse(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, false, out var kept, out var notice));
            Assert.IsNotNull(notice, "the player is told");
            StringAssert.Contains("mission save was kept", notice, "a matching save exists, so the notice may point at it");
            Assert.IsTrue(SaveStore.HasSave, "the mission save is kept");
            Assert.IsTrue(SaveStore.TryReadSave(out var back, out _));
            Assert.AreEqual("hold_the_line", back.missionId);
            Assert.AreSame(p, kept, "the progress in use stays the one passed in");
        }

        [Test]
        public void AFailedProgressWriteLeavesTheProgressInUseUnchanged()
        {
            // review 4753864058: the win must not reach the cached progress unless it is on disk, or the next mission
            // unlocks for this session only, can be saved into the slot, and is refused as locked after a restart
            Directory.CreateDirectory(SaveStore.ProgressPath);
            var p = CampaignProgress.New();
            p.RecordVictory(0, 100f, false);
            string beforeJson = p.ToJson();
            Assert.IsFalse(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, true, out var kept, out _));
            Assert.AreSame(p, kept);
            Assert.IsFalse(kept.IsCompleted(1), "the win isn't recorded in memory either");
            Assert.IsFalse(kept.IsUnlocked(2), "the next mission stays locked");
            Assert.IsFalse(kept.HasBonus(1));
            Assert.AreEqual(beforeJson, p.ToJson(), "the passed-in progress is not mutated");
        }

        [Test]
        public void ASuccessfulProgressWriteSwapsInTheUpdatedProgress()
        {
            var p = CampaignProgress.New();
            p.RecordVictory(0, 100f, false);
            Assert.IsTrue(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, true, out var updated, out var notice));
            Assert.IsNull(notice);
            Assert.IsTrue(updated.IsCompleted(1));
            Assert.IsTrue(updated.IsUnlocked(2));
            Assert.IsTrue(updated.HasBonus(1));
            Assert.IsTrue(updated.IsCompleted(0), "earlier records carried over");
            Assert.IsTrue(SaveStore.LoadProgress(out _).IsCompleted(1), "and it is what is on disk");
        }

        [Test]
        public void FailureNoticeSaysTheWinIsLostWhenThereIsNoMatchingMissionSave()
        {
            // review 4753864069: no save at all
            Directory.CreateDirectory(SaveStore.ProgressPath);
            var p = CampaignProgress.New();
            p.RecordVictory(0, 100f, false);
            Assert.IsFalse(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, false, out _, out var notice));
            StringAssert.DoesNotContain("save was kept", notice);
            StringAssert.Contains("couldn't be recorded", notice);
            StringAssert.Contains("replay", notice.ToLowerInvariant());

            // a save of another scenario: Continue would load that, not this mission
            var other = Sample(); other.scenario = "Skirmish"; other.missionId = "";
            Assert.IsTrue(SaveStore.WriteSave(other, out _));
            Assert.IsFalse(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, false, out _, out notice));
            StringAssert.DoesNotContain("save was kept", notice);
            StringAssert.Contains("couldn't be recorded", notice);

            // a save of another campaign mission
            var otherMission = Sample(); otherMission.missionId = "first_light";
            Assert.IsTrue(SaveStore.WriteSave(otherMission, out _));
            Assert.IsFalse(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, false, out _, out notice));
            StringAssert.DoesNotContain("save was kept", notice);
            Assert.IsTrue(SaveStore.TryReadSave(out var still, out _));
            Assert.AreEqual("first_light", still.missionId, "the other save is left alone");
        }

        [Test]
        public void MissionWinClearsOnlyThatMissionsSaveOnceProgressIsWritten()
        {
            Assert.IsTrue(SaveStore.WriteSave(Sample(), out _));
            var p = CampaignProgress.New();
            p.RecordVictory(0, 100f, false);
            Assert.IsTrue(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 300f, false, out p, out var notice));
            Assert.IsNull(notice);
            Assert.IsFalse(SaveStore.HasSave, "the save of the mission just won is cleared");
            Assert.IsTrue(SaveStore.LoadProgress(out _).IsCompleted(1));

            // a save of something else stays
            var other = Sample(); other.scenario = "Skirmish"; other.missionId = "";
            Assert.IsTrue(SaveStore.WriteSave(other, out _));
            Assert.IsTrue(SaveStore.CommitMissionWin(p, 1, "hold_the_line", 250f, false, out _, out _));
            Assert.IsTrue(SaveStore.HasSave);
        }

        [Test]
        public void BlankTemporaryProgressFileIsNotPromoted()
        {
            // review 4753895957: an empty or whitespace-only campaign.json.tmp is not a finished write
            foreach (var blank in new[] { "", "   ", "\n\t " })
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(SaveStore.ProgressPath + ".tmp", blank);
                var p = SaveStore.LoadProgress(out var error);
                Assert.IsNull(error, "blank temporary file: no error");
                Assert.IsNull(SaveStore.ProgressNotice);
                Assert.IsTrue(p.IsUnlocked(0));
                Assert.IsFalse(File.Exists(SaveStore.ProgressPath), "a blank temporary file is not promoted");
                Assert.IsFalse(File.Exists(SaveStore.ProgressPath + ".tmp"), "and is cleared");
            }
        }

        [Test]
        public void HasSaveIsCachedAndUpdatedOnWriteAndDelete()
        {
            Assert.IsFalse(SaveStore.HasSave);
            SaveStore.WriteSave(Sample(), out _);
            Assert.IsTrue(SaveStore.HasSave);
            SaveStore.DeleteSave();
            Assert.IsFalse(SaveStore.HasSave);
        }

        [Test]
        public void ProgressFilePersists()
        {
            var p = SaveStore.LoadProgress(out var err0);
            Assert.IsNull(err0);
            Assert.IsFalse(p.IsUnlocked(1));
            p.RecordVictory(0, 99f, false);
            Assert.IsTrue(SaveStore.SaveProgress(p));
            var back = SaveStore.LoadProgress(out var err1);
            Assert.IsNull(err1);
            Assert.IsTrue(back.IsUnlocked(1));
            Assert.AreEqual(99f, back.BestTime(0), 1e-4);
        }

        [Test]
        public void CorruptProgressFileFallsBackToFresh()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(SaveStore.ProgressPath, "garbage");
            var p = SaveStore.LoadProgress(out var error);
            Assert.IsNotNull(error);
            Assert.IsTrue(p.IsUnlocked(0));
            Assert.IsTrue(File.Exists(SaveStore.BadProgressPath), "the unreadable file is kept aside");
            Assert.AreEqual("garbage", File.ReadAllText(SaveStore.BadProgressPath));
            Assert.IsTrue(SaveStore.SaveProgress(p));
            Assert.AreEqual("garbage", File.ReadAllText(SaveStore.BadProgressPath), "saving fresh progress leaves the copy alone");
        }

        [Test]
        public void VersionFiveCampaignSavesPlayedTheCompactAgainstTheDrift()
        {
            // before chapters 2 and 3 every campaign mission was the Compact against the Drift, whatever the menu had picked
            var s = Sample();
            s.version = 5; s.factionIndex = 2; s.enemyFactionIndex = 2;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(SaveCodec.CurrentVersion, back.version);
            Assert.AreEqual(0, back.factionIndex, "the Compact");
            Assert.AreEqual(1, back.enemyFactionIndex, "the Drift");
            // a skirmish keeps the factions it was saved with
            var k = Sample();
            k.version = 5; k.scenario = "Skirmish"; k.missionId = ""; k.factionIndex = 2; k.enemyFactionIndex = 0;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(k), out back, out error), error);
            Assert.AreEqual(2, back.factionIndex);
            Assert.AreEqual(0, back.enemyFactionIndex);
        }

        [Test]
        public void CurrentCampaignSavesKeepTheirFactions()
        {
            var s = Sample();
            s.missionId = "first_light"; s.factionIndex = 0; s.enemyFactionIndex = 2;   // chapter 1 against the Seamkin
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(0, back.factionIndex);
            Assert.AreEqual(2, back.enemyFactionIndex);
        }

        static SaveGame SkirmishWithSurge(out SeamSurgeNode node)
        {
            var s = Sample();
            s.scenario = "Skirmish"; s.missionId = ""; s.waves = new WaveSave(); s.mission = new MissionSave();
            var rules = new SeamSurgeRules { seamSurge = true, baseOre = 60f, gapOre = 300f, respawn = 90f };
            node = new SeamSurgeNode(rules);
            node.Step(200f, 1f, 3, 0, 0, 0f, out _);                  // first clash at 200 s; still waiting
            node.Step(400f, 1f, 3, 0, 0, 0f, out _);                  // open
            for (float t = 401f; t < 401f + rules.holdSeconds; t += 1f) node.Step(t, 1f, 3, 0, 2, 0.5f, out _);   // slot 1, behind, captures
            node.Step(500f, 1f, 3, 0, 0, 0f, out _);                  // reopens after the 90 s respawn
            node.Step(501f, 1f, 3, 2, 0, 0f, out _);                  // slot 0 starts holding it
            node.Step(502f, 1f, 3, 2, 0, 0f, out _);
            s.surge = SurgeSave.From(rules, node, new UnityEngine.Vector3(61.5f, 0f, 58.5f));
            return s;
        }

        [Test]
        public void SeamSurgeRoundTripsWithItsRuleAndState()
        {
            var s = SkirmishWithSurge(out var node);
            Assert.AreEqual(SeamSurgeNode.Phase.Open, node.State);
            Assert.AreEqual(1, node.captures[1]);
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.IsTrue(back.surge.present);
            Assert.AreEqual(61.5f, back.surge.x, 1e-4f);
            Assert.AreEqual(58.5f, back.surge.z, 1e-4f);
            var rules = back.surge.Rules();
            Assert.IsTrue(rules.seamSurge, "a saved node plays its rule even when today's tuning has it off");
            Assert.AreEqual(60f, rules.baseOre, 1e-4f);
            Assert.AreEqual(300f, rules.gapOre, 1e-4f);
            Assert.AreEqual(90f, rules.respawn, 1e-4f);
            var again = new SeamSurgeNode(rules);
            back.surge.ApplyTo(again);
            Assert.AreEqual(node.State, again.State);
            Assert.AreEqual(node.Holder, again.Holder);
            Assert.AreEqual(node.Progress, again.Progress, 1e-4f);
            Assert.AreEqual(node.ClashAt, again.ClashAt, 1e-4f);
            Assert.AreEqual(node.firstOpenAt, again.firstOpenAt, 1e-4f);
            Assert.AreEqual(node.captures[1], again.captures[1]);
            Assert.AreEqual(node.ore[1], again.ore[1], 1e-4f);
            Assert.AreEqual(node.capturesBehind, again.capturesBehind);
            Assert.AreEqual(node.Summary(), again.Summary());
            // both carry on the same way: slot 0 finishes its hold on the same step
            int a = -1, b = -1;
            for (float t = 503f; t < 520f && a < 0; t += 1f) { a = node.Step(t, 1f, 3, 2, 0, 0f, out _); b = again.Step(t, 1f, 3, 2, 0, 0f, out _); }
            Assert.AreEqual(0, a);
            Assert.AreEqual(a, b);
        }

        [Test]
        public void SavesWithoutASeamSurgeLoadWithout()
        {
            var s = Sample();
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.IsFalse(back.surge.present);
            // a save written before the field existed
            var json = SaveCodec.ToJson(s).Replace(",\"surge\":", ",\"surgeGone\":");
            Assert.IsTrue(SaveCodec.TryParse(json, out back, out error), error);
            Assert.IsNotNull(back.surge);
            Assert.IsFalse(back.surge.present);
        }

        [Test]
        public void ABrokenSeamSurgeIsRejectedCleanly()
        {
            var s = SkirmishWithSurge(out _);
            s.surge.baseOre = -5f; s.surge.radius = -1f;   // a dev tuning can play these, so the save must load
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(0f, back.surge.Rules().baseOre, 1e-5f, "a negative burst pays nothing, as in play");
            Assert.Greater(back.surge.Rules().radius, 0f);
            s = SkirmishWithSurge(out _);
            s.surge.progress = float.NaN;
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out _), "NaN may already fail as JSON");
            s = SkirmishWithSurge(out _);
            s.scenario = "Holdout";
            Assert.IsFalse(SaveCodec.TryParse(SaveCodec.ToJson(s), out _, out error), "only a skirmish has the node");
            StringAssert.Contains("Seam Surge", error);
        }

        [Test]
        public void ZeroHoldOrRadiusStillLoadsWithPlayableNumbers()
        {
            var s = SkirmishWithSurge(out _);
            s.surge.holdSeconds = 0f; s.surge.radius = 0f;   // a dev tuning can play these, so the save must load
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            var r = back.surge.Rules();
            Assert.Greater(r.holdSeconds, 0f);
            Assert.Greater(r.radius, 0f);
            s = SkirmishWithSurge(out _);
            s.surge.holdSeconds = 0.05f; s.surge.radius = 0.04f;   // small but positive: kept as saved
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out back, out error), error);
            r = back.surge.Rules();
            Assert.AreEqual(0.05f, r.holdSeconds, 1e-5f);
            Assert.AreEqual(0.04f, r.radius, 1e-5f);
        }

        [Test]
        public void ARestoredNodePullsBadStateBackIn()
        {
            var n = new SeamSurgeNode(new SeamSurgeRules { seamSurge = true });
            n.Restore(phase: 7, holder: 3, progress: 99f, opensAt: -1f, clashAt: -5f, firstOpen: -1f, captures0: -2, captures1: 1, ore0: -10f, ore1: 75f, behind: 9);
            Assert.AreEqual(SeamSurgeNode.Phase.Waiting, n.State);
            Assert.AreEqual(-1, n.Holder);
            Assert.AreEqual(0f, n.Progress);
            Assert.AreEqual(-1f, n.ClashAt);
            Assert.AreEqual(0, n.captures[0]);
            Assert.AreEqual(0f, n.ore[0]);
            Assert.AreEqual(1, n.capturesBehind, "never more captures from behind than captures");
            n.Restore(phase: (int)SeamSurgeNode.Phase.Open, holder: 1, progress: 99f, opensAt: -1f, clashAt: 10f, firstOpen: 200f, captures0: 0, captures1: 0, ore0: 0f, ore1: 0f, behind: 0);
            Assert.AreEqual(1, n.Holder);
            Assert.AreEqual(6f, n.Progress, 1e-4f, "progress is capped at the hold time");
        }
    }
}
