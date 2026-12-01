using RTS.UI;
using UnityEngine;
using UnityEngine.UI;

namespace RTS
{
    /// <summary>
    /// Campaign and save screens: the menu's Campaign and Continue buttons, mission select, briefing, debrief,
    /// the in-game mission hint and the pause screen's Save button. Same style as the rest of the HUD,
    /// tall screens wrapped in scrollers for phones.
    /// </summary>
    public partial class HUD
    {
        public enum MenuScreen { Main, Campaign, Briefing }

        /// <summary>Which menu page shows while the game is in the Menu state.</summary>
        public static MenuScreen MenuPage = MenuScreen.Main;
        static int briefingIndex;

        public static void ShowMainMenu() => MenuPage = MenuScreen.Main;
        public static void ShowCampaign() => MenuPage = MenuScreen.Campaign;
        public static void ShowBriefing(int index) { briefingIndex = Mathf.Clamp(index, 0, CampaignDefs.Missions.Count - 1); MenuPage = MenuScreen.Briefing; }

        GameObject campaignScreen, briefingScreen, debriefScreen;
        UIKit.Btn continueBtn;
        string continueNote;
        bool menuWasActive;

        static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return s / 60 + ":" + (s % 60).ToString("00");
        }

        static bool CampaignEnded(GameManager gm) => gm.state == GameState.Ended && gm.scenario == ScenarioId.Campaign && gm.mission != null;

        void BuildCampaignScreens()
        {
            BuildCampaignSelect();
            BuildBriefing();
            BuildDebrief();
        }

        void RefreshCampaignScreens(GameManager gm)
        {
            bool inMenu = gm.state == GameState.Menu;
            SetActive(campaignScreen, inMenu && MenuPage == MenuScreen.Campaign);
            SetActive(briefingScreen, inMenu && MenuPage == MenuScreen.Briefing);
            SetActive(debriefScreen, CampaignEnded(gm));
            bool mainMenu = inMenu && MenuPage == MenuScreen.Main;
            if (mainMenu && !menuWasActive) continueNote = null;   // re-read the save slot each time the menu opens
            menuWasActive = mainMenu;
            if (mainMenu) RefreshContinue();
            if (campaignScreen.activeSelf) RefreshCampaignSelect(gm);
            if (briefingScreen.activeSelf) RefreshBriefing(gm);
            if (debriefScreen.activeSelf) RefreshDebrief(gm);
        }

        // ---------- Main menu row ----------

        void BuildMenuCampaignRow(Transform col, float y, float half)
        {
            var gm = GameManager.I;
            var camp = UIKit.Button(col, "Campaign", "Campaign", ShowCampaign, 32);
            camp.Rt.Place(new Vector2(0, 1), new Vector2(half, 96), new Vector2(0, y));
            camp.sub.text = CampaignDefs.ChapterTitle;
            camp.sub.fontSize = 20;
            camp.label.rectTransform.Stretch(6, 6, 4, 26);
            continueBtn = UIKit.Button(col, "Continue", "Continue saved game", () =>
            {
                if (!gm.ContinueSavedGame(out var msg)) continueNote = "<color=#ff8a80>" + msg + "</color>";
            }, 28);
            continueBtn.Rt.Place(new Vector2(0, 1), new Vector2(half, 96), new Vector2(half + 10, y));
            continueBtn.sub.fontSize = 18;
            continueBtn.label.rectTransform.Stretch(6, 6, 4, 26);
        }

        void RefreshContinue()
        {
            if (continueBtn == null) return;
            if (continueNote == null)
            {
                if (!SaveStore.HasSave) continueNote = "No saved game yet. Save from the pause menu.";
                else if (SaveStore.TryReadSave(out var s, out var error)) continueNote = Describe(s);
                else continueNote = "<color=#ff8a80>Saved game can't be loaded: " + error + "</color>";
            }
            continueBtn.sub.text = continueNote;
            continueBtn.SetEnabled(SaveStore.HasSave);
        }

        static string Describe(SaveGame s)
        {
            string what = s.scenario == nameof(ScenarioId.Campaign) && s.missionIndex >= 0 && s.missionIndex < CampaignDefs.Missions.Count
                ? "Mission " + (s.missionIndex + 1) + ": " + CampaignDefs.Missions[s.missionIndex].title
                : s.scenario == nameof(ScenarioId.Holdout) ? "Holdout" : "Skirmish";
            return what + ", " + Clock(s.elapsed) + " in" + (string.IsNullOrEmpty(s.savedAt) ? "" : ", saved " + s.savedAt);
        }

        // ---------- Mission select ----------

