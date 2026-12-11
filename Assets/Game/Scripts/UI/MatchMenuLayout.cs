using UnityEngine;
using UnityEngine.UI;

namespace RTS.UI
{
    static class FrontierUI
    {
        static readonly Sprite[] insignia = new Sprite[16];

        public static Sprite Symbol(int index)
        {
            if (insignia[index] != null) return insignia[index];
            var sheet = Art.Texture("Frontier/Insignia");
            if (sheet == null) return null;
            const int size = 96;
            return insignia[index] = Sprite.Create(sheet, new Rect(index % 8 * size, (1 - index / 8) * size, size, size),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        public static Sprite OrderSymbol(string label)
        {
            switch (label)
            {
                case "Attack": return Symbol(5);
                case "Stop": return Symbol(6);
                case "Hold": case "Brace": return Symbol(7);
                case "Overclock": return Symbol(8);
                case "Surge Dash": return Symbol(9);
                case "Cancel": case "Stop research": return Symbol(10);
                case "Follow": return Symbol(11);
                case "More": return Symbol(12);
                case "Transit": case "Cast Off": case "Moor": return Symbol(13);
                default: return null;
            }
        }
    }

    /// <summary>The cover stands beside the setup on desktop and scrolls with it on narrow displays.</summary>
    public class MatchMenuLayout : MonoBehaviour
    {
        RectTransform safe, body, content, column, hero;
        RawImage cover;
        Text title;
        Vector2 lastSize;
        bool lastTouch;
        const float ColumnWidth = 1240f;
        float columnHeight;

        public RectTransform Build(RectTransform safeArea)
        {
            safe = safeArea;
            body = UIKit.Rect("Setup", safe).Stretch();
            content = UIKit.Scroller(body, columnHeight);
            column = UIKit.Rect("Choices", content);
            hero = UIKit.Rect("Gate at Ashfall", safe);
            cover = hero.gameObject.AddComponent<RawImage>();
            cover.texture = Art.Texture("Frontier/Gatefall");
            cover.raycastTarget = false;
            cover.enabled = cover.texture != null;
            title = UIKit.Label(hero, "Title", "SHATTERED\nMERIDIAN", 84, Color.white, TextAnchor.LowerLeft).Disp();
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 34;
            title.resizeTextMaxSize = 84;
            title.lineSpacing = .90f;
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.02f,.04f,.05f,.85f);
            shadow.effectDistance = new Vector2(1,-2);
            return column;
        }

        // Convert the design-time row widths and gaps to horizontal anchors. Touch controls
        // can then fit the safe width while retaining their original height and text proportions.
        public void Finish(float height)
        {
            columnHeight = height;
            foreach (RectTransform item in column)
            {
                var min = item.offsetMin;
                var max = item.offsetMax;
                item.anchorMin += Vector2.right * (min.x / ColumnWidth);
                item.anchorMax += Vector2.right * (max.x / ColumnWidth);
                item.offsetMin = new Vector2(0, min.y);
                item.offsetMax = new Vector2(0, max.y);
            }
        }

        void LateUpdate()
        {
            if (safe == null) return;
            var size = safe.rect.size;
            bool touch = GameManager.I.touchMode;
            if ((size == lastSize && touch == lastTouch) || size.x <= 0 || size.y <= 0) return;
            lastSize = size; lastTouch = touch;
            bool split = size.x >= (touch ? 2050f : 1610f);
            float panel = split ? Mathf.Clamp(size.x * .56f, touch ? 1310f : 970f, 1390f) : size.x;
            float margin = split ? 40f : 18f;
            float widthFit = Mathf.Clamp01((panel - margin * 2f) / ColumnWidth);
            float scale = touch ? 1f : widthFit;
            float banner = split ? 0f : 198f;
            float contentHeight = banner + columnHeight * scale + margin * 2f;

            body.Stretch(size.x - panel, 0, 0, 0);
            content.sizeDelta = new Vector2(0, contentHeight);
            var view = (RectTransform)content.parent;
            view.GetComponent<CenterWhenFits>().Init(content, view, contentHeight);
            content.anchoredPosition = Vector2.zero;
            column.Place(new Vector2(.5f, 1), new Vector2(touch ? ColumnWidth * widthFit : ColumnWidth, columnHeight), new Vector2(0, -margin - banner));
            column.localScale = Vector3.one * scale;

            hero.SetParent(split ? safe : content, false);
            float width = split ? size.x - panel : size.x;
            float height = split ? size.y : banner;
            hero.Place(new Vector2(0,1), new Vector2(width, height), Vector2.zero);
            if (cover.texture != null)
            {
                float aspect = (width / height) / ((float)cover.texture.width / cover.texture.height);
                cover.uvRect = aspect > 1f
                    ? new Rect(0, .45f * (1f - 1f / aspect), 1, 1f / aspect)
                    : new Rect((1f - aspect) * .5f, 0, aspect, 1);
            }
            float inset = split ? 54f : 30f;
            title.rectTransform.Place(Vector2.zero, new Vector2(width - inset * 2f, split ? 250f : 138f), new Vector2(inset, split ? 62f : 18f));
            title.resizeTextMaxSize = split ? 84 : 54;
        }
    }
}
