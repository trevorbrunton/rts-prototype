using System.Collections.Generic;
using System.Text;
using RTS.UI;
using UnityEngine;
using UnityEngine.UI;

namespace RTS
{
    /// <summary>
    /// Campaign and save screens: the menu's Campaign and Continue buttons, mission select, briefing, debrief,
    /// the in-game mission hint and the pause screen's Save button. Same style as the rest of the HUD.
    /// Tall screens scroll their text while the buttons stay in a fixed footer, so phones never lose them.
    /// Text is rebuilt about four times a second (or when a screen opens), not every frame.
    /// </summary>
    public partial class HUD
    {
        public enum MenuScreen { Main, Campaign, Briefing, Ship, Drills, Gauntlet }

        /// <summary>Which menu page shows while the game is in the Menu state.</summary>
        public static MenuScreen MenuPage = MenuScreen.Main;
        static int briefingIndex;

        public static void ShowMainMenu() => MenuPage = MenuScreen.Main;
        public static void ShowCampaign() => MenuPage = MenuScreen.Campaign;
        public static void ShowBriefing(int index) { briefingIndex = Mathf.Clamp(index, 0, CampaignDefs.Missions.Count - 1); MenuPage = MenuScreen.Briefing; }
        /// <summary>The home ship between missions; its Continue goes on to <paramref name="next"/> (a mission index, or -1 for mission select).</summary>
        public static void ShowShip(int next) { shipNext = next; shipOpenedAt = Time.unscaledTime; MenuPage = MenuScreen.Ship; }

        const float FooterH = 120f;
        /// <summary>Space kept between a campaign panel and the edge of the safe area when the screen is narrower than the panel.</summary>
        const float PanelMargin = 12f;
        const float RefreshInterval = 0.25f;

        GameObject campaignScreen, briefingScreen, debriefScreen;
        UIKit.Btn continueBtn;
        string continueNote;
        bool continueAvailable;
        bool menuWasActive, campaignWasActive, briefingWasActive, debriefWasActive;
        float campaignRefreshTimer;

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
            BuildShip();
            BuildDrills();
            BuildGauntlet();
        }

        void RefreshCampaignScreens(GameManager gm)
        {
            bool inMenu = gm.state == GameState.Menu;
            bool mainMenu = inMenu && MenuPage == MenuScreen.Main;
            bool camp = inMenu && MenuPage == MenuScreen.Campaign;
            bool brief = inMenu && MenuPage == MenuScreen.Briefing;
            bool debrief = CampaignEnded(gm);
            bool shipPage = inMenu && MenuPage == MenuScreen.Ship;
            bool drillsPage = inMenu && MenuPage == MenuScreen.Drills;
            SetActive(drillsScreen, drillsPage);
            if (drillsPage) RefreshDrills();
            bool gauntletPage = inMenu && MenuPage == MenuScreen.Gauntlet;
            SetActive(gauntletScreen, gauntletPage);
            if (gauntletPage) RefreshGauntlet(gm);
            SetActive(shipScreen, shipPage);
            if (shipPage) RefreshShip(gm);
            SetActive(campaignScreen, camp);
            SetActive(briefingScreen, brief);
            SetActive(debriefScreen, debrief);

            // a screen that has just opened refreshes now; open ones refresh a few times a second
            bool opened = (mainMenu && !menuWasActive) || (camp && !campaignWasActive) || (brief && !briefingWasActive) || (debrief && !debriefWasActive);
            if (mainMenu && !menuWasActive) continueNote = null;   // re-read the save slot each time the menu opens
            menuWasActive = mainMenu; campaignWasActive = camp; briefingWasActive = brief; debriefWasActive = debrief;
            campaignRefreshTimer -= Time.unscaledDeltaTime;
            if (!opened && campaignRefreshTimer > 0f) return;
            campaignRefreshTimer = RefreshInterval;
            if (mainMenu) RefreshContinue();
            if (camp) RefreshCampaignSelect(gm);
            if (brief) RefreshBriefing(gm);
            if (debrief) RefreshDebrief(gm);
        }

        // ---------- Main menu row ----------

        static string MutatorLine(MutationDef m)
        {
            var parts = new List<string>();
            foreach (var x in m.mutators) parts.Add(Mutators.Name(x));
            return string.Join(" + ", parts);
        }

