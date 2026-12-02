using RTS.UI;
using UnityEngine;

namespace RTS
{
    /// <summary>The medal drills page: each drill with its goal, its medal times and your best medal.</summary>
    public partial class HUD
    {
        public static void ShowDrills() => MenuPage = MenuScreen.Drills;

        GameObject drillsScreen;
        UIKit.Btn[] drillBtns;
        float drillsRefresh;

        void BuildDrills()
        {
            drillsScreen = Backdrop("Drills", 1f, new Vector2(1300, 760), true, out var p, out var footer);
            var title = UIKit.Label(p, "Title", "MEDAL DRILLS", 52, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            title.rectTransform.TopRow(-24, 66);
            drillBtns = new UIKit.Btn[Drills.All.Length];
            for (int i = 0; i < Drills.All.Length; i++)
            {
                var d = Drills.All[i];
                drillBtns[i] = BigChoice(p, d.name, "", new Vector2(30, -110 - i * 200), 1240, 180, () => { ShowMainMenu(); GameManager.I.StartDrill(d); });
                drillBtns[i].Rt.TopRow(-110 - i * 200, 180);
                BestFit(drillBtns[i].sub, 14);
            }
            var back = UIKit.Button(footer, "Back", "Back", ShowMainMenu, 28);
            back.Rt.Place(new Vector2(0, 0.5f), new Vector2(300, UIKit.MinTouch), new Vector2(20, 0));
            drillsScreen.SetActive(false);
        }

        /// <summary>The objective panel during a drill: the goal, progress and the clock against the next medal.</summary>
        string DrillObjectiveText(GameManager gm, World w)
        {
            var d = gm.drill;
            float t = gm.DrillTime;
            string next = t <= d.gold ? "gold by " + Clock2(d.gold) : t <= d.silver ? "silver by " + Clock2(d.silver) : t <= d.bronze ? "bronze by " + Clock2(d.bronze) : "out of time";
            string progress = "";
            if (d.kind != DrillGoal.ClearCamp)
            {
                int n = 0;
                foreach (var u in w.units) if (u != null && u.alive && u.owner == w.local && (d.kind == DrillGoal.Workers ? u.IsWorker : !u.IsWorker && !u.def.isCommander)) n++;
                progress = n + "/" + d.target + "   ";
            }
            return "<color=#ffd15e><b>" + d.name + "</b></color>   " + progress + Clock2(t) + ", " + next + "\n" + d.goal;
        }

        static string Clock2(float s) => Mathf.FloorToInt(s / 60f) + ":" + Mathf.FloorToInt(s % 60f).ToString("00");

        void RefreshDrills()
        {
            drillsRefresh -= Time.unscaledDeltaTime;
            if (drillsRefresh > 0f) return;
            drillsRefresh = 0.5f;
            for (int i = 0; i < Drills.All.Length; i++)
            {
                var d = Drills.All[i];
                var best = Drills.Best(Drills.Store, d, Factions.All[Mathf.Clamp(GameManager.I.factionIndex, 0, Factions.All.Length - 1)].id);
                drillBtns[i].sub.text = d.goal + "\nGold " + Clock2(d.gold) + "   Silver " + Clock2(d.silver) + "   Bronze " + Clock2(d.bronze) +
                                        "   <color=#ffd15e>Your best (" + Factions.All[Mathf.Clamp(GameManager.I.factionIndex, 0, Factions.All.Length - 1)].name + "): " + Drills.Name(best) + "</color>";
            }
        }
    }
}
