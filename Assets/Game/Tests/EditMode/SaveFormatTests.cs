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
            s.units.Add(new UnitSave { def = "trooper", owner = 0, x = 10.5f, z = 20.25f, hp = 33f, order = nameof(OrderType.AttackMove), destX = 40f, destZ = 41f });
            s.units.Add(new UnitSave { def = "rigger", owner = 0, x = 3f, z = 4f, hp = 40f, order = nameof(OrderType.Gather), carry = 5, carryType = (int)ResourceType.Ore, nodeX = 7, nodeY = 8 });
            var b = new BuildingSave { def = "barracks", owner = 0, cellX = 30, cellY = 31, hp = 700f, complete = true, progress = 1f, prodTimer = 3.5f, seen = true, hasRally = true, rallyX = 33f, rallyZ = 36f };
            b.queue.Add("trooper"); b.queue.Add("lancer");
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
            CollectionAssert.AreEqual(new[] { "trooper", "lancer" }, back.buildings[0].queue);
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
    }
}
