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

        /// <summary>A figure standing still, feet together and arms down: "do not move".</summary>
        public static Sprite StandIcon()
        {
            return MakeIcon((u, v) =>
            {
                bool head = new Vector2(u - 0.5f, v - 0.83f).magnitude < 0.13f;
                bool body = v > 0.36f && v < 0.68f && Mathf.Abs(u - 0.5f) < 0.15f;
                bool arms = v > 0.36f && v < 0.66f && Mathf.Abs(Mathf.Abs(u - 0.5f) - 0.215f) < 0.04f;
                bool legs = v > 0.04f && v <= 0.36f && Mathf.Abs(Mathf.Abs(u - 0.5f) - 0.08f) < 0.06f;
                return head || body || arms || legs;
            });
        }

        public static Sprite DiscIcon()
        {
            return MakeIcon((u, v) => (new Vector2(u - 0.5f, v - 0.5f)).magnitude < 0.48f);
        }

        public static Sprite LockIcon()
        {
            return MakeIcon((u, v) =>
            {
                bool body = v > 0.08f && v < 0.52f && Mathf.Abs(u - 0.5f) < 0.3f;
                float r = new Vector2(u - 0.5f, v - 0.55f).magnitude;
                bool shackle = v >= 0.5f && r > 0.14f && r < 0.25f;
                bool keyhole = new Vector2(u - 0.5f, v - 0.3f).magnitude < 0.06f;
                return (body && !keyhole) || shackle;
            });
        }

        /// <summary>A small alien face: a coloured body with one to three eyes. A grey shape when not collected yet.</summary>
        public static RectTransform AlienBadge(Transform parent, SpaceJump.Data.Rewards.Alien alien, bool collected, float size)
        {
            RectTransform root = Rect("Alien", parent);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(size, size);
            Sprite disc = DiscIcon();
            Color bodyColor = collected ? alien.Color : Palette.WithAlpha(Palette.StoneDark, 0.25f);

            // What the friends of its place wear on their heads: a stalk, horns, a ring or a star.
            switch (alien.Look)
            {
                case SpaceJump.Data.Rewards.Look.Horns:
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Image horn = Box("Horn", root, bodyColor);
                        Centre(horn.rectTransform, new Vector2(side * size * 0.3f, size * 0.46f), new Vector2(size * 0.13f, size * 0.34f));
                        horn.rectTransform.localEulerAngles = new Vector3(0f, 0f, -side * 26f);
                    }
                    break;
                case SpaceJump.Data.Rewards.Look.Star:
                {
                    Image stalk = Box("Stalk", root, bodyColor);
                    Centre(stalk.rectTransform, new Vector2(0f, size * 0.5f), new Vector2(size * 0.06f, size * 0.2f));
                    Image star = Box("Star", root, collected ? Palette.LemonDark : bodyColor);
                    star.sprite = StarIcon();
                    Centre(star.rectTransform, new Vector2(0f, size * 0.68f), new Vector2(size * 0.36f, size * 0.36f));
                    break;
                }
                case SpaceJump.Data.Rewards.Look.Ring:
                    break; // drawn over the body, below
                default:
                {
                    Image stalk = Box("Stalk", root, bodyColor);
                    Centre(stalk.rectTransform, new Vector2(0f, size * 0.5f), new Vector2(size * 0.06f, size * 0.24f));
                    Image tip = Box("Tip", root, collected ? Palette.Copper : bodyColor);
                    tip.sprite = disc;
                    Centre(tip.rectTransform, new Vector2(0f, size * 0.64f), new Vector2(size * 0.16f, size * 0.16f));
                    break;
                }
            }
            Image body = Box("Body", root, bodyColor);
            body.sprite = disc;
            Centre(body.rectTransform, Vector2.zero, new Vector2(size, size * 0.9f));
            if (alien.Look == SpaceJump.Data.Rewards.Look.Ring)
            {
                Image ring = Box("Ring", root, collected ? Palette.LemonDark : bodyColor);
                Centre(ring.rectTransform, new Vector2(0f, -size * 0.3f), new Vector2(size * 1.3f, size * 0.07f));
                ring.rectTransform.localEulerAngles = new Vector3(0f, 0f, -10f);
            }
            if (!collected) return root;

            for (int i = 0; i < alien.Eyes; i++)
            {
                float x = (i - (alien.Eyes - 1) * 0.5f) * size * 0.27f;
                Image eye = Box("Eye", root, Palette.Paper);
                eye.sprite = disc;
                Centre(eye.rectTransform, new Vector2(x, size * 0.1f), new Vector2(size * 0.22f, size * 0.26f));
                Image pupil = Box("Pupil", root, Palette.Pencil);
                pupil.sprite = disc;
                Centre(pupil.rectTransform, new Vector2(x, size * 0.08f), new Vector2(size * 0.1f, size * 0.12f));
            }
            Image mouth = Box("Mouth", root, Palette.Pencil);
            mouth.sprite = disc;
            Centre(mouth.rectTransform, new Vector2(0f, -size * 0.2f), new Vector2(size * 0.2f, size * 0.07f));
            return root;
        }

        /// <summary>A monster's face: a ball in its colour with what marks it out. A grey ball until it has been beaten.</summary>
        public static RectTransform MonsterBadge(Transform parent, SpaceJump.Data.Rewards.Monster monster, bool beaten, float size)
        {
            RectTransform root = Rect("Monster", parent);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(size, size);
            Sprite disc = DiscIcon();
            Color grey = Palette.WithAlpha(Palette.StoneDark, 0.25f);

            void Part(string name, Sprite sprite, Color colour, Vector2 at, Vector2 partSize, float turn = 0f)
            {
                Image img = Box(name, root, beaten ? colour : grey);
                img.sprite = sprite;
                Centre(img.rectTransform, at * size, partSize * size);
                img.rectTransform.localEulerAngles = new Vector3(0f, 0f, turn);
            }

            bool king = monster.Id == "monster_king";
            bool hole = monster.Level == "blackhole";   // a black ball in its fire: the arch round it, the disc a band behind
            if (hole)
            {
                Part("Arch", disc, Palette.Ember, Vector2.zero, new Vector2(1.36f, 1.36f));
                Part("Disc", disc, Palette.EmberDeep, new Vector2(0f, -0.04f), new Vector2(1.9f, 0.2f));
            }
            // Behind the ball: horns, or the far side of a ring.
            if (monster.Id == "monster_mars")
            {
                Part("Horn", null, Palette.CopperDark, new Vector2(-0.3f, 0.46f), new Vector2(0.15f, 0.36f), 26f);
                Part("Horn", null, Palette.CopperDark, new Vector2(0.3f, 0.46f), new Vector2(0.15f, 0.36f), -26f);
            }
            if (king)
            {
                Part("Crown", null, Palette.LemonDark, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.16f));
                foreach (float x in new[] { -0.2f, 0f, 0.2f })
                    Part("CrownPoint", null, Palette.LemonDark, new Vector2(x, 0.62f), new Vector2(0.13f, 0.13f), 45f);
            }
            if (beaten) Part("Outline", disc, hole ? Palette.EmberHot : Palette.Pencil, Vector2.zero, hole ? new Vector2(1.1f, 1.1f) : new Vector2(1.04f, 1.04f));
            Part("Ball", disc, monster.Color, Vector2.zero, Vector2.one);
            switch (monster.Id)
            {
                case "monster_moon":
                    Part("Crater", disc, Palette.LemonDark, new Vector2(-0.3f, 0.3f), new Vector2(0.2f, 0.2f));
                    Part("Crater", disc, Palette.LemonDark, new Vector2(0.32f, -0.22f), new Vector2(0.16f, 0.16f));
                    Part("Crater", disc, Palette.LemonDark, new Vector2(0.24f, 0.34f), new Vector2(0.12f, 0.12f));
                    break;
                case "monster_mars":
                    Part("Dust", null, Palette.Copper, new Vector2(0f, -0.3f), new Vector2(1.25f, 0.06f), 6f);
                    break;
                case "monster_saturn":
                    Part("Ring", null, Palette.LemonDark, new Vector2(0f, -0.26f), new Vector2(1.4f, 0.07f), -12f);
                    Part("Ring", null, Palette.MintDark, new Vector2(0f, -0.36f), new Vector2(1.25f, 0.05f), -12f);
                    break;
            }
            if (!beaten) return root;

            foreach (float side in new[] { -1f, 1f })
            {
                Part("Eye", disc, Palette.Paper, new Vector2(side * 0.17f, 0.08f), new Vector2(0.26f, 0.3f));
                Part("Pupil", disc, Palette.Pencil, new Vector2(side * 0.16f, 0.06f), new Vector2(0.11f, 0.13f));
            }
            Part("Mouth", disc, hole ? Palette.Paper : Palette.Pencil, new Vector2(0f, -0.14f), new Vector2(0.16f, 0.07f));
            return root;
        }

        static void Centre(RectTransform rt, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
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
