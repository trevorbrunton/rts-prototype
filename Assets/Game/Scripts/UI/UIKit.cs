using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RTS.UI
{
    /// <summary>
    /// Small helpers that build the uGUI interface in code: panels, labels, buttons, bars and sliders,
    /// all in one dark translucent sci-fi style with a single accent colour.
    /// Sizes are in canvas units (reference 1920x1080).
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Accent = new Color(0.57f, 0.88f, 0.82f);
        public static readonly Color PanelFill = new Color(0.044f, 0.070f, 0.083f, 0.94f);
        public static readonly Color PanelEdge = new Color(0.58f, 0.67f, 0.66f, 0.34f);
        public static readonly Color ButtonFill = new Color(0.10f, 0.15f, 0.17f, 0.97f);
        public static readonly Color ButtonOn = new Color(0.16f, 0.29f, 0.29f, 0.99f);
        public static readonly Color Text = new Color(0.9f, 0.94f, 0.97f);
        public static readonly Color TextDim = new Color(0.62f, 0.7f, 0.76f);
        public static readonly Color Gold = new Color(0.99f, 0.73f, 0.38f);

        /// <summary>Smallest touch target in canvas units. With the touch reference resolution this is about 44 pt.</summary>
        public const float MinTouch = 84f;

        static Font font;
        static Sprite fill, frame, round, plate, seam;

        static Font display;

        /// <summary>Body text: a plain, readable sans (Resources/Fonts/Body when present, else Unity's built-in font).</summary>
        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.Load<Font>("Fonts/Body");
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        /// <summary>Big titles and section headers only: Kenney Future (all capitals; its K and X are too stylised for small labels).</summary>
        public static Font DisplayFont
        {
            get
            {
                if (display != null) return display;
                display = Resources.Load<Font>("Fonts/Display");
                if (display == null) display = Font;
                return display;
            }
        }

        public static Text Disp(this Text t)
        {
            t.font = DisplayFont;
            if (DisplayFont != Font) t.fontStyle = FontStyle.Normal;
            return t;
        }

        /// <summary>Plain white sprite, tinted by Image.color.</summary>
        public static Sprite Fill => fill != null ? fill : fill = MakeSprite(8, 0, false);

        /// <summary>Two-pixel edge with a clear middle, nine-sliced so edges stay crisp at any size.</summary>
        public static Sprite Frame => frame != null ? frame : frame = MakeSprite(16, 2, true);

        /// <summary>Soft round dot for minimap markers and decorations.</summary>
        public static Sprite Round
        {
            get
            {
                if (round != null) return round;
                const int n = 32;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                        t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 8f)));
                    }
                t.Apply();
                return round = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        static Sprite MakeSprite(int n, int edge, bool hollow)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool onEdge = x < edge || y < edge || x >= n - edge || y >= n - edge;
                    t.SetPixel(x, y, new Color(1, 1, 1, hollow ? (onEdge ? 1f : 0f) : 1f));
                }
            t.Apply();
            int b = Mathf.Max(edge + 1, 2);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        // Nine-sliced panel skin. The bevel and corner cuts keep their size on both a card and a full-width dock.
        static Sprite Plate(bool outline)
        {
            var cached = outline ? seam : plate;
            if (cached != null) return cached;
            const int size = 32, border = 9;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int cut = Mathf.Min(x + size - 1 - y, size - 1 - x + y) - 6;
                    int edge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    float v = Mathf.Lerp(.79f, 1f, y / (size - 1f));
                    float a = cut < 0 || (outline && cut > 1 && edge > 0) ? 0f : 1f;
                    tex.SetPixel(x, y, new Color(v, v, v, a));
                }
            tex.Apply(false, true);
            cached = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f,.5f), 100f, 0,
                SpriteMeshType.FullRect, Vector4.one * border);
            if (outline) seam = cached; else plate = cached;
            return cached;
        }

        // ---------- Layout ----------

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Anchors at a corner or edge (anchor 0..1 on each axis) with a pixel size and offset from that anchor.</summary>
        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 size, Vector2 offset)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = offset;
            return rt;
        }

        /// <summary>A row across the full width of its parent (less left and right insets), at a fixed height and offset from the top.</summary>
        public static RectTransform TopRow(this RectTransform rt, float y, float height, float left = 30, float right = 30)
        {
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(-(left + right), height);
            rt.anchoredPosition = new Vector2((left - right) * 0.5f, y);
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float left = 0, float right = 0, float top = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static Image Image(Transform parent, string name, Color c, bool raycast = false, Sprite sprite = null)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite ?? Fill;
            img.type = sprite == Frame ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = c;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>A dark translucent panel with a thin accent edge. Panels block world input under them.</summary>
        public static RectTransform Panel(Transform parent, string name, bool edge = true)
        {
            var img = Image(parent, name, PanelFill, true, Plate(false));
            img.type = UnityEngine.UI.Image.Type.Sliced;
            if (edge)
            {
                var f = Image(img.transform, "Edge", PanelEdge, false, Plate(true));
                f.type = UnityEngine.UI.Image.Type.Sliced;
                f.rectTransform.Stretch();
            }
            return img.rectTransform;
        }

        public static Text Label(Transform parent, string name, string text, int size, Color c, TextAnchor align = TextAnchor.UpperLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = c;
            t.alignment = align;
            t.text = text;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public class Btn
        {
            public Button button;
            public Image bg, icon, edge;
            public Text label, sub, key;
            public bool on;
            public RectTransform Rt => (RectTransform)button.transform;

            public void SetOn(bool v)
            {
                on = v;
                bg.color = v ? ButtonOn : ButtonFill;
                edge.color = v ? Accent : new Color(1, 1, 1, 0.20f);
            }

            public void SetEnabled(bool v)
            {
                var g = button.GetComponent<CanvasGroup>();
                g.alpha = v ? 1f : 0.45f;
            }

            public void SetText(string text) { if (label.text != text) label.text = text; }
        }

        /// <summary>A button with a main label, an optional second line, a hotkey corner and an optional icon.</summary>
        public static Btn Button(Transform parent, string name, string text, UnityAction onClick, int fontSize = 26, bool withIcon = false, bool clickSound = true)
        {
            var b = new Btn();
            b.bg = Image(parent, name, ButtonFill, true, Plate(false));
            b.bg.type = UnityEngine.UI.Image.Type.Sliced;
            b.button = b.bg.gameObject.AddComponent<Button>();
            b.bg.gameObject.AddComponent<CanvasGroup>();
            var colors = b.button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.selectedColor = Color.white;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.06f;
            b.button.colors = colors;
            b.button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) b.button.onClick.AddListener(() => { if (clickSound) Audio.UI(); onClick(); });

            b.edge = Image(b.bg.transform, "Edge", new Color(1, 1, 1, 0.20f), false, Plate(true));
            b.edge.type = UnityEngine.UI.Image.Type.Sliced;
            b.edge.rectTransform.Stretch();
            if (withIcon)
            {
                b.icon = Image(b.bg.transform, "Icon", Color.white);
                b.icon.preserveAspect = true;
                b.icon.rectTransform.Stretch(8, 8, 8, 34);
                b.icon.enabled = false;
            }
            b.label = Label(b.bg.transform, "Label", text, fontSize, Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            b.label.rectTransform.Stretch(6, 6, 4, 4);
            b.label.resizeTextForBestFit = true;
            b.label.resizeTextMinSize = Mathf.Max(12, fontSize / 2);
            b.label.resizeTextMaxSize = fontSize;
            b.sub = Label(b.bg.transform, "Sub", "", Mathf.RoundToInt(fontSize * 0.7f), TextDim, TextAnchor.LowerCenter);
            b.sub.rectTransform.Stretch(4, 4, 4, 4);
            b.key = Label(b.bg.transform, "Key", "", 18, Gold, TextAnchor.UpperLeft, FontStyle.Bold);
            b.key.rectTransform.Stretch(7, 4, 4, 4);
            return b;
        }

        public static Slider Slider(Transform parent, string name, string title, float value, UnityAction<float> onChange)
        {
            var row = Rect(name, parent);
            var t = Label(row, "Title", title, 24, Text, TextAnchor.MiddleLeft);
            t.rectTransform.anchorMin = new Vector2(0, 0); t.rectTransform.anchorMax = new Vector2(0.32f, 1);
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;

            var area = Rect("Slider", row);
            area.anchorMin = new Vector2(0.34f, 0); area.anchorMax = new Vector2(1, 1);
            area.offsetMin = area.offsetMax = Vector2.zero;
            var bg = Image(area, "Track", new Color(1, 1, 1, 0.12f), true);
            bg.rectTransform.anchorMin = new Vector2(0, 0.5f); bg.rectTransform.anchorMax = new Vector2(1, 0.5f);
            bg.rectTransform.sizeDelta = new Vector2(0, 10);
            var fillArea = Rect("Fill Area", area);
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f);
            fillArea.sizeDelta = new Vector2(0, 10); fillArea.anchoredPosition = Vector2.zero;
            var fillImg = Image(fillArea, "Fill", Accent);
            fillImg.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Rect("Handle Area", area);
            handleArea.anchorMin = new Vector2(0, 0.5f); handleArea.anchorMax = new Vector2(1, 0.5f);
            handleArea.offsetMin = new Vector2(18, 0); handleArea.offsetMax = new Vector2(-18, 0);
            var handle = Image(handleArea, "Handle", Color.white, true, Round);
            handle.rectTransform.sizeDelta = new Vector2(40, 40);

            var s = area.gameObject.AddComponent<Slider>();
            s.fillRect = fillImg.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = 0; s.maxValue = 1;
            s.value = value;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            s.onValueChanged.AddListener(onChange);
            return s;
        }

        /// <summary>
        /// A full-size scroll area for screens taller than a phone in landscape: content of the given height
        /// sits centred when it fits and can be dragged up and down when it doesn't. Returns the content rect.
        /// </summary>
        public static RectTransform Scroller(Transform parent, float contentHeight)
        {
            var view = Rect("Viewport", parent).Stretch();
            var bg = view.gameObject.AddComponent<Image>();
            bg.color = new Color(0, 0, 0, 0);        // catches drags on empty space
            view.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = new Vector2(0, contentHeight);
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.content = content; sr.viewport = view;
            sr.horizontal = false; sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 40f;
            view.gameObject.AddComponent<CenterWhenFits>().Init(content, view, contentHeight);
            return content;
        }

        /// <summary>Thin bar with a dark back: health, progress.</summary>
        public static Image Bar(Transform parent, string name, Color c, out Image back)
        {
            back = Image(parent, name, new Color(0, 0, 0, 0.75f));
            var fillImg = Image(back.transform, "Fill", c);
            fillImg.type = UnityEngine.UI.Image.Type.Filled;
            fillImg.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            fillImg.rectTransform.Stretch(1, 1, 1, 1);
            return fillImg;
        }

        public static void AddHover(GameObject go, System.Action enter, System.Action exit)
        {
            var et = go.AddComponent<EventTrigger>();
            var e1 = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            e1.callback.AddListener(_ => enter());
            var e2 = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            e2.callback.AddListener(_ => exit());
            et.triggers.Add(e1); et.triggers.Add(e2);
        }
    }

    /// <summary>Centres scroll content vertically when the screen is tall enough, so desktop screens look unchanged.</summary>
    public class CenterWhenFits : MonoBehaviour
    {
        RectTransform content, view;
        float height;
        ScrollRect sr;

        public void Init(RectTransform c, RectTransform v, float h) { content = c; view = v; height = h; sr = GetComponent<ScrollRect>(); }

        void LateUpdate()
        {
            float vh = view.rect.height;
            bool fits = vh >= height;
            sr.vertical = !fits;
            if (fits) content.anchoredPosition = new Vector2(0, -(vh - height) * 0.5f);
        }
    }

    /// <summary>
    /// Keeps a panel's width at its design width on big screens but never wider than its parent (the safe area)
    /// less a margin each side, so narrow touch layouts don't cut it off. Children laid out with TopRow reflow with it.
    /// </summary>
    public class FitWidth : MonoBehaviour
    {
        float max, margin;
        RectTransform rt, parent;

        public static float Width(float max, float available, float margin) => Mathf.Max(0f, Mathf.Min(max, available - 2f * margin));

        public FitWidth Init(float maxWidth, float sideMargin)
        {
            max = maxWidth; margin = sideMargin;
            rt = (RectTransform)transform; parent = (RectTransform)transform.parent;
            Apply();
            return this;
        }

        void OnEnable() => Apply();
        void LateUpdate() => Apply();

        void Apply()
        {
            if (rt == null || parent == null) return;
            float w = Width(max, parent.rect.width, margin);
            if (w > 0f && !Mathf.Approximately(rt.sizeDelta.x, w)) rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
        }
    }

    /// <summary>Keeps its RectTransform inside Screen.safeArea, so phone notches and rounded corners don't cover the HUD.</summary>
    public class SafeAreaFit : MonoBehaviour
    {
        /// <summary>Pretend insets in pixels (left, right, top, bottom) to preview a phone notch on a desktop window.</summary>
        public static Vector4 DebugInsets;

        public static Rect Current
        {
            get
            {
                if (DebugInsets == Vector4.zero) return Screen.safeArea;
                return Rect.MinMaxRect(DebugInsets.x, DebugInsets.w, Screen.width - DebugInsets.y, Screen.height - DebugInsets.z);
            }
        }

        Rect last;
        Vector2Int lastSize;

        void Update()
        {
            var sa = Current;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (sa == last && size == lastSize) return;
            last = sa; lastSize = size;
            if (Screen.width <= 0 || Screen.height <= 0) return;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            rt.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
