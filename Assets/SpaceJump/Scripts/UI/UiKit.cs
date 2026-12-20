using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceJump.UI
{
    /// <summary>Building blocks for the screens: palette-styled text, panels, buttons and icons.</summary>
    public static class UiKit
    {
        static TMP_FontAsset s_font;

        /// <summary>
        /// A Traditional Chinese font. For now this is built at run time from the system's
        /// Microsoft JhengHei; swap in a bundled rounded hand-written font in the art pass.
        /// </summary>
        public static TMP_FontAsset Font
        {
            get
            {
                if (s_font != null) return s_font;
                try { s_font = TMP_FontAsset.CreateFontAsset("Microsoft JhengHei", "Bold", 90); }
                catch (System.Exception) { s_font = null; }
                if (s_font == null)
                {
                    try { s_font = TMP_FontAsset.CreateFontAsset("Microsoft JhengHei", "Regular", 90); }
                    catch (System.Exception) { s_font = null; }
                }
                if (s_font == null) s_font = TMP_Settings.defaultFontAsset;
                return s_font;
            }
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Anchor and pivot at the same point, then offset and size in reference pixels.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Box(string name, Transform parent, Color color)
        {
            RectTransform rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            RectTransform rt = Rect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = Font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.characterSpacing = 3f;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button TextButton(string name, Transform parent, string text, System.Action onClick, bool primary)
        {
            Image bg = Box(name, parent, primary ? Palette.Copper : Palette.StoneDark);
            bg.raycastTarget = true;
            var button = bg.gameObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.selectedColor = Color.white;
            button.colors = colors;
            button.onClick.AddListener(() => onClick());
            TextMeshProUGUI label = Label("Label", bg.transform, text, 44f, Palette.Paper);
            Stretch(label.rectTransform);
            return button;
        }

        // ── Icons drawn in code ──────────────────────────────────────────

        public static Sprite ArrowIcon(bool up)
        {
            return MakeIcon((u, v) =>
            {
                if (!up) v = 1f - v;
                bool head = v > 0.5f && Mathf.Abs(u - 0.5f) < (1f - v) * 0.78f;
                bool stem = v <= 0.5f && v > 0.1f && Mathf.Abs(u - 0.5f) < 0.13f;
                return head || stem;
            });
        }

        public static Sprite HandIcon()
        {
            return MakeIcon((u, v) =>
            {
                bool palm = v > 0.12f && v < 0.52f && Mathf.Abs(u - 0.5f) < 0.24f;
                bool fingers = false;
                for (int i = 0; i < 4; i++)
                {
                    float cx = 0.29f + i * 0.14f;
                    float top = i == 0 || i == 3 ? 0.82f : 0.92f;
                    if (Mathf.Abs(u - cx) < 0.05f && v >= 0.5f && v < top) fingers = true;
                }
                bool thumb = v > 0.3f && v < 0.44f && u > 0.14f && u < 0.3f;
                return palm || fingers || thumb;
            });
        }

        public static Sprite StarIcon()
        {
            return MakeIcon((u, v) =>
            {
                float x = u - 0.5f, y = v - 0.47f;
                float angle = Mathf.Atan2(x, y);
                float r = Mathf.Sqrt(x * x + y * y);
                float k = Mathf.Abs(Mathf.Repeat(angle / (Mathf.PI * 2f) * 5f, 1f) - 0.5f) * 2f; // 1 at a point, 0 between
                return r < Mathf.Lerp(0.2f, 0.48f, k * k);
            });
        }

        public static Sprite DiscIcon()
        {
            return MakeIcon((u, v) => (new Vector2(u - 0.5f, v - 0.5f)).magnitude < 0.48f);
        }

        static Sprite MakeIcon(System.Func<float, float, bool> inside)
        {
            const int size = 128;
            const int ss = 3; // supersampling for soft edges
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                            if (inside((x + (sx + 0.5f) / ss) / size, (y + (sy + 0.5f) / ss) / size)) hits++;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, hits / (float)(ss * ss));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
