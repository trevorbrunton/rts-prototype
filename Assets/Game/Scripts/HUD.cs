using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// All on-screen UI, drawn with Unity's immediate-mode GUI so it needs no scene or prefab setup.
    /// Layout uses a virtual 720-pixel-high canvas scaled to the screen.
    /// </summary>
    public class HUD : MonoBehaviour
    {
        public static HUD I;

        float s = 1f, vw = 1280f, vh = 720f;
        GUIStyle panel, label, small, title, big, button, buttonOn, tile, centered;
        Texture2D panelTex, buttonTex, buttonOnTex, buttonOffTex;
        bool stylesReady;
        bool showHelp;

        // UI rects from the last repaint, in virtual coordinates, so world input can ignore taps on the UI
        List<Rect> uiRects = new List<Rect>();
        List<Rect> pendingRects = new List<Rect>();

        static readonly List<(string text, float time)> messages = new List<(string, float)>();

        Texture2D minimap;
        Color32[] minimapPixels;
        float minimapTimer;
        Rect minimapRect;

        void Awake() { I = this; }

        public static void Message(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (messages.Count > 0 && messages[messages.Count - 1].text == text) messages.RemoveAt(messages.Count - 1);
            messages.Add((text, Time.unscaledTime));
            if (messages.Count > 4) messages.RemoveAt(0);
        }

        public static void ClearMessages() => messages.Clear();

        public static bool IsPointerOverUI(Vector2 screenYUp)
        {
            if (I == null) return false;
            var gm = GameManager.I;
            if (gm != null && gm.state != GameState.Playing) return true;
            Vector2 p = new Vector2(screenYUp.x / I.s, (Screen.height - screenYUp.y) / I.s);
            foreach (var r in I.uiRects) if (r.Contains(p)) return true;
            return false;
        }

        Rect R(Rect r)
        {
            if (Event.current.type == EventType.Repaint) pendingRects.Add(r);
            return r;
        }

        // ---------- Styles ----------

        static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t;
        }

        void InitStyles()
        {
            if (stylesReady) return;
            stylesReady = true;
            panelTex = Tex(new Color(0.06f, 0.07f, 0.1f, 0.88f));
            buttonTex = Tex(new Color(0.16f, 0.19f, 0.26f, 0.95f));
            buttonOnTex = Tex(new Color(0.2f, 0.42f, 0.8f, 0.95f));
            buttonOffTex = Tex(new Color(0.12f, 0.12f, 0.14f, 0.9f));

            panel = new GUIStyle { normal = { background = panelTex }, padding = new RectOffset(10, 10, 8, 8) };
            label = new GUIStyle { fontSize = 15, normal = { textColor = new Color(0.92f, 0.94f, 0.98f) }, wordWrap = true, richText = true };
            small = new GUIStyle(label) { fontSize = 12, normal = { textColor = new Color(0.7f, 0.74f, 0.82f) } };
            title = new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Bold };
            big = new GUIStyle(label) { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            centered = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            button = new GUIStyle
            {
                fontSize = 14, alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = true,
                normal = { background = buttonTex, textColor = Color.white },
                hover = { background = Tex(new Color(0.22f, 0.27f, 0.36f, 0.95f)), textColor = Color.white },
                active = { background = buttonOnTex, textColor = Color.white },
                padding = new RectOffset(4, 4, 3, 3),
            };
            buttonOn = new GUIStyle(button) { normal = { background = buttonOnTex, textColor = Color.white } };
            tile = new GUIStyle(button) { fontSize = 11 };
        }

        // ---------- Main ----------

        void OnGUI()
        {
            InitStyles();
            s = Mathf.Min(Screen.height / 720f, Screen.width / 1100f);
            if (s <= 0f) s = 1f;
            vw = Screen.width / s; vh = Screen.height / s;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            if (Event.current.type == EventType.Repaint) pendingRects.Clear();

            var gm = GameManager.I;
            if (gm == null) return;
            if (gm.state == GameState.Menu) DrawMenu(gm);
            else
            {
                if (World.I != null) DrawGame(gm);
                if (gm.state == GameState.Paused) DrawPause(gm);
                if (gm.state == GameState.Ended) DrawEnd(gm);
            }

            if (Event.current.type == EventType.Repaint)
            {
                var t = uiRects; uiRects = pendingRects; pendingRects = t;
            }
        }

        // ---------- Menu ----------

        void DrawMenu(GameManager gm)
        {
            GUI.DrawTexture(new Rect(0, 0, vw, vh), Visuals.White, ScaleMode.StretchToFill, false, 0, new Color(0.04f, 0.05f, 0.08f, 1f), 0, 0);
            float w = Mathf.Min(820f, vw - 32f);
            float x = (vw - w) * 0.5f, y = 24f;
            GUI.Label(new Rect(x, y, w, 40), "Project RTS", new GUIStyle(title) { fontSize = 32 });
            GUI.Label(new Rect(x, y + 40, w, 22), "Phase 1 prototype. Working title; all names and art are placeholders.", small);
            y += 74;

            GUI.Label(new Rect(x, y, w, 22), "Scenario", title); y += 28;
            float half = (w - 10) * 0.5f;
            if (GUI.Button(new Rect(x, y, half, 78), "<b>Skirmish: Ridgeline</b>\n1v1 against the computer. Build a base, raise an army, destroy every enemy structure.", gm.scenario == ScenarioId.Skirmish ? buttonOn : button)) gm.scenario = ScenarioId.Skirmish;
            if (GUI.Button(new Rect(x + half + 10, y, half, 78), "<b>Holdout: Last Light</b>\nDefend a walled compound against 10 waves of raiders coming through three gates.", gm.scenario == ScenarioId.Holdout ? buttonOn : button)) gm.scenario = ScenarioId.Holdout;
            y += 92;

            GUI.Label(new Rect(x, y, w, 22), "Your faction", title); y += 28;
            for (int i = 0; i < 2; i++)
            {
                var f = Factions.All[i];
                if (GUI.Button(new Rect(x + i * (half + 10), y, half, 66), "<b>" + f.name + "</b>\n" + f.tagline + " " + f.traitText, gm.factionIndex == i ? buttonOn : button)) gm.factionIndex = i;
            }
            y += 80;

            GUI.Label(new Rect(x, y, w, 22), "Options", title); y += 28;
            float q = (w - 30) / 4f;
            if (GUI.Button(new Rect(x, y, q, 44), "Easy", gm.difficulty == Difficulty.Easy ? buttonOn : button)) gm.difficulty = Difficulty.Easy;
            if (GUI.Button(new Rect(x + q + 10, y, q, 44), "Normal", gm.difficulty == Difficulty.Normal ? buttonOn : button)) gm.difficulty = Difficulty.Normal;
            if (GUI.Button(new Rect(x + 2 * (q + 10), y, q, 44), "Touch controls: " + (gm.touchMode ? "on" : "off"), gm.touchMode ? buttonOn : button)) gm.touchMode = !gm.touchMode;
            if (GUI.Button(new Rect(x + 3 * (q + 10), y, q, 44), "Fog of war: " + (gm.fogEnabled ? "on" : "off"), gm.fogEnabled ? buttonOn : button)) gm.fogEnabled = !gm.fogEnabled;
            y += 58;

            if (GUI.Button(new Rect(x, y, half, 56), "<size=22><b>Start</b></size>", buttonOn)) gm.StartGame();
            if (GUI.Button(new Rect(x + half + 10, y, half, 56), showHelp ? "Hide controls" : "How to play", button)) showHelp = !showHelp;
            y += 66;
            if (showHelp) GUI.Label(new Rect(x, y, w, vh - y - 8), HelpText(gm.touchMode), small);
        }

        static string HelpText(bool touch)
        {
            string common = "<b>Goal:</b> workers gather ore (blue crystals) and flux (green vents). Spend them on structures and units. Every unit uses supply, so build supply structures as you grow.\n\n";
            string desk = "<b>Mouse and keyboard</b>\nLeft-click select, drag to box-select, double-click or Ctrl-click to select all of a type on screen, Shift to add.\nRight-click to move, attack, gather, build or set a rally point.\nA attack-move, S stop, H hold. Q W E R T: build or train (shown on buttons). C cancel.\nCtrl+1-5 set group, 1-5 select group (twice to jump). F1 idle worker, F2 whole army, Space last alert, Backspace home.\nArrow keys, screen edges or middle-drag to pan; mouse wheel to zoom. Esc pause.";
            string tch = "<b>Touch</b>\nTap a unit to select it; double-tap or long-press for all of that type on screen.\nWith units selected, tap the ground to move, an enemy to attack, a crystal to gather.\nLong-press the ground to attack-move. Drag to pan, pinch to zoom.\nBox button: the next drag selects an area. Set + a number saves a group; a number recalls it.\nWhen placing a structure, drag the outline and lift your finger to build.";
            return common + (touch ? tch + "\n\n" + desk : desk + "\n\n" + tch);
        }

        // ---------- In-game ----------

        void DrawGame(GameManager gm)
        {
            var w = World.I;
            var me = w.local;
            var input = InputController.I;

            DrawWorldOverlays(w);
            if (input.IsBoxing) DrawBox(input.BoxStart, input.BoxEnd);

            // top bar
            float tbw = Mathf.Min(560f, vw - 220f);
            var top = R(new Rect((vw - tbw) * 0.5f, 6, tbw, 36));
            GUI.Box(top, GUIContent.none, panel);
            bool blocked = me.supplyUsed >= me.SupplyLimit && me.SupplyLimit < Player.MaxSupply;
            string supply = (blocked ? "<color=#ff7a6b>" : "") + "Supply " + me.supplyUsed + " / " + me.SupplyLimit + (blocked ? "</color>" : "");
            int mins = Mathf.FloorToInt(w.elapsed / 60f), secs = Mathf.FloorToInt(w.elapsed % 60f);
            GUI.Label(new Rect(top.x + 12, top.y + 8, tbw - 24, 24),
                "<color=#7fd8ff>Ore " + Mathf.FloorToInt(me.ore) + "</color>     <color=#a8ff7f>Flux " + Mathf.FloorToInt(me.flux) + "</color>     " + supply + "     " + mins + ":" + secs.ToString("00"), label);

            if (GUI.Button(R(new Rect(vw - 100, 6, 92, 36)), "Menu", button)) gm.Pause();

            // objective / wave panel
            float ow = Mathf.Min(300f, (vw - tbw) * 0.5f - 18f);
            if (ow > 150f)
            {
                string obj = gm.scenario == ScenarioId.Holdout && gm.waves != null
                    ? "<b>Wave " + gm.waves.wave + " / " + gm.waves.totalWaves + "</b>\n" + (gm.waves.wave < gm.waves.totalWaves ? "Next wave in " + Mathf.CeilToInt(gm.waves.TimeToNext) + "s" : "Final wave") + ". Raiders left: " + gm.waves.Remaining
                    : "<b>Objective</b>\nDestroy every enemy structure.";
                var or = R(new Rect(8, 6, ow, 52));
                GUI.Box(or, GUIContent.none, panel);
                GUI.Label(new Rect(or.x + 10, or.y + 6, or.width - 20, or.height - 8), obj, small);
            }

            DrawMessages();
            DrawMinimap(w);
            DrawQuickButtons(gm, input);
            DrawCommandCard(input);
            DrawSelectionPanel(w, input);
        }

        void DrawMessages()
        {
            float y = 50f;
            for (int i = 0; i < messages.Count; i++)
            {
                float age = Time.unscaledTime - messages[i].time;
                if (age > 5f) continue;
                float a = Mathf.Clamp01(5f - age);
                var c = GUI.color; GUI.color = new Color(1, 1, 1, a);
                var r = new Rect((vw - 640) * 0.5f, y, 640, 24);
                GUI.Label(r, "<color=#ffe08a>" + messages[i].text + "</color>", centered);
                GUI.color = c;
                y += 24;
            }
        }

        void DrawWorldOverlays(World w)
        {
            var cam = CameraRig.I.cam;
            foreach (var u in w.units)
            {
                if (!u.alive || !u.visibleToLocal) continue;
                bool sel = w.selection.Contains(u);
                if (!sel && u.hp >= u.maxHp - 0.5f) continue;
                Bar(cam, u.Pos + Vector3.up * (u.def.scale.y * 2f + 0.35f), Mathf.Clamp(u.radius * 50f, 24f, 60f), u.hp / u.maxHp, u.owner == w.local ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.35f, 0.3f));
            }
            foreach (var b in w.buildings)
            {
                if (!b.alive || !b.visibleToLocal) continue;
                bool sel = w.selection.Contains(b);
                Vector3 top = b.Center + Vector3.up * (b.def.height + 0.6f);
                if (sel || b.hp < b.maxHp - 0.5f) Bar(cam, top, b.def.size * 16f, b.hp / b.maxHp, b.owner == w.local ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.35f, 0.3f));
                if (!b.complete) Bar(cam, top + Vector3.up * 0.5f, b.def.size * 16f, b.progress, new Color(0.4f, 0.7f, 1f));
                else if (b.Producing && b.owner == w.local) Bar(cam, top + Vector3.up * 0.5f, b.def.size * 16f, b.ProductionFraction, new Color(1f, 0.85f, 0.35f));
            }
        }

        void Bar(Camera cam, Vector3 world, float width, float frac, Color c)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0) return;
            float x = sp.x / s - width * 0.5f, y = (Screen.height - sp.y) / s;
            if (x < -width || x > vw || y < 0 || y > vh) return;
            GUI.DrawTexture(new Rect(x - 1, y - 1, width + 2, 6), Visuals.White, ScaleMode.StretchToFill, false, 0, new Color(0, 0, 0, 0.75f), 0, 0);
            GUI.DrawTexture(new Rect(x, y, width * Mathf.Clamp01(frac), 4), Visuals.White, ScaleMode.StretchToFill, false, 0, c, 0, 0);
        }

        void DrawBox(Vector2 a, Vector2 b)
        {
            float x0 = Mathf.Min(a.x, b.x) / s, x1 = Mathf.Max(a.x, b.x) / s;
            float y0 = (Screen.height - Mathf.Max(a.y, b.y)) / s, y1 = (Screen.height - Mathf.Min(a.y, b.y)) / s;
            var r = new Rect(x0, y0, x1 - x0, y1 - y0);
            GUI.DrawTexture(r, Visuals.White, ScaleMode.StretchToFill, false, 0, new Color(0.3f, 1f, 0.4f, 0.12f), 0, 0);
            Outline(r, new Color(0.3f, 1f, 0.4f, 0.9f), 1f);
        }

        static void Outline(Rect r, Color c, float t)
        {
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Visuals.White, ScaleMode.StretchToFill, false, 0, c, 0, 0);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Visuals.White, ScaleMode.StretchToFill, false, 0, c, 0, 0);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Visuals.White, ScaleMode.StretchToFill, false, 0, c, 0, 0);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Visuals.White, ScaleMode.StretchToFill, false, 0, c, 0, 0);
        }

        // ---------- Minimap ----------

        void DrawMinimap(World w)
        {
            float size = Mathf.Min(188f, vh * 0.28f);
            minimapRect = R(new Rect(8, vh - size - 8, size, size));
            GUI.Box(new Rect(minimapRect.x - 3, minimapRect.y - 3, size + 6, size + 6), GUIContent.none, panel);

            minimapTimer -= Time.unscaledDeltaTime;
            if (minimap == null || minimap.width != w.width || minimapTimer <= 0f) { RebuildMinimap(w); minimapTimer = 0.25f; }
            GUI.DrawTexture(minimapRect, minimap, ScaleMode.StretchToFill, false);

            // camera view frame
            var corners = CameraRig.I.ViewCorners();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var c in corners) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z); }
            Vector2 a = WorldToMinimap(w, new Vector3(minX, 0, maxZ)), b = WorldToMinimap(w, new Vector3(maxX, 0, minZ));
            var vr = Rect.MinMaxRect(Mathf.Max(a.x, minimapRect.x), Mathf.Max(a.y, minimapRect.y), Mathf.Min(b.x, minimapRect.xMax), Mathf.Min(b.y, minimapRect.yMax));
            if (vr.width > 0 && vr.height > 0) Outline(vr, Color.white, 1f);

            // interaction: left/tap moves the camera, right-click (desktop) sends selected units
            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && minimapRect.Contains(e.mousePosition))
            {
                Vector3 world = MinimapToWorld(w, e.mousePosition);
                if (e.button == 0) CameraRig.I.JumpTo(world);
                else if (e.button == 1 && e.type == EventType.MouseDown) InputController.I.MoveOrderToWorld(world, false);
                e.Use();
            }
        }

        Vector2 WorldToMinimap(World w, Vector3 p) =>
            new Vector2(minimapRect.x + p.x / w.width * minimapRect.width, minimapRect.y + (1f - p.z / w.height) * minimapRect.height);

        Vector3 MinimapToWorld(World w, Vector2 m) =>
            new Vector3((m.x - minimapRect.x) / minimapRect.width * w.width, 0, (1f - (m.y - minimapRect.y) / minimapRect.height) * w.height);

        void RebuildMinimap(World w)
        {
            int W = w.width, H = w.height;
            if (minimap == null || minimap.width != W || minimap.height != H)
            {
                minimap = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                minimapPixels = new Color32[W * H];
            }
            var ground = new Color32(48, 56, 50, 255);
            var rock = new Color32(110, 100, 90, 255);
            var ore = new Color32(90, 210, 255, 255);
            var flux = new Color32(150, 255, 90, 255);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    byte k = w.grid.Kind(x, y);
                    minimapPixels[y * W + x] = k == 1 ? rock : ground;
                }
            foreach (var r in w.resources) Plot(r.cell.x, r.cell.y, W, H, r.type == ResourceType.Ore ? ore : flux, 0);
            foreach (var b in w.buildings)
            {
                if (!b.visibleToLocal) continue;
                Color32 c = b.owner.color;
                for (int y = b.cell.y; y < b.cell.y + b.def.size; y++)
                    for (int x = b.cell.x; x < b.cell.x + b.def.size; x++)
                        Plot(x, y, W, H, c, 0);
            }
            // fog
            if (w.fog != null && w.fog.enabled)
            {
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        byte st = w.fog.StateAt(x, y);
                        if (st == 2) continue;
                        var p = minimapPixels[y * W + x];
                        float k = st == 1 ? 0.55f : 0.15f;
                        minimapPixels[y * W + x] = new Color32((byte)(p.r * k), (byte)(p.g * k), (byte)(p.b * k), 255);
                    }
            }
            foreach (var u in w.units)
            {
                if (!u.alive || !u.visibleToLocal) continue;
                Color32 c = u.owner == w.local ? new Color32(90, 255, 120, 255) : new Color32(255, 80, 70, 255);
                var cell = w.grid.WorldToCell(u.Pos);
                Plot(cell.x, cell.y, W, H, c, 1);
            }
            minimap.SetPixels32(minimapPixels);
            minimap.Apply(false);
        }

        void Plot(int x, int y, int W, int H, Color32 c, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px >= 0 && py >= 0 && px < W && py < H) minimapPixels[py * W + px] = c;
                }
        }

        // ---------- Buttons ----------

        void DrawQuickButtons(GameManager gm, InputController input)
        {
            float x = 8f, y = minimapRect.y - 50f, bw = 92f, bh = 42f;
            if (GUI.Button(R(new Rect(x, y, bw, bh)), "Army\n<size=10>F2</size>", button)) input.SelectArmy();
            int idle = input.IdleWorkerCount();
            if (GUI.Button(R(new Rect(x + bw + 4, y, bw, bh)), "Idle workers: " + idle + "\n<size=10>F1</size>", idle > 0 ? buttonOn : button)) input.SelectIdleWorker();

            y -= 46f;
            float gw = 34f;
            for (int i = 0; i < 5; i++)
            {
                int n = input.groups[i].Count;
                string txt = (i + 1) + (n > 0 ? "\n<size=9>" + n + "</size>" : "");
                if (GUI.Button(R(new Rect(x + i * (gw + 3), y, gw, bh)), txt, n > 0 ? button : tile)) input.GroupButton(i);
            }
            if (gm.touchMode)
            {
                if (GUI.Button(R(new Rect(x + 5 * (gw + 3), y, 188 - 5 * (gw + 3) + 4, bh)), "Set", input.setGroupArmed ? buttonOn : button)) input.setGroupArmed = !input.setGroupArmed;
                y -= 46f;
                if (GUI.Button(R(new Rect(x, y, 60, bh)), "Box", input.boxArmed ? buttonOn : button)) input.boxArmed = !input.boxArmed;
                if (GUI.Button(R(new Rect(x + 64, y, 60, bh)), "Clear", button)) input.ClearSelection();
                if (GUI.Button(R(new Rect(x + 128, y, 60, bh)), "Base", button)) { var hq = World.I.MainBase(World.I.local); if (hq != null) CameraRig.I.JumpTo(hq.Center); }
            }
        }

        void DrawCommandCard(InputController input)
        {
            var buttons = CommandCard.Build();
            const int cols = 4;
            float bw = 88f, bh = 64f, gap = 4f;
            float cw = cols * bw + (cols - 1) * gap;
            float x0 = vw - cw - 8f, y0 = vh - 2 * bh - gap - 8f;
            var card = R(new Rect(x0 - 6, y0 - 6, cw + 12, 2 * bh + gap + 12));
            GUI.Box(card, GUIContent.none, panel);

            string tooltip = null;
            for (int i = 0; i < 8; i++)
            {
                var r = new Rect(x0 + (i % cols) * (bw + gap), y0 + (i / cols) * (bh + gap), bw, bh);
                if (i >= buttons.Count) { GUI.Box(r, GUIContent.none, tile); continue; }
                var b = buttons[i];
                var style = b.active ? buttonOn : button;
                var prev = GUI.color;
                if (!b.enabled) GUI.color = new Color(1, 1, 1, 0.45f);
                string text = "<b>" + b.label + "</b>" + (string.IsNullOrEmpty(b.sub) ? "" : "\n<size=10>" + b.sub + "</size>");
                if (GUI.Button(r, text, style)) CommandCard.Press(b);
                GUI.color = prev;
                if (b.key != KeyCode.None && !GameManager.I.touchMode)
                    GUI.Label(new Rect(r.x + 4, r.y + 2, 20, 14), "<size=10><color=#ffd25e>" + b.KeyLabel + "</color></size>", small);
                if (r.Contains(Event.current.mousePosition)) tooltip = b.label + ": " + b.tooltip + (b.enabled ? "" : " (" + b.disabledReason + ")");
            }

            // placement / targeting helpers above the card
            float hy = card.y - 48f;
            if (input.mode == InputController.Mode.Placing && input.placingDef != null)
            {
                var hr = R(new Rect(card.x, hy, card.width, 42));
                GUI.Box(hr, GUIContent.none, panel);
                GUI.Label(new Rect(hr.x + 10, hr.y + 4, hr.width - 110, 36), "Placing " + input.placingDef.name + (GameManager.I.touchMode ? ". Drag the outline and lift to build." : ". Left-click to build, Shift for more."), small);
                if (GUI.Button(new Rect(hr.xMax - 94, hr.y + 5, 88, 32), "Cancel", button)) input.CancelMode();
                hy -= 46f;
            }
            else if (input.mode == InputController.Mode.AttackTarget)
            {
                var hr = R(new Rect(card.x, hy, card.width, 42));
                GUI.Box(hr, GUIContent.none, panel);
                GUI.Label(new Rect(hr.x + 10, hr.y + 4, hr.width - 110, 36), GameManager.I.touchMode ? "Tap the ground to attack-move." : "Left-click to attack-move.", small);
                if (GUI.Button(new Rect(hr.xMax - 94, hr.y + 5, 88, 32), "Cancel", button)) input.CancelMode();
                hy -= 46f;
            }
            if (tooltip != null && !GameManager.I.touchMode)
            {
                var tr = new Rect(card.x, hy, card.width, 42);
                GUI.Box(tr, GUIContent.none, panel);
                GUI.Label(new Rect(tr.x + 10, tr.y + 4, tr.width - 20, 36), tooltip, small);
            }
        }

        // ---------- Selection panel ----------

        void DrawSelectionPanel(World w, InputController input)
        {
            float left = minimapRect.xMax + 12f;
            float right = vw - (4 * 88f + 3 * 4f) - 26f;
            float width = right - left;
            if (width < 180f) return;
            var r = R(new Rect(left, vh - 144f, width, 136f));
            GUI.Box(r, GUIContent.none, panel);
            var inner = new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16);
            var sel = w.selection;

            if (sel.Count == 0)
            {
                GUI.Label(inner, GameManager.I.touchMode
                    ? "Tap a unit or structure to select it. Long-press a unit to select all of that type on screen."
                    : "Click a unit or structure to select it, or drag a box around units. Right-click to give orders.", small);
                return;
            }
            if (sel.Count == 1) { DrawSingle(sel[0], inner, w); return; }

            // several: one tile per entity
            float tw = 44f, th = 40f;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((inner.width + 4) / (tw + 4)));
            int maxTiles = perRow * 3;
            Entity clicked = null;
            for (int i = 0; i < sel.Count && i < maxTiles; i++)
            {
                var e = sel[i];
                var tr = new Rect(inner.x + (i % perRow) * (tw + 4), inner.y + (i / perRow) * (th + 4), tw, th);
                string abbr = e.DisplayName.Length > 5 ? e.DisplayName.Substring(0, 5) : e.DisplayName;
                if (GUI.Button(tr, abbr, tile)) clicked = e;
                float frac = e.hp / e.maxHp;
                GUI.DrawTexture(new Rect(tr.x + 3, tr.yMax - 6, (tw - 6) * frac, 3), Visuals.White, ScaleMode.StretchToFill, false, 0, Color.Lerp(new Color(1f, 0.3f, 0.3f), new Color(0.3f, 1f, 0.4f), frac), 0, 0);
            }
            if (sel.Count > maxTiles) GUI.Label(new Rect(inner.xMax - 60, inner.yMax - 18, 60, 18), "+" + (sel.Count - maxTiles) + " more", small);
            if (clicked != null) input.Select(clicked);
        }

        void DrawSingle(Entity e, Rect r, World w)
        {
            bool mine = e.owner == w.local;
            string who = mine ? "" : "  <color=#ff8a80>(enemy)</color>";
            GUI.Label(new Rect(r.x, r.y, r.width, 24), "<b>" + e.DisplayName + "</b>" + who, title);
            GUI.Label(new Rect(r.x, r.y + 28, r.width * 0.5f, 20), "Health " + Mathf.CeilToInt(e.hp) + " / " + Mathf.CeilToInt(e.maxHp) + "   Armor " + e.armor, label);

            if (e is Unit u)
            {
                string stats = "Damage " + u.def.damage + (u.def.hasBonus ? " (+" + u.def.bonusDamage + " vs " + u.def.bonusVs.ToString().ToLower() + ")" : "") + "   Range " + u.def.range + "   Speed " + u.def.speed;
                GUI.Label(new Rect(r.x, r.y + 50, r.width, 20), stats, small);
                if (mine)
                {
                    string state = OrderText(u);
                    if (u.carry > 0) state += "   Carrying " + u.carry + " " + u.carryType.ToString().ToLower();
                    GUI.Label(new Rect(r.x, r.y + 72, r.width, 20), state, small);
                }
                GUI.Label(new Rect(r.x, r.y + 94, r.width, 20), u.def.description, small);
            }
            else if (e is Building b)
            {
                if (!b.complete)
                {
                    GUI.Label(new Rect(r.x, r.y + 52, r.width, 20), "Under construction: " + Mathf.FloorToInt(b.progress * 100f) + "%" + (mine ? ". A worker must stay to finish it." : ""), small);
                    return;
                }
                GUI.Label(new Rect(r.x, r.y + 50, r.width, 20), b.def.description + (b.def.supplyProvided > 0 ? "  (+" + b.def.supplyProvided + " supply)" : ""), small);
                if (mine && b.queue.Count > 0)
                {
                    float qy = r.y + 74;
                    GUI.Label(new Rect(r.x, qy, 80, 20), "Training:", small);
                    for (int i = 0; i < b.queue.Count; i++)
                    {
                        var qr = new Rect(r.x + 70 + i * 74, qy, 70, 36);
                        string name = b.queue[i].name;
                        if (GUI.Button(qr, name + (i == 0 ? "\n<size=10>" + Mathf.FloorToInt(b.ProductionFraction * 100f) + "%</size>" : ""), tile))
                            b.CancelLast();
                    }
                    GUI.Label(new Rect(r.x, qy + 40, r.width, 18), "Tap or click the queue to cancel the last unit.", small);
                }
                else if (mine && b.def.trains.Count > 0)
                    GUI.Label(new Rect(r.x, r.y + 74, r.width, 40), b.hasRally ? "Rally point set. New units go there." : (GameManager.I.touchMode ? "Tap the ground to set a rally point." : "Right-click the ground to set a rally point."), small);
            }
        }

        static string OrderText(Unit u)
        {
            switch (u.order)
            {
                case OrderType.Move: return "Moving";
                case OrderType.AttackMove: return u.target != null ? "Fighting" : "Attack-moving";
                case OrderType.Attack: return "Attacking " + (u.target != null ? u.target.DisplayName : "");
                case OrderType.Gather: return "Gathering " + (u.gatherNode != null ? u.gatherNode.type.ToString().ToLower() : "");
                case OrderType.ReturnCargo: return "Returning cargo";
                case OrderType.Build: return "Building " + (u.buildTarget != null ? u.buildTarget.def.name : "");
                case OrderType.Hold: return "Holding position";
                default: return "Idle";
            }
        }

        // ---------- Overlays ----------

        void DrawPause(GameManager gm)
        {
            GUI.DrawTexture(new Rect(0, 0, vw, vh), Visuals.White, ScaleMode.StretchToFill, false, 0, new Color(0, 0, 0, 0.6f), 0, 0);
            float w = Mathf.Min(560f, vw - 32f), x = (vw - w) * 0.5f, y = 60f;
            GUI.Label(new Rect(x, y, w, 50), "Paused", big); y += 70;
            if (GUI.Button(new Rect(x, y, w, 50), "Resume", buttonOn)) gm.Resume(); y += 58;
            if (GUI.Button(new Rect(x, y, w, 50), "Restart scenario", button)) gm.StartGame(); y += 58;
            if (GUI.Button(new Rect(x, y, w, 50), "Touch controls: " + (gm.touchMode ? "on" : "off"), button)) { gm.touchMode = !gm.touchMode; InputController.I.CancelMode(); } y += 58;
            if (GUI.Button(new Rect(x, y, w, 50), "Quit to menu", button)) gm.QuitToMenu(); y += 64;
            GUI.Label(new Rect(x, y, w, vh - y - 8), HelpText(gm.touchMode), small);
        }

        void DrawEnd(GameManager gm)
        {
            GUI.DrawTexture(new Rect(0, 0, vw, vh), Visuals.White, ScaleMode.StretchToFill, false, 0, new Color(0, 0, 0, 0.65f), 0, 0);
            var w = World.I;
            var me = w != null ? w.local : null;
            float bw = Mathf.Min(560f, vw - 32f), x = (vw - bw) * 0.5f, y = 70f;
            GUI.Label(new Rect(x, y, bw, 56), "<color=" + (gm.won ? "#8affa0" : "#ff8a80") + ">" + gm.endTitle + "</color>", big); y += 64;
            GUI.Label(new Rect(x, y, bw, 24), gm.endDetail, centered); y += 40;
            if (me != null)
            {
                int mins = Mathf.FloorToInt(w.elapsed / 60f), secs = Mathf.FloorToInt(w.elapsed % 60f);
                string stats = "Time " + mins + ":" + secs.ToString("00") +
                               "\nUnits built " + me.unitsBuilt + "    Units lost " + me.unitsLost + "    Kills " + me.kills +
                               "\nOre gathered " + Mathf.FloorToInt(me.oreGathered) + "    Flux gathered " + Mathf.FloorToInt(me.fluxGathered);
                GUI.Label(new Rect(x, y, bw, 70), stats, centered); y += 90;
            }
            if (GUI.Button(new Rect(x, y, bw, 50), "Play again", buttonOn)) gm.StartGame(); y += 58;
            if (GUI.Button(new Rect(x, y, bw, 50), "Back to menu", button)) gm.QuitToMenu();
        }
    }
}
