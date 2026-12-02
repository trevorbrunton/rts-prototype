using System.Text;
using RTS.UI;
using UnityEngine;
using UnityEngine.UI;

namespace RTS
{
    /// <summary>
    /// The Gauntlet page: the run's map (six steps, two choices each), the boons held, and the boon pick after a won
    /// fight or at a rest. With three boons held, a new one replaces one the player picks.
    /// </summary>
    public partial class HUD
    {
        public static void ShowGauntlet() => MenuPage = MenuScreen.Gauntlet;

        GameObject gauntletScreen;
        Text gauntletStatus, gauntletNote, gauntletOfferTitle;
        readonly UIKit.Btn[] gauntletNodes = new UIKit.Btn[GauntletRun.Steps * 2];
        readonly UIKit.Btn[] gauntletOffer = new UIKit.Btn[3];
        readonly UIKit.Btn[] gauntletHeld = new UIKit.Btn[GauntletRun.MaxBoons];
        UIKit.Btn gauntletNew, gauntletSkip, gauntletAbandon;
        float gauntletRefresh;
        /// <summary>With three boons held: the offered boon picked, waiting for the one to give up (-1 when none).</summary>
        int gauntletPicked = -1;

        void BuildGauntlet()
        {
            gauntletScreen = Backdrop("Gauntlet", 1f, new Vector2(1300, 1060), true, out var p, out var footer);
            var title = UIKit.Label(p, "Title", "THE GAUNTLET", 52, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            title.rectTransform.TopRow(-24, 66);
            gauntletStatus = UIKit.Label(p, "Status", "", 24, UIKit.TextDim);
            gauntletStatus.rectTransform.TopRow(-96, 64);
            BestFit(gauntletStatus, 14);

            // the map: one column per step, two lanes
            float colW = (1240f - 5 * 10f) / GauntletRun.Steps;
            for (int col = 0; col < GauntletRun.Steps; col++)
                for (int lane = 0; lane < 2; lane++)
                {
                    int c = col, l = lane;
                    var b = UIKit.Button(p, "Node" + col + lane, "", () => GauntletGo(c, l), 22);
                    b.Rt.Place(new Vector2(0, 1), new Vector2(colW, 150), new Vector2(30 + col * (colW + 10), -176 - lane * 160));
                    b.label.rectTransform.Stretch(6, 6, 6, 64);
                    b.sub.fontSize = 17;
                    BestFit(b.label, 13); BestFit(b.sub, 11);
                    gauntletNodes[col * 2 + lane] = b;
                }

            gauntletOfferTitle = UIKit.Label(p, "OfferTitle", "", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            gauntletOfferTitle.rectTransform.TopRow(-512, 34);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                gauntletOffer[i] = BigChoice(p, "Offer" + i, "", new Vector2(30 + i * 420, -556), 400, 150, () => GauntletPick(k));
                gauntletOffer[i].Rt.Place(new Vector2(0, 1), new Vector2(400, 150), new Vector2(30 + i * 420, -556));
                BestFit(gauntletOffer[i].sub, 12);
            }
            var heldTitle = UIKit.Label(p, "HeldTitle", "BOONS HELD (THREE AT MOST)", 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold).Disp();
            heldTitle.rectTransform.TopRow(-728, 34);
            for (int i = 0; i < GauntletRun.MaxBoons; i++)
            {
                int k = i;
                gauntletHeld[i] = BigChoice(p, "Held" + i, "", new Vector2(30 + i * 420, -772), 400, 130, () => GauntletReplace(k));
                gauntletHeld[i].Rt.Place(new Vector2(0, 1), new Vector2(400, 130), new Vector2(30 + i * 420, -772));
                BestFit(gauntletHeld[i].sub, 12);
            }
            gauntletNote = UIKit.Label(p, "Note", "", 22, UIKit.TextDim);
            gauntletNote.rectTransform.TopRow(-920, 110);
            BestFit(gauntletNote, 13);

            var back = UIKit.Button(footer, "Back", "Back", () => { gauntletPicked = -1; ShowMainMenu(); }, 28);
            back.Rt.Place(new Vector2(0, 0.5f), new Vector2(240, UIKit.MinTouch), new Vector2(20, 0));
            gauntletSkip = UIKit.Button(footer, "Skip", "Skip the boon", () => { GameManager.I.TakeGauntletBoon(-1, -1, out _); gauntletPicked = -1; gauntletRefresh = 0f; }, 24);
            gauntletSkip.Rt.Place(new Vector2(0, 0.5f), new Vector2(260, UIKit.MinTouch), new Vector2(280, 0));
            gauntletAbandon = UIKit.Button(footer, "Abandon", "Give up the run", () => { GameManager.I.AbandonGauntlet(); gauntletPicked = -1; gauntletRefresh = 0f; }, 24);
            gauntletAbandon.Rt.Place(new Vector2(1, 0.5f), new Vector2(280, UIKit.MinTouch), new Vector2(-330, 0));
            gauntletNew = UIKit.Button(footer, "NewRun", "New run", () => { GameManager.I.NewGauntletRun(); gauntletPicked = -1; gauntletRefresh = 0f; }, 28);
            gauntletNew.Rt.Place(new Vector2(1, 0.5f), new Vector2(280, UIKit.MinTouch), new Vector2(-20, 0));
            gauntletNew.SetOn(true);
            gauntletScreen.SetActive(false);
        }

        void GauntletGo(int col, int lane)
        {
            var gm = GameManager.I;
            var run = gm.GauntletNow;
            if (run == null || col != run.step) return;
            if (!gm.StartGauntletNode(lane, out var why)) { Audio.UI(Sfx.Error); gauntletNote.text = why; }
            gauntletRefresh = 0f;
        }

        void GauntletPick(int k)
        {
            var gm = GameManager.I;
            var run = gm.GauntletNow;
            if (run == null || k >= run.offer.Count) return;
            if (run.boons.Count >= GauntletRun.MaxBoons) { gauntletPicked = k; gauntletRefresh = 0f; return; }   // now pick the one to give up
            if (gm.TakeGauntletBoon(k, -1, out var why)) Audio.UI(Sfx.Construct); else { Audio.UI(Sfx.Error); gauntletNote.text = why; }
            gauntletRefresh = 0f;
        }

        void GauntletReplace(int held)
        {
            var gm = GameManager.I;
            if (gauntletPicked < 0) return;
            if (gm.TakeGauntletBoon(gauntletPicked, held, out var why)) Audio.UI(Sfx.Construct); else { Audio.UI(Sfx.Error); gauntletNote.text = why; }
            gauntletPicked = -1;
            gauntletRefresh = 0f;
        }

        void RefreshGauntlet(GameManager gm)
        {
            gauntletRefresh -= Time.unscaledDeltaTime;
            if (gauntletRefresh > 0f) return;
            gauntletRefresh = 0.5f;
            var run = gm.GauntletNow;
            int best = GameManager.GauntletBest;
            string bestLine = best >= GauntletRun.Steps ? "Best: a run won." : best > 0 ? "Best: " + best + " of " + GauntletRun.Steps + " steps." : "";
            bool offering = run != null && run.offer.Count > 0;
            if (run == null)
                gauntletStatus.text = "Six short fights on a branching map, a boon after each win, twists on the way. One loss ends the run.  " + bestLine +
                                      "\nNew run: " + gm.PlayerFaction.name + " against " + gm.EnemyFaction.name + " (the menu's picks).";
            else
            {
                var sb = new StringBuilder();
                sb.Append(Factions.All[run.playerFaction].name).Append(" against ").Append(Factions.All[run.enemyFaction].name).Append(". ");
                if (run.won) sb.Append("<color=#ffd15e>Run won!</color> ");
                else if (run.over) sb.Append("<color=#ff8a80>Run over at step ").Append(run.step + 1).Append(".</color> ");
                else if (offering) sb.Append("Pick a boon, or skip it. ");
                else sb.Append("Step ").Append(run.step + 1).Append(" of ").Append(GauntletRun.Steps).Append(": pick a node. ");
                sb.Append(bestLine).Append("\nLeaving a fight before it ends counts as a loss. The run is saved between fights.");
                gauntletStatus.text = sb.ToString();
            }

            for (int col = 0; col < GauntletRun.Steps; col++)
                for (int lane = 0; lane < 2; lane++)
                {
                    var b = gauntletNodes[col * 2 + lane];
                    bool show = run != null && !(col == GauntletRun.Steps - 1 && lane == 1);   // the elite sits alone
                    b.Rt.gameObject.SetActive(show);
                    if (!show) continue;
                    var n = run.Node(col, lane);
                    bool cleared = col < run.path.Count && run.path[col] == lane;
                    bool next = !run.Finished && !offering && col == run.step;
                    b.SetText((col + 1) + ". " + Gauntlet.NodeName(n));
                    b.sub.text = (n.IsFight ? n.difficulty.ToString() : "Pick a boon") + (n.HasTwist ? "\n<color=#ffb36b>" + Mutators.Name(n.Twist) + "</color>" : "") +
                                 (cleared ? "\n<color=#8fe388>Cleared</color>" : "");
                    b.SetOn(cleared || next);
                    b.SetEnabled(next);
                }

            gauntletOfferTitle.text = offering ? (gauntletPicked >= 0 ? "GIVE UP ONE BOON BELOW FOR " + Gauntlet.Name(run.offer[gauntletPicked]).ToUpperInvariant() : "PICK A BOON") : "";
            for (int i = 0; i < 3; i++)
            {
                bool on = offering && i < run.offer.Count;
                gauntletOffer[i].Rt.gameObject.SetActive(on);
                if (!on) continue;
                gauntletOffer[i].SetText(Gauntlet.Name(run.offer[i]));
                gauntletOffer[i].sub.text = Gauntlet.Describe(run.offer[i]);
                gauntletOffer[i].SetOn(gauntletPicked == i);
            }
            for (int i = 0; i < GauntletRun.MaxBoons; i++)
            {
                bool has = run != null && i < run.boons.Count;
                gauntletHeld[i].Rt.gameObject.SetActive(has);
                if (!has) continue;
                gauntletHeld[i].SetText(Gauntlet.Name(run.boons[i]));
                gauntletHeld[i].sub.text = Gauntlet.Describe(run.boons[i]) + (gauntletPicked >= 0 ? "\n<color=#ffb36b>Tap to give this up</color>" : "");
                gauntletHeld[i].SetEnabled(gauntletPicked >= 0);
            }
            gauntletSkip.Rt.gameObject.SetActive(offering);
            gauntletAbandon.Rt.gameObject.SetActive(run != null && !run.Finished);
            gauntletNew.Rt.gameObject.SetActive(run == null || run.Finished);
            if (gm.gauntletNotice != null) gauntletNote.text = "<color=#ff8a80>" + gm.gauntletNotice + "</color>";
        }

        /// <summary>The objective panel during a Gauntlet fight.</summary>
        string GauntletObjectiveText(GameManager gm)
        {
            var n = gm.GauntletFightNode;
            var run = gm.GauntletNow;
            string head = "<color=#ffd15e><b>Gauntlet " + (run.step + 1) + "/" + GauntletRun.Steps + "</b></color>  " + Gauntlet.NodeName(n) + (n.HasTwist ? ", " + Mutators.Name(n.Twist) : "");
            if (gm.scenario == ScenarioId.Holdout && gm.waves != null)
                return head + "\nWave " + gm.waves.wave + " / " + gm.waves.totalWaves + ". Raiders left: " + gm.waves.Remaining;
            return head + "\nDestroy every enemy structure, or claim victory when it's offered.";
        }
    }
}