        readonly UIKit.Btn[] missionBtns = new UIKit.Btn[3];
        Text campaignNote;

        GameObject Backdrop(string name, float alpha, float contentHeight, Vector2 size, out RectTransform panel)
        {
            var backdrop = UIKit.Image(canvas.transform, name, new Color(0.02f, 0.03f, 0.05f, alpha), true);
            backdrop.rectTransform.Stretch();
            var safe = UIKit.Rect("Safe", backdrop.transform).Stretch();
            safe.gameObject.AddComponent<SafeAreaFit>();
            panel = UIKit.Panel(UIKit.Scroller(safe, contentHeight), "Panel");
            panel.Place(new Vector2(0.5f, 1f), size, new Vector2(0, -10));
            backdrop.gameObject.SetActive(false);
            return backdrop.gameObject;
        }

        void BuildCampaignSelect()
        {
            campaignScreen = Backdrop("Campaign", 1f, 940f, new Vector2(1300, 920), out var p);
            var t = UIKit.Label(p, "Title", "CAMPAIGN", 56, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(1000, 70), new Vector2(30, -26));
            var sub = UIKit.Label(p, "Chapter", CampaignDefs.ChapterTitle + ". Ashfall, Gate 7. You command the Directorate.", 26, UIKit.TextDim);
            sub.rectTransform.Place(new Vector2(0, 1), new Vector2(1240, 40), new Vector2(30, -100));
            float y = -156f;
            for (int i = 0; i < missionBtns.Length && i < CampaignDefs.Missions.Count; i++)
            {
                int k = i;
                var m = CampaignDefs.Missions[i];
                missionBtns[i] = BigChoice(p, (i + 1) + ". " + m.title, "", new Vector2(30, y), 1240, 150, () =>
                {
                    if (GameManager.I.Progress.IsUnlocked(k)) ShowBriefing(k);
                });
                y -= 166f;
            }
            campaignNote = UIKit.Label(p, "Note", "", 24, UIKit.Gold);
            campaignNote.rectTransform.Place(new Vector2(0, 1), new Vector2(1240, 70), new Vector2(30, y - 6));
            var back = UIKit.Button(p, "Back", "Back", ShowMainMenu, 28);
            back.Rt.Place(new Vector2(0, 0), new Vector2(300, UIKit.MinTouch), new Vector2(30, 28));
        }

        void RefreshCampaignSelect(GameManager gm)
        {
            var prog = gm.Progress;
            for (int i = 0; i < missionBtns.Length; i++)
            {
                var b = missionBtns[i];
                if (b == null) continue;
                var m = CampaignDefs.Missions[i];
                bool open = prog.IsUnlocked(i);
                string status;
                if (prog.IsCompleted(i))
                    status = "<color=#8cf5a0>Completed</color>   Best time " + Clock(prog.BestTime(i)) + (prog.HasBonus(i) ? "   <color=#ffd15e>Bonus earned</color>" : "");
                else if (open) status = "<color=#ffd15e>Ready</color>";
                else status = "Locked. Win \"" + CampaignDefs.Missions[i - 1].title + "\" to open it.";
                b.sub.text = m.subtitle + "\n" + status;
                b.SetEnabled(open);
                b.SetOn(open && !prog.IsCompleted(i));
            }
            campaignNote.text = prog.CampaignComplete ? "Chapter complete. Gate 7 is lit. Replay any mission to beat your best time." : "";
        }

        // ---------- Briefing ----------

        Text briefTitle, briefSub, briefStory, briefObjectives;

