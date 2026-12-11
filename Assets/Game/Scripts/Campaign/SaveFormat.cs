using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace RTS
{
    [Serializable] public class PlayerSave { public float ore, flux, oreGathered, fluxGathered, salvaged, oreFromDebris; public int unitsBuilt, unitsLost, kills; public int[] upgrades;
        /// <summary>Game time this player's computer opponent last moved its base (Moorings; -999: never). Version 5.</summary>
        public float lastRelocation = -999f;
        /// <summary>The faction power currency and uses this match (missing in older saves: none).</summary>
        public float power;
        public int powerUses;
        /// <summary>Keystones dedicated (KeystoneDef ids). One being dedicated isn't saved: its cost is refunded in the save.</summary>
        public List<string> keystones = new List<string>();
        /// <summary>Squad games: seconds until this player's fallen commander returns (0: not waiting). Missing in older saves.</summary>
        public float commanderRespawn;
        /// <summary>The player's team (chapter 4: a scripted truce can change it mid-mission). -1 in older saves: the scenario's own.</summary>
        public int team = -1; }

    [Serializable]
    public class UnitSave
    {
        public string def;
        public int owner;
        public float x, z, rotY, hp;
        /// <summary>Order name (OrderType). A name this build doesn't know loads as Idle.</summary>
        public string order;
        public float destX, destZ;
        public int carry, carryType, gatherType;
        public int nodeX = -1, nodeY = -1;     // gather node cell
        public int buildX = -1, buildY = -1;   // structure being built
        public bool wave;                       // part of a raider wave
        /// <summary>Started the mission with the ship's health and sight perks.</summary>
        public bool shipBoosted;
        /// <summary>Squad games: follows its side's commander. Missing in older saves (false).</summary>
        public bool follows;
        /// <summary>Seconds left in the Seam (0: not phased) and where the unit re-emerges. Version 4.</summary>
        public float phaseLeft, phaseX, phaseZ;
        /// <summary>Where a phased unit went into the Seam, the far end of its way back to open ground. Version 4; saves
        /// without it (hasPhaseFrom false) use where the unit is.</summary>
        public bool hasPhaseFrom;
        public float phaseFromX, phaseFromZ;
        /// <summary>Seconds until its ability is ready again. Version 4; older saves load ready.</summary>
        public float abilityCd;
        public bool paid;                       // trained, so it gives salvage (Entity.paid)
        public bool anchored, heldBeforeAnchor; // Anchor toggled on, and whether it was on Hold before (older saves: false)
        /// <summary>Seconds left in a Gate Anchor (0: not in one) and the cell of the anchor it comes out of (-1: none). Version 5.</summary>
        public float gateLeft;
        public int gateX = -1, gateY = -1;
        /// <summary>The cell of the anchor it went in by (-1: none). Version 5.</summary>
        public int gateFromX = -1, gateFromY = -1;
        /// <summary>The cell of the anchor a Transit order walks to (-1: none). Version 5.</summary>
        public int anchorX = -1, anchorY = -1;
    }

    [Serializable]
    public class BuildingSave
    {
        public string def;
        public int owner, cellX, cellY;
        public float hp, progress, prodTimer;
        public bool complete, seen, hasRally;
        /// <summary>Started by a worker, so it gives salvage (Entity.paid).</summary>
        public bool paid;
        public float rallyX, rallyZ;
        public int rallyNodeX = -1, rallyNodeY = -1;
        public List<string> queue = new List<string>();
        /// <summary>Ore a Sounding Post has already turned out of its debris pile (0 in saves from before the pile, which load full).</summary>
        public float debrisUsed;
        /// <summary>Cast off (Moorings): where it hovers (x, z: its centre), where it is drifting to, and the cell it
        /// will moor on (-1: none). Version 5.</summary>
        public bool adrift;
        public float x, z, driftX, driftZ;
        public int moorX = -1, moorY = -1;
        /// <summary>Seconds of settling left after mooring. Version 5.</summary>
        public float settle;
        /// <summary>It has cast off and moored somewhere new (Cold Salvage's Moorings objective). Missing (false) in older saves.</summary>
        public bool relocated;
        /// <summary>Seconds until a Gate Anchor takes the next unit. Version 5.</summary>
        public float gateCd;
    }

    [Serializable] public class ResourceSave { public int type, cellX, cellY, amount; public bool seen; }
    [Serializable] public class WaveSave { public bool present; public int wave; public float nextWaveAt; }
    /// <summary>
    /// The Seam Surge node (an opt-in skirmish rule) and the rule numbers its match started with. No format bump: a save
    /// without it (present false) is a match without the node, and an older build reading a newer save ignores it.
    /// </summary>
    [Serializable]
    public class SurgeSave
    {
        public bool present;
        public float x, z;
        public float baseOre, gapOre, holdSeconds, radius, afterClash, earliest, fallback, respawn, contestRatio, contestAhead;
        public int contestMinSupply;
        /// <summary>SeamSurgeNode.Phase as a number, the side holding it (-1 nobody) and its seconds so far.</summary>
        public int phase, holder = -1;
        public float progress, opensAt = -1f, clashAt = -1f, firstOpenAt = -1f;
        public int captures0, captures1, capturesBehind;
        public float ore0, ore1;

        public static SurgeSave From(SeamSurgeRules r, SeamSurgeNode n, Vector3 at) => new SurgeSave
        {
            present = true, x = at.x, z = at.z,
            baseOre = r.baseOre, gapOre = r.gapOre, holdSeconds = r.holdSeconds, radius = r.radius, afterClash = r.afterClash,
            earliest = r.earliest, fallback = r.fallback, respawn = r.respawn, contestRatio = r.contestRatio, contestAhead = r.contestAhead,
            contestMinSupply = r.contestMinSupply,
            phase = (int)n.State, holder = n.Holder, progress = n.Progress, opensAt = n.OpensAt, clashAt = n.ClashAt, firstOpenAt = n.firstOpenAt,
            captures0 = n.captures[0], captures1 = n.captures[1], capturesBehind = n.capturesBehind, ore0 = n.ore[0], ore1 = n.ore[1],
        };

        /// <summary>The rule as the match started it (switched on). Validate has already checked the numbers; any number a dev
        /// tuning can play loads: a negative ore burst plays as 0 (as Burst does), a zero or negative hold time or radius as
        /// 0.1, and any positive value as saved. So a save that could be written can always be read back.</summary>
        public SeamSurgeRules Rules() => new SeamSurgeRules
        {
            seamSurge = true, baseOre = Mathf.Max(0f, baseOre), gapOre = Mathf.Max(0f, gapOre), holdSeconds = holdSeconds > 0f ? holdSeconds : 0.1f, radius = radius > 0f ? radius : 0.1f, afterClash = afterClash,
            earliest = earliest, fallback = fallback, respawn = respawn, contestRatio = contestRatio, contestAhead = contestAhead,
            contestMinSupply = contestMinSupply,
        };

        public void ApplyTo(SeamSurgeNode n) =>
            n.Restore(phase, holder, progress, opensAt, clashAt, firstOpenAt, captures0, captures1, ore0, ore1, capturesBehind);

        /// <summary>Null when the numbers can be played; otherwise why not.</summary>
        public string Check()
        {
            foreach (var v in new[] { x, z, baseOre, gapOre, holdSeconds, radius, afterClash, earliest, fallback, respawn, contestRatio, contestAhead,
                                      progress, opensAt, clashAt, firstOpenAt, ore0, ore1 })
                if (float.IsNaN(v) || float.IsInfinity(v)) return "The save's Seam Surge has a bad number.";
            return null;
        }
    }

    [Serializable] public class MissionSave { public List<ObjectiveSave> objectives = new List<ObjectiveSave>(); public float counter; }

    /// <summary>Everything needed to restore a match. Plain data, saved as JSON.</summary>
    [Serializable]
    public class SaveGame
    {
        public int version = SaveCodec.CurrentVersion;
        public string gameVersion, savedAt;
        public string scenario;
        /// <summary>Campaign mission id (CampaignDefs), empty outside the campaign.</summary>
        public string missionId;
        public int factionIndex, difficulty;
        /// <summary>The computer opponent's faction (index into Factions.All). Version 4; older saves get the other of the first two.</summary>
        public int enemyFactionIndex = 1;
        public bool fog = true;
        /// <summary>The ship perks the campaign mission started with (0: none saved, older saves).</summary>
        public float shipHealth, shipSight, shipGather;
        /// <summary>Mbeki's bond perk on structures for this mission (0: none saved).</summary>
        public float crewStructure;
        /// <summary>The weekly mutation (MutationDef id) and its week, for a holdout played as one. Missing: a plain holdout.</summary>
        public string mutation, mutationWeek;
        /// <summary>The opening doctrine card (Doctrine name). Missing or unknown: none.</summary>
        public string doctrine;
        /// <summary>ArmySize (0 Full, 1 Squad: the phone army cap). Saves without it load as Full.</summary>
        public int armySize;
        public float elapsed;
        public string fogExplored;
        public List<PlayerSave> players = new List<PlayerSave>();
        public List<UnitSave> units = new List<UnitSave>();
        public List<BuildingSave> buildings = new List<BuildingSave>();
        public List<ResourceSave> resources = new List<ResourceSave>();
        public WaveSave waves = new WaveSave();
        public MissionSave mission = new MissionSave();
        /// <summary>The Seam Surge node, in a skirmish played with it. Missing or not present: no node.</summary>
        public SurgeSave surge = new SurgeSave();
    }

    public static class SaveCodec
    {
        /// <summary>Bump when the format changes in a way older code can't read. Saves of any other version are refused, not guessed at.</summary>
        public const int CurrentVersion = 6;   // 2: mission, objectives and orders by name; 3: the Compact and the Drift ids (SaveMigration);
                                               // 4: three factions (the enemy's faction is saved), phase and recharge state per unit;
                                               // 5: Moorings (structures adrift or settling) and Gate Anchors (recharge, units in a gate or heading for one);
                                               // 6: a campaign save's factions are the ones its mission was built with (chapters 2 and 3)

        public static string ToJson(SaveGame s) => JsonUtility.ToJson(s);

        /// <summary>Parses and sanity-checks a save. Never throws: a bad save gives false and a reason.</summary>
        public static bool TryParse(string json, out SaveGame save, out string error)
        {
            save = null; error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "The save is empty."; return false; }
            SaveGame s;
            try { s = JsonUtility.FromJson<SaveGame>(json); }
            catch (Exception e) { error = "The save could not be read (" + e.Message + ")."; return false; }
            if (s == null) { error = "The save could not be read."; return false; }
            if (s.version != CurrentVersion && !SaveMigration.CanMigrate(s.version))
            { error = "The save is format version " + s.version + "; this build reads versions " + SaveMigration.OldestReadable + " to " + CurrentVersion + "."; return false; }
            error = Validate(s);
            if (error == null) SaveMigration.Migrate(s);
            if (error != null) return false;
            save = s;
            return true;
        }

        static string Validate(SaveGame s)
        {
            if (string.IsNullOrEmpty(s.scenario) || int.TryParse(s.scenario, out _) || !Enum.TryParse(s.scenario, false, out ScenarioId sc) || !Enum.IsDefined(typeof(ScenarioId), sc))
                return "Unknown scenario \"" + s.scenario + "\" in the save.";
            if (sc == ScenarioId.Campaign && CampaignDefs.IndexOf(s.missionId) < 0) return "Unknown campaign mission \"" + s.missionId + "\" in the save.";
            // before version 4 there were two factions and the enemy was always the other one
            int factions = s.version < 4 ? 2 : Factions.All.Length;
            if (s.factionIndex < 0 || s.factionIndex >= factions) return "Unknown faction in the save.";
            if (s.version >= 4 && (s.enemyFactionIndex < 0 || s.enemyFactionIndex >= factions)) return "Unknown enemy faction in the save.";
            if (float.IsNaN(s.elapsed) || float.IsInfinity(s.elapsed) || s.elapsed < 0f) return "The save's game time is invalid.";
            if (s.players == null || s.players.Count == 0) return "The save has no players.";
            foreach (var p in s.players)
                if (p == null || !Finite(p.lastRelocation) || !Finite(p.commanderRespawn) || !Finite(p.ore)
                    || !Finite(p.flux) || !Finite(p.oreGathered) || !Finite(p.fluxGathered)
                    || !Finite(p.salvaged) || !Finite(p.oreFromDebris) || !Finite(p.power)) return "The save has a player with a bad state.";
            s.units ??= new List<UnitSave>();
            s.buildings ??= new List<BuildingSave>();
            s.resources ??= new List<ResourceSave>();
            s.waves ??= new WaveSave();
            s.mission ??= new MissionSave();
            s.mission.objectives ??= new List<ObjectiveSave>();
            s.surge ??= new SurgeSave();
            if (!Finite(s.shipHealth) || !Finite(s.shipSight) || !Finite(s.shipGather) || !Finite(s.crewStructure)
                || !Finite(s.waves.nextWaveAt) || !Finite(s.mission.counter)) return "The save has an invalid mission state.";
            if (s.surge.present)
            {
                if (sc != ScenarioId.Skirmish) return "The save has a Seam Surge outside a skirmish.";
                var bad = s.surge.Check();
                if (bad != null) return bad;
            }
            foreach (var u in s.units)
            {
                if (u == null || string.IsNullOrEmpty(u.def) || u.owner < 0 || u.owner >= s.players.Count) return "The save has a unit with a bad owner or type.";
                if (!Finite(u.x) || !Finite(u.z) || !Finite(u.destX) || !Finite(u.destZ) || !Finite(u.rotY) || !Finite(u.hp))
                    return "The save has a unit with invalid movement or health.";
                if (!Finite(u.phaseLeft) || u.phaseLeft < 0f || !Finite(u.phaseX) || !Finite(u.phaseZ) || !Finite(u.abilityCd) || u.abilityCd < 0f
                    || !Finite(u.phaseFromX) || !Finite(u.phaseFromZ))
                    return "The save has a unit with a bad ability state.";
                if (!Finite(u.gateLeft) || u.gateLeft < 0f) return "The save has a unit with a bad gate state.";
            }
            foreach (var b in s.buildings)
            {
                if (b == null || string.IsNullOrEmpty(b.def) || b.owner < 0 || b.owner >= s.players.Count) return "The save has a structure with a bad owner or type.";
                if (!Finite(b.hp) || !Finite(b.progress) || !Finite(b.prodTimer) || !Finite(b.rallyX) || !Finite(b.rallyZ))
                    return "The save has a structure with invalid health, production or rally point.";
                if (!Finite(b.debrisUsed) || b.debrisUsed < 0f) return "The save has a structure with a bad debris pile.";
                b.queue ??= new List<string>();
                if (!Finite(b.settle) || b.settle < 0f || !Finite(b.gateCd) || b.gateCd < 0f) return "The save has a structure with a bad mooring or gate state.";
                if (b.adrift && (!Finite(b.x) || !Finite(b.z) || !Finite(b.driftX) || !Finite(b.driftZ))) return "The save has a structure adrift at a bad position.";
                // only a finished structure that can cast off (Moorings, from version 5) is ever adrift; anything else
                // would be restored without its cells claimed. A Drift structure that could cast off before only the
                // Mooring could may still be adrift in an older save: it is moored where it hovers on load (MatchSnapshot).
                if (s.version >= 5 && b.adrift && (!b.complete || !(CanLift(b.def) || SaveMigration.FormerlyLifted(b.def)))) return "The save has a structure adrift that can't be.";
            }
            foreach (var r in s.resources) if (r == null || r.amount < 0) return "The save has a bad resource node.";
            return null;
        }

        /// <summary>Whether any faction's structure of this id can cast off (structure ids are unique across factions).</summary>
        static bool CanLift(string id)
        {
            foreach (var f in Factions.All)
                if (f.buildings.TryGetValue(id, out var d) && d.liftSpeed > 0f) return true;
            return false;
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>
    /// Brings older saves up to the current format. Version 2 saves use the Directorate and Thornwild unit and structure
    /// ids; version 3 renamed them for the Compact and the Drift. The faction is saved by index, which didn't change
    /// (0: Directorate, now the Compact; 1: Thornwild, now the Drift). Objective ids are mission data and stay as they were.
    /// An id not in the table is left alone, and the loader skips anything it doesn't know.
    /// Version 4 added the Seamkin (faction 2), so the enemy's faction is saved; a version 2 or 3 save played the other
    /// of the first two. Its units had no phase or recharge state saved, so they load out of the Seam and ready.
    /// Version 6 records a campaign save's own factions; a version 5 or older campaign save was the Compact against the Drift.
    /// </summary>
    public static class SaveMigration
    {
        public const int OldestReadable = 2;

        public static readonly IReadOnlyDictionary<string, string> RenamedIds = new Dictionary<string, string>
        {
            // the Directorate, now the Compact ("rigger" kept its id)
            ["trooper"] = "picket", ["lancer"] = "ringrunner", ["bastion"] = "gantry",
            ["command_hub"] = "gatehouse", ["habitat"] = "bunkhouse", ["barracks"] = "muster_yard", ["foundry"] = "machine_works", ["sentry"] = "redoubt",
            // the Thornwild, now the Drift
            ["tender"] = "diver", ["spiner"] = "deckhand", ["ravager"] = "scrapjack", ["behemoth"] = "rambarge",
            ["heartmound"] = "mooring", ["spore_sac"] = "berth", ["brood_pit"] = "slipway", ["sinew_den"] = "wreckyard", ["thornspire"] = "gun_mast",
        };

        /// <summary>
        /// Drift structures that could cast off until 2 Dec 2026, when only the Mooring kept Moorings. A save may have one
        /// adrift; MatchSnapshot moors it on the nearest open ground to where it hovers.
        /// </summary>
        static readonly HashSet<string> formerlyLifted = new HashSet<string> { "berth", "slipway", "wreckyard", "gun_mast" };

        public static bool FormerlyLifted(string id) => id != null && formerlyLifted.Contains(id);

        public static bool CanMigrate(int version) => version >= OldestReadable && version < SaveCodec.CurrentVersion;

        static string Map(string id) => id != null && RenamedIds.TryGetValue(id, out var to) ? to : id;

        /// <summary>Upgrades a validated save in place to the current version. A current save is left untouched.</summary>
        public static void Migrate(SaveGame s)
        {
            if (s.version == 2)
            {
                // version 2 didn't record who paid for what (salvage): count everything but raid waves as paid for
                foreach (var u in s.units) { u.def = Map(u.def); u.paid = !u.wave; }
                foreach (var b in s.buildings)
                {
                    b.def = Map(b.def);
                    b.paid = true;
                    for (int i = 0; i < b.queue.Count; i++) b.queue[i] = Map(b.queue[i]);
                }
                s.version = 3;
            }
            if (s.version == 3)
            {
                s.enemyFactionIndex = 1 - s.factionIndex;
                foreach (var u in s.units) { u.phaseLeft = 0f; u.abilityCd = 0f; }
                s.version = 4;
            }
            if (s.version == 4)
            {
                // before Moorings and Gate Anchors: everything stood moored and settled, and nobody was in a gate
                foreach (var b in s.buildings) { b.adrift = false; b.settle = 0f; b.gateCd = 0f; b.moorX = b.moorY = -1; }
                foreach (var u in s.units) { u.gateLeft = 0f; u.gateX = u.gateY = -1; u.gateFromX = u.gateFromY = -1; u.anchorX = u.anchorY = -1; }
                foreach (var p in s.players) p.lastRelocation = -999f;
                s.version = 5;
            }
            if (s.version == 5)
            {
                // before chapters 2 and 3 every campaign mission was the Compact against the Drift; the save held the
                // menu's skirmish choice instead, which the campaign ignored
                if (s.scenario == nameof(ScenarioId.Campaign)) { s.factionIndex = 0; s.enemyFactionIndex = 1; }
                s.version = 6;
            }
        }
    }

    /// <summary>Run-length encoding of the fog's explored mask (one byte, 0 or 1, per cell): alternating run lengths, starting with zeros.</summary>
    public static class FogCodec
    {
        public static string Encode(byte[] mask)
        {
            if (mask == null || mask.Length == 0) return "";
            var sb = new StringBuilder();
            byte cur = 0; int run = 0;
            foreach (var b in mask)
            {
                byte v = b != 0 ? (byte)1 : (byte)0;
                if (v == cur) { run++; continue; }
                sb.Append(run).Append(',');
                cur = v; run = 1;
            }
            sb.Append(run);
            return sb.ToString();
        }

        /// <summary>Null when the data is malformed or doesn't cover exactly 'length' cells.</summary>
        public static byte[] Decode(string data, int length)
        {
            if (data == null || length < 0) return null;
            var mask = new byte[length];
            if (data.Length == 0) return length == 0 ? mask : null;
            int pos = 0; byte cur = 0;
            int start = 0;
            while (true)
            {
                int end = data.IndexOf(',', start);
                var part = end < 0 ? data.AsSpan(start) : data.AsSpan(start, end - start);
                // run > length - pos, not pos + run > length: the sum can overflow and pass the check
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int run) || run < 0 || run > length - pos) return null;
                if (cur == 1) for (int i = 0; i < run; i++) mask[pos + i] = 1;
                pos += run;
                cur ^= 1;
                if (end < 0) break;
                start = end + 1;
            }
            return pos == length ? mask : null;
        }
    }

    /// <summary>The save slot and the campaign progress file, both JSON in Application.persistentDataPath.</summary>
    public static class SaveStore
    {
        static string directory;
        static bool? hasSave;

        /// <summary>Override for tests and automated checks; null means Application.persistentDataPath.</summary>
        public static string Directory
        {
            get => directory;
            set { directory = value; hasSave = null; }
        }

        static string Dir => string.IsNullOrEmpty(directory) ? Application.persistentDataPath : directory;
        public static string SavePath => Path.Combine(Dir, "savegame.json");
        public static string ProgressPath => Path.Combine(Dir, "campaign.json");
        /// <summary>Where an unreadable progress file is copied before fresh progress replaces it.</summary>
        public static string BadProgressPath => Path.Combine(Dir, "campaign.bad.json");
        public static string BadSavePath => Path.Combine(Dir, "savegame.bad.json");

        /// <summary>One-line notice for the player when progress had to be reset (null otherwise).</summary>
        public static string ProgressNotice { get; private set; }

        /// <summary>
        /// Whether the slot holds a save (or a finished temporary write, which is promoted). Cached; updated on write,
        /// read and delete.
        /// </summary>
        public static bool HasSave
        {
            get
            {
                if (hasSave == null)
                {
                    try { RecoverTemporary(SavePath, IsCompleteSave); }
                    catch (Exception e) { Debug.LogWarning("RTS: could not recover the temporary save: " + e.Message); }
                    hasSave = File.Exists(SavePath);
                }
                return hasSave.Value;
            }
        }

        static bool IsCompleteSave(string text) => SaveCodec.TryParse(text, out _, out _);
        /// <summary>Blank text is not a finished progress write (FromJson reads it as fresh progress, for a missing file).</summary>
        static bool IsCompleteProgress(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            CampaignProgress.FromJson(text, out var error);
            return error == null;
        }

        /// <summary>
        /// Writes a temporary file, then swaps it in with File.Replace (or a move when there is no old file),
        /// so a crash mid-write leaves the old file or the new one, never half of one. A write that fails
        /// here removes its temporary file, so nothing half-written is left to be recovered later.
        /// </summary>
        static bool WriteAtomically(string path, string text, out string error)
        {
            error = null;
            string tmp = path + ".tmp";
            try
            {
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tmp, text);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch (Exception e2) { Debug.LogWarning("RTS: could not remove the temporary file " + tmp + ": " + e2.Message); }
                return false;
            }
        }

        /// <summary>
        /// When only a temporary file is left (a crash between writing it and swapping it in), promotes it if it is a
        /// complete file by <paramref name="isComplete"/>, otherwise deletes it: it is the remains of a write that never finished.
        /// </summary>
        static void RecoverTemporary(string path, Func<string, bool> isComplete)
        {
            string tmp = path + ".tmp";
            if (File.Exists(path) || !File.Exists(tmp)) return;
            if (isComplete(File.ReadAllText(tmp))) File.Move(tmp, path);
            else File.Delete(tmp);
        }

        /// <summary>Reads a file, first recovering a temporary file left by an interrupted write. Null if there is none.</summary>
        static string ReadRecovering(string path, Func<string, bool> isComplete)
        {
            RecoverTemporary(path, isComplete);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        public static string ShipPath => Path.Combine(Dir, "ship.json");

        static bool IsCompleteShip(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            ShipLog.FromJson(text, out var error);
            return error == null;
        }

        /// <summary>Set when the ship log on disk couldn't be read: nothing is written over it until a load succeeds.</summary>
        public static bool ShipUnwritable { get; private set; }
        /// <summary>One line for the player when the ship log couldn't be read or written (null otherwise).</summary>
        public static string ShipNotice { get; private set; }

        /// <summary>
        /// The ship log; fresh when there is none. If the file can't be read (locked, damaged, a newer version) a copy is
        /// kept beside it (ship.bad-&lt;time&gt;.json), a fresh log is used for now, and the file on disk is never written
        /// over this session, so nothing real is lost.
        /// </summary>
        public static ShipLog LoadShip(out string error)
        {
            error = null;
            ShipUnwritable = false; ShipNotice = null;
            string text;
            try { text = ReadRecovering(ShipPath, IsCompleteShip); }
            catch (Exception e) { error = e.Message; KeepBadShip(); return new ShipLog(); }
            if (text != null && string.IsNullOrWhiteSpace(text))
            {
                error = "The ship log is empty.";
                KeepBadShip();
                return new ShipLog();
            }
            var log = ShipLog.FromJson(text, out error);
            if (log != null) return log;
            KeepBadShip();
            return new ShipLog();
        }

        static void KeepBadShip()
        {
            ShipUnwritable = true;
            ShipNotice = "The ship log couldn't be read, so this session's ship progress won't be saved. Your file is kept as it was.";
            try
            {
                if (File.Exists(ShipPath))
                    File.Copy(ShipPath, Path.Combine(Dir, "ship.bad-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json"), false);
            }
            catch (Exception e) { Debug.LogWarning("RTS: could not keep the unreadable ship log: " + e.Message); }
        }

        public static bool SaveShip(ShipLog log, out string error)
        {
            if (ShipUnwritable) { error = "the ship log on disk couldn't be read, so it isn't written over"; return false; }
            bool ok = WriteAtomically(ShipPath, ShipLog.ToJson(log), out error);
            ShipNotice = ok ? null : "The ship log couldn't be saved (" + error + ").";
            return ok;
        }

        public static string GauntletPath => Path.Combine(Dir, "gauntlet.json");

        static bool IsCompleteGauntlet(string text) => Gauntlet.FromJson(text, out _) != null;

        /// <summary>
        /// The Gauntlet run on disk, or null when there is none. An unreadable file is copied aside
        /// (gauntlet.bad-&lt;time&gt;.json) and treated as no run, so a new one can start.
        /// </summary>
        /// <summary>Set when the run on disk couldn't be opened at all: it isn't written over this session.</summary>
        public static bool GauntletUnwritable { get; private set; }

        public static GauntletRun LoadGauntlet(out string error)
        {
            error = null;
            GauntletUnwritable = false;
            string text;
            try { text = ReadRecovering(GauntletPath, IsCompleteGauntlet); }
            catch (Exception e) { error = e.Message; GauntletUnwritable = true; return null; }
            if (text == null) return null;
            var run = Gauntlet.FromJson(text, out error);
            if (run != null) return run;
            try
            {
                File.Move(GauntletPath, Path.Combine(Dir, "gauntlet.bad-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json"));
            }
            catch (Exception e) { Debug.LogWarning("RTS: could not set the unreadable Gauntlet run aside: " + e.Message); }
            return null;
        }

        public static bool SaveGauntlet(GauntletRun run, out string error)
        {
            if (GauntletUnwritable) { error = "the run on disk couldn't be opened, so it isn't written over"; return false; }
            return WriteAtomically(GauntletPath, Gauntlet.ToJson(run), out error);
        }

        public static void DeleteGauntlet()
        {
            if (GauntletUnwritable) return;
            try
            {
                File.Delete(GauntletPath + ".tmp");
                File.Delete(GauntletPath);
            }
            catch (Exception e) { Debug.LogWarning("RTS: could not remove the Gauntlet run: " + e.Message); }
        }

        public static bool WriteSave(SaveGame s, out string error)
        {
            bool ok = WriteAtomically(SavePath, SaveCodec.ToJson(s), out error);
            hasSave = null;
            return ok;
        }

        public static bool TryReadSave(out SaveGame s, out string error)
        {
            s = null;
            string text;
            try { text = ReadRecovering(SavePath, IsCompleteSave); }
            catch (Exception e) { error = "The saved game could not be opened (" + e.Message + ")."; return false; }
            hasSave = text != null;
            if (text == null) { error = "There is no saved game."; return false; }
            if (SaveCodec.TryParse(text, out s, out error)) return true;
            // keep the unreadable save before anything can overwrite it, as campaign progress does
            try { File.Copy(SavePath, BadSavePath, true); error += " The file is kept as savegame.bad.json."; }
            catch (Exception e) { Debug.LogWarning("RTS: could not keep the unreadable save: " + e.Message); }
            return false;
        }

        public static void DeleteSave()
        {
            try
            {
                File.Delete(SavePath + ".tmp");
                File.Delete(SavePath);
            }
            catch (Exception e) { Debug.LogWarning("RTS: could not delete the save: " + e.Message); }
            hasSave = null;
        }

        /// <summary>
        /// Loads progress. A missing file gives fresh progress. An unreadable or other-version file is copied to
        /// campaign.bad.json before fresh progress is returned, and ProgressNotice says so.
        /// </summary>
        public static CampaignProgress LoadProgress(out string error)
        {
            error = null;
            ProgressNotice = null;
            string text = null;
            try { text = ReadRecovering(ProgressPath, IsCompleteProgress); }
            catch (Exception e) { error = e.Message; }
            if (text == null && error == null) return CampaignProgress.New();
            if (text != null && string.IsNullOrWhiteSpace(text)) error = "Campaign progress file is empty.";
            var p = error == null ? CampaignProgress.FromJson(text, out error) : CampaignProgress.New();
            if (error != null)
            {
                ProgressNotice = "Campaign progress couldn't be read and was reset.";
                try
                {
                    if (File.Exists(ProgressPath))
                    {
                        File.Copy(ProgressPath, BadProgressPath, true);
                        ProgressNotice += " The old file is kept as campaign.bad.json.";
                    }
                }
                catch (Exception e) { Debug.LogWarning("RTS: could not keep a copy of the unreadable progress file: " + e.Message); }
            }
            return p;
        }

        /// <summary>Automated tests only: make every progress write fail, as a full or read-only disk would.</summary>
        public static bool FailProgressWritesForTest;

        public static bool SaveProgress(CampaignProgress p)
        {
            if (FailProgressWritesForTest) { Debug.LogWarning("RTS: could not save campaign progress: write failure forced by a test"); return false; }
            if (WriteAtomically(ProgressPath, p.ToJson(), out var error)) return true;
            Debug.LogWarning("RTS: could not save campaign progress: " + error);
            return false;
        }

        public const string WinNotSavedKeptNotice = "Campaign progress couldn't be saved, so your mission save was kept. Continue it and win again to record the victory.";
        public const string WinNotSavedLostNotice = "Campaign progress couldn't be saved, so this victory couldn't be recorded. Replay the mission to record it.";

        /// <summary>
        /// Records a mission win and writes progress. The win goes on a copy, which becomes
        /// <paramref name="result"/> only once it is on disk; if the write fails, <paramref name="result"/> is
        /// <paramref name="p"/> untouched, so nothing unlocks for this session that a restart would take back.
        /// Only once progress is written is a save of that mission cleared; if progress can't be written the save is
        /// kept (so the win isn't lost twice) and <paramref name="notice"/> tells the player, pointing at that save only
        /// when the slot really holds one of this mission. Returns whether progress was written.
        /// </summary>
        public static bool CommitMissionWin(CampaignProgress p, int index, string missionId, float time, bool bonus, out CampaignProgress result, out string notice)
        {
            notice = null;
            var won = p.Clone();
            won.RecordVictory(index, time, bonus);
            bool matchingSave = TryReadSave(out var slot, out _) && slot.scenario == nameof(ScenarioId.Campaign) && slot.missionId == missionId;
            if (!SaveProgress(won))
            {
                result = p;
                notice = matchingSave ? WinNotSavedKeptNotice : WinNotSavedLostNotice;
                return false;
            }
            result = won;
            // a save of the mission just won has served its purpose; a save of anything else stays
            if (matchingSave) DeleteSave();
            return true;
        }
    }
}
