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
        Text shipTitle, shipTally, shipHold;
        UIKit.Btn shipContinue;
        int tallyShown = -1;
        float shipShownFor = -1f;

        void BuildShip()
        {
            shipScreen = Backdrop("Ship", 1f, new Vector2(1300, 860), true, out var p, out var footer);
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
            shipHold.rectTransform.TopRow(-500, 330);
            shipHold.lineSpacing = 1.1f;
            BestFit(shipHold, 14);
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
            if (shipShownFor != shipOpenedAt) { shipShownFor = shipOpenedAt; tallyShown = -1; }   // opened again: start the tally over
            if (show == tallyShown) return;   // nothing changed: no rebuilding text every frame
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
            shipContinue.SetText(shipNext >= 0 ? "Next: " + CampaignDefs.Missions[shipNext].title : "Mission select");
        }
    }
}