        UIKit.Btn weeklyBtn;
        MutationDef weeklyShown;

        /// <summary>Names this week's mutation (again when a week turns over while the menu is open or the app sleeps).</summary>
        void RefreshWeekly()
        {
            if (weeklyBtn == null) return;
            var week = WeeklyMutations.ForDate(System.DateTime.UtcNow);
            if (week == weeklyShown) return;
            weeklyShown = week;
            weeklyBtn.SetText("Weekly: " + week.name);
            weeklyBtn.sub.text = MutatorLine(week) + "  " + Mathf.RoundToInt(WeeklyMutations.ExpectedMinutes(week)) + " min";
        }

        void BuildMenuCampaignRow(Transform col, float y, float half)
        {
            var gm = GameManager.I;
            // three across: the campaign, this week's mutation and the save slot
            float third = (2 * half + 10 - 20) / 3f;
            var camp = UIKit.Button(col, "Campaign", "Campaign", ShowCampaign, 32);
            camp.Rt.Place(new Vector2(0, 1), new Vector2(third, 96), new Vector2(0, y));
            camp.sub.text = CampaignDefs.CampaignTitle + ": chapters 1 to 3";
            camp.sub.fontSize = 20;
            camp.label.rectTransform.Stretch(6, 6, 4, 26);
            continueBtn = UIKit.Button(col, "Continue", "Continue saved game", () =>
            {
                if (!gm.ContinueSavedGame(out var msg)) { continueNote = "<color=#ff8a80>" + msg + "</color>"; ApplyContinue(); }
            }, 28);
            continueBtn.Rt.Place(new Vector2(0, 1), new Vector2(third, 96), new Vector2(2 * (third + 10), y));
            weeklyBtn = UIKit.Button(col, "Weekly", "", gm.StartWeeklyMutation, 28);
            var weekly = weeklyBtn;
            weekly.Rt.Place(new Vector2(0, 1), new Vector2(third, 96), new Vector2(third + 10, y));
            RefreshWeekly();
            weekly.sub.fontSize = 18;
            weekly.label.rectTransform.Stretch(6, 6, 4, 26);
            BestFit(weekly.label, 16); BestFit(weekly.sub, 12);
            continueBtn.sub.fontSize = 18;
            continueBtn.label.rectTransform.Stretch(6, 6, 4, 26);
            BestFit(continueBtn.label, 16); BestFit(continueBtn.sub, 12); BestFit(camp.label, 16); BestFit(camp.sub, 12);
        }

        /// <summary>Reads the save slot only when the note was invalidated (menu opened, game saved).</summary>
        void RefreshContinue()
        {
            if (continueBtn == null || continueNote != null) return;
            continueAvailable = SaveStore.HasSave;
            if (!continueAvailable) continueNote = "No saved game yet. Save from the pause menu.";
            else if (SaveStore.TryReadSave(out var s, out var error)) continueNote = Describe(s);
            else continueNote = "<color=#ff8a80>Saved game can't be loaded: " + error + "</color>";
            ApplyContinue();
        }

        void ApplyContinue()
        {
            continueBtn.sub.text = continueNote;
            continueBtn.SetEnabled(continueAvailable);
        }

        static string Describe(SaveGame s)
        {
            int mi = CampaignDefs.IndexOf(s.missionId);
            string what = s.scenario == nameof(ScenarioId.Campaign) && mi >= 0
                ? "Chapter " + CampaignDefs.Missions[mi].chapter + ": " + CampaignDefs.Missions[mi].title
                : s.scenario == nameof(ScenarioId.Holdout) ? "Holdout" : "Skirmish";
            if (s.scenario == nameof(ScenarioId.Campaign) && mi >= 0 && !Entitlements.CanPlay(CampaignDefs.Missions[mi]))
                return what + ": <color=#9ad0ff>full game</color>. " + Entitlements.LockedReason(CampaignDefs.Missions[mi]);
            return what + ", " + Clock(s.elapsed) + " in" + (string.IsNullOrEmpty(s.savedAt) ? "" : ", saved " + s.savedAt);
        }

        // ---------- Shared layout ----------

