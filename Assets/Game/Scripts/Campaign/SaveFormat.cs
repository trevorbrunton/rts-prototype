using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace RTS
{
    [Serializable] public class PlayerSave { public float ore, flux, oreGathered, fluxGathered; public int unitsBuilt, unitsLost, kills; }

    [Serializable]
    public class UnitSave
    {
        public string def;
        public int owner;
        public float x, z, rotY, hp;
        public int order;
        public float destX, destZ;
        public int carry, carryType, gatherType;
        public int nodeX = -1, nodeY = -1;     // gather node cell
        public int buildX = -1, buildY = -1;   // structure being built
        public bool wave;                       // part of a raider wave
    }

    [Serializable]
    public class BuildingSave
    {
        public string def;
        public int owner, cellX, cellY;
        public float hp, progress, prodTimer;
        public bool complete, seen, hasRally;
        public float rallyX, rallyZ;
        public int rallyNodeX = -1, rallyNodeY = -1;
        public List<string> queue = new List<string>();
    }

    [Serializable] public class ResourceSave { public int type, cellX, cellY, amount; public bool seen; }
    [Serializable] public class WaveSave { public bool present; public int wave; public float nextWaveAt; }
    [Serializable] public class MissionSave { public List<int> objectives = new List<int>(); public float counter; public bool flag; }

    /// <summary>Everything needed to restore a match. Plain data, saved as JSON.</summary>
    [Serializable]
    public class SaveGame
    {
        public int version = SaveCodec.CurrentVersion;
        public string gameVersion, savedAt;
        public string scenario;
        public int missionIndex, factionIndex, difficulty;
        public bool fog = true;
        public float elapsed;
        public string fogExplored;
        public List<PlayerSave> players = new List<PlayerSave>();
        public List<UnitSave> units = new List<UnitSave>();
        public List<BuildingSave> buildings = new List<BuildingSave>();
        public List<ResourceSave> resources = new List<ResourceSave>();
        public WaveSave waves = new WaveSave();
        public MissionSave mission = new MissionSave();
    }

    public static class SaveCodec
    {
        /// <summary>Bump when the format changes in a way older code can't read. Saves of any other version are refused, not guessed at.</summary>
        public const int CurrentVersion = 1;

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
            if (s.version != CurrentVersion) { error = "The save is format version " + s.version + "; this build reads version " + CurrentVersion + "."; return false; }
            error = Validate(s);
            if (error != null) return false;
            save = s;
            return true;
        }

        static string Validate(SaveGame s)
        {
            if (string.IsNullOrEmpty(s.scenario) || int.TryParse(s.scenario, out _) || !Enum.TryParse(s.scenario, false, out ScenarioId sc) || !Enum.IsDefined(typeof(ScenarioId), sc))
                return "Unknown scenario \"" + s.scenario + "\" in the save.";
            if (sc == ScenarioId.Campaign && (s.missionIndex < 0 || s.missionIndex >= CampaignDefs.Missions.Count)) return "Unknown campaign mission " + s.missionIndex + ".";
            if (s.factionIndex < 0 || s.factionIndex > 1) return "Unknown faction in the save.";
            if (float.IsNaN(s.elapsed) || float.IsInfinity(s.elapsed) || s.elapsed < 0f) return "The save's game time is invalid.";
            if (s.players == null || s.players.Count == 0) return "The save has no players.";
            s.units ??= new List<UnitSave>();
            s.buildings ??= new List<BuildingSave>();
            s.resources ??= new List<ResourceSave>();
            s.waves ??= new WaveSave();
            s.mission ??= new MissionSave();
            s.mission.objectives ??= new List<int>();
            foreach (var u in s.units)
                if (u == null || string.IsNullOrEmpty(u.def) || u.owner < 0 || u.owner >= s.players.Count) return "The save has a unit with a bad owner or type.";
            foreach (var b in s.buildings)
            {
                if (b == null || string.IsNullOrEmpty(b.def) || b.owner < 0 || b.owner >= s.players.Count) return "The save has a structure with a bad owner or type.";
                b.queue ??= new List<string>();
            }
            foreach (var r in s.resources) if (r == null || r.amount < 0) return "The save has a bad resource node.";
            return null;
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
            foreach (var part in data.Split(','))
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int run) || run < 0 || pos + run > length) return null;
                if (cur == 1) for (int i = 0; i < run; i++) mask[pos + i] = 1;
                pos += run;
                cur ^= 1;
            }
            return pos == length ? mask : null;
        }
    }

    /// <summary>The save slot and the campaign progress file, both JSON in Application.persistentDataPath.</summary>
    public static class SaveStore
    {
        /// <summary>Override for tests and automated checks; null means Application.persistentDataPath.</summary>
        public static string Directory;

        static string Dir => string.IsNullOrEmpty(Directory) ? Application.persistentDataPath : Directory;
        public static string SavePath => Path.Combine(Dir, "savegame.json");
        public static string ProgressPath => Path.Combine(Dir, "campaign.json");
        public static bool HasSave => File.Exists(SavePath);

        /// <summary>Writes a temporary file first so a crash mid-write never leaves a half-written save behind.</summary>
        static bool WriteAtomically(string path, string text, out string error)
        {
            error = null;
            try
            {
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }

        public static bool WriteSave(SaveGame s, out string error) => WriteAtomically(SavePath, SaveCodec.ToJson(s), out error);

        public static bool TryReadSave(out SaveGame s, out string error)
        {
            s = null;
            if (!HasSave) { error = "There is no saved game."; return false; }
            string text;
            try { text = File.ReadAllText(SavePath); }
            catch (Exception e) { error = "The saved game could not be opened (" + e.Message + ")."; return false; }
            return SaveCodec.TryParse(text, out s, out error);
        }

        public static void DeleteSave()
        {
            try { if (HasSave) File.Delete(SavePath); }
            catch (Exception e) { Debug.LogWarning("RTS: could not delete the save: " + e.Message); }
        }

        public static CampaignProgress LoadProgress(out string error)
        {
            error = null;
            if (!File.Exists(ProgressPath)) return CampaignProgress.New();
            try { return CampaignProgress.FromJson(File.ReadAllText(ProgressPath), out error); }
            catch (Exception e) { error = e.Message; return CampaignProgress.New(); }
        }

        public static bool SaveProgress(CampaignProgress p)
        {
            if (WriteAtomically(ProgressPath, p.ToJson(), out var error)) return true;
            Debug.LogWarning("RTS: could not save campaign progress: " + error);
            return false;
        }
    }
}
