using System.Text;
using RTS.UI;
using UnityEngine;
using UnityEngine.UI;

namespace RTS
{
    /// <summary>
    /// The home ship between missions (Stardew report): the homecoming tally, item by item, then the hold. Later steps
    /// add the bays, the relight manifests and the sector map here. Big tap targets, one screen, no walking avatar.
    /// </summary>
    public partial class HUD
    {
        static int shipNext = -1;
        static float shipOpenedAt;
        /// <summary>Seconds between tally lines as they come in.</summary>
        const float TallyStep = 0.35f;

        GameObject shipScreen;
        Text shipTitle, shipTally, shipHold, shipManifest, shipMap, shipNote;
        readonly UIKit.Btn[] bayBtns = new UIKit.Btn[ShipRules.Bays.Length];
        UIKit.Btn handInBtn, authorityBtn;

        /// <summary>A ship button's result: saved at once (nothing decays or waits), the reason shown if it didn't happen.</summary>
        void ShipAction(bool done, string why)
        {
            var gm = GameManager.I;
            if (done && gm.SaveShip()) { Audio.UI(Sfx.Construct); shipNote.text = ""; }
            else if (done) { Audio.UI(Sfx.Error); shipNote.text = SaveStore.ShipNotice; }   // done in memory, but not on disk: say so
            else { Audio.UI(Sfx.Error); shipNote.text = why; }
            shipDirty = true;
        }
        bool shipDirty;
        UIKit.Btn keepsakeBtn;
        readonly UIKit.Btn[] crewBtns = new UIKit.Btn[Crew.All.Length];
        Text shipScene;
        int keepsakePick;

        /// <summary>The keepsake the selector shows (cycling through the ones in the hold), or null.</summary>
        static string PickedKeepsake(ShipLog log, int pick)
        {
            var have = System.Array.FindAll(Crew.Keepsakes, k => log.Count(k) > 0);
            return have.Length == 0 ? null : have[((pick % have.Length) + have.Length) % have.Length];
        }

        void GiveKeepsake(string crewId)
        {
            var gm = GameManager.I;
            var log = gm.Ship;
            shipScene.text = "";
            var k = PickedKeepsake(log, keepsakePick);
            int before = Crew.LevelFor(Crew.Bond(log, crewId).points);
            if (k == null) { ShipAction(false, "No keepsakes in the hold. They come home from missions."); return; }
            bool ok = Crew.Give(log, crewId, k, LanternTides.Current, out var reaction);
            ShipAction(ok, reaction);
            if (!ok) return;
            var b = Crew.Bond(log, crewId);
            int after = Crew.LevelFor(b.points);
            // a new level plays its scene once
            shipScene.text = reaction + (after > before && after > b.sceneSeen ? "\n\n" + Crew.Scene(crewId, after) : "");
            if (after > b.sceneSeen) { b.sceneSeen = after; gm.SaveShip(); }
        }
        UIKit.Btn shipContinue;
        int tallyShown = -1;
        float shipShownFor = -1f;