        /// <summary>
        /// Full-screen page: a scrolling panel of the given size and, when asked, a fixed footer for buttons
        /// below it (outside the scroller, so it never scrolls away on a short phone screen).
        /// </summary>
        GameObject Backdrop(string name, float alpha, Vector2 size, bool withFooter, out RectTransform panel, out RectTransform footer)
        {
            var backdrop = UIKit.Image(canvas.transform, name, new Color(0.02f, 0.03f, 0.05f, alpha), true);
            backdrop.rectTransform.Stretch();
            var safe = UIKit.Rect("Safe", backdrop.transform).Stretch();
            safe.gameObject.AddComponent<SafeAreaFit>();
            var body = UIKit.Rect("Body", safe).Stretch(0, 0, 0, withFooter ? FooterH : 0f);
            panel = UIKit.Panel(UIKit.Scroller(body, size.y + 20f), "Panel");
            panel.Place(new Vector2(0.5f, 1f), size, new Vector2(0, -10));
            panel.gameObject.AddComponent<FitWidth>().Init(size.x, PanelMargin);
            footer = null;
            if (withFooter)
            {
                footer = UIKit.Panel(safe, "Footer");
                footer.Place(new Vector2(0.5f, 0f), new Vector2(size.x, FooterH - 16f), new Vector2(0, 8));
                footer.gameObject.AddComponent<FitWidth>().Init(size.x, PanelMargin);
            }
            backdrop.gameObject.SetActive(false);
            return backdrop.gameObject;
        }

        /// <summary>
        /// For automated checks: null when every element of the open campaign screen (mission select, briefing or
        /// debrief) lies across the screen within the safe area, otherwise the first one that sticks out.
        /// </summary>
        public string CampaignScreenOverflow()
        {
            var s = campaignScreen.activeSelf ? campaignScreen : briefingScreen.activeSelf ? briefingScreen : debriefScreen.activeSelf ? debriefScreen : null;
            if (s == null) return "no campaign screen is open";
            Canvas.ForceUpdateCanvases();
            var safe = SafeAreaFit.Current;
            var corners = new Vector3[4];
            foreach (var rt in s.GetComponentsInChildren<RectTransform>())
            {
                if (rt.gameObject == s) continue;   // the backdrop covers the whole screen on purpose
                rt.GetWorldCorners(corners);       // screen pixels on an overlay canvas
                if (corners[0].x < safe.xMin - 1f || corners[2].x > safe.xMax + 1f)
                    return s.name + "/" + rt.parent.name + "/" + rt.name + " spans x " + corners[0].x.ToString("0") + ".." + corners[2].x.ToString("0") +
                           ", safe area " + safe.xMin.ToString("0") + ".." + safe.xMax.ToString("0");
            }
            return null;
        }

        // ---------- Mission select ----------

        UIKit.Btn[] missionBtns;
        Text campaignNote;

        /// <summary>"You play the Compact" for a chapter's faction id.</summary>
        /// <summary>"You play the Compact": one mission's side.</summary>
        static string PlayedBy(string factionId)
        {
            var f = Factions.ById(factionId);
            return f != null ? "You play " + f.name.Replace("The ", "the ") : "";
        }

        /// <summary>"You play the Compact", or both sides for a chapter played from each (Crossed Wires).</summary>
        static string PlayedBy(ChapterDef c)
        {
            var sides = new System.Collections.Generic.List<string>();
            foreach (var m in CampaignDefs.Missions)
            {
                if (m.chapter != c.number || m.PlayerFaction == null) continue;
                string name = m.PlayerFaction.name.Replace("The ", "the ");
                if (!sides.Contains(name)) sides.Add(name);
            }
            if (sides.Count == 0) { var f = Factions.ById(c.faction); if (f != null) sides.Add(f.name.Replace("The ", "the ")); }
            return sides.Count > 0 ? "You play " + string.Join(" and ", sides) : "";
        }

