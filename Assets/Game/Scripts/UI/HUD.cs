using System.Collections.Generic;
using RTS.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RTS
{
    /// <summary>
    /// All on-screen UI, built in code with uGUI so it needs no scene or prefab setup.
    /// One Canvas (reference 1920x1080, scaled with the screen) holds the menu, the in-game HUD,
    /// the pause and end screens; a second canvas underneath holds health bars and the selection box.
    /// Everything except full-screen backdrops sits inside the screen's safe area.
    /// </summary>
    public partial class HUD : MonoBehaviour
    {
        public static HUD I;

        static readonly List<(string text, float time)> messages = new List<(string, float)>();

        Canvas canvas, worldCanvas;
        CanvasScaler scaler, worldScaler;
        GraphicRaycaster raycaster;
        readonly List<RaycastResult> hits = new List<RaycastResult>();
        PointerEventData ped;
        RectTransform root, worldRoot;

        GameObject menu, game, pause, end, help;

        void Awake()
        {
            I = this;
            EnsureEventSystem();
            BuildCanvases();
            BuildMenu();
            BuildGame();
            BuildPause();
            BuildDoctrine();
            BuildEnd();
            BuildHelp();
            BuildCampaignScreens();
        }

        public static void Message(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (messages.Count > 0 && messages[messages.Count - 1].text == text) messages.RemoveAt(messages.Count - 1);
            messages.Add((text, Time.unscaledTime));
            if (messages.Count > 4) messages.RemoveAt(0);
        }

        /// <summary>Rounds a stat for display, halves away from zero (12.5 shows as 13; Mathf.RoundToInt would give 12).</summary>
        public static int RoundStat(float x) => x >= 0f ? Mathf.FloorToInt(x + 0.5f) : -Mathf.FloorToInt(-x + 0.5f);

        public static void ClearMessages() => messages.Clear();

        /// <summary>True when a screen position (pixels, origin bottom-left) is over any interactive UI, or a menu is open.</summary>
        public static bool IsPointerOverUI(Vector2 screen)
        {
            if (I == null) return false;
            var gm = GameManager.I;
            if (gm != null && gm.state != GameState.Playing) return true;
            var es = EventSystem.current;
            if (es == null) return false;
            // a finger currently on the screen at this spot: ask the EventSystem about that finger
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if ((t.position - screen).sqrMagnitude < 4f && es.IsPointerOverGameObject(t.fingerId)) return true;
            }
            if (I.ped == null) I.ped = new PointerEventData(es);
            I.ped.position = screen;
            I.hits.Clear();
            I.raycaster.Raycast(I.ped, I.hits);
            return I.hits.Count > 0;
        }

        // ---------- Setup ----------

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            DontDestroyOnLoad(go);
            var es = go.AddComponent<EventSystem>();
            es.sendNavigationEvents = false;   // Space and Enter are game hotkeys, not "submit"
            go.AddComponent<StandaloneInputModule>();
        }

        void BuildCanvases()
        {
            worldCanvas = MakeCanvas("World UI", 0, out worldScaler);
            worldRoot = (RectTransform)worldCanvas.transform;
            canvas = MakeCanvas("HUD", 10, out scaler);
            raycaster = canvas.gameObject.AddComponent<GraphicRaycaster>();
            root = UIKit.Rect("Safe Area", canvas.transform).Stretch();
            root.gameObject.AddComponent<SafeAreaFit>();
        }

        Canvas MakeCanvas(string name, int order, out CanvasScaler cs)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            c.pixelPerfect = false;
            cs = go.AddComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920, 1080);
            cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            return c;
        }

        CanvasScaler[] scalers;

        /// <summary>Pretend screen DPI for previewing phone scaling on a desktop window (0 = use the real one).</summary>
        public static float DebugDpi;

        /// <summary>
        /// Desktop: scale with the screen from a 1920x1080 reference.
        /// Touch on a phone (or with a preview DPI): size by physical size so the smallest button (84 units) is about
        /// 7 mm, Apple's 44 pt, but never so large that the HUD stops fitting (at least 640 units tall).
        /// Touch on a desktop without a DPI: a 1280x720 reference.
        /// </summary>
        void UpdateScaling()
        {
            bool touch = GameManager.I != null && GameManager.I.touchMode;
            float dpi = DebugDpi > 0f ? DebugDpi : Screen.dpi;
            bool physical = touch && dpi > 0f && (Application.isMobilePlatform || DebugDpi > 0f);
            scalers ??= new[] { scaler, worldScaler };
            foreach (var cs in scalers)
            {
                if (physical)
                {
                    float sf = Mathf.Min(0.27f * dpi / UIKit.MinTouch, Screen.height / 640f);
                    if (cs.uiScaleMode != CanvasScaler.ScaleMode.ConstantPixelSize) cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                    cs.scaleFactor = sf;
                    continue;
                }
                if (cs.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                var reference = touch ? new Vector2(1280, 720) : new Vector2(1920, 1080);
                float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.77f;
                if (cs.referenceResolution != reference) cs.referenceResolution = reference;
                cs.matchWidthOrHeight = aspect >= reference.x / reference.y ? 1f : 0f;
            }
        }

        /// <summary>
        /// Narrow screens (most phones in landscape) get a compact layout: a smaller minimap and narrower
        /// command buttons, which leaves the selection panel room. The in-game HUD is rebuilt when this flips.
        /// </summary>
        void UpdateLayout()
        {
            float usable = root.rect.width;
            if (usable <= 0f) return;
            bool want = usable < 1850f;   // the centred 860-wide top bar meets the objective panel below about 1804
            if (want == compact && touchLayout == GameManager.I.touchMode && game != null) return;
            touchLayout = GameManager.I.touchMode;
            compact = want;
            MinimapSize = compact ? 236f : 300f;
            CardW = compact ? 104f : 130f;
            bool wasActive = game != null && game.activeSelf;
            if (game != null) Destroy(game);
            tiles.Clear();
            hoveredCard = -1;
            BuildGame();
            game.SetActive(wasActive);
        }

        bool compact, touchLayout;
        float QuickHeight => touchLayout ? UIKit.MinTouch : 54f;
        const string Gap = "   ";
        float ObjectiveW => compact ? 330f : 460f;

        // ---------- Frame ----------

        void Update()
        {
            UpdateScaling();
            UpdateLayout();
            var gm = GameManager.I;
            if (gm == null) return;
            bool inMenu = gm.state == GameState.Menu;
            SetActive(menu, inMenu && MenuPage == MenuScreen.Main);
            SetActive(game, !inMenu && World.I != null);
            RefreshPauseSave(gm.state == GameState.Paused && !pause.activeSelf);
            SetActive(pause, gm.state == GameState.Paused);
            SetActive(doctrineScreen, gm.state == GameState.Playing && gm.doctrinePending);
            SetActive(end, gm.state == GameState.Ended && !CampaignEnded(gm));
            RefreshCampaignScreens(gm);
            if (help.activeSelf && gm.state == GameState.Playing) help.SetActive(false);
            worldRoot.gameObject.SetActive(!inMenu && World.I != null);

            if (inMenu) RefreshMenu(gm);
            else if (World.I != null)
            {
                RefreshGame(gm);
                RefreshWorldOverlays(World.I);
            }
            if (gm.state == GameState.Paused) RefreshPause(gm);
            if (gm.state == GameState.Ended) RefreshEnd(gm);
        }

        static void SetActive(GameObject go, bool v) { if (go.activeSelf != v) go.SetActive(v); }

        // ---------- Menu ----------

        UIKit.Btn skirmishBtn, holdoutBtn, easyBtn, normalBtn, hardBtn, touchBtn, fogBtn, gfxBtn, armyBtnMenu;

        static void CycleGraphics() => QualityTier.Setting = (QualityTier.Choice)(((int)QualityTier.Setting + 1) % 3);

        static string gfxLabel;
        static (QualityTier.Choice, Tier) gfxLabelFor;

        static string GraphicsLabel()
        {
            var key = (QualityTier.Setting, QualityTier.Current);
            if (gfxLabel == null || key != gfxLabelFor)
            {
                gfxLabelFor = key;
                gfxLabel = "Graphics: " + (key.Item1 == QualityTier.Choice.Auto ? "auto (" + key.Item2.ToString().ToLower() + ")" : key.Item1.ToString().ToLower());
            }
            return gfxLabel;
        }
        readonly UIKit.Btn[] factionBtns = new UIKit.Btn[Factions.All.Length], opponentBtns = new UIKit.Btn[Factions.All.Length];

        void BuildMenu()
        {
            var gm = GameManager.I;
            var backdrop = UIKit.Image(canvas.transform, "Menu", new Color(0.02f, 0.03f, 0.05f, 1f), true);
            backdrop.rectTransform.Stretch();
            backdrop.transform.SetAsFirstSibling();
            menu = backdrop.gameObject;
            var safe = UIKit.Rect("Safe", backdrop.transform).Stretch();
            safe.gameObject.AddComponent<SafeAreaFit>();
            var layout = safe.gameObject.AddComponent<MatchMenuLayout>();
            var col = layout.Build(safe);

            var title = UIKit.Label(col, "Setup title", "Match setup", 58, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(new Vector2(0, 1), new Vector2(740, 86), Vector2.zero);
            var start = UIKit.Button(col, "Start", "Deploy", gm.StartGame, 36);
            start.Rt.Place(new Vector2(1, 1), new Vector2(252, 84), Vector2.zero);
            start.bg.color = UIKit.Gold;
            start.label.color = new Color(.09f, .11f, .12f);
            float y = -108f;
            Header(col, "SCENARIO", ref y);
            float half = 615f;
            skirmishBtn = BigChoice(col, "Skirmish: Ridgeline", "1v1 against the computer. Build a base, raise an army, destroy every enemy structure.", new Vector2(0, y), half, 120, () => gm.scenario = ScenarioId.Skirmish);
            holdoutBtn = BigChoice(col, "Holdout: Last Light", "Defend a walled compound against 10 waves of raiders coming through three gates.", new Vector2(half + 10, y), half, 120, () => gm.scenario = ScenarioId.Holdout);
            ChoiceSymbol(skirmishBtn, 3, UIKit.Gold);
            ChoiceSymbol(holdoutBtn, 4, UIKit.Gold);
            y -= 140f;

            Header(col, "YOUR FACTION", ref y);
            int nf = Factions.All.Length;
            float third = (1240f - 10f * (nf - 1)) / nf;
            for (int i = 0; i < nf; i++)
            {
                int k = i;
                var f = Factions.All[i];
                factionBtns[i] = BigChoice(col, f.name, f.tagline + " " + f.traitText, new Vector2(i * (third + 10), y), third, 160, () => gm.PickFaction(k));
                factionBtns[i].sub.fontSize = 18;
                ChoiceSymbol(factionBtns[i], i, f.color);
            }
            y -= 180f;

            Header(col, "OPPONENT & ARMY SIZE", ref y);
            // the opponents share the row with the army size toggle (Full, or the phone cap)
            float armyW = 300f, opp = (1240f - armyW - 10f * nf) / nf;
            for (int i = 0; i < nf; i++)
            {
                int k = i;
                opponentBtns[i] = Small(col, "vs " + Factions.All[i].name, new Vector2(i * (opp + 10), y), opp, () => gm.PickOpponent(k));
            }
            armyBtnMenu = Small(col, "Army size", new Vector2(nf * (opp + 10), y), armyW,
                () => gm.armySize = gm.armySize == ArmySize.Squad ? ArmySize.Full : ArmySize.Squad);
            y -= 104f;

            Header(col, "OPTIONS", ref y);
            // three narrow difficulty buttons, then three wider toggles: 6 buttons and 5 gaps across 1240
            float d = 150f, q = (1240f - 50f - 3f * d) / 3f;
            easyBtn = Small(col, "Easy", new Vector2(0, y), d, () => gm.difficulty = Difficulty.Easy);
            normalBtn = Small(col, "Normal", new Vector2(d + 10, y), d, () => gm.difficulty = Difficulty.Normal);
            hardBtn = Small(col, "Hard", new Vector2(2 * (d + 10), y), d, () => gm.difficulty = Difficulty.Hard);
            float x0 = 3 * (d + 10);
            touchBtn = Small(col, "Touch controls", new Vector2(x0, y), q, () => gm.touchMode = !gm.touchMode);
            fogBtn = Small(col, "Fog of war", new Vector2(x0 + q + 10, y), q, () => gm.fogEnabled = !gm.fogEnabled);
            gfxBtn = Small(col, "Graphics", new Vector2(x0 + 2 * (q + 10), y), q, CycleGraphics);
            y -= 104f;

            Header(col, "AUDIO", ref y);
            AudioSliders(col, new Vector2(0, y), 1240f);
            y -= 84f;

            float third3 = (2 * half + 10 - 20) / 3f;
            var how = UIKit.Button(col, "HowTo", "How to play", () => help.SetActive(!help.activeSelf), 28);
            how.Rt.Place(new Vector2(0, 1), new Vector2(third3, 96), new Vector2(0, y));
            var drillsBtn = UIKit.Button(col, "Drills", "Medal drills", ShowDrills, 28);
            drillsBtn.Rt.Place(new Vector2(0, 1), new Vector2(third3, 96), new Vector2(third3 + 10, y));
            var gauntletBtn = UIKit.Button(col, "Gauntlet", "Gauntlet", ShowGauntlet, 28);
            gauntletBtn.Rt.Place(new Vector2(0, 1), new Vector2(third3, 96), new Vector2(2 * (third3 + 10), y));
            BestFit(how.label, 16); BestFit(drillsBtn.label, 16); BestFit(gauntletBtn.label, 16);
            BuildMenuCampaignRow(col, y - 106f, half);
            layout.Finish(-y + 106f + 96f);
        }

        static void ChoiceSymbol(UIKit.Btn button, int symbol, Color color)
        {
            var sprite = FrontierUI.Symbol(symbol);
            if (sprite == null) return;
            var icon = UIKit.Image(button.bg.transform, "Insignia", color, false, sprite);
            icon.rectTransform.Place(new Vector2(0,1), new Vector2(52,52), new Vector2(12,-6));
            button.label.rectTransform.offsetMin = new Vector2(70, button.label.rectTransform.offsetMin.y);
            button.sub.rectTransform.offsetMin = new Vector2(18, button.sub.rectTransform.offsetMin.y);
        }

        static void Header(Transform parent, string text, ref float y)
        {
            var h = UIKit.Label(parent, "Header", text, 22, UIKit.Gold, TextAnchor.LowerLeft, FontStyle.Bold);
            h.rectTransform.Place(new Vector2(0, 1), new Vector2(1240, 34), new Vector2(0, y));
            y -= 42f;
        }

        static UIKit.Btn BigChoice(Transform parent, string name, string desc, Vector2 pos, float w, float h, System.Action onClick)
        {
            var b = UIKit.Button(parent, name, name, () => onClick(), 32);
            b.Rt.Place(new Vector2(0, 1), new Vector2(w, h), pos);
            b.label.alignment = TextAnchor.UpperLeft;
            b.label.rectTransform.Stretch(30, 16, 12, h - 54);
            b.sub.text = desc;
            b.sub.fontSize = 22;
            b.sub.alignment = TextAnchor.UpperLeft;
            b.sub.rectTransform.Stretch(30, 16, 54, 4);
            return b;
        }

        static UIKit.Btn Small(Transform parent, string text, Vector2 pos, float w, System.Action onClick)
        {
            var b = UIKit.Button(parent, text, text, () => onClick(), 26);
            b.Rt.Place(new Vector2(0, 1), new Vector2(w, UIKit.MinTouch), pos);
            return b;
        }

        /// <summary>A volume slider that also follows changes made elsewhere (the menu and pause screens share the values).</summary>
        static Slider VolumeSlider(Transform parent, string name, System.Func<float> get, UnityEngine.Events.UnityAction<float> set)
        {
            var s = UIKit.Slider(parent, name, name, get(), set);
            Audio.VolumesChanged += () => { if (s != null && !Mathf.Approximately(s.value, get())) s.SetValueWithoutNotify(get()); };
            return s;
        }

        static void AudioSliders(Transform parent, Vector2 pos, float width)
        {
            float w = (width - 40f) / 3f;
            var a = VolumeSlider(parent, "Master", () => Audio.Master, v => Audio.Master = v);
            ((RectTransform)a.transform.parent).Place(new Vector2(0, 1), new Vector2(w, 64), pos);
            var m = VolumeSlider(parent, "Music", () => Audio.MusicVol, v => Audio.MusicVol = v);
            ((RectTransform)m.transform.parent).Place(new Vector2(0, 1), new Vector2(w, 64), pos + new Vector2(w + 20, 0));
            var e = VolumeSlider(parent, "Effects", () => Audio.EffectsVol, v => Audio.EffectsVol = v);
            ((RectTransform)e.transform.parent).Place(new Vector2(0, 1), new Vector2(w, 64), pos + new Vector2(2 * (w + 20), 0));
        }

        void RefreshMenu(GameManager gm)
        {
            skirmishBtn.SetOn(gm.scenario == ScenarioId.Skirmish);
            holdoutBtn.SetOn(gm.scenario == ScenarioId.Holdout);
            for (int i = 0; i < factionBtns.Length; i++) { factionBtns[i].SetOn(gm.factionIndex == i); opponentBtns[i].SetOn(gm.enemyFactionIndex == i); }
            easyBtn.SetOn(gm.difficulty == Difficulty.Easy);
            normalBtn.SetOn(gm.difficulty == Difficulty.Normal);
            hardBtn.SetOn(gm.difficulty == Difficulty.Hard);
            touchBtn.SetOn(gm.touchMode); touchBtn.SetText("Touch controls: " + (gm.touchMode ? "on" : "off"));
            fogBtn.SetOn(gm.fogEnabled); fogBtn.SetText("Fog of war: " + (gm.fogEnabled ? "on" : "off"));
            gfxBtn.SetText(GraphicsLabel());
            RefreshWeekly();
            armyBtnMenu.SetOn(gm.armySize == ArmySize.Squad);
            armyBtnMenu.SetText(gm.armySize == ArmySize.Squad ? "Army: " + ArmyRules.SquadCap + " a side" : "Army: full size");
        }

        // ---------- Help ----------

        Text helpText;

        void BuildHelp()
        {
            var backdrop = UIKit.Image(canvas.transform, "Help", new Color(0, 0, 0, 0.6f), true);
            backdrop.rectTransform.Stretch();
            help = backdrop.gameObject;
            var helpSafe = UIKit.Rect("Safe", backdrop.transform).Stretch();
            helpSafe.gameObject.AddComponent<SafeAreaFit>();
            var p = UIKit.Panel(UIKit.Scroller(helpSafe, 920f), "Panel");
            p.Place(new Vector2(0.5f, 1f), new Vector2(1300, 900), new Vector2(0, -10));
            var t = UIKit.Label(p, "Title", "HOW TO PLAY", 40, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(1000, 56), new Vector2(36, -28));
            helpText = UIKit.Label(p, "Body", "", 24, UIKit.Text);
            helpText.rectTransform.Stretch(36, 36, 100, 130);
            helpText.lineSpacing = 1.1f;
            var close = UIKit.Button(p, "Close", "Close", () => help.SetActive(false), 28);
            close.Rt.Place(new Vector2(1, 0), new Vector2(240, UIKit.MinTouch), new Vector2(-36, 28));
            help.SetActive(false);
        }

        static string helpTouch, helpDesk;

        static string HelpText(bool touch)
        {
            if (touch && helpTouch != null) return helpTouch;
            if (!touch && helpDesk != null) return helpDesk;
            string common = "<b>Goal:</b> workers gather ore (blue crystals) and flux (green vents). Spend them on structures and units. Every unit uses supply, so build supply structures as you grow.\n\n";
            string desk = "<b>Mouse and keyboard</b>\nLeft-click select, drag to box-select, double-click or Ctrl-click to select all of a type on screen, Shift to add.\nRight-click to move, attack, gather, build or set a rally point.\nA attack-move, S stop, H hold. Q W E R T: build or train (shown on buttons). C cancel.\nCtrl+1-5 set group, 1-5 select group (twice to jump). F1 idle worker, F2 whole army, Space last alert, Backspace home.\nArrow keys, screen edges or middle-drag to pan; mouse wheel to zoom. Esc pause menu.\nP holds time while you keep giving orders; - and = slow the battle to 1/2 or 1/4 speed and back.";
            string tch = "<b>Touch</b>\nTap a unit to select it; double-tap or long-press for all of that type on screen.\nWith units selected, tap the ground to move, an enemy to attack, a crystal to gather.\nLong-press the ground to attack-move. Drag to pan, pinch to zoom.\nHold a finger still for a moment, then drag, to draw a selection box (or press Box first). The type buttons above the selection panel select every unit of that type; press twice to jump to them. Set + a number saves a group; a number recalls it.\nWhen placing a structure, drag the outline and lift your finger to build.\nPause (top right) holds time: keep selecting and giving orders, then press Go. Speed slows the battle to 1/2 or 1/4.";
            string text = common + (touch ? tch + "\n\n" + desk : desk + "\n\n" + tch);
            if (touch) helpTouch = text; else helpDesk = text;
            return text;
        }

        void LateUpdate()
        {
            if (help.activeSelf && GameManager.I != null) { var t = HelpText(GameManager.I.touchMode); if (!ReferenceEquals(helpText.text, t)) helpText.text = t; }
        }

        // ---------- In-game HUD ----------

        readonly RectTransform[] meterCells = new RectTransform[5];
        readonly Text[] meters = new Text[5];
        int meterCount;
        Text resourcesText, objectiveText, hintText, tooltipText;
        RectTransform objectivePanel, hintPanel, tooltipPanel, cardPanel;
        UIKit.Btn hintCancel, armyBtn, idleBtn, setBtn, boxBtn, clearBtn, baseBtn;
        readonly UIKit.Btn[] groupBtns = new UIKit.Btn[5];
        readonly Text[] messageLines = new Text[4];
        readonly UIKit.Btn[] cardBtns = new UIKit.Btn[8];
        List<CommandButton> cardData = new List<CommandButton>();
        int hoveredCard = -1;

        void BuildGame()
        {
            lastResources = null;
            var g = UIKit.Rect("Game", root).Stretch();
            game = g.gameObject;

            // top bar
            var top = UIKit.Panel(g, "Top Bar");
            topBar = top;
            if (compact)
            {
                // between the objective panel and the Menu button, so they never overlap on a narrow screen
                top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1); top.pivot = new Vector2(0.5f, 1);
                top.offsetMin = new Vector2(12 + ObjectiveW + 12, -74); top.offsetMax = new Vector2(-(12 + 150 + 12), -10);
            }
            else top.Place(new Vector2(0.5f, 1f), new Vector2(860, 64), new Vector2(0, -10));
            resourcesText = UIKit.Label(top, "Resources", "", 28, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            resourcesText.rectTransform.Stretch(16, 16, 0, 0);
            resourcesText.resizeTextForBestFit = true; resourcesText.resizeTextMinSize = 14; resourcesText.resizeTextMaxSize = 28;
            resourcesText.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (compact) resourcesText.lineSpacing = 0.9f;
            else
            {
                resourcesText.gameObject.SetActive(false);
                var names = new[] { "ORE", "FLUX", "SUPPLY", "ARMY", "TIME" };
                var colors = new[] { new Color(.54f,.84f,.95f), new Color(.72f,.87f,.56f), UIKit.TextDim, UIKit.Gold, UIKit.TextDim };
                for (int i = 0; i < names.Length; i++)
                {
                    var cell = UIKit.Rect(names[i], top);
                    meterCells[i] = cell;
                    var head = UIKit.Label(cell, "Metric", names[i], 16, colors[i], TextAnchor.MiddleLeft, FontStyle.Bold);
                    head.rectTransform.Stretch(16, 4, 2, 34);
                    meters[i] = UIKit.Label(cell, "Value", "", 30, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    meters[i].rectTransform.Stretch(16, 4, 20, 1);
                    if (i > 0)
                        UIKit.Image(cell, "Divider", UIKit.PanelEdge).rectTransform.Place(new Vector2(0,.5f), new Vector2(1,32), Vector2.zero);
                }
                meterCount = 0;
            }

            var menuBtn = UIKit.Button(g, "Menu", "Menu", () => GameManager.I.Pause(), 28);
            menuBtn.Rt.Place(new Vector2(1, 1), new Vector2(150, QuickHeight), new Vector2(-12, -10));

            // tactical pause and slow motion: the match stays on screen and takes orders
            holdBtn = UIKit.Button(g, "Hold Time", "Pause", () => GameManager.I.ToggleTacticalPause(), 26);
            holdBtn.Rt.Place(new Vector2(1, 1), new Vector2(150, QuickHeight), new Vector2(-12, -10 - QuickHeight - 6));
            speedBtn = UIKit.Button(g, "Speed", "Speed 1x", () => GameManager.I.ChangeSpeed(0), 24);
            speedBtn.Rt.Place(new Vector2(1, 1), new Vector2(150, QuickHeight), new Vector2(-12, -10 - 2 * (QuickHeight + 6)));
            // the faction power: right under the speed controls
            powerBtn = UIKit.Button(g, "Power", "Power", () => InputController.I.BeginPowerTarget(), 20);
            powerBtn.Rt.Place(new Vector2(1, 1), new Vector2(150, QuickHeight), new Vector2(-12 - 150 - 8, -10 - QuickHeight - 6));
            BestFit(powerBtn.label, 12);
            speedText = UIKit.Label(g, "Speed Status", "", 24, UIKit.Gold, TextAnchor.MiddleRight, FontStyle.Bold);
            speedText.rectTransform.Place(new Vector2(1, 1), new Vector2(560, 34), new Vector2(-12, -10 - 3 * (QuickHeight + 6)));
            var speedShadow = speedText.gameObject.AddComponent<Shadow>();
            speedShadow.effectColor = new Color(0, 0, 0, 0.8f); speedShadow.effectDistance = new Vector2(2, -2);

            // touch: fold the controls away to see more of the battlefield
            hideBtn = UIKit.Button(g, "Hide", "Hide HUD", ToggleFold, 24);
            hideBtn.Rt.Place(new Vector2(1, 1), new Vector2(150, QuickHeight), new Vector2(-12 - 150 - 8, -10));

            objectivePanel = UIKit.Panel(g, "Objective");
            objectivePanel.Place(new Vector2(0, 1), new Vector2(ObjectiveW, 92), new Vector2(12, -10));
            objectiveText = UIKit.Label(objectivePanel, "Text", "", 22, UIKit.TextDim);
            objectiveText.rectTransform.Stretch(18, 14, 10, 8);
            BestFit(objectiveText, 15);
            var objectiveAccent = UIKit.Image(objectivePanel, "Objective accent", UIKit.Gold);
            objectiveAccent.rectTransform.Place(new Vector2(0, .5f), new Vector2(4, 52), new Vector2(2, 0));
            BuildHorizon(g);

            for (int i = 0; i < messageLines.Length; i++)
            {
                var m = UIKit.Label(g, "Message " + i, "", 26, UIKit.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
                m.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1100, 36), new Vector2(0, -86 - i * 36));
                var sh = m.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.8f); sh.effectDistance = new Vector2(2, -2);
                messageLines[i] = m;
            }

            speedShown = (false, -1);   // the controls are new: show the current speed on them
            powerShown = -1;
            BuildDecisive(g);
            BuildMinimap(g);
            BuildQuickButtons(g);
            BuildCommandCard(g);
            BuildMissionHint(g);
            BuildSelectionPanel(g);
            BuildSlimBar(g);
        }

        void BuildQuickButtons(Transform g)
        {
            var input = (System.Func<InputController>)(() => InputController.I);
            float x = 12f, y = 12f + MinimapSize + 12f;
            float groupW = touchLayout ? UIKit.MinTouch : 66f;
            float colW = 5 * groupW + 4 * 5f;
            float half = (colW - 6f) / 2f;
            armyBtn = UIKit.Button(g, "Army", "Army", () => input().SelectArmy(), 26);
            armyBtn.Rt.Place(Vector2.zero, new Vector2(half, QuickHeight), new Vector2(x, y));
            armyBtn.key.text = "F2";
            if (!touchLayout) armyBtn.label.rectTransform.Stretch(24, 4, 3, 3);
            idleBtn = UIKit.Button(g, "Idle", "Idle workers", () => input().SelectIdleWorker(), 24);
            idleBtn.Rt.Place(Vector2.zero, new Vector2(half, QuickHeight), new Vector2(x + half + 6, y));
            idleBtn.key.text = "F1";
            if (!touchLayout) idleBtn.label.rectTransform.Stretch(24, 4, 3, 3);
            y += QuickHeight + 6f;
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                var b = UIKit.Button(g, "Group " + (i + 1), (i + 1).ToString(), () => input().GroupButton(k), 28);
                b.Rt.Place(Vector2.zero, new Vector2(groupW, QuickHeight), new Vector2(x + i * (groupW + 5f), y));
                groupBtns[i] = b;
            }
            y += QuickHeight + 6f;
            float t = (colW - 18f) / 4f;
            setBtn = UIKit.Button(g, "Set", "Set", () => input().setGroupArmed = !input().setGroupArmed, 24);
            setBtn.Rt.Place(Vector2.zero, new Vector2(t, QuickHeight), new Vector2(x, y));
            boxBtn = UIKit.Button(g, "Box", "Box", () => input().boxArmed = !input().boxArmed, 24);
            boxBtn.Rt.Place(Vector2.zero, new Vector2(t, QuickHeight), new Vector2(x + (t + 6), y));
            clearBtn = UIKit.Button(g, "Clear", "Clear", () => input().ClearSelection(), 24);
            clearBtn.Rt.Place(Vector2.zero, new Vector2(t, QuickHeight), new Vector2(x + 2 * (t + 6), y));
            baseBtn = UIKit.Button(g, "Base", "Base", () => { var hq = World.I.MainBase(World.I.local); if (hq != null) CameraRig.I.JumpTo(hq.Center); }, 24);
            baseBtn.Rt.Place(Vector2.zero, new Vector2(t, QuickHeight), new Vector2(x + 3 * (t + 6), y));
            touchOnlyBtns = new[] { setBtn, boxBtn, clearBtn, baseBtn };
            lastSlimIdle = lastIdle = -1;
            // thumb-first: one button per combat unit type, selecting all of that type anywhere (twice: jump to them).
            // On the bottom edge, just above the selection panel: clear of the objective panel on any screen or notch.
            // right of the quick-button column (which is wider than the minimap), and on a compact screen three of them,
            // so they end before the tooltip and hint panels over the command card
            float tx = 12 + Mathf.Max(MinimapSize, colW) + 12, ty = 12 + 2 * CardH + CardGap + 20 + 6, tw = compact ? 112f : 150f;
            typeStrip = UIKit.Rect("Unit types", g);
            typeStrip.Place(Vector2.zero, new Vector2(typeBtns.Length * (tw + 6), QuickHeight), new Vector2(tx, ty));
            typeMax = compact ? 3 : typeBtns.Length;
            typeTimer = 0f;   // a rebuilt HUD shows its row at once
            for (int i = 0; i < typeBtns.Length; i++)
            {
                int k = i;
                var b = UIKit.Button(typeStrip, "Type " + i, "", () => { if (k < typeRow.Count) input().SelectAllOfType(typeRow[k].def); }, 20);
                b.Rt.Place(Vector2.zero, new Vector2(tw, QuickHeight), new Vector2(i * (tw + 6), 0));
                b.label.resizeTextForBestFit = true; b.label.resizeTextMinSize = 12; b.label.resizeTextMaxSize = 20;
                b.bg.gameObject.SetActive(false);
                typeBtns[i] = b;
            }
        }

        readonly UIKit.Btn[] typeBtns = new UIKit.Btn[4];
        RectTransform typeStrip;
        int typeMax = 4;
        List<UnitTypeRow.Entry> typeRow = new List<UnitTypeRow.Entry>();
        readonly List<UnitDef> typeScratch = new List<UnitDef>();
        float typeTimer;

        void RefreshTypeRow(World w, bool full)
        {
            typeTimer -= Time.unscaledDeltaTime;
            if (typeTimer > 0f && full == typeRowFull) return;
            typeTimer = 0.4f; typeRowFull = full;
            typeScratch.Clear();
            foreach (var u in w.units) if (u != null && u.alive && u.owner == w.local) typeScratch.Add(u.def);
            typeRow = UnitTypeRow.Build(typeScratch, typeMax);
            for (int i = 0; i < typeBtns.Length; i++)
            {
                bool on = full && i < typeRow.Count;
                SetActive(typeBtns[i].bg.gameObject, on);
                if (!on) continue;
                string text = typeRow[i].def.name + " " + typeRow[i].count;
                typeBtns[i].SetText(text);
            }
        }
        bool typeRowFull;

        float CardW = 130f;
        const float CardH = 112f, CardGap = 6f;

        void BuildCommandCard(Transform g)
        {
            float cw = 4 * CardW + 3 * CardGap, ch = 2 * CardH + CardGap;
            cardPanel = UIKit.Panel(g, "Command Card");
            cardPanel.Place(new Vector2(1, 0), new Vector2(cw + 20, ch + 20), new Vector2(-12, 12));
            for (int i = 0; i < 8; i++)
            {
                int k = i;
                var b = UIKit.Button(cardPanel, "Slot " + i, "", () => PressCard(k), 22, true, false);   // CommandCard.Press plays the sound
                b.Rt.Place(new Vector2(0, 1), new Vector2(CardW, CardH), new Vector2(10 + (i % 4) * (CardW + CardGap), -10 - (i / 4) * (CardH + CardGap)));
                b.label.alignment = TextAnchor.LowerCenter;
                b.label.rectTransform.Stretch(4, 4, 4, 26);
                b.label.resizeTextMaxSize = 20;
                b.sub.fontSize = 16;
                b.sub.rectTransform.Stretch(2, 2, 2, 4);
                UIKit.AddHover(b.bg.gameObject, () => hoveredCard = k, () => { if (hoveredCard == k) hoveredCard = -1; });
                cardBtns[i] = b;
            }

            hintPanel = UIKit.Panel(g, "Hint");
            hintPanel.Place(new Vector2(1, 0), new Vector2(cw + 20, 92), new Vector2(-12, 12 + ch + 20 + 8));
            hintText = UIKit.Label(hintPanel, "Text", "", 22, UIKit.Text, TextAnchor.MiddleLeft);
            hintText.rectTransform.Stretch(18, 190, 6, 6);
            hintCancel = UIKit.Button(hintPanel, "Cancel", "Cancel", () => InputController.I.CancelMode(), 24);
            hintCancel.Rt.Place(new Vector2(1, 0.5f), new Vector2(160, UIKit.MinTouch - 8), new Vector2(-6, 0));

            tooltipPanel = UIKit.Panel(g, "Tooltip");
            tooltipPanel.Place(new Vector2(1, 0), new Vector2(cw + 20, 92), new Vector2(-12, 12 + ch + 20 + 8));
            tooltipText = UIKit.Label(tooltipPanel, "Text", "", 22, UIKit.Text, TextAnchor.MiddleLeft);
            tooltipText.rectTransform.Stretch(18, 18, 6, 6);
        }

        int cardSig;
        float cardTimer;

        static int CardSignature(InputController input)
        {
            var w = World.I;
            int h = w.selection.Count * 31 + (int)input.mode * 7 + (input.placingDef != null ? input.placingDef.GetHashCode() : 0) + CommandCard.BuildPage * 977;
            for (int i = 0; i < w.selection.Count && i < 4; i++) h = h * 17 + w.selection[i].GetHashCode();
            h = h * 13 + Mathf.FloorToInt(w.local.ore) * 3 + Mathf.FloorToInt(w.local.flux) + w.local.supplyUsed * 101 + w.local.SupplyLimit * 7;
            return h;
        }

        void PressCard(int i)
        {
            if (i < cardData.Count) CommandCard.Press(cardData[i]);
        }

        // ---------- Selection panel ----------

        RectTransform selPanel, singleView, multiView, queueRow;
        Text selName, selHealth, selStats, selState, selDesc, selHint, queueLabel, moreText, emptyText;
        Image selIcon, selHpFill;
        readonly UIKit.Btn[] queueBtns = new UIKit.Btn[5];
        readonly List<(UIKit.Btn btn, Image hp)> tiles = new List<(UIKit.Btn, Image)>();
        readonly List<Entity> tileEntities = new List<Entity>();
        const float TileSize = 84f;

        void BuildSelectionPanel(Transform g)
        {
            float left = 12 + MinimapSize + 12, right = 12 + 4 * CardW + 3 * CardGap + 20 + 12;
            dockExpanded = true;
            selPanel = UIKit.Panel(g, "Selection");
            selPanel.anchorMin = new Vector2(0, 0); selPanel.anchorMax = new Vector2(1, 0);
            selPanel.pivot = new Vector2(0, 0);
            selPanel.offsetMin = new Vector2(left, 12); selPanel.offsetMax = new Vector2(-right, 12 + 2 * CardH + CardGap + 20);

            emptyText = UIKit.Label(selPanel, "Empty", "", 22, UIKit.TextDim, TextAnchor.MiddleLeft);
            emptyText.rectTransform.Stretch(18, 18, 4, 4);
            BestFit(emptyText, 15);

            singleView = UIKit.Rect("Single", selPanel).Stretch(16, 16, 12, 12);
            var iconBack = UIKit.Image(singleView, "IconBack", new Color(1, 1, 1, 0.05f));
            iconBack.rectTransform.Place(new Vector2(0, 1), new Vector2(120, 120), Vector2.zero);
            selIcon = UIKit.Image(iconBack.transform, "Icon", Color.white);
            selIcon.rectTransform.Stretch(4, 4, 4, 4);
            selIcon.preserveAspect = true;
            selHpFill = UIKit.Bar(singleView, "HP", new Color(0.3f, 1f, 0.45f), out var hpBack);
            hpBack.rectTransform.Place(new Vector2(0, 1), new Vector2(120, 10), new Vector2(0, -126));
            selName = UIKit.Label(singleView, "Name", "", 32, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            TopRow(selName.rectTransform, 0, 42);
            selHealth = UIKit.Label(singleView, "Health", "", 22, UIKit.Text);
            TopRow(selHealth.rectTransform, -44, 30);
            selStats = UIKit.Label(singleView, "Stats", "", 20, UIKit.TextDim);
            TopRow(selStats.rectTransform, -74, 28);
            selState = UIKit.Label(singleView, "State", "", 20, UIKit.TextDim);
            TopRow(selState.rectTransform, -102, 28);
            selDesc = UIKit.Label(singleView, "Desc", "", 20, UIKit.TextDim);
            TopRow(selDesc.rectTransform, -130, 52);

            queueRow = UIKit.Rect("Queue", singleView);
            queueRow.anchorMin = new Vector2(0, 0); queueRow.anchorMax = new Vector2(1, 0); queueRow.pivot = new Vector2(0, 0);
            queueRow.offsetMin = new Vector2(136, 0); queueRow.offsetMax = new Vector2(0, 120);
            queueLabel = UIKit.Label(queueRow, "Label", "Training", 20, UIKit.TextDim, TextAnchor.UpperLeft);
            queueLabel.rectTransform.anchorMin = new Vector2(0, 1); queueLabel.rectTransform.anchorMax = new Vector2(1, 1); queueLabel.rectTransform.pivot = new Vector2(0, 1);
            queueLabel.rectTransform.offsetMin = new Vector2(0, -26); queueLabel.rectTransform.offsetMax = Vector2.zero;
            for (int i = 0; i < 5; i++)
            {
                var b = UIKit.Button(queueRow, "Q" + i, "", () => SelectedBuilding()?.CancelLast(), 16, true);
                b.Rt.Place(new Vector2(0, 1), new Vector2(QueueStep - 6, UIKit.MinTouch), new Vector2(i * QueueStep, -28));
                b.label.alignment = TextAnchor.LowerCenter;
                b.icon.rectTransform.Stretch(4, 4, 4, 22);
                queueBtns[i] = b;
            }

            foreach (var t in new[] { selHealth, selStats, selState, selDesc, queueLabel }) BestFit(t, 14);
            multiView = UIKit.Rect("Multi", selPanel).Stretch(12, 12, 12, 12);
            moreText = UIKit.Label(selPanel, "More", "", 20, UIKit.TextDim, TextAnchor.LowerRight);
            moreText.rectTransform.Stretch(12, 16, 12, 10);
        }

        const float QueueStep = 98f;
        (int, bool) queueLabelFor = (-1, false);

        /// <summary>Shrinks a label's text (down to minSize) instead of cutting it off on narrow screens.</summary>
        static void BestFit(Text t, int minSize)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = t.fontSize;
        }

        /// <summary>A text row in the single-selection view: from beside the icon to the panel's right edge.</summary>
        static void TopRow(RectTransform rt, float y, float h)
        {
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0, 1);
            rt.offsetMin = new Vector2(136, y - h); rt.offsetMax = new Vector2(0, y);
        }

        Building SelectedBuilding()
        {
            var w = World.I;
            return w != null && w.selection.Count == 1 ? w.selection[0] as Building : null;
        }

        // ---------- Minimap ----------

        float MinimapSize = 300f;
        RawImage minimapImage;
        RectTransform minimapRect;
        readonly Image[] viewFrame = new Image[4];
        Texture2D minimap;
        Color32[] minimapPixels;
        float minimapTimer;

        void BuildMinimap(Transform g)
        {
            var frame = UIKit.Panel(g, "Minimap");
            frame.Place(Vector2.zero, new Vector2(MinimapSize + 12, MinimapSize + 12), new Vector2(6, 6));
            var raw = UIKit.Rect("Map", frame);
            raw.Stretch(6, 6, 6, 6);
            minimapImage = raw.gameObject.AddComponent<RawImage>();
            minimapImage.raycastTarget = true;
            minimapRect = raw;
            var view = raw.gameObject.AddComponent<MinimapView>();
            view.hud = this;
            for (int i = 0; i < 4; i++)
            {
                viewFrame[i] = UIKit.Image(raw, "View " + i, new Color(1, 1, 1, 0.9f));
                viewFrame[i].rectTransform.anchorMin = viewFrame[i].rectTransform.anchorMax = Vector2.zero;
                viewFrame[i].rectTransform.pivot = Vector2.zero;
            }
        }

        /// <summary>Normalised point on the minimap (0..1 from bottom-left) to world.</summary>
        public Vector3 MinimapToWorld(Vector2 n)
        {
            var w = World.I;
            return new Vector3(n.x * w.width, 0, n.y * w.height);
        }

        public bool ScreenToMinimap(Vector2 screen, Camera eventCam, out Vector2 normalized)
        {
            normalized = Vector2.zero;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(minimapRect, screen, eventCam, out var local)) return false;
            var r = minimapRect.rect;
            normalized = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            normalized.x = Mathf.Clamp01(normalized.x); normalized.y = Mathf.Clamp01(normalized.y);
            return true;
        }

        void RefreshMinimap(World w)
        {
            minimapTimer -= Time.unscaledDeltaTime;
            if (minimap == null || minimap.width != w.width || minimapTimer <= 0f) { RebuildMinimap(w); minimapTimer = 0.25f; }
            if (minimapImage.texture != minimap) minimapImage.texture = minimap;

            var corners = CameraRig.I.ViewCorners();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var c in corners) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z); }
            var r = minimapRect.rect;
            float x0 = Mathf.Clamp01(minX / w.width) * r.width, x1 = Mathf.Clamp01(maxX / w.width) * r.width;
            float y0 = Mathf.Clamp01(minZ / w.height) * r.height, y1 = Mathf.Clamp01(maxZ / w.height) * r.height;
            const float t = 2f;
            SetLine(viewFrame[0], x0, y0, x1 - x0, t);
            SetLine(viewFrame[1], x0, y1 - t, x1 - x0, t);
            SetLine(viewFrame[2], x0, y0, t, y1 - y0);
            SetLine(viewFrame[3], x1 - t, y0, t, y1 - y0);
        }

        static void SetLine(Image img, float x, float y, float w, float h)
        {
            img.rectTransform.anchoredPosition = new Vector2(x, y);
            img.rectTransform.sizeDelta = new Vector2(Mathf.Max(0, w), Mathf.Max(0, h));
        }

        void RebuildMinimap(World w)
        {
            int W = w.width, H = w.height;
            if (minimap == null || minimap.width != W || minimap.height != H)
            {
                if (minimap != null) Destroy(minimap);
                minimap = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                minimapPixels = new Color32[W * H];
            }
            var ground = new Color32(49, 59, 61, 255);
            var rock = new Color32(149, 130, 101, 255);
            var ore = new Color32(90, 210, 255, 255);
            var flux = new Color32(150, 255, 90, 255);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    minimapPixels[y * W + x] = w.grid.Kind(x, y) == 1 ? rock : ground;
            foreach (var r in w.resources)
                if (r.VisibleToLocal) Plot(r.cell.x, r.cell.y, W, H, r.type == ResourceType.Ore ? ore : flux, 0);
            foreach (var b in w.buildings)
            {
                if (!b.visibleToLocal) continue;
                Color32 c = b.owner.color;
                for (int y = b.cell.y; y < b.cell.y + b.def.size; y++)
                    for (int x = b.cell.x; x < b.cell.x + b.def.size; x++)
                        Plot(x, y, W, H, c, 0);
            }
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
                Color32 c = u.owner == w.local ? new Color32(90, 255, 120, 255)
                    : w.local != null && w.local.IsAlly(u.owner) ? new Color32(90, 190, 255, 255) : new Color32(255, 80, 70, 255);
                var cell = w.grid.WorldToCell(u.Pos);
                Plot(cell.x, cell.y, W, H, c, 1);
            }
            minimap.SetPixels32(minimapPixels);
            minimap.Apply(false);
        }

        /// <summary>Green for your own, blue for an ally's (chapter 4), red for an enemy's: on the minimap and health bars.</summary>
        static Color32 SideColor(Player owner, Player local) =>
            owner == local ? new Color32(108, 236, 190, 255)
            : local != null && local.IsAlly(owner) ? new Color32(90, 190, 255, 255)
            : new Color32(255, 89, 77, 255);

        void Plot(int x, int y, int W, int H, Color32 c, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px >= 0 && py >= 0 && px < W && py < H) minimapPixels[py * W + px] = c;
                }
        }

        // ---------- Refresh: in-game ----------

        // ---------- Decisive moment (Civ report, feature G) ----------

        RectTransform decisivePanel;

        void BuildDecisive(Transform g)
        {
            var gm = GameManager.I;
            decisivePanel = UIKit.Panel(g, "Decisive");
            decisivePanel.Place(new Vector2(0.5f, 1), new Vector2(640, 150), new Vector2(0, -250));   // below the four message lines
            var t = UIKit.Label(decisivePanel, "Text", "The enemy is broken.", 28, UIKit.Gold, TextAnchor.UpperCenter, FontStyle.Bold);
            t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(600, 40), new Vector2(0, -12));
            var claim = UIKit.Button(decisivePanel, "Claim", "Claim victory", gm.ClaimVictory, 26);
            claim.Rt.Place(new Vector2(0.5f, 0), new Vector2(290, UIKit.MinTouch), new Vector2(-152, 14));
            claim.SetOn(true);
            var twist = UIKit.Button(decisivePanel, "Twist", "Final twist", gm.CallFinalTwist, 26);
            twist.Rt.Place(new Vector2(0.5f, 0), new Vector2(290, UIKit.MinTouch), new Vector2(152, 14));
            decisivePanel.gameObject.SetActive(false);
        }

        // ---------- Horizon tray: what finishes next ----------

        RectTransform horizonPanel;
        readonly Text[] horizonText = new Text[Horizon.Shown];
        readonly Image[] horizonBar = new Image[Horizon.Shown];
        float horizonTimer;

        void BuildHorizon(Transform g)
        {
            const float row = 32f;
            horizonPanel = UIKit.Panel(g, "Horizon");
            horizonPanel.Place(new Vector2(0, 1), new Vector2(ObjectiveW, Horizon.Shown * row + 12), new Vector2(12, -10 - 92 - 6));
            for (int i = 0; i < Horizon.Shown; i++)
            {
                var bar = UIKit.Image(horizonPanel, "Bar " + i, new Color(0.25f, 0.85f, 0.8f, 0.22f));
                bar.rectTransform.anchorMin = new Vector2(0, 1); bar.rectTransform.anchorMax = new Vector2(0, 1); bar.rectTransform.pivot = new Vector2(0, 1);
                bar.rectTransform.anchoredPosition = new Vector2(8, -6 - i * row); bar.rectTransform.sizeDelta = new Vector2(0, row - 4);
                horizonBar[i] = bar;
                var t = UIKit.Label(horizonPanel, "Item " + i, "", 20, UIKit.Text, TextAnchor.MiddleLeft);
                t.rectTransform.anchorMin = new Vector2(0, 1); t.rectTransform.anchorMax = new Vector2(1, 1); t.rectTransform.pivot = new Vector2(0, 1);
                t.rectTransform.anchoredPosition = new Vector2(14, -6 - i * row); t.rectTransform.sizeDelta = new Vector2(-28, row - 4);
                BestFit(t, 13);
                horizonText[i] = t;
            }
            horizonPanel.gameObject.SetActive(false);
        }

        List<HorizonItem> horizonTray = new List<HorizonItem>();

        void RefreshHorizon(GameManager gm, World w)
        {
            horizonTimer -= Time.unscaledDeltaTime;
            if (horizonTimer <= 0f)
            {
                horizonTimer = 0.2f;
                // only the rows that fit between the objective panel and the quick buttons on this screen (none on a short one)
                const float row = 32f;
                float screenH = ((RectTransform)horizonPanel.parent).rect.height;
                float quickTop = 12 + MinimapSize + 12 + 3 * (QuickHeight + 6);
                int fit = Mathf.Clamp(Mathf.FloorToInt((screenH - 10 - 92 - 6 - 12 - quickTop - 12) / row), 0, Horizon.Shown);
                horizonTray = Horizon.Pick(Horizon.Collect(gm, w), fit);
                horizonPanel.sizeDelta = new Vector2(horizonPanel.sizeDelta.x, horizonTray.Count * row + 12);
                SetActive(horizonPanel.gameObject, horizonTray.Count > 0);
                float inner = ObjectiveW - 16f;
                for (int i = 0; i < Horizon.Shown; i++)
                {
                    bool on = i < horizonTray.Count;
                    horizonText[i].text = on ? Horizon.Line(horizonTray[i]) : "";
                    horizonBar[i].rectTransform.sizeDelta = new Vector2(on ? inner * horizonTray[i].Done : 0f, horizonBar[i].rectTransform.sizeDelta.y);
                }
            }
            // the next thing to land pulses gold as it finishes (every frame, so the pulse is smooth)
            for (int i = 0; i < horizonTray.Count; i++)
                horizonText[i].color = Horizon.Pulses(horizonTray[i]) ? Color.Lerp(UIKit.Text, UIKit.Gold, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f)) : UIKit.Text;
        }

        // ---------- Folding (touch) ----------

        RectTransform topBar, slimBar;
        UIKit.Btn holdBtn, speedBtn, powerBtn;
        int powerShown = -1, powerCostShown = -1;

        void RefreshPower(World w)
        {
            var me = w.local;
            if (me == null) return;
            int have = Mathf.FloorToInt(me.power), cost = FactionPowers.Cost(me.powerUses);
            if (have == powerShown && cost == powerCostShown) return;
            powerShown = have; powerCostShown = cost;
            var def = FactionPowers.For(me.faction);
            powerBtn.SetText(def.name + "\n" + have + "/" + cost);
            powerBtn.SetOn(have >= cost);
        }
        Text speedText;
        (bool, int) speedShown = (false, -1);

        void RefreshSpeed(GameManager gm)
        {
            var key = (gm.speed.Held, gm.speed.Step);
            if (key == speedShown) return;
            speedShown = key;
            holdBtn.SetText(gm.speed.Held ? "Go" : "Pause");
            holdBtn.SetOn(gm.speed.Held);
            speedBtn.SetText(gm.speed.Step == 0 ? "Speed 1x" : gm.speed.Step == 1 ? "Speed 1/2" : "Speed 1/4");
            speedBtn.SetOn(gm.speed.Step != 0);
            speedText.text = gm.speed.Label;
        }
        UIKit.Btn hideBtn, slimArmy, slimIdle;

        /// <summary>For automated screenshots: fold or unfold the touch HUD.</summary>
        public static void SetFolded(bool v) { FoldPref = v; if (I != null) I.peekSuppressedVersion = -1; }

        /// <summary>Folded: the selection panel, command card and quick buttons give way to one slim bar. Remembered between sessions.</summary>
        static int foldPref = -1;   // cached; -1 = not read yet
        public static bool FoldPref
        {
            get { if (foldPref < 0) foldPref = PlayerPrefs.GetInt("hud_folded", 0); return foldPref == 1; }
            set { foldPref = value ? 1 : 0; PlayerPrefs.SetInt("hud_folded", foldPref); PlayerPrefs.Save(); }
        }

        // while folded, selecting something opens the controls ("peek") until the selection empties again;
        // pressing Hide during a peek closes them until the player changes the selection (units dying doesn't count)
        int peekSuppressedVersion = -1;
        int lastSlimIdle = -1, lastIdle = -1;
        bool folded, dockExpanded;

        void ToggleFold()
        {
            if (folded) { FoldPref = false; peekSuppressedVersion = -1; return; }
            FoldPref = true;
            peekSuppressedVersion = InputController.SelectionVersion;
        }

        void BuildSlimBar(Transform g)
        {
            var input = (System.Func<InputController>)(() => InputController.I);
            slimBar = UIKit.Panel(g, "Slim Bar");
            slimBar.Place(new Vector2(1, 0), new Vector2(3 * 160 + 2 * 6 + 16, UIKit.MinTouch + 16), new Vector2(-12, 12));
            slimArmy = UIKit.Button(slimBar, "Army", "Army", () => input().SelectArmy(), 26);
            slimArmy.Rt.Place(new Vector2(0, 0.5f), new Vector2(160, UIKit.MinTouch), new Vector2(8, 0));
            slimIdle = UIKit.Button(slimBar, "Idle", "Idle: 0", () => input().SelectIdleWorker(), 24);
            slimIdle.Rt.Place(new Vector2(0, 0.5f), new Vector2(160, UIKit.MinTouch), new Vector2(8 + 166, 0));
            var show = UIKit.Button(slimBar, "Show", "Show HUD", ToggleFold, 24);
            show.Rt.Place(new Vector2(0, 0.5f), new Vector2(160, UIKit.MinTouch), new Vector2(8 + 2 * 166, 0));
            show.SetOn(true);
        }

        void RefreshFold(World w, InputController input, bool touch, int idle)
        {
            int selCount = w.selection.Count;
            if (peekSuppressedVersion >= 0 && InputController.SelectionVersion != peekSuppressedVersion) peekSuppressedVersion = -1;
            bool peek = (selCount > 0 || input.mode != InputController.Mode.Normal) && peekSuppressedVersion < 0;
            folded = touch && FoldPref && !peek;

            bool full = !folded;
            SetActive(selPanel.gameObject, full);
            bool commands = selCount > 0 || input.mode != InputController.Mode.Normal;
            SetActive(cardPanel.gameObject, full && commands);
            if (full && commands != dockExpanded)
            {
                dockExpanded = commands;
                float dockHeight = commands ? 2 * CardH + CardGap + 20 : QuickHeight;
                float right = commands ? 24 + 4 * CardW + 3 * CardGap + 20 : 12;
                selPanel.offsetMax = new Vector2(-right, 12 + dockHeight);
                typeStrip.anchoredPosition = new Vector2(typeStrip.anchoredPosition.x, 18 + dockHeight);
            }
            SetActive(armyBtn.bg.gameObject, full);
            SetActive(idleBtn.bg.gameObject, full);
            foreach (var b in groupBtns) SetActive(b.bg.gameObject, full);
            foreach (var b in touchOnlyBtns) SetActive(b.bg.gameObject, full && touch);
            if (!full) { SetActive(hintPanel.gameObject, false); SetActive(tooltipPanel.gameObject, false); }
            SetActive(slimBar.gameObject, folded);
            SetActive(hideBtn.bg.gameObject, touch && !folded);
            if (idle != lastSlimIdle) { lastSlimIdle = idle; slimIdle.SetText("Idle: " + idle); }
            slimIdle.SetOn(idle > 0);
            if (compact) topBar.offsetMax = new Vector2(-(12 + 150 + 12 + (touch ? 158 : 0)), -10);
        }

        UIKit.Btn[] touchOnlyBtns;

        (int ore, int flux, int supply, int limit, int army, int cap, int seconds)? lastResources;

        void RefreshResources(World w, Player me)
        {
            var values = (ore: Mathf.FloorToInt(me.ore), flux: Mathf.FloorToInt(me.flux), me.supplyUsed, me.SupplyLimit,
                me.armyCount, me.armyCap, seconds: Mathf.FloorToInt(w.elapsed));
            if (lastResources.HasValue && lastResources.Value == values) return;
            lastResources = values;
            bool blocked = me.supplyUsed >= me.SupplyLimit && me.SupplyLimit < Player.MaxSupply;
            int mins = values.seconds / 60, secs = values.seconds % 60;
            if (!compact)
            {
                int count = me.armyCap > 0 ? 5 : 4;
                if (meterCount != count)
                {
                    meterCount = count;
                    int slot = 0;
                    for (int i = 0; i < meterCells.Length; i++)
                    {
                        bool show = i != 3 || me.armyCap > 0;
                        meterCells[i].gameObject.SetActive(show);
                        if (!show) continue;
                        meterCells[i].anchorMin = new Vector2((float)slot / count, 0);
                        meterCells[i].anchorMax = new Vector2((float)++slot / count, 1);
                        meterCells[i].offsetMin = meterCells[i].offsetMax = Vector2.zero;
                    }
                }
                meters[0].text = values.ore.ToString();
                meters[1].text = values.flux.ToString();
                meters[2].text = me.supplyUsed + "/" + me.SupplyLimit;
                meters[2].color = blocked ? new Color(1,.52f,.44f) : UIKit.Text;
                if (me.armyCap > 0)
                {
                    meters[3].text = me.armyCount + "/" + me.armyCap;
                    meters[3].color = me.ArmyCapped ? new Color(1,.52f,.44f) : UIKit.Text;
                }
                meters[4].text = mins + ":" + secs.ToString("00");
            }
            else resourcesText.text = "<color=#80d9ff>ORE</color> " + values.ore + Gap + "<color=#a8ff80>FLUX</color> " + values.flux +
                                 Gap + (blocked ? "<color=#ff7a6b>" : "") + "SUPPLY " + me.supplyUsed + "/" + me.SupplyLimit + (blocked ? "</color>" : "") +
                                 (me.armyCap > 0 ? Gap + (me.ArmyCapped ? "<color=#ff7a6b>" : "") + "ARMY " + me.armyCount + "/" + me.armyCap + (me.ArmyCapped ? "</color>" : "") : "") +
                                 Gap + "<color=#9aa8b4>" + mins + ":" + secs.ToString("00") + "</color>";
        }

        void RefreshGame(GameManager gm)
        {
            var w = World.I;
            var me = w.local;
            var input = InputController.I;

            RefreshResources(w, me);
            if (gm.mission == null) SetActive(missionHint.gameObject, false);
            objectiveText.text = gm.mission != null ? MissionObjectiveText(gm) : gm.drill != null ? DrillObjectiveText(gm, w) : gm.InGauntletFight ? GauntletObjectiveText(gm) : gm.scenario == ScenarioId.Holdout && gm.waves != null
                ? (gm.mutation != null ? "<color=#ffd15e><b>" + gm.mutation.name + "</b></color>  " : "") + "<color=#e6eef5><b>Wave " + gm.waves.wave + " / " + gm.waves.totalWaves + "</b></color>\n" + (gm.waves.wave < gm.waves.totalWaves ? "Next wave in " + Mathf.CeilToInt(gm.waves.TimeToNext) + "s" : "Final wave") + ". Raiders left: " + gm.waves.Remaining
                : "<color=#e6eef5><b>Objective</b></color>\nDestroy every enemy structure.";

            for (int i = 0; i < messageLines.Length; i++)
            {
                var line = messageLines[i];
                if (i >= messages.Count) { line.text = ""; continue; }
                float age = Time.unscaledTime - messages[i].time;
                line.text = age > 5f ? "" : messages[i].text;
                var c = line.color; c.a = Mathf.Clamp01(5f - age); line.color = c;
            }

            RefreshMinimap(w);
            RefreshPower(w);
            SetActive(decisivePanel.gameObject, gm.pacing != null && gm.pacing.offering && gm.state == GameState.Playing);
            RefreshHorizon(gm, w);
            RefreshSpeed(gm);

            // quick buttons
            int idle = input.IdleWorkerCount();
            if (idle != lastIdle) { lastIdle = idle; idleBtn.SetText("Idle workers: " + idle); }
            idleBtn.SetOn(idle > 0);
            for (int i = 0; i < 5; i++)
            {
                int n = input.groups[i].Count;
                groupBtns[i].sub.text = n > 0 ? n.ToString() : "";
                groupBtns[i].SetEnabled(n > 0 || gm.touchMode && input.setGroupArmed);
            }
            bool touch = gm.touchMode;

            setBtn.SetOn(input.setGroupArmed);
            boxBtn.SetOn(input.boxArmed);
            armyBtn.key.text = touch ? "" : "F2";
            idleBtn.key.text = touch ? "" : "F1";

            RefreshFold(w, input, touch, idle);
            RefreshTypeRow(w, !folded);
            if (folded) return;
            RefreshCommandCard(input, touch);
            RefreshSelection(w, input, touch);
        }

        void RefreshCommandCard(InputController input, bool touch)
        {
            // rebuild the buttons only when the selection, mode or resources change, or every quarter second for cooldowns and queues
            int sig = CardSignature(input);
            cardTimer -= Time.unscaledDeltaTime;
            if (sig != cardSig || cardTimer <= 0f) { cardData = CommandCard.Build(); cardSig = sig; cardTimer = 0.25f; }
            var me = World.I.local;
            for (int i = 0; i < 8; i++)
            {
                var b = cardBtns[i];
                if (i >= cardData.Count)
                {
                    b.SetText(""); b.sub.text = ""; b.key.text = ""; b.icon.enabled = false;
                    b.SetOn(false); b.SetEnabled(true); b.button.interactable = false;
                    b.bg.color = new Color(1, 1, 1, 0.03f);
                    continue;
                }
                var d = cardData[i];
                b.button.interactable = true;
                b.SetOn(d.active);
                b.SetEnabled(d.enabled);
                Sprite icon = d.unit != null ? Portraits.For(d.unit, me.color) : d.building != null ? Portraits.For(d.building, me.color) : FrontierUI.OrderSymbol(d.label);
                b.icon.color = d.unit == null && d.building == null ? UIKit.Accent : Color.white;
                b.icon.sprite = icon; b.icon.enabled = icon != null;
                // with an icon the name goes small at the bottom and the cost replaces the sub line
                b.SetText(d.label);
                b.label.alignment = icon != null ? TextAnchor.LowerCenter : TextAnchor.MiddleCenter;
                b.label.rectTransform.Stretch(4, 4, icon != null ? 60 : 4, icon != null ? 22 : 24);
                b.sub.text = d.sub ?? "";
                b.key.text = d.key != KeyCode.None && !touch ? d.KeyLabel : "";
            }

            // placement or attack hint, otherwise the hovered button's tooltip
            string hint = null;
            if (input.mode == InputController.Mode.Placing && input.mooring != null)
                hint = "Mooring the " + input.mooring.def.name + (touch ? ". Drag the outline onto open ground and lift." : ". Left-click open ground.");
            else if (input.mode == InputController.Mode.Placing && input.placingDef != null)
                hint = "Placing " + input.placingDef.name + (touch ? ". Drag the outline and lift to build." : ". Left-click to build, Shift for more.");
            else if (input.mode == InputController.Mode.AttackTarget)
                hint = touch ? "Tap the ground to attack-move." : "Left-click to attack-move.";
            else if (input.mode == InputController.Mode.AbilityTarget && input.targetingAbility != null)
                hint = InputController.AbilityHint(input.targetingAbility, touch);
            SetActive(hintPanel.gameObject, hint != null);
            if (hint != null) hintText.text = hint;

            string tip = null;
            if (!touch && hoveredCard >= 0 && hoveredCard < cardData.Count)
            {
                var d = cardData[hoveredCard];
                tip = "<b>" + d.label + "</b>  " + d.tooltip + (d.enabled ? "" : "  <color=#ff8a80>(" + d.disabledReason + ")</color>");
            }
            SetActive(tooltipPanel.gameObject, tip != null);
            if (tip != null)
            {
                tooltipText.text = tip;
                tooltipPanel.anchoredPosition = new Vector2(-12, 12 + 2 * CardH + CardGap + 20 + 8 + (hint != null ? 100 : 0));
            }
        }

        void RefreshSelection(World w, InputController input, bool touch)
        {
            var sel = w.selection;
            SetActive(emptyText.gameObject, sel.Count == 0);
            SetActive(singleView.gameObject, sel.Count == 1);
            SetActive(multiView.gameObject, sel.Count > 1);
            moreText.text = "";
            if (sel.Count == 0)
            {
                emptyText.text = touch
                    ? "Tap a unit or structure to select it. Long-press a unit to select all of that type on screen."
                    : "Click a unit or structure to select it, or drag a box around units. Right-click to give orders.";
                return;
            }
            if (sel.Count == 1) { RefreshSingle(sel[0], w, touch); return; }

            var r = multiView.rect;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((r.width + 6) / (TileSize + 6)));
            int rows = Mathf.Max(1, Mathf.FloorToInt((r.height + 6) / (TileSize + 6)));
            int max = perRow * rows;
            while (tiles.Count < Mathf.Min(sel.Count, max))
            {
                int k = tiles.Count;
                var b = UIKit.Button(multiView, "Tile " + k, "", () => { if (k < tileEntities.Count && tileEntities[k] != null) InputController.I.Select(tileEntities[k]); }, 16, true);
                b.icon.rectTransform.Stretch(4, 4, 4, 12);
                var hp = UIKit.Bar(b.bg.transform, "HP", Color.green, out var back);
                back.rectTransform.anchorMin = new Vector2(0, 0); back.rectTransform.anchorMax = new Vector2(1, 0);
                back.rectTransform.pivot = new Vector2(0.5f, 0);
                back.rectTransform.offsetMin = new Vector2(5, 4); back.rectTransform.offsetMax = new Vector2(-5, 10);
                tiles.Add((b, hp));
            }
            tileEntities.Clear();
            for (int i = 0; i < tiles.Count; i++)
            {
                var (b, hp) = tiles[i];
                bool show = i < sel.Count && i < max;
                SetActive(b.bg.gameObject, show);
                if (!show) continue;
                var e = sel[i];
                tileEntities.Add(e);
                b.Rt.Place(new Vector2(0, 1), new Vector2(TileSize, TileSize), new Vector2((i % perRow) * (TileSize + 6), -(i / perRow) * (TileSize + 6)));
                var icon = Portraits.For(e);
                b.icon.sprite = icon; b.icon.enabled = icon != null;
                b.SetText(icon != null ? "" : (e.DisplayName.Length > 6 ? e.DisplayName.Substring(0, 6) : e.DisplayName));
                float frac = e.hp / e.maxHp;
                hp.fillAmount = frac;
                hp.color = Color.Lerp(new Color(1f, 0.3f, 0.3f), new Color(0.3f, 1f, 0.45f), frac);
            }
            if (sel.Count > max) moreText.text = "+" + (sel.Count - max) + " more";
        }

        void RefreshSingle(Entity e, World w, bool touch)
        {
            bool mine = e.owner == w.local;
            bool ally = !mine && w.local != null && w.local.IsAlly(e.owner);
            selName.text = e.DisplayName + (mine ? "" : ally ? "  <color=#80c8ff><size=22>ally</size></color>" : "  <color=#ff8a80><size=22>enemy</size></color>");
            selHealth.text = "Health " + Mathf.CeilToInt(e.hp) + " / " + Mathf.CeilToInt(e.maxHp) + "     Armor " + e.armor;
            float frac = e.hp / e.maxHp;
            selHpFill.fillAmount = frac;
            selHpFill.color = Color.Lerp(new Color(1f, 0.3f, 0.3f), new Color(0.3f, 1f, 0.45f), frac);
            var icon = Portraits.For(e);
            selIcon.sprite = icon; selIcon.enabled = icon != null;
            selStats.text = selState.text = selDesc.text = "";
            SetActive(queueRow.gameObject, false);

            if (e is Unit u)
            {
                if (!u.def.CanFight)
                    selStats.text = "No weapon     " + u.def.aura + " " + RoundStat(u.def.aura == AuraKind.Mend ? u.def.auraAmount : u.def.auraAmount * 100f) + (u.def.aura == AuraKind.Mend ? "/s" : "%") + " within " + u.def.auraRadius + (u.def.auraFieldOnly ? " in a field" : "") + "     Speed " + u.def.speed;
                else selStats.text = "Damage " + RoundStat(u.Damage) + (u.def.hasBonus ? " (+" + RoundStat(u.BonusDamage) + " vs " + u.def.bonusVs.ToString().ToLower() + ")" : "") + "     Range " + u.Range + "     Speed " + u.def.speed;
                if (!u.IsWorker && (u.owner.WeaponLevel > 0 || u.owner.ArmorLevel > 0))
                    selStats.text += "     <color=#ffd27a>Weapons " + u.owner.WeaponLevel + "  Armour " + u.owner.ArmorLevel + "</color>";
                if (mine)
                {
                    string state = OrderText(u);
                    if (u.Anchored) state += "     Braced";
                    if (u.Overclocked) state += "     Overclocked";
                    if (u.Phased) state += "     In the Seam";
                    else if (u.InField) state += "     In a resonance field";
                    if (u.Stunned) state += "     Stunned";
                    else if (u.Slowed) state += "     Slowed";
                    if (u.Ability != null) state += "     " + u.Ability.name + ": " + AbilityRules.CooldownLabel(u.Ability, u.AbilityCooldownLeft, u.Anchored);
                    if (u.carry > 0) state += "     Carrying " + u.carry + " " + u.carryType.ToString().ToLower();
                    selState.text = state;
                }
                selDesc.text = u.def.description;
            }
            else if (e is Building b)
            {
                if (!b.complete)
                {
                    selStats.text = "Under construction: " + Mathf.FloorToInt(b.progress * 100f) + "%" + (mine ? ". A worker must stay to finish it." : "");
                    return;
                }
                selStats.text = b.def.description + (b.def.supplyProvided > 0 ? "  (+" + b.def.supplyProvided + " supply)" : "");
                if (mine && b.queue.Count > 0)
                {
                    SetActive(queueRow.gameObject, true);
                    int fit = Mathf.Clamp(Mathf.FloorToInt((queueRow.rect.width + 6) / QueueStep), 1, queueBtns.Length);
                    for (int i = 0; i < queueBtns.Length; i++)
                    {
                        var qb = queueBtns[i];
                        bool show = i < b.queue.Count && i < fit;
                        SetActive(qb.bg.gameObject, show);
                        if (!show) continue;
                        var qd = b.queue[i];
                        var qi = Portraits.For(qd, b.owner.color);
                        qb.icon.sprite = qi; qb.icon.enabled = qi != null;
                        qb.SetText(i == 0 ? Mathf.FloorToInt(b.ProductionFraction * 100f) + "%" : (qi != null ? "" : qd.name));
                        qb.SetOn(i == 0);
                    }
                    var qkey = (b.queue.Count > fit ? b.queue.Count - fit : 0, touch);
                    if (qkey != queueLabelFor || queueLabel.text.Length == 0)
                    {
                        queueLabelFor = qkey;
                        queueLabel.text = "Training" + (qkey.Item1 > 0 ? " (+" + qkey.Item1 + " more)" : "") +
                                          "<color=#6f7d88>   " + (touch ? "Tap" : "Click") + " the queue to cancel the last unit.</color>";
                    }
                }
                if (b.Adrift)
                    selState.text = mine ? "Adrift: work paused. " + (touch ? "Tap the ground to move it; Moor to settle." : "Right-click to move it; Moor (" + MooringTuning.MoorHotkey + ") to settle.") : "Adrift";
                else if (b.Settling)
                    selState.text = "Settling: works again in " + Mathf.CeilToInt(b.SettleLeft) + "s";
                else if (mine && b.IsGate)
                    selState.text = b.GatePartner == null ? "Build a second Gate Anchor to link them." :
                                    b.GateCooldownLeft > 0f ? "Linked. Recharging: " + b.GateCooldownLeft.ToString("0.0") + "s" : "Linked. " + (touch ? "Tap it with units selected to send them through." : "Right-click it with units selected to send them through.");
                else if (mine && b.Researching)
                    selState.text = "Researching " + b.research.name + " " + b.ResearchLevel + ": " + Mathf.FloorToInt(b.ResearchFraction * 100f) + "%";
                else if (mine && b.IsResearchBuilding && b.queue.Count == 0)
                    selState.text = "Weapons " + b.owner.WeaponLevel + "/" + b.owner.faction.weapons.MaxLevel + "   Armour " + b.owner.ArmorLevel + "/" + b.owner.faction.armor.MaxLevel + ". Research upgrades here.";
                else if (mine && b.def.trains.Count > 0 && b.queue.Count == 0)
                    selState.text = b.hasRally ? "Rally point set. New units go there." : (touch ? "Tap the ground to set a rally point." : "Right-click the ground to set a rally point.");
            }
        }

        /// <summary>The order line of the selection panel (public for tests).</summary>
        public static string OrderText(Unit u)
        {
            if (u.InGate) return "In the gate";   // an order given meanwhile is kept and runs once it is out
            switch (u.order)
            {
                case OrderType.Move: return "Moving";
                case OrderType.AttackMove: return u.target != null ? "Fighting" : "Attack-moving";
                case OrderType.Attack: return "Attacking " + (u.target != null ? u.target.DisplayName : "");
                case OrderType.Gather: return "Gathering " + (u.gatherNode != null ? u.gatherNode.type.ToString().ToLower() : "");
                case OrderType.ReturnCargo: return "Returning cargo";
                case OrderType.Build: return "Building " + (u.buildTarget != null ? u.buildTarget.def.name : "");
                case OrderType.Hold: return "Holding position";
                case OrderType.Ability: return "Moving to use " + (u.Ability != null ? u.Ability.name : "ability");
                case OrderType.Transit: return "Heading for the Gate Anchor";
                default: return "Idle";
            }
        }

        // ---------- World overlays: health bars and the selection box ----------

        readonly List<(Image back, Image fill)> bars = new List<(Image, Image)>();
        int barCount;
        Image boxFill, boxEdge;

        void RefreshWorldOverlays(World w)
        {
            var cam = CameraRig.I.cam;
            barCount = 0;
            foreach (var u in w.units)
            {
                if (!u.alive || !u.visibleToLocal) continue;
                bool sel = w.selection.Contains(u);
                if (!sel && u.hp >= u.maxHp - 0.5f) continue;
                Bar(cam, u.Pos + Vector3.up * (u.def.Height + 0.45f), Mathf.Clamp(u.radius * 80f, 40f, 96f), u.hp / u.maxHp, SideColor(u.owner, w.local));
            }
            foreach (var b in w.buildings)
            {
                if (!b.alive || !b.visibleToLocal) continue;
                bool sel = w.selection.Contains(b);
                Vector3 top = b.Center + Vector3.up * (b.def.height + 0.6f);
                float width = b.def.size * 26f;
                if (sel || b.hp < b.maxHp - 0.5f) Bar(cam, top, width, b.hp / b.maxHp, SideColor(b.owner, w.local));
                if (!b.complete) Bar(cam, top + Vector3.up * 0.55f, width, b.progress, new Color(0.4f, 0.7f, 1f));
                else if (b.Producing && b.owner == w.local) Bar(cam, top + Vector3.up * 0.55f, width, b.ProductionFraction, UIKit.Gold);
                if (b.complete && b.Researching && b.owner == w.local) Bar(cam, top + Vector3.up * (b.Producing ? 1.1f : 0.55f), width, b.ResearchFraction, new Color(0.75f, 0.5f, 1f));
            }
            for (int i = barCount; i < bars.Count; i++) SetActive(bars[i].back.gameObject, false);

            var input = InputController.I;
            if (boxFill == null)
            {
                boxFill = UIKit.Image(worldRoot, "Box", new Color(0.3f, 1f, 0.45f, 0.12f));
                boxEdge = UIKit.Image(boxFill.transform, "Edge", new Color(0.3f, 1f, 0.45f, 0.9f), false, UIKit.Frame);
                boxEdge.rectTransform.Stretch();
                boxFill.rectTransform.anchorMin = boxFill.rectTransform.anchorMax = boxFill.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }
            bool boxing = input != null && input.IsBoxing;
            SetActive(boxFill.gameObject, boxing);
            if (boxing)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(worldRoot, input.BoxStart, null, out var a);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(worldRoot, input.BoxEnd, null, out var b);
                boxFill.rectTransform.anchoredPosition = (a + b) * 0.5f;
                boxFill.rectTransform.sizeDelta = new Vector2(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
            }
        }

        void Bar(Camera cam, Vector3 world, float width, float frac, Color c)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0 || sp.x < -100 || sp.y < -100 || sp.x > Screen.width + 100 || sp.y > Screen.height + 100) return;
            if (barCount >= bars.Count)
            {
                var fill = UIKit.Bar(worldRoot, "Bar", c, out var back);
                back.rectTransform.anchorMin = back.rectTransform.anchorMax = back.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                bars.Add((back, fill));
            }
            var (bk, fl) = bars[barCount++];
            SetActive(bk.gameObject, true);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(worldRoot, sp, null, out var local);
            bk.rectTransform.anchoredPosition = local;
            bk.rectTransform.sizeDelta = new Vector2(width, 7);
            fl.fillAmount = Mathf.Clamp01(frac);
            fl.color = c;
        }

        // ---------- Opening doctrine (Civ report, feature E) ----------

        GameObject doctrineScreen;

        void BuildDoctrine()
        {
            var gm = GameManager.I;
            var backdrop = UIKit.Image(canvas.transform, "Doctrine", new Color(0, 0, 0, 0.55f), true);
            backdrop.rectTransform.Stretch();
            doctrineScreen = backdrop.gameObject;
            var p = UIKit.Panel(backdrop.transform, "Panel");
            p.Place(new Vector2(0.5f, 0.5f), new Vector2(1200, 470), Vector2.zero);
            var title = UIKit.Label(p, "Title", "CHOOSE YOUR DOCTRINE", 40, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold).Disp();
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1100, 56), new Vector2(0, -24));
            float w = (1200f - 40f - 2 * 20f) / 3f;
            for (int i = 0; i < Doctrines.Cards.Length; i++)
            {
                var d = Doctrines.Cards[i];
                var card = BigChoice(p, Doctrines.Name(d), Doctrines.Describe(d), new Vector2(20 + i * (w + 20), -100), w, 250, () => gm.PickDoctrine(d));
                card.sub.fontSize = 22;
                BestFit(card.sub, 14);
            }
            var skip = UIKit.Button(p, "Skip", "No doctrine", () => gm.PickDoctrine(Doctrine.None), 24);
            skip.Rt.Place(new Vector2(0.5f, 0), new Vector2(300, UIKit.MinTouch), new Vector2(0, 16));
            doctrineScreen.SetActive(false);
        }

        // ---------- Pause ----------

        UIKit.Btn pauseTouchBtn, pauseGfxBtn, pauseRestart;
        Text pauseHelp;

        void BuildPause()
        {
            var gm = GameManager.I;
            var backdrop = UIKit.Image(canvas.transform, "Pause", new Color(0, 0, 0, 0.62f), true);
            backdrop.rectTransform.Stretch();
            pause = backdrop.gameObject;
            var safe = UIKit.Rect("Safe", backdrop.transform).Stretch();
            safe.gameObject.AddComponent<SafeAreaFit>();
            var p = UIKit.Panel(UIKit.Scroller(safe, 920f), "Panel");
            p.Place(new Vector2(0.5f, 1f), new Vector2(1500, 900), new Vector2(0, -10));
            var t = UIKit.Label(p, "Title", "PAUSED", 56, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold).Disp();
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(560, 70), new Vector2(40, -30));
            float y = -120f, w = 560f;
            var resume = UIKit.Button(p, "Resume", "Resume", gm.Resume, 30);
            resume.Rt.Place(new Vector2(0, 1), new Vector2(w, 90), new Vector2(40, y)); resume.SetOn(true); y -= 100;
            pauseRestart = UIKit.Button(p, "Restart", "Restart scenario", () => { if (gm.InGauntletFight) gm.QuitToMenu(); else gm.StartGame(); }, 30);
            var restart = pauseRestart;
            restart.Rt.Place(new Vector2(0, 1), new Vector2(w, 90), new Vector2(40, y)); y -= 100;
            pauseTouchBtn = UIKit.Button(p, "Touch", "Touch controls", () => { gm.touchMode = !gm.touchMode; InputController.I.CancelMode(); }, 30);
            pauseTouchBtn.Rt.Place(new Vector2(0, 1), new Vector2(w * 0.5f - 5, 90), new Vector2(40, y));
            pauseGfxBtn = UIKit.Button(p, "Graphics", "Graphics", CycleGraphics, 26);
            pauseGfxBtn.Rt.Place(new Vector2(0, 1), new Vector2(w * 0.5f - 5, 90), new Vector2(40 + w * 0.5f + 5, y)); y -= 100;
            var quit = UIKit.Button(p, "Quit", "Quit to menu", gm.QuitToMenu, 30);
            quit.Rt.Place(new Vector2(0, 1), new Vector2(w, 90), new Vector2(40, y)); y -= 120;
            var audioHeader = UIKit.Label(p, "AudioHeader", "AUDIO", 22, UIKit.Gold, TextAnchor.LowerLeft, FontStyle.Bold);
            audioHeader.rectTransform.Place(new Vector2(0, 1), new Vector2(w, 34), new Vector2(40, y)); y -= 44;
            foreach (var (name, get, set) in new (string, System.Func<float>, UnityEngine.Events.UnityAction<float>)[]
                     { ("Master", () => Audio.Master, v => Audio.Master = v), ("Music", () => Audio.MusicVol, v => Audio.MusicVol = v), ("Effects", () => Audio.EffectsVol, v => Audio.EffectsVol = v) })
            {
                var s = VolumeSlider(p, name, get, set);
                ((RectTransform)s.transform.parent).Place(new Vector2(0, 1), new Vector2(w, 60), new Vector2(40, y));
                y -= 64;
            }
            pauseHelp = UIKit.Label(p, "Help", "", 22, UIKit.TextDim);
            pauseHelp.rectTransform.Stretch(660, 40, 120, 150);
            BuildPauseSave(p);
            pause.SetActive(false);
        }

        void RefreshPause(GameManager gm)
        {
            pauseTouchBtn.SetText("Touch controls: " + (gm.touchMode ? "on" : "off"));
            pauseRestart.SetText(gm.InGauntletFight ? "Give up the fight (ends the run)" : "Restart scenario");
            pauseTouchBtn.SetOn(gm.touchMode);
            pauseGfxBtn.SetText(GraphicsLabel());
            var ht = HelpText(gm.touchMode);
            if (!ReferenceEquals(pauseHelp.text, ht)) pauseHelp.text = ht;
        }

        // ---------- End ----------

        Text endTitle, endDetail, endStats;

        void BuildEnd()
        {
            var gm = GameManager.I;
            var backdrop = UIKit.Image(canvas.transform, "End", new Color(0, 0, 0, 0.66f), true);
            backdrop.rectTransform.Stretch();
            end = backdrop.gameObject;
            var p = UIKit.Panel(backdrop.transform, "Panel");
            p.Place(new Vector2(0.5f, 0.5f), new Vector2(900, 640), Vector2.zero);
            endTitle = UIKit.Label(p, "Title", "", 80, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold).Disp();
            endTitle.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(840, 100), new Vector2(0, -40));
            endDetail = UIKit.Label(p, "Detail", "", 28, UIKit.Text, TextAnchor.UpperCenter);
            endDetail.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(840, 40), new Vector2(0, -150));
            endStats = UIKit.Label(p, "Stats", "", 24, UIKit.TextDim, TextAnchor.UpperCenter);
            endStats.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(840, 120), new Vector2(0, -210));
            endStats.lineSpacing = 1.2f;
            endNext = UIKit.Label(p, "Next Up", "", 24, UIKit.Gold, TextAnchor.UpperCenter);
            endNext.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(840, 100), new Vector2(0, -340));
            endNext.lineSpacing = 1.1f;
            BestFit(endNext, 14);
            endAgain = UIKit.Button(p, "Again", "Play again", () => { if (gm.InGauntletFight) gm.QuitToMenu(); else if (gm.drill != null) gm.StartDrill(gm.drill); else if (gm.mutation != null) gm.StartMutation(gm.mutation, gm.mutationWeek); else gm.StartGame(); }, 30);
            var again = endAgain;
            again.Rt.Place(new Vector2(0.5f, 0), new Vector2(270, 90), new Vector2(-280, 40)); again.SetOn(true);
            endCheckpoint = UIKit.Button(p, "Checkpoint", "From checkpoint", () => gm.RetryFromCheckpoint(), 28);
            endCheckpoint.Rt.Place(new Vector2(0.5f, 0), new Vector2(270, 90), new Vector2(0, 40));
            BestFit(endCheckpoint.label, 14);
            var back = UIKit.Button(p, "Back", "Back to menu", gm.QuitToMenu, 30);
            back.Rt.Place(new Vector2(0.5f, 0), new Vector2(270, 90), new Vector2(280, 40));
            end.SetActive(false);
        }

        UIKit.Btn endCheckpoint, endAgain;
        string endCheckpointFor;

        Text endNext;
        string endNextShown;

        void RefreshEnd(GameManager gm)
        {
            if (endNextShown != gm.endTitle + gm.endDetail)
            {
                endNextShown = gm.endTitle + gm.endDetail;
                var next = NextUp.AfterMatch(gm.Progress, System.DateTime.UtcNow, gm.mutation, gm.mutationWeek);
                endNext.text = next.next + "\n<color=#9aa8b4>" + next.chapter + "   ·   " + next.weekly + "</color>";
            }
            var w = World.I;
            var me = w != null ? w.local : null;
            endTitle.text = gm.endTitle.ToUpperInvariant();
            endTitle.color = gm.won ? new Color(0.55f, 1f, 0.65f) : new Color(1f, 0.55f, 0.5f);
            endDetail.text = gm.endDetail;
            bool cp = !gm.won && gm.HasCheckpoint && !gm.InGauntletFight;
            endAgain.SetText(gm.InGauntletFight ? "To the Gauntlet" : "Play again");
            SetActive(endCheckpoint.bg.gameObject, cp);
            if (cp && !ReferenceEquals(endCheckpointFor, gm.checkpointStep)) { endCheckpointFor = gm.checkpointStep; endCheckpoint.SetText("From checkpoint (" + gm.checkpointStep + ")"); }
            if (me != null)
            {
                int mins = Mathf.FloorToInt(w.elapsed / 60f), secs = Mathf.FloorToInt(w.elapsed % 60f);
                endStats.text = "Time " + mins + ":" + secs.ToString("00") +
                                "\nUnits built " + me.unitsBuilt + "     Units lost " + me.unitsLost + "     Kills " + me.kills +
                                "\nOre gathered " + Mathf.FloorToInt(me.oreGathered) + "     Flux gathered " + Mathf.FloorToInt(me.fluxGathered);
            }
        }
    }

    /// <summary>Minimap input: left button or a finger moves the camera, right-click sends the selected units.</summary>
    public class MinimapView : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public HUD hud;

        public void OnPointerDown(PointerEventData e) => Handle(e, true);
        public void OnDrag(PointerEventData e) => Handle(e, false);

        void Handle(PointerEventData e, bool down)
        {
            if (World.I == null || !hud.ScreenToMinimap(e.position, e.pressEventCamera, out var n)) return;
            var world = hud.MinimapToWorld(n);
            if (e.button == PointerEventData.InputButton.Left) CameraRig.I.JumpTo(world);
            else if (e.button == PointerEventData.InputButton.Right && down) InputController.I.MoveOrderToWorld(world, false);
        }
    }
}
