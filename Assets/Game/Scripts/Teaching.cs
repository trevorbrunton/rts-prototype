using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace RTS
{
    /// <summary>Plain-language tips (SC2-lessons report: teach inside the game). Each shows once, the first time it applies.</summary>
    public enum Tip { SupplyBlocked, IdleBarracks, ArmyCapFull, FirstFight, MoreWorkers, SpendResources, UsePause }

    public interface ITipStore
    {
        bool Seen(string key);
        void MarkSeen(string key);
    }

    /// <summary>Which tips have shown, and their words.</summary>
    public sealed class TipBook
    {
        readonly ITipStore store;
        public TipBook(ITipStore store) { this.store = store; }

        /// <summary>The tip's text the first time it is asked for; null after that (this session or any later one).</summary>
        public string Take(Tip t, string supply = "supply structure", string barracks = "barracks")
        {
            string key = "tip_" + t;
            if (store.Seen(key)) return null;
            store.MarkSeen(key);
            return Text(t, supply, barracks);
        }

        public static string Text(Tip t, string supply, string barracks) => t switch
        {
            Tip.SupplyBlocked => "Tip: you're out of supply. Build a " + supply + " to train more.",
            Tip.IdleBarracks => "Tip: your " + barracks + " is idle. Train soldiers while you have ore.",
            Tip.ArmyCapFull => "Tip: your army is full. Lose a unit or spend on upgrades instead.",
            Tip.FirstFight => "Tip: press P (or Pause) to stop time and give orders mid-fight.",
            Tip.MoreWorkers => "Tip: more workers early means a bigger army later. Aim for " + TipBook.WorkerTarget + " or more.",
            Tip.SpendResources => "Tip: unspent ore doesn't fight. Keep your structures training.",
            _ => "Tip: pause (P) or slow the battle (-) whenever it gets busy.",
        };

        public const int WorkerTarget = 16;

        /// <summary>The one tip a defeat screen gives: the biggest problem first. <paramref name="peakWorkers"/> is the most the
        /// player had at once (not how many survived); a negative value means workers couldn't be trained there.</summary>
        public static Tip ForDefeat(int peakWorkers, float unspentOre, float supplyBlockedSeconds)
        {
            if (peakWorkers >= 0 && peakWorkers < WorkerTarget) return Tip.MoreWorkers;
            if (unspentOre >= 500f) return Tip.SpendResources;
            if (supplyBlockedSeconds >= 30f) return Tip.SupplyBlocked;
            return Tip.UsePause;
        }
    }

    /// <summary>Watches the player's match for the moments a tip helps (ticked by GameManager once a second).</summary>
    public sealed class TipWatcher
    {
        sealed class PrefsStore : ITipStore
        {
            public bool Seen(string key) => PlayerPrefs.GetInt(key, 0) == 1;
            public void MarkSeen(string key) { PlayerPrefs.SetInt(key, 1); PlayerPrefs.Save(); }
        }

        public static TipBook Book = new TipBook(new PrefsStore());
        readonly World w;
        float timer, idleBarracks, age;
        /// <summary>The most workers the player had at once (for the defeat tip).</summary>
        public int peakWorkers;
        /// <summary>No tips in a match's first seconds, while the starting state settles.</summary>
        const float Grace = 20f;
        int lastLost;
        /// <summary>Seconds the player spent unable to train for lack of supply (for the defeat tip).</summary>
        public float supplyBlockedSeconds;

        public TipWatcher(World w) { this.w = w; lastLost = w.local != null ? w.local.unitsLost : 0; }

        public void Tick(float dt)
        {
            var me = w.local;
            if (me == null || !me.isHuman) return;
            bool blocked = me.supplyUsed >= me.SupplyLimit && me.SupplyLimit < Player.MaxSupply;
            if (blocked) supplyBlockedSeconds += dt;
            age += dt;
            timer -= dt;
            if (timer > 0f) return;
            timer = 1f;
            int workers = 0;
            foreach (var u in w.units) if (u != null && u.alive && u.owner == me && u.IsWorker) workers++;
            if (workers > peakWorkers) peakWorkers = workers;
            if (age < Grace) { lastLost = me.unitsLost; return; }
            var f = me.faction;
            string supplyName = f.Building(f.supply).name, barracksName = f.Building(f.barracks).name;
            if (blocked) Show(Tip.SupplyBlocked, supplyName, barracksName);
            if (me.armyCap > 0 && me.armyCount >= me.armyCap) Show(Tip.ArmyCapFull, supplyName, barracksName);
            // a finished barracks with an empty queue while the player has the ore for its first unit, for 15 s
            bool idle = false;
            foreach (var b in w.buildings)
                if (b.owner == me && b.complete && b.def.id == f.barracks && b.queue.Count == 0 && b.def.trains.Count > 0 && CouldTrain(me, f.Unit(b.def.trains[0]))) { idle = true; break; }
            idleBarracks = idle ? idleBarracks + 1f : 0f;
            if (idleBarracks >= 15f) Show(Tip.IdleBarracks, supplyName, barracksName);
            if (me.unitsLost > lastLost) Show(Tip.FirstFight, supplyName, barracksName);
            lastLost = me.unitsLost;
        }

        /// <summary>Has the ore and the room (supply and army cap) for this unit: an idle barracks is then a missed chance.</summary>
        static bool CouldTrain(Player me, UnitDef u) => me.ore >= u.ore && me.flux >= u.flux && me.HasSupplyFor(u.supply) && me.HasArmyRoomFor(u);

        static void Show(Tip t, string supply, string barracks)
        {
            var text = Book.Take(t, supply, barracks);
            if (text != null) HUD.Message(text);
        }
    }

    /// <summary>
    /// Playtest builds only (development builds): appends one JSON object a line to playtest.jsonl in the save folder.
    /// Nothing is sent anywhere; testers send the file. tools/playtest_report.py turns a folder of them into D1/D7
    /// return, campaign reach and where players quit.
    /// </summary>
    public static class PlaytestLog
    {
        public static bool Enabled = Debug.isDebugBuild;
        public static string PathOverride;
        static string FilePath => PathOverride ?? Path.Combine(SaveStore.Directory ?? Application.persistentDataPath, "playtest.jsonl");

        public static string Line(string evt, DateTime utc, params (string key, string value)[] fields)
        {
            var sb = new StringBuilder();
            sb.Append("{\"event\":\"").Append(Escape(evt)).Append("\",\"utc\":\"").Append(utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture)).Append('"');
            foreach (var (k, v) in fields) sb.Append(",\"").Append(Escape(k)).Append("\":\"").Append(Escape(v ?? "")).Append('"');
            return sb.Append('}').ToString();
        }

        static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static void Write(string evt, params (string key, string value)[] fields)
        {
            if (!Enabled) return;
            try { File.AppendAllText(FilePath, Line(evt, DateTime.UtcNow, fields) + "\n"); }
            catch (Exception e) { Debug.LogWarning("RTS: playtest log not written: " + e.Message); }
        }
    }
}