        /// <summary>One header row per playable chapter, then its missions; story-only chapters are listed in one line at the end.</summary>
        void BuildCampaignSelect()
        {
            int n = CampaignDefs.Missions.Count;
            int chapters = CampaignDefs.Chapters.FindAll(c => c.Playable).Count;
            const float ChapterH = 64f, MissionH = 150f, MissionGap = 16f;
            float height = 156f + chapters * ChapterH + n * (MissionH + MissionGap) + 70f + 90f;
            campaignScreen = Backdrop("Campaign", 1f, new Vector2(1300, height), true, out var p, out var footer);
            var t = UIKit.Label(p, "Title", "CAMPAIGN", 56, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            t.rectTransform.TopRow(-26, 70);
            var sub = UIKit.Label(p, "Season", CampaignDefs.CampaignTitle + ". The Meridian is broken. Each chapter is told by one side, until the truce.", 26, UIKit.TextDim);
            sub.rectTransform.TopRow(-100, 40);
            BestFit(sub, 16);
            float y = -156f;
            missionBtns = new UIKit.Btn[n];
            var story = new StringBuilder();
            foreach (var c in CampaignDefs.Chapters)
            {
                if (!c.Playable)
                {
                    story.Append(story.Length == 0 ? "Story only for now: " : ", ").Append(c.number).Append(' ').Append(c.title);
                    continue;
                }
                var head = UIKit.Label(p, "Chapter " + c.number, "<b>Chapter " + c.number + ": " + c.title + "</b>   " + c.place + "   <color=#41e0d1>" + PlayedBy(c) + "</color>",
                    28, UIKit.Accent, TextAnchor.LowerLeft);
                head.rectTransform.TopRow(y, ChapterH - 8f);
                BestFit(head, 16);
                y -= ChapterH;
                int num = 0;
                for (int i = 0; i < n; i++)
                {
                    var m = CampaignDefs.Missions[i];
                    if (m.chapter != c.number || !CampaignDefs.IsReleased(i)) continue;   // a monthly drop's missions appear on its date
                    int k = i;
                    num++;
                    missionBtns[i] = BigChoice(p, num + ". " + m.title, "", new Vector2(30, y), 1240, MissionH, () =>
                    {
                        if (GameManager.I.Progress.IsUnlocked(k) && Entitlements.CanPlay(CampaignDefs.Missions[k])) ShowBriefing(k);
                    });
                    missionBtns[i].Rt.TopRow(y, MissionH);
                    BestFit(missionBtns[i].sub, 14);
                    y -= MissionH + MissionGap;
                }
            }
            var later = UIKit.Label(p, "Later", story.Append('.').ToString(), 22, UIKit.TextDim);
            later.rectTransform.TopRow(y - 6, 56);
            BestFit(later, 14);
            y -= 70f;
            campaignNote = UIKit.Label(p, "Note", "", 24, UIKit.Gold);
            campaignNote.rectTransform.TopRow(y - 6, 76);
            BestFit(campaignNote, 15);
            var back = UIKit.Button(footer, "Back", "Back", ShowMainMenu, 28);
            back.Rt.Place(new Vector2(0, 0.5f), new Vector2(300, UIKit.MinTouch), new Vector2(20, 0));
            // the entitlement gate's stand-in for a store: unlocks (or relocks) with no payment, and says so
            entitlementBtn = UIKit.Button(footer, "Entitlement", "", ToggleEntitlement, 22);
            entitlementBtn.bg.gameObject.SetActive(Entitlements.ShowTestUnlock);
            // the right half of the footer: clear of Back (300 wide at the left) on any footer 640 or more wide (every supported screen)
            var ert = entitlementBtn.Rt;
            ert.anchorMin = new Vector2(0.5f, 0.5f); ert.anchorMax = new Vector2(1f, 0.5f); ert.pivot = new Vector2(1f, 0.5f);
            ert.sizeDelta = new Vector2(-40f, UIKit.MinTouch); ert.anchoredPosition = new Vector2(-20f, 0f);
            BestFit(entitlementBtn.label, 14);
        }

        UIKit.Btn entitlementBtn;

        static void ToggleEntitlement()
        {
            if (Entitlements.Current == Entitlement.Full && Entitlements.Source is StubEntitlements stub) { stub.ResetToTrial(); HUD.Message("Back to the trial (test stub)."); }
            else if (Entitlements.Source.Unlock(out var msg)) HUD.Message(msg);
        }

        void RefreshCampaignSelect(GameManager gm)
        {
            bool full = Entitlements.Current == Entitlement.Full;
            entitlementBtn.SetText(full ? "Full game (test stub): back to trial" : "Trial: unlock full game (test stub, no payment)");
            entitlementBtn.SetOn(!full);
            var prog = gm.Progress;
            for (int i = 0; i < missionBtns.Length; i++)
            {
                var b = missionBtns[i];
                if (b == null) continue;
                var m = CampaignDefs.Missions[i];
                bool owned = Entitlements.CanPlay(m);
                bool open = prog.IsUnlocked(i) && owned;
                string status;
                if (!owned) status = "<color=#9ad0ff>Full game.</color> The trial is chapter " + Entitlements.TrialChapter + ", skirmish and holdout.";
                else if (prog.IsCompleted(i))
                    status = "<color=#8cf5a0>Completed</color>   Best time " + Clock(prog.BestTime(i)) + (prog.HasBonus(i) ? "   <color=#ffd15e>Bonus earned</color>" : "");
                else if (open) status = "<color=#ffd15e>Ready</color>";
                else status = "Locked. Win \"" + CampaignDefs.Missions[i - 1].title + "\" to open it.";
                b.sub.text = m.subtitle + "\n" + status;
                b.SetEnabled(open);
                b.SetOn(open && !prog.IsCompleted(i));
            }
            string note = CampaignDefs.ProgressNote(prog);
            if (SaveStore.ProgressNotice != null) note = "<color=#ff8a80>" + SaveStore.ProgressNotice + "</color>" + (note.Length > 0 ? "\n" + note : "");
            campaignNote.text = note;
        }

        // ---------- Briefing ----------

        Text briefTitle, briefSub, briefStory, briefObjectives;

        void BuildBriefing()
        {
            briefingScreen = Backdrop("Briefing", 1f, new Vector2(1400, 860), true, out var p, out var footer);
            briefTitle = UIKit.Label(p, "Title", "", 52, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            briefTitle.rectTransform.TopRow(-24, 66);
            briefSub = UIKit.Label(p, "Sub", "", 24, UIKit.Accent);
            briefSub.rectTransform.TopRow(-94, 36);
            BestFit(briefSub, 15);
            briefStory = UIKit.Label(p, "Story", "", 26, UIKit.Text);
            briefStory.rectTransform.TopRow(-140, 330);
            briefStory.lineSpacing = 1.1f;
            BestFit(briefStory, 16);
            var h = UIKit.Label(p, "ObjHeader", "OBJECTIVES", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h.rectTransform.TopRow(-484, 34);
            briefObjectives = UIKit.Label(p, "Objectives", "", 24, UIKit.TextDim);
            briefObjectives.rectTransform.TopRow(-526, 320);
            briefObjectives.lineSpacing = 1.1f;
            BestFit(briefObjectives, 15);
            var back = UIKit.Button(footer, "Back", "Back", ShowCampaign, 28);
            back.Rt.Place(new Vector2(0, 0.5f), new Vector2(300, UIKit.MinTouch), new Vector2(20, 0));
            var start = UIKit.Button(footer, "Start", "Start mission", () => { ShowMainMenu(); if (!GameManager.I.StartMission(briefingIndex)) ShowCampaign(); }, 34);   // refused (say, past the trial): back to the list, which says why
            start.Rt.Place(new Vector2(1, 0.5f), new Vector2(420, 90), new Vector2(-20, 0));
            start.SetOn(true);
        }

        void RefreshBriefing(GameManager gm)
        {
            var m = CampaignDefs.Missions[briefingIndex];
            briefTitle.text = m.title.ToUpperInvariant();
            var (pos, count) = CampaignDefs.PlaceInChapter(briefingIndex);
            var chapter = CampaignDefs.Chapter(m.chapter);
            briefSub.text = "Chapter " + m.chapter + ": " + chapter.title + ", mission " + pos + " of " + count + "   " + m.subtitle + "   " + PlayedBy(m.playerFaction);
            briefStory.text = m.story;
            var sb = new StringBuilder();
            foreach (var o in m.objectives)
                sb.Append(o.bonus ? "<color=#ffd15e>Bonus:</color> " : "- ").Append(o.text).Append('\n');
            float best = gm.Progress.BestTime(briefingIndex);
            if (best >= 0f) sb.Append("\nBest time ").Append(Clock(best));
            sb.Append("\n").Append(gm.touchMode ? "Hints on screen will use touch controls." : "Hints on screen will use mouse and keyboard. Turn on touch controls in the menu for touch hints.");
            briefObjectives.text = sb.ToString();
        }

        // ---------- Debrief ----------

        Text debriefTitle, debriefMission, debriefDetail, debriefStats, debriefNext;
        UIKit.Btn debriefContinue;

        void BuildDebrief()
        {
            var gm = GameManager.I;
            debriefScreen = Backdrop("Debrief", 0.78f, new Vector2(1200, 760), true, out var p, out var footer);
            debriefTitle = UIKit.Label(p, "Title", "", 64, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold).Disp();
            debriefTitle.rectTransform.TopRow(-30, 84);
            BestFit(debriefTitle, 30);
            debriefMission = UIKit.Label(p, "Mission", "", 28, UIKit.Accent, TextAnchor.UpperCenter);
            debriefMission.rectTransform.TopRow(-120, 40);
            BestFit(debriefMission, 16);
            debriefDetail = UIKit.Label(p, "Detail", "", 26, UIKit.Text, TextAnchor.UpperCenter);
            debriefDetail.rectTransform.TopRow(-172, 130, 60, 60);
            BestFit(debriefDetail, 16);
            debriefStats = UIKit.Label(p, "Stats", "", 24, UIKit.TextDim, TextAnchor.UpperCenter);
            debriefStats.rectTransform.TopRow(-316, 320, 60, 60);
            debriefNext = UIKit.Label(p, "Next Up", "", 24, UIKit.Gold, TextAnchor.UpperCenter);
            debriefNext.rectTransform.TopRow(-646, 104, 60, 60);
            debriefNext.lineSpacing = 1.1f;
            BestFit(debriefNext, 14);
            debriefStats.lineSpacing = 1.15f;
            BestFit(debriefStats, 15);
            debriefContinue = UIKit.Button(footer, "Continue", "Continue", DebriefContinue, 30);
            FooterThird(debriefContinue, 0);
            debriefContinue.SetOn(true);
            var retry = UIKit.Button(footer, "Retry", "Retry mission", gm.RetryMission, 30);
            FooterThird(retry, 1);
            var camp = UIKit.Button(footer, "Campaign", "Campaign", () => { gm.QuitToMenu(); ShowCampaign(); }, 30);
            FooterThird(camp, 2);
        }

        /// <summary>One of three equal buttons across a footer, so they share whatever width the footer has.</summary>
        static void FooterThird(UIKit.Btn b, int i)
        {
            var rt = b.Rt;
            rt.anchorMin = new Vector2(i / 3f, 0.5f); rt.anchorMax = new Vector2((i + 1) / 3f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(-20f, 90f);
            rt.anchoredPosition = Vector2.zero;
            BestFit(b.label, 18);
        }

        /// <summary>The debrief's Continue button (public so automated tests can press it).</summary>
        public static void DebriefContinue()
        {
            var gm = GameManager.I;
            if (gm.mission == null) return;
            int next = gm.mission.index + 1;
            if (!gm.won) { if (!gm.RetryFromCheckpoint()) gm.RetryMission(); return; }
            bool recorded = gm.Progress.IsCompleted(gm.mission.index);
            gm.QuitToMenu();
            // only brief the next mission if the win actually unlocked it on disk; otherwise back to mission select
            bool canBrief = next < CampaignDefs.ReleasedCount && gm.Progress.IsUnlocked(next) && Entitlements.CanPlay(CampaignDefs.Missions[next]);   // never a drop that isn't out, or a mission past the trial
            // a recorded win goes home to the ship first (the homecoming tally), then on
            if (recorded && gm.lastTally.HasValue) ShowShip(canBrief ? next : -1);
            else if (canBrief) ShowBriefing(next); else ShowCampaign();
        }

        void RefreshDebrief(GameManager gm)
        {
            var m = gm.mission;
            var w = World.I;
            debriefTitle.text = gm.won ? "MISSION COMPLETE" : "MISSION FAILED";
            debriefTitle.color = gm.won ? new Color(0.55f, 1f, 0.65f) : new Color(1f, 0.55f, 0.5f);
            debriefMission.text = "Chapter " + m.def.chapter + ": " + m.def.title;
            debriefDetail.text = gm.endDetail;   // the mission's detail plus any notice (progress not saved)
            var sb = new StringBuilder();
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
            var next = NextUp.AfterMission(gm.Progress, m.index, gm.won, System.DateTime.UtcNow);
            debriefNext.text = next.next + "\n<color=#9aa8b4>" + next.chapter + "   ·   " + next.weekly + "</color>";
            bool last = m.index + 1 >= CampaignDefs.ReleasedCount;
            debriefContinue.SetText(!gm.won ? (gm.HasCheckpoint ? "From checkpoint" : "Try again") : last ? "Finish" : CampaignDefs.IsLastInChapter(m.index) ? "Next chapter" : "Next mission");
        }

        // ---------- In-game: objective text and hint ----------

        RectTransform missionHint;
        Text missionHintText;
        string missionText = "", missionHintLine;
        float missionTextTimer;
        MissionDirector missionTextFor;
        bool missionTouch;

        void BuildMissionHint(Transform g)
        {
            float cw = 4 * CardW + 3 * CardGap;
            missionHint = UIKit.Panel(g, "Mission Hint");
            missionHint.Place(new Vector2(1, 0), new Vector2(cw + 20, 104), new Vector2(-12, 12 + 2 * CardH + CardGap + 20 + 8 + 100));
            missionHintText = UIKit.Label(missionHint, "Text", "", 21, UIKit.Text, TextAnchor.MiddleLeft);
            missionHintText.rectTransform.Stretch(16, 14, 6, 6);
            BestFit(missionHintText, 13);
            missionHint.gameObject.SetActive(false);
            missionTextFor = null;   // the HUD was rebuilt: refill the new labels
        }

        /// <summary>
        /// The objective panel text for a campaign mission, rebuilt about four times a second (or when the mission
        /// or control scheme changes). Also shows or hides the hint panel.
        /// </summary>
        string MissionObjectiveText(GameManager gm)
        {
            var m = gm.mission;
            missionTextTimer -= Time.unscaledDeltaTime;
            if (missionTextTimer <= 0f || missionTextFor != m || missionTouch != gm.touchMode)
            {
                missionTextTimer = RefreshInterval;
                missionTextFor = m; missionTouch = gm.touchMode;
                var cur = m.tracker.Current;
                var sb = new StringBuilder();
                sb.Append("<color=#e6eef5><b>").Append(m.def.title).Append("</b></color>  ").Append(m.tracker.PrimaryDoneCount).Append(" / ").Append(m.tracker.PrimaryCount).Append('\n');
                if (cur != null) sb.Append("<color=#e6eef5>").Append(cur.text).Append("</color>");
                else sb.Append("All objectives complete");
                string prog = cur != null ? m.Progress(cur) : "";
                if (prog.Length > 0) sb.Append("  <color=#ffd15e>").Append(prog).Append("</color>");
                foreach (var o in m.def.objectives)
                {
                    if (!o.bonus) continue;
                    var st = m.tracker.StateOf(o.id);
                    sb.Append("\n<color=#ffd15e>Bonus</color> ").Append(st == ObjectiveState.Active ? Clock(m.tracker.TimeLeft(o.id, World.I.elapsed)) + " left" : st == ObjectiveState.Done ? "earned" : "missed");
                }
                missionText = sb.ToString();
                string hint = cur == null ? null : gm.touchMode ? cur.hintTouch : cur.hintMouse;
                missionHintLine = string.IsNullOrEmpty(hint) ? null : "<color=#41e0d1><b>Hint</b></color>  " + hint;
                if (missionHintLine != null) missionHintText.text = missionHintLine;
            }
            SetActive(missionHint.gameObject, missionHintLine != null && !folded && gm.state == GameState.Playing);
            return missionText;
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

        /// <summary>Resets the save note when the pause screen opens again.</summary>
        void RefreshPauseSave(bool opened) { if (opened && pauseSaveNote != null) pauseSaveNote.text = SaveStore.HasSave ? "Saving replaces the previous save." : ""; }
    }
}
