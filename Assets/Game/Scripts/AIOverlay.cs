#if DEBUG
using System.Text;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// H1 dev overlay: what each computer player is weighing and what it decided lately (its BrainLog).
    /// F7 toggles it in the editor and development builds. Showing it switches the AIs' brain logs on (recording reads
    /// state only, so the match plays the same); hiding it keeps the history.
    /// </summary>
    public class AIOverlay : MonoBehaviour
    {
        public static bool Visible;
        const int Recent = 8;
        GUIStyle style;
        readonly StringBuilder sb = new StringBuilder(2048);
        string text = "";
        float refresh;

        void Update()
        {
            if (!(Debug.isDebugBuild || Application.isEditor)) return;
            if (Input.GetKeyDown(KeyCode.F7)) Visible = !Visible;
            var gm = GameManager.I;
            if (!Visible || gm == null || gm.state != GameState.Playing && gm.state != GameState.Paused) return;
            if (gm.ai != null) gm.ai.brain.Enabled = true;
            if (gm.localAI != null) gm.localAI.brain.Enabled = true;
            refresh -= Time.unscaledDeltaTime;
            if (refresh > 0f) return;
            refresh = 0.5f;
            sb.Clear();
            Describe(gm.ai, "Enemy");
            Describe(gm.localAI, "Your side (AI)");
            text = sb.ToString();
        }

        void Describe(AIController ai, string who)
        {
            if (ai == null) return;
            var p = ai.profile;
            sb.Append("<b>").Append(who).Append(": ").Append(ai.Owner.faction.name).Append(' ').Append(p.difficulty)
              .Append(ai.stats.rival != "classic" ? " (" + ai.stats.rival + ")" : "").Append("</b>  plan ").Append(ai.stats.plan).Append('\n');
            foreach (var kv in ai.brain.BoardLines) sb.Append("  ").Append(kv.Key).Append(": ").Append(kv.Value).Append('\n');
            for (int i = 0; i < Recent; i++)
            {
                var d = ai.brain.Recent(i);
                if (d == null) break;
                sb.Append("  · ").Append(d).Append('\n');
            }
            sb.Append('\n');
        }

        void OnGUI()
        {
            if (!Visible || text.Length == 0) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, richText = true, wordWrap = true, fontSize = Mathf.Max(12, Screen.height / 70) };
                style.normal.textColor = Color.white;
            }
            float width = Mathf.Min(Screen.width * 0.45f, 760f);
            float height = style.CalcHeight(new GUIContent(text), width);
            GUI.Box(new Rect(12f, Screen.height * 0.12f, width, Mathf.Min(height, Screen.height * 0.8f)), text, style);
        }
    }
}
#endif