        void BuildBriefing()
        {
            briefingScreen = Backdrop("Briefing", 1f, 1000f, new Vector2(1400, 980), out var p);
            briefTitle = UIKit.Label(p, "Title", "", 52, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            briefTitle.rectTransform.Place(new Vector2(0, 1), new Vector2(1340, 66), new Vector2(30, -24));
            briefSub = UIKit.Label(p, "Sub", "", 24, UIKit.Accent);
            briefSub.rectTransform.Place(new Vector2(0, 1), new Vector2(1340, 36), new Vector2(30, -94));
            briefStory = UIKit.Label(p, "Story", "", 26, UIKit.Text);
            briefStory.rectTransform.Place(new Vector2(0, 1), new Vector2(1340, 330), new Vector2(30, -140));
            briefStory.lineSpacing = 1.1f;
            BestFit(briefStory, 16);
            var h = UIKit.Label(p, "ObjHeader", "OBJECTIVES", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h.rectTransform.Place(new Vector2(0, 1), new Vector2(1340, 34), new Vector2(30, -484));
            briefObjectives = UIKit.Label(p, "Objectives", "", 24, UIKit.TextDim);
            briefObjectives.rectTransform.Place(new Vector2(0, 1), new Vector2(1340, 320), new Vector2(30, -526));
            briefObjectives.lineSpacing = 1.1f;
            BestFit(briefObjectives, 15);
            var start = UIKit.Button(p, "Start", "Start mission", () => { ShowMainMenu(); GameManager.I.StartMission(briefingIndex); }, 34);
            start.Rt.Place(new Vector2(1, 0), new Vector2(420, 96), new Vector2(-30, 28));
            start.SetOn(true);
            var back = UIKit.Button(p, "Back", "Back", ShowCampaign, 28);
            back.Rt.Place(new Vector2(0, 0), new Vector2(300, UIKit.MinTouch), new Vector2(30, 34));
        }

        void RefreshBriefing(GameManager gm)
        {
            var m = CampaignDefs.Missions[briefingIndex];
            briefTitle.text = m.title.ToUpperInvariant();
            briefSub.text = "Mission " + (briefingIndex + 1) + " of " + CampaignDefs.Missions.Count + "   " + m.subtitle;
            briefStory.text = m.story;
            var sb = new System.Text.StringBuilder();
            foreach (var o in m.objectives)
                sb.Append(o.bonus ? "<color=#ffd15e>Bonus:</color> " : "- ").Append(o.text).Append('\n');
            float best = gm.Progress.BestTime(briefingIndex);
            if (best >= 0f) sb.Append("\nBest time ").Append(Clock(best));
            sb.Append("\n").Append(gm.touchMode ? "Hints on screen will use touch controls." : "Hints on screen will use mouse and keyboard. Turn on touch controls in the menu for touch hints.");
            briefObjectives.text = sb.ToString();
        }

        // ---------- Debrief ----------

        Text debriefTitle, debriefMission, debriefDetail, debriefStats;
        UIKit.Btn debriefContinue;

        void BuildDebrief()
        {
            var gm = GameManager.I;
            debriefScreen = Backdrop("Debrief", 0.78f, 900f, new Vector2(1200, 880), out var p);
            debriefTitle = UIKit.Label(p, "Title", "", 64, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold).Disp();
            debriefTitle.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1140, 84), new Vector2(0, -30));
            debriefMission = UIKit.Label(p, "Mission", "", 28, UIKit.Accent, TextAnchor.UpperCenter);
            debriefMission.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1140, 40), new Vector2(0, -120));
            debriefDetail = UIKit.Label(p, "Detail", "", 26, UIKit.Text, TextAnchor.UpperCenter);
            debriefDetail.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1080, 130), new Vector2(0, -172));
            BestFit(debriefDetail, 16);
            debriefStats = UIKit.Label(p, "Stats", "", 24, UIKit.TextDim, TextAnchor.UpperCenter);
            debriefStats.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1080, 420), new Vector2(0, -316));
            debriefStats.lineSpacing = 1.15f;
            BestFit(debriefStats, 15);
            debriefContinue = UIKit.Button(p, "Continue", "Continue", DebriefContinue, 30);
            debriefContinue.Rt.Place(new Vector2(0.5f, 0), new Vector2(360, 90), new Vector2(-370, 30));
            debriefContinue.SetOn(true);
            var retry = UIKit.Button(p, "Retry", "Retry mission", gm.StartGame, 30);
            retry.Rt.Place(new Vector2(0.5f, 0), new Vector2(360, 90), new Vector2(0, 30));
            var camp = UIKit.Button(p, "Campaign", "Campaign", () => { gm.QuitToMenu(); ShowCampaign(); }, 30);
            camp.Rt.Place(new Vector2(0.5f, 0), new Vector2(360, 90), new Vector2(370, 30));
        }

        static void DebriefContinue()
        {
            var gm = GameManager.I;
            if (gm.mission == null) return;
            int next = gm.mission.index + 1;
            if (!gm.won) { gm.StartGame(); return; }
            gm.QuitToMenu();
            if (next < CampaignDefs.Missions.Count) ShowBriefing(next); else ShowCampaign();
        }

        void RefreshDebrief(GameManager gm)
        {
            var m = gm.mission;
            var w = World.I;
            debriefTitle.text = gm.won ? "MISSION COMPLETE" : "MISSION FAILED";
            debriefTitle.color = gm.won ? new Color(0.55f, 1f, 0.65f) : new Color(1f, 0.55f, 0.5f);
            debriefMission.text = "Mission " + (m.index + 1) + ": " + m.def.title;
            debriefDetail.text = m.Detail;
            var sb = new System.Text.StringBuilder();
            if (w != null)
            {
                var me = w.local;
                sb.Append("Time ").Append(Clock(w.elapsed));
                if (gm.won) sb.Append(m.newBest ? "   <color=#ffd15e>New best time</color>" : "   Best " + Clock(gm.Progress.BestTime(m.index)));
                sb.Append("\nUnits built ").Append(me.unitsBuilt).Append("     Units lost ").Append(me.unitsLost).Append("     Kills ").Append(me.kills);
                sb.Append("\nOre gathered ").Append(Mathf.FloorToInt(me.oreGathered)).Append("     Flux gathered ").Append(Mathf.FloorToInt(me.fluxGathered)).Append("\n\n");
            }
            foreach (var o in m.def.objectives)
            {
                var st = m.tracker.StateOf(o.id);
                string mark = st == ObjectiveState.Done ? "<color=#8cf5a0>Done</color>" : st == ObjectiveState.Failed ? "<color=#ff8a80>Missed</color>" : "<color=#6f7d88>Not reached</color>";
                sb.Append(o.bonus ? "Bonus: " : "").Append(o.text).Append("   ").Append(mark).Append('\n');
            }
            debriefStats.text = sb.ToString();
            bool last = m.index + 1 >= CampaignDefs.Missions.Count;
            debriefContinue.SetText(!gm.won ? "Try again" : last ? "Finish chapter" : "Next mission");
        }

        // ---------- In-game: objective text and hint ----------

        RectTransform missionHint;
        Text missionHintText;

        void BuildMissionHint(Transform g)
        {
            float cw = 4 * CardW + 3 * CardGap;
            missionHint = UIKit.Panel(g, "Mission Hint");
            missionHint.Place(new Vector2(1, 0), new Vector2(cw + 20, 104), new Vector2(-12, 12 + 2 * CardH + CardGap + 20 + 8 + 100));
            missionHintText = UIKit.Label(missionHint, "Text", "", 21, UIKit.Text, TextAnchor.MiddleLeft);
            missionHintText.rectTransform.Stretch(16, 14, 6, 6);
            BestFit(missionHintText, 13);
            missionHint.gameObject.SetActive(false);
        }

        /// <summary>The objective panel text for a campaign mission; also shows or hides the hint panel.</summary>
        string MissionObjectiveText(GameManager gm)
        {
            var m = gm.mission;
            var w = World.I;
            var cur = m.tracker.Current;
            string head = "<color=#e6eef5><b>" + m.def.title + "</b></color>  " + m.tracker.PrimaryDoneCount + " / " + m.tracker.PrimaryCount;
            string body = cur != null ? "<color=#e6eef5>" + cur.text + "</color>" : "All objectives complete";
            string prog = cur != null ? m.Progress(cur) : "";
            if (prog.Length > 0) body += "  <color=#ffd15e>" + prog + "</color>";
            foreach (var o in m.def.objectives)
            {
                if (!o.bonus) continue;
                var st = m.tracker.StateOf(o.id);
                body += "\n<color=#ffd15e>Bonus</color> " + (st == ObjectiveState.Active ? Clock(m.tracker.TimeLeft(o.id, w.elapsed)) + " left" : st == ObjectiveState.Done ? "earned" : "missed");
            }
            string hint = cur == null ? null : gm.touchMode ? cur.hintTouch : cur.hintMouse;
            bool show = !string.IsNullOrEmpty(hint) && !folded && gm.state == GameState.Playing;
            SetActive(missionHint.gameObject, show);
            if (show) missionHintText.text = "<color=#41e0d1><b>Hint</b></color>  " + hint;
            return head + "\n" + body;
        }

        // ---------- Pause: save ----------

        Text pauseSaveNote;

        void BuildPauseSave(RectTransform p)
        {
            var gm = GameManager.I;
            var save = UIKit.Button(p, "Save", "Save game", () =>
            {
                gm.SaveCurrentGame(out var msg);
                pauseSaveNote.text = msg;
                continueNote = null;
            }, 30);
            save.Rt.Place(new Vector2(1, 0), new Vector2(320, 90), new Vector2(-40, 36));
            pauseSaveNote = UIKit.Label(p, "SaveNote", "", 22, UIKit.Gold, TextAnchor.MiddleRight);
            pauseSaveNote.rectTransform.Place(new Vector2(1, 0), new Vector2(440, 90), new Vector2(-380, 36));
        }

        /// <summary>Clears the save note when the pause screen opens again.</summary>
        void RefreshPauseSave(bool opened) { if (opened && pauseSaveNote != null) pauseSaveNote.text = SaveStore.HasSave ? "Saving replaces the previous save." : ""; }
    }
}