        void BuildShip()
        {
            shipScreen = Backdrop("Ship", 1f, new Vector2(1300, 2150), true, out var p, out var footer);
            shipTitle = UIKit.Label(p, "Title", "THE LAMPLIGHTER", 52, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            shipTitle.rectTransform.TopRow(-24, 66);
            var h1 = UIKit.Label(p, "TallyHeader", "HOMECOMING", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h1.rectTransform.TopRow(-100, 34);
            shipTally = UIKit.Label(p, "Tally", "", 26, UIKit.Text);
            shipTally.rectTransform.TopRow(-140, 300);
            shipTally.lineSpacing = 1.15f;
            BestFit(shipTally, 15);
            var h2 = UIKit.Label(p, "HoldHeader", "IN THE HOLD", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h2.rectTransform.TopRow(-460, 34);
            shipHold = UIKit.Label(p, "Hold", "", 24, UIKit.TextDim);
            shipHold.rectTransform.TopRow(-500, 160);
            shipHold.lineSpacing = 1.1f;
            BestFit(shipHold, 14);
            // bays: repaired one at a time with salvage
            var h3 = UIKit.Label(p, "BaysHeader", "BAYS", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h3.rectTransform.TopRow(-680, 34);
            for (int i = 0; i < ShipRules.Bays.Length; i++)
            {
                var bay = ShipRules.Bays[i];
                bayBtns[i] = BigChoice(p, bay.name, bay.perk, new Vector2(30 + i * 630, -722), 610, 120, () => ShipAction(ShipRules.RepairBay(GameManager.I.Ship, bay.id, out var why), why));
                BestFit(bayBtns[i].sub, 14);
            }
            // the relight manifest for chapter 1's gate
            var h4 = UIKit.Label(p, "ManifestHeader", "RELIGHT MANIFEST: " + ShipRules.Gate7.gate.ToUpperInvariant(), 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h4.rectTransform.TopRow(-862, 34);
            shipManifest = UIKit.Label(p, "Manifest", "", 24, UIKit.Text);
            shipManifest.rectTransform.TopRow(-902, 120);
            BestFit(shipManifest, 14);
            handInBtn = UIKit.Button(p, "HandIn", "Hand in", () => ShipAction(ShipRules.HandIn(GameManager.I.Ship, ShipRules.Gate7, out var why), why), 26);
            handInBtn.Rt.Place(new Vector2(0, 1), new Vector2(400, UIKit.MinTouch), new Vector2(30, -1030));
            authorityBtn = UIKit.Button(p, "Authority", "Authority contract: " + ShipRules.AuthorityPrice + " salvage, +1 Seam Damage",
                () => ShipAction(ShipRules.BuyWithAuthority(GameManager.I.Ship, ShipRules.Gate7, out var why), why), 22);
            authorityBtn.Rt.Place(new Vector2(0, 1), new Vector2(780, UIKit.MinTouch), new Vector2(450, -1030));
            BestFit(authorityBtn.label, 14);
            // the ring map: chapter 1's sectors (Civ report H, a one-chapter prototype)
            var h5 = UIKit.Label(p, "MapHeader", "THE RING: CHAPTER 1 SECTORS", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h5.rectTransform.TopRow(-1130, 34);
            shipMap = UIKit.Label(p, "Map", "", 24, UIKit.Text);
            shipMap.rectTransform.TopRow(-1170, 260);
            shipMap.lineSpacing = 1.15f;
            BestFit(shipMap, 14);
            // crew bonds: keepsakes as gifts
            var h6 = UIKit.Label(p, "CrewHeader", "CREW", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            h6.rectTransform.TopRow(-1530, 34);
            keepsakeBtn = UIKit.Button(p, "Keepsake", "", () => { keepsakePick++; shipDirty = true; }, 24);
            keepsakeBtn.Rt.Place(new Vector2(0, 1), new Vector2(560, UIKit.MinTouch), new Vector2(30, -1572));
            BestFit(keepsakeBtn.label, 14);
            for (int i = 0; i < Crew.All.Length; i++)
            {
                var c = Crew.All[i];
                crewBtns[i] = BigChoice(p, "Give to " + c.name, "", new Vector2(30 + i * 420, -1670), 400, 150, () => GiveKeepsake(c.id));
                BestFit(crewBtns[i].sub, 13);
            }
            shipScene = UIKit.Label(p, "Scene", "", 24, UIKit.Text);
            shipScene.rectTransform.TopRow(-1830, 150);
            shipScene.lineSpacing = 1.1f;
            BestFit(shipScene, 14);
            shipNote = UIKit.Label(p, "Note", "", 24, UIKit.Gold);
            shipNote.rectTransform.TopRow(-1970, 60);
            shipContinue = UIKit.Button(footer, "Continue", "Continue", ShipContinue, 32);
            shipContinue.Rt.Place(new Vector2(1, 0.5f), new Vector2(460, 90), new Vector2(-20, 0));
            shipContinue.SetOn(true);
            BestFit(shipContinue.label, 16);
            var camp = UIKit.Button(footer, "Campaign", "Campaign", ShowCampaign, 28);
            camp.Rt.Place(new Vector2(0, 0.5f), new Vector2(300, UIKit.MinTouch), new Vector2(20, 0));
            shipScreen.SetActive(false);
        }

        /// <summary>The ship's Continue: on to the next mission's briefing, or mission select (public for automated checks).</summary>
        public static void ShipContinue()
        {
            if (shipNext >= 0) ShowBriefing(shipNext); else ShowCampaign();
        }

        void RefreshShip(GameManager gm)
        {
            // the tally comes in a line at a time, with a tick for each
            var t = gm.lastTally;
            int lines = t.HasValue ? 1 + t.Value.items.Count + 1 : 0;
            int show = Mathf.Min(lines, Mathf.FloorToInt((Time.unscaledTime - shipOpenedAt) / TallyStep) + 1);
            if (shipShownFor != shipOpenedAt) { shipShownFor = shipOpenedAt; tallyShown = -1; shipNote.text = ""; shipScene.text = ""; }   // opened again: start the tally over
            if (show == tallyShown && !shipDirty) return;   // nothing changed: no rebuilding text every frame
            shipDirty = false;
            {
                if (show > tallyShown && tallyShown >= 0) Audio.UI(Sfx.Click);
                tallyShown = show;
                var sb = new StringBuilder();
                if (t.HasValue)
                {
                    var v = t.Value;
                    int i = 0;
                    if (i++ < show) sb.Append("<color=#ffd15e>+").Append(v.salvage).Append(" salvage</color>\n");
                    foreach (var (id, n) in v.items) if (i++ < show) sb.Append("+").Append(n).Append("  ").Append(ShipItems.Name(id)).Append("  <color=#9aa8b4>").Append(ShipItems.About(id)).Append("</color>\n");
                    if (i++ < show) sb.Append('\n').Append(v.line);
                }
                else sb.Append("Nothing new came home.");
                shipTally.text = sb.ToString();
            }
            var log = gm.Ship;
            var hold = new StringBuilder();
            hold.Append("Salvage ").Append(log.salvage).Append("    Missions flown ").Append(log.missionsPlayed);
            if (log.seamDamage > 0) hold.Append("    <color=#ff8a80>Seam Damage ").Append(log.seamDamage).Append("</color>");
            if (SaveStore.ShipNotice != null) hold.Append("\n<color=#ff8a80>").Append(SaveStore.ShipNotice).Append("</color>");
            foreach (var s in log.items) hold.Append('\n').Append(ShipItems.Name(s.id)).Append("  x").Append(s.count);
            if (log.items.Count == 0) hold.Append("\nThe hold is empty.");
            shipHold.text = hold.ToString();
            // bays, manifest and map
            for (int i = 0; i < ShipRules.Bays.Length; i++)
            {
                var bay = ShipRules.Bays[i];
                bool done = log.bays.Contains(bay.id);
                bayBtns[i].SetText(bay.name + (done ? "  (repaired)" : "  (" + bay.cost + " salvage)"));
                bayBtns[i].SetOn(done);
                bayBtns[i].SetEnabled(!done);
            }
            var m = ShipRules.Gate7;
            var ms = new StringBuilder();
            if (ShipRules.Relit(log, m)) ms.Append("<color=#8cf5a0>Relit").Append(log.bought.Contains(m.id) ? " by Authority contract" : "").Append(".</color> ").Append(m.service);
            else
            {
                foreach (var (id, n) in m.needs) ms.Append(ShipItems.Name(id)).Append(' ').Append(Mathf.Min(log.Count(id), n)).Append('/').Append(n).Append("   ");
                ms.Append("\n<color=#9aa8b4>Relit, ").Append(m.service).Append("</color>");
            }
            shipManifest.text = ms.ToString();
            handInBtn.SetEnabled(ShipRules.CanHandIn(log, m));
            authorityBtn.SetEnabled(!ShipRules.Relit(log, m) && log.salvage >= ShipRules.AuthorityPrice);
            var map = new StringBuilder();
            var sectors = ShipRules.SectorsFor(1);
            foreach (var sct in sectors)
            {
                bool claimed = ShipRules.Claimed(gm.Progress, sct), open = gm.Progress.IsUnlocked(sct.mission);
                map.Append(claimed ? "<color=#8cf5a0>Claimed</color>  " : open ? "<color=#ffd15e>Open</color>  " : "<color=#9aa8b4>Held by the enemy</color>  ")
                   .Append("<b>").Append(sct.name).Append("</b>  (").Append(CampaignDefs.Missions[sct.mission].title).Append(")  ").Append(sct.bonus).Append('\n');
            }
            map.Append(ShipRules.Relit(log, m) ? "<color=#8cf5a0>" + m.gate + " is lit.</color>" : "<color=#9aa8b4>" + m.gate + " is dark.</color>");
            if (log.seamDamage > 0) map.Append("   <color=#ff8a80>Seam Damage ").Append(log.seamDamage).Append("</color>");
            var tide = LanternTides.Current;
            map.Append("\n<color=#9fd3ff>").Append(LanternTides.Line(tide)).Append("</color>  <color=#9aa8b4>").Append(LanternTides.Blurb(tide)).Append("</color>");
            if (ShipRules.LoopComplete(gm.Progress, 1))
                map.Append("\n<color=#ffd15e>The chapter 1 ring is held. Every sector's bonus is yours to keep, and nothing here wears off: a good place to stop.</color>");
            shipMap.text = map.ToString();
            var pk = PickedKeepsake(log, keepsakePick);
            keepsakeBtn.SetText(pk != null ? "Keepsake: " + ShipItems.Name(pk) + " x" + log.Count(pk) + "  (tap to change)" : "No keepsakes in the hold");
            for (int i = 0; i < Crew.All.Length; i++)
            {
                var c = Crew.All[i];
                var b = Crew.Bond(log, c.id);
                int lvl = Crew.LevelFor(b.points);
                crewBtns[i].sub.text = c.role + "   Bond " + lvl + "/" + Crew.MaxLevel + "   Gifts left " + Crew.GiftsLeft(log, c.id) +
                    "\n" + (lvl >= 2 ? "<color=#8cf5a0>" + c.perk + "</color>" : "<color=#9aa8b4>Bond 2: " + c.perk + "</color>") +
                    (lvl >= 3 ? "\n<color=#ffd15e>Loyalty mission earned (it comes with a later chapter).</color>" : "");
                bool canGive = pk != null && Crew.GiftsLeft(log, c.id) > 0;
                crewBtns[i].SetEnabled(canGive);
                crewBtns[i].button.interactable = canGive;
            }
            int si = sectors.FindIndex(x => x.mission == shipNext);
            shipContinue.SetText(shipNext < 0 ? "Mission select" : si >= 0 ? "Attack: " + sectors[si].name : "Next: " + CampaignDefs.Missions[shipNext].title);
        }
    }
}
