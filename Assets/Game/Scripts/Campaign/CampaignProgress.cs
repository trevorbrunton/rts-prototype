using System;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    [Serializable]
    public class MissionRecord
    {
        public string id;
        public bool completed;
        public float bestTime = -1f;
        public bool bonus;
    }

    /// <summary>
    /// Which campaign missions are done, best times and bonuses. Stored as JSON by SaveStore.
    /// Records are keyed by mission id, so reordering or adding missions doesn't scramble them.
    /// Unlock rule: the first mission is always open; every other one opens when the one before it is won, across
    /// chapters too. Progress written before chapters 2 and 3 existed loads as it was: their missions have no records,
    /// so they are not completed, and they stay locked until the mission before them is won.
    /// </summary>
    [Serializable]
    public class CampaignProgress
    {
        public const int CurrentVersion = 1;
        public int version = CurrentVersion;
        public List<MissionRecord> missions = new List<MissionRecord>();

        public static CampaignProgress New() => new CampaignProgress();

        static bool InRange(int index) => index >= 0 && index < CampaignDefs.Missions.Count;

        MissionRecord Find(int index)
        {
            if (!InRange(index)) return null;
            string id = CampaignDefs.Missions[index].id;
            return missions.Find(r => r.id == id);
        }

        public bool IsUnlocked(int index) => InRange(index) && (index == 0 || IsCompleted(index - 1));
        public bool IsCompleted(int index) => Find(index)?.completed ?? false;
        public float BestTime(int index) => Find(index)?.bestTime ?? -1f;
        public bool HasBonus(int index) => Find(index)?.bonus ?? false;

        /// <summary>Every mission of the chapter is won. False for a chapter with no missions (story only).</summary>
        public bool ChapterComplete(int chapter)
        {
            bool any = false;
            for (int i = 0, n = CampaignDefs.ReleasedCount; i < n; i++)   // a drop's missions count once they are out
            {
                if (CampaignDefs.Missions[i].chapter != chapter) continue;
                any = true;
                if (!IsCompleted(i)) return false;
            }
            return any;
        }

        public bool CampaignComplete
        {
            get
            {
                for (int i = 0, n = CampaignDefs.ReleasedCount; i < n; i++) if (!IsCompleted(i)) return false;
                return true;
            }
        }

        public void RecordVictory(int index, float time, bool bonus)
        {
            if (!InRange(index)) return;
            var r = Find(index);
            if (r == null) { r = new MissionRecord { id = CampaignDefs.Missions[index].id }; missions.Add(r); }
            r.completed = true;
            if (r.bestTime < 0f || time < r.bestTime) r.bestTime = time;
            r.bonus |= bonus;
        }

        /// <summary>A deep copy: changing it leaves this progress as it was.</summary>
        public CampaignProgress Clone()
        {
            var c = new CampaignProgress { version = version };
            foreach (var r in missions) c.missions.Add(new MissionRecord { id = r.id, completed = r.completed, bestTime = r.bestTime, bonus = r.bonus });
            return c;
        }

        public string ToJson() => JsonUtility.ToJson(this, true);

        /// <summary>Reads progress. Missing text gives fresh progress; unreadable text or another version gives fresh progress and an error.</summary>
        public static CampaignProgress FromJson(string json, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json)) return New();
            CampaignProgress p;
            try { p = JsonUtility.FromJson<CampaignProgress>(json); }
            catch (Exception e) { error = "Campaign progress could not be read (" + e.Message + ")"; return New(); }
            if (p == null) { error = "Campaign progress file is empty or invalid"; return New(); }
            if (p.version != CurrentVersion) { error = "Campaign progress has version " + p.version + ", expected " + CurrentVersion; return New(); }
            if (p.missions == null) p.missions = new List<MissionRecord>();
            p.missions.RemoveAll(r => r == null || string.IsNullOrEmpty(r.id));
            return p;
        }
    }
}
