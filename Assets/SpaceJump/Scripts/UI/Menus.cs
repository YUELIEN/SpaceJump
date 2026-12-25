using System;
using System.Collections.Generic;
using SpaceJump.Audio;
using SpaceJump.Data;
using SpaceJump.Game;
using SpaceJump.Pose;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceJump.UI
{
    /// <summary>
    /// The screens reached from the home screen: planet list, how to get the rope ready,
    /// costume, alien collection and settings. A grown-up works these with the mouse.
    /// </summary>
    public sealed class Menus : MonoBehaviour
    {
        public enum Screen { None, Planets, Placement, Costume, Collection, Settings, Report, Players }

        public Screen Current { get; private set; }
        /// <summary>Raised when a screen opens or closes.</summary>
        public event Action Changed;

        GameFlow _flow;
        GameBootstrap _boot;
        readonly Dictionary<Screen, GameObject> _panels = new Dictionary<Screen, GameObject>();

        // Parts that change with the save.
        RectTransform _costumeRoot, _collectionRoot, _planetRoot, _reportRoot, _playersRoot;
        TextMeshProUGUI _volumeText, _inputText, _ropeText, _clearText;
        GameObject _otherRopeButton;
        bool _clearArmed;

        public static Menus Create(Transform canvas, GameFlow flow, GameBootstrap boot)
        {
            RectTransform root = UiKit.Rect("Menus", canvas);
            UiKit.Stretch(root);
            var menus = root.gameObject.AddComponent<Menus>();
            menus._flow = flow;
            menus._boot = boot;
            menus.BuildPlanets();
            menus.BuildPlacement();
            menus.BuildCostume();
            menus.BuildCollection();
            menus.BuildSettings();
            menus.BuildReport();
            menus.BuildPlayers();
            menus.Show(Screen.None);
            return menus;
        }

        public void Show(Screen screen)
        {
            Current = screen;
            foreach (KeyValuePair<Screen, GameObject> p in _panels) p.Value.SetActive(p.Key == screen);
            _boot.SetCloseUp(screen == Screen.Costume);
            _clearArmed = false;
            switch (screen)
            {
                case Screen.Planets: FillPlanets(); break;
                case Screen.Costume: FillCostume(); break;
                case Screen.Collection: FillCollection(); break;
                case Screen.Settings: RefreshSettings(); break;
                case Screen.Report: FillReport(); break;
                case Screen.Players: FillPlayers(); break;
            }
            Changed?.Invoke();
        }

        string _chosen;

        /// <summary>A planet was chosen: show how to get the rope ready first when the rope is in use.</summary>
        public void Choose(string levelId)
        {
            if (!_flow.IsOpen(levelId)) return;
            _chosen = levelId;
            if (_boot.UsingRope && Current != Screen.Placement) Show(Screen.Placement);
            else StartLevel();
        }

        /// <summary>
        /// The Enter key: on the rope tips, go on with the planet already chosen; otherwise go to
        /// the first planet not visited yet, or to the last one when all have been.
        /// </summary>
        public void ChooseDefault()
        {
            if (Current == Screen.Placement && _chosen != null)
            {
                StartLevel();
                return;
            }
            string id = LevelDefinition.Catalogue[0].Id;
            foreach (LevelInfo info in LevelDefinition.Catalogue)
            {
                if (!_flow.IsOpen(info.Id)) break;
                id = info.Id;
                if (!_flow.Save.IsCompleted(info.Id)) break;
            }
            Choose(id);
        }

        void StartLevel()
        {
            Show(Screen.None);
            _flow.StartLevel(_chosen ?? _flow.Level.levelId);
        }

        // ── Shared parts ─────────────────────────────────────────────────

        Transform Panel(Screen screen, string title, bool scrim = true)
        {
            RectTransform rt = UiKit.Rect(screen.ToString(), transform);
            UiKit.Stretch(rt);
            _panels[screen] = rt.gameObject;
            if (scrim)
            {
                Image bg = UiKit.Box("Scrim", rt, Palette.WithAlpha(Palette.Paper, 0.93f));
                UiKit.Stretch(bg.rectTransform);
                bg.raycastTarget = true;
            }
            TextMeshProUGUI label = UiKit.Label("Title", rt, title, 84f, Palette.Copper);
            UiKit.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(1200f, 110f));
            Button back = UiKit.TextButton("Back", rt, "返回", () => Show(Screen.None), false);
            UiKit.Place((RectTransform)back.transform, new Vector2(0f, 0f), new Vector2(50f, 50f), new Vector2(200f, 80f));
            back.GetComponentInChildren<TextMeshProUGUI>().fontSize = 38f;
            return rt;
        }

        static RectTransform Centered(RectTransform rt, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject);
        }

        /// <summary>A card with a thin pencil border.</summary>
        static RectTransform Card(string name, Transform parent, Vector2 position, Vector2 size)
        {
            Image border = UiKit.Box(name, parent, Palette.WithAlpha(Palette.Pencil, 0.55f));
            Centered(border.rectTransform, position, size);
            Image fill = UiKit.Box("Fill", border.transform, Palette.Paper);
            UiKit.Stretch(fill.rectTransform);
            fill.rectTransform.offsetMin = new Vector2(4f, 4f);
            fill.rectTransform.offsetMax = new Vector2(-4f, -4f);
            return border.rectTransform;
        }

        // ── Planets ──────────────────────────────────────────────────────

        void BuildPlanets()
        {
            Transform panel = Panel(Screen.Planets, "要去哪裡？");
            _planetRoot = UiKit.Rect("Cards", panel);
            UiKit.Stretch(_planetRoot);
        }

        void FillPlanets()
        {
            Clear(_planetRoot);
            // The four places, and after them the endless trip, which opens when all four have been visited.
            var levels = new System.Collections.Generic.List<LevelInfo>(LevelDefinition.Catalogue) { LevelDefinition.Endless };
            for (int i = 0; i < levels.Count; i++)
            {
                LevelInfo level = levels[i];
                bool endless = level.Id == LevelDefinition.EndlessId;
                bool open = _flow.IsOpen(level.Id);
                bool visited = open && _flow.Save.IsCompleted(level.Id);
                RectTransform card = Card(level.Title, _planetRoot, new Vector2((i - (levels.Count - 1) * 0.5f) * 364f, -10f), new Vector2(336f, 540f));
                // A picture of the planet itself, rendered from the same model the game flies to.
                RectTransform planet = UiKit.Rect("Planet", card);
                var picture = planet.gameObject.AddComponent<RawImage>();
                picture.texture = Resources.Load<Texture2D>("Sky/" + level.Picture);
                picture.color = new Color(1f, 1f, 1f, open ? 1f : 0.4f);
                picture.raycastTarget = false;
                Centered(planet, new Vector2(0f, 90f), new Vector2(250f, 250f));
                TextMeshProUGUI name = UiKit.Label("Name", card, level.Title, 58f, open ? Palette.Pencil : Palette.WithAlpha(Palette.Pencil, 0.45f));
                Centered(name.rectTransform, new Vector2(0f, -95f), new Vector2(330f, 80f));

                string info;
                bool big = false;
                if (!open) info = endless ? "四個地方都去過才開放" : "先去" + levels[i - 1].Title;
                else if (!visited) info = endless ? "能飛多遠？" : "還沒去過";
                else if (endless) info = "最遠 " + _flow.Save.Level(level.Id).best_waves + " 波";
                else
                {
                    int stars = _flow.Save.Level(level.Id).best_stars;
                    info = new string('★', stars) + new string('☆', 3 - stars);
                    big = true;
                }
                TextMeshProUGUI sub = UiKit.Label("Info", card, info, big ? 64f : !open && endless ? 28f : 36f,
                    open ? Palette.Copper : Palette.WithAlpha(Palette.StoneDark, 0.7f));
                Centered(sub.rectTransform, new Vector2(0f, -185f), new Vector2(330f, 80f));

                if (open)
                {
                    if (_flow.Save.collection.badges.Contains(level.Id))
                    {
                        TextMeshProUGUI badge = UiKit.Label("Badge", card, level.Title + "徽章", 30f, Palette.Paper);
                        Image badgeBg = UiKit.Box("BadgeBg", card, Palette.Copper);
                        Centered(badgeBg.rectTransform, new Vector2(64f, 215f), new Vector2(188f, 50f));
                        badge.transform.SetParent(badgeBg.transform, false);
                        UiKit.Stretch(badge.rectTransform);
                    }
                    Image fill = card.Find("Fill").GetComponent<Image>();
                    fill.raycastTarget = true;
                    var button = fill.gameObject.AddComponent<Button>();
                    string id = level.Id;
                    button.onClick.AddListener(() => Choose(id));
                }
                else
                {
                    Image lockIcon = UiKit.Box("Lock", card, Palette.StoneDark);
                    lockIcon.sprite = UiKit.LockIcon();
                    Centered(lockIcon.rectTransform, new Vector2(0f, 90f), new Vector2(110f, 110f));
                }
            }
        }

        // ── Placement ────────────────────────────────────────────────────

        void BuildPlacement()
        {
            Transform panel = Panel(Screen.Placement, "先把跳繩準備好");
            Sprite disc = UiKit.DiscIcon();
            string[] captions = { "打開跳繩的電源", "站在電腦附近", "清出 2 × 2 公尺的空地" };
            for (int i = 0; i < 3; i++)
            {
                RectTransform card = Card("Tip" + i, panel, new Vector2((i - 1) * 560f, 20f), new Vector2(500f, 480f));
                TextMeshProUGUI caption = UiKit.Label("Caption", card, captions[i], 42f, Palette.Pencil);
                Centered(caption.rectTransform, new Vector2(0f, -180f), new Vector2(480f, 60f));
                RectTransform art = UiKit.Rect("Art", card);
                Centered(art, new Vector2(0f, 40f), new Vector2(420f, 300f));
                switch (i)
                {
                    case 0: // the rope's two handles, the lamp on one of them lit, and the rope hanging between
                        for (int k = -6; k <= 6; k++)
                            Shape(art, disc, Palette.StoneDark, new Vector2(k * 21f, -105f + 85f * (k * k / 36f)), new Vector2(14f, 14f));
                        Shape(art, null, Palette.Pencil, new Vector2(-130f, 40f), new Vector2(46f, 150f));
                        Shape(art, null, Palette.Pencil, new Vector2(130f, 40f), new Vector2(46f, 150f));
                        Shape(art, disc, Palette.Glow, new Vector2(130f, 80f), new Vector2(40f, 40f));
                        Shape(art, disc, Palette.Copper, new Vector2(130f, 80f), new Vector2(24f, 24f));
                        break;
                    case 1: // the computer on the left, a child on the right, not far apart
                        Shape(art, null, Palette.Pencil, new Vector2(-150f, -5f), new Vector2(120f, 84f));
                        Shape(art, null, Palette.Chrome, new Vector2(-150f, -5f), new Vector2(104f, 68f));
                        Shape(art, null, Palette.Pencil, new Vector2(-150f, -58f), new Vector2(150f, 12f));
                        Figure(art, disc, new Vector2(150f, -20f), 1f);
                        Shape(art, null, Palette.Copper, new Vector2(-5f, -110f), new Vector2(300f, 8f));
                        Shape(art, null, Palette.Copper, new Vector2(-155f, -110f), new Vector2(8f, 34f));
                        Shape(art, null, Palette.Copper, new Vector2(145f, -110f), new Vector2(8f, 34f));
                        break;
                    case 2: // a clear square of floor with the child in the middle
                        Shape(art, null, Palette.Copper, new Vector2(0f, -20f), new Vector2(280f, 240f));
                        Shape(art, null, Palette.Paper, new Vector2(0f, -20f), new Vector2(264f, 224f));
                        Figure(art, disc, new Vector2(0f, -20f), 0.8f);
                        break;
                }
            }
            TextMeshProUGUI note = UiKit.Label("Note", panel, "握把的燈亮了，遊戲就會自己連上跳繩", 40f, Palette.StoneDark);
            Centered(note.rectTransform, new Vector2(0f, -290f), new Vector2(1200f, 56f));
            Button ready = UiKit.TextButton("Ready", panel, "準備好了", StartLevel, true);
            UiKit.Place((RectTransform)ready.transform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(360f, 110f));
            ready.GetComponentInChildren<TextMeshProUGUI>().fontSize = 56f;
        }

        static Image Shape(Transform parent, Sprite sprite, Color color, Vector2 position, Vector2 size)
        {
            Image img = UiKit.Box("Shape", parent, color);
            img.sprite = sprite;
            Centered(img.rectTransform, position, size);
            return img;
        }

        // A simple standing figure: head, body, legs.
        static void Figure(Transform parent, Sprite disc, Vector2 centre, float scale)
        {
            Shape(parent, disc, Palette.Copper, centre + new Vector2(0f, 78f) * scale, new Vector2(56f, 56f) * scale);
            Shape(parent, null, Palette.Copper, centre + new Vector2(0f, 12f) * scale, new Vector2(60f, 76f) * scale);
            Shape(parent, null, Palette.Copper, centre + new Vector2(-17f, -62f) * scale, new Vector2(20f, 72f) * scale);
            Shape(parent, null, Palette.Copper, centre + new Vector2(17f, -62f) * scale, new Vector2(20f, 72f) * scale);
        }

        // ── Costume ──────────────────────────────────────────────────────

        void BuildCostume()
        {
            // No scrim: the astronaut on the stage is the preview.
            Transform panel = Panel(Screen.Costume, "換裝", scrim: false);
            Image band = UiKit.Box("Band", panel, Palette.WithAlpha(Palette.Paper, 0.94f));
            band.raycastTarget = true;
            band.rectTransform.anchorMin = new Vector2(0f, 0f);
            band.rectTransform.anchorMax = new Vector2(1f, 0f);
            band.rectTransform.pivot = new Vector2(0.5f, 0f);
            band.rectTransform.anchoredPosition = Vector2.zero;
            band.rectTransform.sizeDelta = new Vector2(0f, 330f);
            _costumeRoot = UiKit.Rect("Items", band.transform);
            UiKit.Stretch(_costumeRoot);
            panel.Find("Back").SetAsLastSibling();
        }

        void FillCostume()
        {
            Clear(_costumeRoot);
            SaveData save = _flow.Save;
            TextMeshProUGUI stars = UiKit.Label("Stars", _costumeRoot, "累計星星 ★ " + save.collection.total_stars_earned, 36f, Palette.Copper, TextAlignmentOptions.Right);
            UiKit.Place(stars.rectTransform, new Vector2(1f, 1f), new Vector2(-50f, -16f), new Vector2(500f, 50f));

            Sprite disc = UiKit.DiscIcon();
            for (int i = 0; i < Rewards.Colors.Length; i++)
            {
                Rewards.Item item = Rewards.Colors[i];
                bool unlocked = Rewards.IsUnlocked(item, save);
                bool selected = save.profile.astronaut_color == item.Id;
                Vector2 pos = new Vector2(-780f + i * 140f, 60f);
                if (selected) Shape(_costumeRoot, disc, Palette.Pencil, pos, new Vector2(132f, 132f));
                Image swatch = Shape(_costumeRoot, disc, unlocked ? item.Color : Palette.WithAlpha(item.Color, 0.3f), pos, new Vector2(112f, 112f));
                swatch.raycastTarget = true;
                string id = item.Id;
                swatch.gameObject.AddComponent<Button>().onClick.AddListener(() => Pick(unlocked, id, save.profile.accessory));
                if (!unlocked)
                {
                    TextMeshProUGUI need = UiKit.Label("Need", swatch.transform, "★" + item.Stars, 36f, Palette.Pencil);
                    UiKit.Stretch(need.rectTransform);
                }
            }
            for (int i = 0; i < Rewards.Accessories.Length; i++)
            {
                Rewards.Item item = Rewards.Accessories[i];
                bool unlocked = Rewards.IsUnlocked(item, save);
                bool selected = save.profile.accessory == item.Id;
                string id = item.Id;
                string text = unlocked ? item.Name : item.Name + " ★" + item.Stars;
                Button b = UiKit.TextButton("Acc" + i, _costumeRoot, text, () => Pick(unlocked, save.profile.astronaut_color, id), selected);
                Centered((RectTransform)b.transform, new Vector2(-120f + i * 250f, 60f), new Vector2(230f, 96f));
                TextMeshProUGUI label = b.GetComponentInChildren<TextMeshProUGUI>();
                label.fontSize = unlocked ? 36f : 28f;
                if (!unlocked) b.GetComponent<Image>().color = Palette.WithAlpha(Palette.StoneDark, 0.4f);
            }
        }

        void Pick(bool unlocked, string colorId, string accessory)
        {
            if (!unlocked)
            {
                _flow.Audio.Play(Sfx.Fail);
                return;
            }
            _flow.Audio.Play(Sfx.Tick);
            _boot.SetCostume(colorId, accessory);
            FillCostume();
        }

        // ── Collection ───────────────────────────────────────────────────

        void BuildCollection()
        {
            Transform panel = Panel(Screen.Collection, "太空圖鑑");
            _collectionRoot = UiKit.Rect("Cards", panel);
            UiKit.Stretch(_collectionRoot);
        }

        // A column for each place: its picture and name, the two friends met there, and its
        // monster (the black hole has two). What has not been met yet is a grey shape.
        void FillCollection()
        {
            Clear(_collectionRoot);
            SaveData save = _flow.Save;
            LevelInfo[] levels = LevelDefinition.Catalogue;
            for (int i = 0; i < levels.Length; i++)
            {
                LevelInfo level = levels[i];
                float x = (i - (levels.Length - 1) * 0.5f) * 450f;
                bool open = _flow.IsOpen(level.Id);

                RectTransform planet = UiKit.Rect("Planet", _collectionRoot);
                var picture = planet.gameObject.AddComponent<RawImage>();
                picture.texture = Resources.Load<Texture2D>("Sky/" + level.Picture);
                picture.color = new Color(1f, 1f, 1f, open ? 1f : 0.4f);
                picture.raycastTarget = false;
                Centered(planet, new Vector2(x - 110f, 300f), new Vector2(96f, 96f));
                TextMeshProUGUI title = UiKit.Label("Place", _collectionRoot, level.Title, 50f,
                    open ? Palette.Pencil : Palette.WithAlpha(Palette.Pencil, 0.45f), TextAlignmentOptions.Left);
                Centered(title.rectTransform, new Vector2(x + 70f, 300f), new Vector2(240f, 70f));

                int column = 0;
                foreach (Rewards.Alien alien in Rewards.Aliens)
                {
                    if (alien.Level != level.Id) continue;
                    bool have = save.collection.aliens.Contains(alien.Id);
                    RectTransform card = Card(alien.Id, _collectionRoot, new Vector2(x + (column++ == 0 ? -104f : 104f), 95f), new Vector2(196f, 250f));
                    RectTransform badge = UiKit.AlienBadge(card, alien, have, 110f);
                    badge.anchoredPosition = new Vector2(0f, 18f);
                    TextMeshProUGUI name = UiKit.Label("Name", card, have ? alien.Name : "？？", 36f,
                        have ? Palette.Pencil : Palette.WithAlpha(Palette.StoneDark, 0.6f));
                    Centered(name.rectTransform, new Vector2(0f, -88f), new Vector2(190f, 50f));
                }

                var monsters = new List<Rewards.Monster>();
                foreach (Rewards.Monster monster in Rewards.Monsters) if (monster.Level == level.Id) monsters.Add(monster);
                for (int m = 0; m < monsters.Count; m++)
                {
                    Rewards.Monster monster = monsters[m];
                    bool beaten = save.collection.monsters.Contains(monster.Id);
                    float width = monsters.Count > 1 ? 196f : 404f;
                    float cx = monsters.Count > 1 ? x + (m == 0 ? -104f : 104f) : x;
                    RectTransform card = Card(monster.Id, _collectionRoot, new Vector2(cx, -180f), new Vector2(width, 250f));
                    RectTransform badge = UiKit.MonsterBadge(card, monster, beaten, monsters.Count > 1 ? 104f : 120f);
                    badge.anchoredPosition = new Vector2(0f, 22f);
                    TextMeshProUGUI name = UiKit.Label("Name", card, beaten ? monster.Name : "？？", beaten && monster.Name.Length > 3 ? 32f : 36f,
                        beaten ? Palette.Pencil : Palette.WithAlpha(Palette.StoneDark, 0.6f));
                    Centered(name.rectTransform, new Vector2(0f, -88f), new Vector2(width - 6f, 50f));
                }
            }
            TextMeshProUGUI hint = UiKit.Label("Hint", _collectionRoot, "連跳救到外星朋友、把怪跳成星星，圖鑑就會多一格", 34f, Palette.StoneDark);
            UiKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1300f, 50f));
        }

        // ── Players ──────────────────────────────────────────────────────

        // Whose turn it is. The children are numbers: who has which is for the grown-ups to keep.
        void BuildPlayers()
        {
            Transform panel = Panel(Screen.Players, "誰要玩？");
            _playersRoot = UiKit.Rect("Body", panel);
            UiKit.Stretch(_playersRoot);
        }

        void FillPlayers()
        {
            Clear(_playersRoot);
            PlayersData data = SaveService.Players;
            const int perRow = 10;
            int count = data.players.Count;
            bool room = count < SaveService.MaxPlayers;
            for (int i = 0; i < count + (room ? 1 : 0); i++)
            {
                bool add = i == count;
                string code = add ? null : data.players[i];
                Button b = UiKit.TextButton(add ? "Add" : code, _playersRoot, add ? "＋ 新增" : code, () =>
                {
                    _flow.Audio.Play(Sfx.Tick);
                    string pick = code ?? SaveService.AddPlayer();
                    if (pick == null || pick == SaveService.Players.current) Show(Screen.None);
                    else _flow.SwitchPlayer(pick);
                }, !add && code == data.current);
                Centered((RectTransform)b.transform, new Vector2((i % perRow - (perRow - 1) * 0.5f) * 170f, 250f - i / perRow * 105f), new Vector2(150f, 88f));
                b.GetComponentInChildren<TextMeshProUGUI>().fontSize = add ? 30f : 44f;
            }
            Text(_playersRoot, "每個編號有自己的進度和紀錄。遊戲不記名字，哪個編號是誰請另外記下來。", 32f, Palette.StoneDark,
                new Vector2(0f, -420f), new Vector2(1300f, 50f), TextAlignmentOptions.Center);
        }

        // ── Report ───────────────────────────────────────────────────────

        // For the grown-up: the last run in numbers, how often each of the five skills was
        // managed, and the runs so far side by side.
        void BuildReport()
        {
            Transform panel = Panel(Screen.Report, "練習紀錄　太空員 " + SaveService.Players.current);
            _reportRoot = UiKit.Rect("Body", panel);
            UiKit.Stretch(_reportRoot);
        }

        TextMeshProUGUI Text(Transform parent, string text, float size, Color color, Vector2 position, Vector2 box, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            TextMeshProUGUI label = UiKit.Label("Text", parent, text, size, color, align);
            Centered(label.rectTransform, position, box);
            return label;
        }

        void FillReport()
        {
            Clear(_reportRoot);
            SaveData save = _flow.Save;
            List<SessionStats> runs = save.sessions;
            if (runs.Count == 0)
            {
                Text(_reportRoot, "還沒有紀錄。玩完一關，這裡就會出現。", 48f, Palette.StoneDark, Vector2.zero, new Vector2(1400f, 80f), TextAlignmentOptions.Center);
                return;
            }

            // The last run.
            SessionStats last = runs[runs.Count - 1];
            RectTransform a = Card("Last", _reportRoot, new Vector2(-620f, 0f), new Vector2(560f, 620f));
            Text(a, "最近一次", 44f, Palette.Copper, new Vector2(0f, 265f), new Vector2(500f, 60f));
            Text(a, last.date + "　" + LevelDefinition.InfoOf(last.level).Title, 30f, Palette.StoneDark, new Vector2(0f, 215f), new Vector2(500f, 44f));
            string[] names = { "跳了", "速度", "穩定度", "最長連跳", "中斷", "後段速度" };
            string[] values =
            {
                last.jumps + " 下",
                last.pace > 0 ? "每分鐘 " + Mathf.RoundToInt(last.pace) + " 下" : "—",
                last.steady >= 0 ? Mathf.RoundToInt(last.steady) + " / 100" : "—",
                last.longest + " 下",
                last.breaks + " 次",
                !last.fadeKnown ? "—" : last.fade <= -3 ? "慢了 " + Mathf.RoundToInt(-last.fade) + "%" : last.fade >= 3 ? "快了 " + Mathf.RoundToInt(last.fade) + "%" : "差不多",
            };
            for (int i = 0; i < names.Length; i++)
            {
                Text(a, names[i], 36f, Palette.StoneDark, new Vector2(-150f, 140f - i * 70f), new Vector2(200f, 50f));
                Text(a, values[i], 38f, Palette.Pencil, new Vector2(110f, 140f - i * 70f), new Vector2(300f, 50f));
            }

            // The five skills: how often each was managed in the last ten runs.
            RectTransform b = Card("Skills", _reportRoot, new Vector2(0f, 0f), new Vector2(620f, 620f));
            Text(b, "五種動作", 44f, Palette.Copper, new Vector2(0f, 265f), new Vector2(560f, 60f));
            int counted = Mathf.Min(10, runs.Count);
            Text(b, "最近 " + counted + " 次的成功率", 28f, Palette.StoneDark, new Vector2(0f, 215f), new Vector2(560f, 44f));
            int weak = -1;
            float weakRate = 1f;
            for (int s = 0; s < Analysis.Skills; s++)
            {
                float y = 135f - s * 84f;
                int tries = 0, wins = 0;
                for (int i = runs.Count - counted; i < runs.Count; i++)
                {
                    if (runs[i].tries == null || runs[i].tries.Length <= s) continue;
                    tries += runs[i].tries[s];
                    wins += runs[i].wins[s];
                }
                float rate = tries > 0 ? (float)wins / tries : 0f;
                if (tries >= 3 && rate < weakRate) { weak = s; weakRate = rate; }
                Text(b, Analysis.SkillNames[s], 38f, Palette.Pencil, new Vector2(-215f, y), new Vector2(130f, 50f));
                Image track = Shape(b, null, Palette.WithAlpha(Palette.StoneDark, 0.2f), new Vector2(-55f, y), new Vector2(190f, 26f));
                if (tries > 0)
                {
                    Image bar = UiKit.Box("Bar", track.transform, Palette.Copper);
                    bar.rectTransform.anchorMin = new Vector2(0f, 0f);
                    bar.rectTransform.anchorMax = new Vector2(rate, 1f);
                    bar.rectTransform.offsetMin = bar.rectTransform.offsetMax = Vector2.zero;
                }
                Text(b, tries > 0 ? Mathf.RoundToInt(rate * 100f) + "%" : "—", 36f, Palette.Pencil, new Vector2(120f, y), new Vector2(110f, 50f));
                Text(b, tries > 0 ? wins + " / " + tries : "", 30f, Palette.StoneDark, new Vector2(245f, y), new Vector2(120f, 50f));
            }
            Text(b, weak < 0 ? "再玩幾次就看得出來" : weakRate >= 0.7f ? "五種都做得不錯" : "最需要練：" + Analysis.SkillNames[weak], 32f, Palette.StoneDark,
                new Vector2(0f, -270f), new Vector2(560f, 50f));

            // The runs so far, the newest on the right.
            RectTransform c = Card("History", _reportRoot, new Vector2(630f, 0f), new Vector2(580f, 620f));
            int shown = Mathf.Min(12, runs.Count);
            Text(c, "最近 " + shown + " 次", 44f, Palette.Copper, new Vector2(0f, 265f), new Vector2(520f, 60f));
            string[] charts = { "速度（每分鐘下數）", "穩定度", "最長連跳" };
            for (int k = 0; k < 3; k++)
            {
                float top = 200f - k * 160f;
                float max = 1f;
                for (int i = runs.Count - shown; i < runs.Count; i++) max = Mathf.Max(max, Value(runs[i], k));
                Text(c, charts[k], 28f, Palette.StoneDark, new Vector2(-60f, top), new Vector2(400f, 40f));
                Text(c, Mathf.RoundToInt(Value(last, k)).ToString(), 34f, Palette.Pencil, new Vector2(200f, top), new Vector2(120f, 40f), TextAlignmentOptions.Right);
                for (int i = 0; i < shown; i++)
                {
                    float v = Mathf.Max(0f, Value(runs[runs.Count - shown + i], k));
                    float h = Mathf.Max(3f, 90f * v / max);
                    Shape(c, null, i == shown - 1 ? Palette.Copper : Palette.WithAlpha(Palette.StoneDark, 0.55f),
                        new Vector2(-242f + i * 44f, top - 118f + h * 0.5f), new Vector2(32f, h));
                }
            }

            // The later runs against the earlier ones.
            int half = Mathf.Min(5, runs.Count / 2);
            string trend = "再玩幾次，就能看出有沒有進步";
            if (half >= 2)
            {
                trend = "最近 " + half + " 次和之前 " + half + " 次比：";
                string[] units = { "速度", "穩定度", "最長連跳" };
                for (int k = 0; k < 3; k++)
                {
                    float now = 0f, before = 0f;
                    for (int i = 0; i < half; i++)
                    {
                        now += Mathf.Max(0f, Value(runs[runs.Count - 1 - i], k)) / half;
                        before += Mathf.Max(0f, Value(runs[runs.Count - 1 - half - i], k)) / half;
                    }
                    int change = Mathf.RoundToInt(now - before);
                    trend += (k > 0 ? "、" : "") + units[k] + (change > 0 ? " +" + change : change < 0 ? " −" + -change : " 持平");
                }
            }
            Text(_reportRoot, trend, 34f, Palette.Pencil, new Vector2(0f, -360f), new Vector2(1100f, 50f), TextAlignmentOptions.Center);
            Text(_reportRoot, "數字都從每一下跳的時間算出來，只存在這台電腦", 26f, Palette.StoneDark, new Vector2(0f, -410f), new Vector2(1100f, 40f), TextAlignmentOptions.Center);
        }

        static float Value(SessionStats run, int which)
        {
            return which == 0 ? run.pace : which == 1 ? run.steady : run.longest;
        }

        // ── Settings ─────────────────────────────────────────────────────

        void BuildSettings()
        {
            Transform panel = Panel(Screen.Settings, "設定");

            Row(panel, 0, "音量");
            Button quieter = UiKit.TextButton("VolDown", panel, "－", () => ChangeVolume(-0.2f), false);
            Centered((RectTransform)quieter.transform, new Vector2(-40f, RowY(0)), new Vector2(90f, 80f));
            _volumeText = UiKit.Label("Volume", panel, "", 44f, Palette.Pencil);
            Centered(_volumeText.rectTransform, new Vector2(170f, RowY(0)), new Vector2(300f, 60f));
            Button louder = UiKit.TextButton("VolUp", panel, "＋", () => ChangeVolume(0.2f), false);
            Centered((RectTransform)louder.transform, new Vector2(380f, RowY(0)), new Vector2(90f, 80f));

            Row(panel, 1, "怎麼玩");
            Button input = UiKit.TextButton("Input", panel, "", () => { _boot.SetUseRope(!_boot.UsingRope); Tick(); }, false);
            Centered((RectTransform)input.transform, new Vector2(170f, RowY(1)), new Vector2(510f, 80f));
            _inputText = input.GetComponentInChildren<TextMeshProUGUI>();
            _inputText.fontSize = 36f;

            Row(panel, 2, "跳繩");
            _ropeText = UiKit.Label("Rope", panel, "", 34f, Palette.Pencil, TextAlignmentOptions.Left);
            Centered(_ropeText.rectTransform, new Vector2(170f, RowY(2)), new Vector2(510f, 60f));
            _ropeText.overflowMode = TextOverflowModes.Ellipsis;
            // This PC keeps to the first rope it connected to; this lets it take another.
            Button other = UiKit.TextButton("OtherRope", panel, "換一條", () => { _boot.ForgetRope(); Tick(); }, false);
            Centered((RectTransform)other.transform, new Vector2(530f, RowY(2)), new Vector2(160f, 80f));
            other.GetComponentInChildren<TextMeshProUGUI>().fontSize = 34f;
            _otherRopeButton = other.gameObject;

            Row(panel, 3, "存檔");
            Button clear = UiKit.TextButton("Clear", panel, "", ClearSave, false);
            Centered((RectTransform)clear.transform, new Vector2(170f, RowY(3)), new Vector2(510f, 80f));
            _clearText = clear.GetComponentInChildren<TextMeshProUGUI>();
            _clearText.fontSize = 36f;

            // Every run is written into tables in this folder, to be copied off and studied.
            Row(panel, 4, "資料");
            Button data = UiKit.TextButton("Data", panel, "打開資料夾", () =>
            {
                System.IO.Directory.CreateDirectory(DataLog.Folder);
                Application.OpenURL("file:///" + DataLog.Folder.Replace('\\', '/'));
                Tick();
            }, false);
            Centered((RectTransform)data.transform, new Vector2(170f, RowY(4)), new Vector2(510f, 80f));
            data.GetComponentInChildren<TextMeshProUGUI>().fontSize = 36f;
        }

        static float RowY(int row) { return 170f - row * 130f; }

        static void Row(Transform panel, int row, string label)
        {
            TextMeshProUGUI text = UiKit.Label("Row" + row, panel, label, 48f, Palette.StoneDark, TextAlignmentOptions.Right);
            Centered(text.rectTransform, new Vector2(-330f, RowY(row)), new Vector2(360f, 70f));
        }

        void Tick()
        {
            _flow.Audio.Play(Sfx.Tick);
            _clearArmed = false;
            RefreshSettings();
            Changed?.Invoke();
        }

        void ChangeVolume(float delta)
        {
            SettingsData s = _flow.Save.settings;
            s.master_volume = Mathf.Clamp01(Mathf.Round((s.master_volume + delta) * 5f) / 5f);
            AudioGain.Music = 0.55f * s.master_volume;
            AudioGain.Sfx = 0.9f * s.master_volume;
            SaveService.Save(_flow.Save);
            Tick();
        }

        // Clearing asks twice, because it cannot be undone.
        void ClearSave()
        {
            if (!_clearArmed)
            {
                _clearArmed = true;
                _flow.Audio.Play(Sfx.Tick);
                RefreshSettings();
                return;
            }
            _flow.ClearSave();
        }

        void RefreshSettings()
        {
            int steps = Mathf.RoundToInt(_flow.Save.settings.master_volume * 5f);
            _volumeText.text = new string('■', steps) + new string('□', 5 - steps);
            _inputText.text = _boot.UsingRope ? "用跳繩" : _boot.RopeAvailable ? "用鍵盤" : "用鍵盤（沒有跳繩程式）";
            var rope = _flow.Source as IInputStatus;
            string kept = _boot.RopeName.Length > 5 ? _boot.RopeName.Substring(5) : "";   // "ROPE_1A2B": the part that tells ropes apart
            if (rope == null) _ropeText.text = kept.Length > 0 ? "沒有在使用（記住 " + kept + "）" : "沒有在使用";
            else if (rope.Problem == null) _ropeText.text = "已連線　" + rope.DeviceLabel;
            else if (SpaceJump.Input.RopeLink.State == SpaceJump.Input.RopeState.Scanning)
                _ropeText.text = kept.Length > 0 ? "正在找 " + kept + "…" : "正在找最近的跳繩…";
            else _ropeText.text = rope.Problem;
            _otherRopeButton.SetActive(_boot.RopeName.Length > 0);
            _clearText.text = _clearArmed ? "再按一次就清除，不能復原" : "清除存檔";
        }

        void Update()
        {
            // Whether the rope is found changes by itself.
            if (Current == Screen.Settings) RefreshSettings();
        }
    }
}
