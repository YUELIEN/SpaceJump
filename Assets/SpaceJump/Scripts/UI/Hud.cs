using SpaceJump.Audio;
using SpaceJump.Data;
using SpaceJump.Game;
using SpaceJump.Motion;
using SpaceJump.Pose;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SpaceJump.UI
{
    /// <summary>
    /// Every screen of the game on one canvas: home, calibration, countdown, the in-game HUD,
    /// pause and the result. It only reads GameFlow; it never decides anything about the run.
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        GameFlow _flow;
        GameBootstrap _boot;
        Menus _menus;
        LevelRunner _runner;
        ScoreKeeper _score;

        // Panels
        GameObject _home, _calib, _play, _pause, _result, _tutorial;
        bool _tutorialPrompt;
        Image[] _standZone;
        RectTransform _resultAlien;
        bool _arrivalShown;
        CanvasGroup _fade;
        float _fadeAlpha = 1f;

        // Home
        TextMeshProUGUI _homePrompt, _homeBest, _inputLabel;

        // Calibration
        TextMeshProUGUI _calibText;
        Image _calibFill;
        RectTransform _previewRoot;
        GameObject _nextCamera;
        TextMeshProUGUI _cameraName;
        RawImage _preview;
        readonly RectTransform[] _previewDots = new RectTransform[PreviewJoints.Length];
        static readonly int[] PreviewJoints =
        {
            PoseLandmark.Nose, PoseLandmark.LeftShoulder, PoseLandmark.RightShoulder,
            PoseLandmark.LeftWrist, PoseLandmark.RightWrist, PoseLandmark.LeftHip, PoseLandmark.RightHip,
            PoseLandmark.LeftAnkle, PoseLandmark.RightAnkle,
        };

        // Countdown and pop-up words
        TextMeshProUGUI _bigText;
        float _bigTextTimer;
        static readonly Vector2 BigTextPlace = new Vector2(0f, 360f);      // top middle, where the prompt also goes
        static readonly Vector2 BigTextAside = new Vector2(-600f, 250f);   // under the energy bar, clear of the prompt and the mecha
        const float BigTextAsideSize = 84f;

        // In-game
        Image _energyFill;
        RectTransform _journeyMarker;
        // The endless trip: which wave it is, and the cells of the battery, in place of the journey.
        GameObject _journey, _endless;
        TextMeshProUGUI _waveText;
        Image[] _cells;
        float _cellPunch;
        const float JourneyHalf = 270f;
        RectTransform _energyBar;
        TextMeshProUGUI _energyLabel, _jumpCount, _scoreText, _comboText, _promptText, _promptSub, _timeText;
        Image _promptIcon;
        RectTransform _promptRoot;
        Sprite _iconUp, _iconDown, _iconHand, _iconStar, _iconDisc, _iconStand;
        readonly Image[] _comboIcons = new Image[3];
        bool _restPrompt;
        float _jumpPunch, _comboPunch, _promptPunch;
        ActiveEvent _promptEvent;
        int _shownCombo;

        // Pause
        TextMeshProUGUI _pauseTitle, _volumeText;

        // Result
        TextMeshProUGUI _resultTitle, _resultStats, _resultBadge;
        readonly Image[] _resultStars = new Image[3];
        TextMeshProUGUI _resultWaves;   // the endless trip: how far it got, where the stars would be
        float _resultTimer;
        int _resultStarsShown;

        public static Hud Create(GameFlow flow, GameBootstrap boot)
        {
            var go = new GameObject("HUD");
            var hud = go.AddComponent<Hud>();
            hud._flow = flow;
            hud._boot = boot;
            hud.BuildCanvas();
            flow.StateChanged += hud.OnStateChanged;
            flow.RunCreated += hud.OnRunCreated;
            flow.CountdownTick += hud.OnCountdownTick;
            flow.TutorialPrompt += hud.OnTutorialPrompt;
            hud._menus.Changed += () => hud.OnStateChanged(flow.State);
            hud.OnStateChanged(flow.State);
            if (GameFlow.OpenPlanetsOnLoad && flow.State == FlowState.Home)
            {
                GameFlow.OpenPlanetsOnLoad = false;
                hud._menus.Show(Menus.Screen.Planets);
            }
            return hud;
        }

        void OnDestroy()
        {
            if (_flow == null) return;
            _flow.StateChanged -= OnStateChanged;
            _flow.RunCreated -= OnRunCreated;
            _flow.CountdownTick -= OnCountdownTick;
            _flow.TutorialPrompt -= OnTutorialPrompt;
        }

        // ── Construction ─────────────────────────────────────────────────

        void BuildCanvas()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            _iconUp = UiKit.ArrowIcon(true);
            _iconDown = UiKit.ArrowIcon(false);
            _iconHand = UiKit.HandIcon();
            _iconStar = UiKit.StarIcon();
            _iconDisc = UiKit.DiscIcon();
            _iconStand = UiKit.StandIcon();

            BuildPlay();
            BuildHome();
            BuildCalibration();
            BuildTutorial();
            BuildPause();
            BuildResult();
            _menus = Menus.Create(transform, _flow, _boot);

            _bigText = UiKit.Label("BigText", transform, "", 300f, Palette.Copper);
            UiKit.Place(_bigText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1600f, 400f));
            _bigText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _bigText.rectTransform.anchoredPosition = BigTextPlace;
            _bigText.outlineWidth = 0.22f;
            _bigText.outlineColor = Palette.Paper;
            _bigText.gameObject.SetActive(false);

            Image fade = UiKit.Box("Fade", transform, Palette.Pencil);
            UiKit.Stretch(fade.rectTransform);
            _fade = fade.gameObject.AddComponent<CanvasGroup>();
            _fade.blocksRaycasts = false;
            _fade.interactable = false;
            _fade.alpha = 1f;
        }

        GameObject Panel(string name)
        {
            RectTransform rt = UiKit.Rect(name, transform);
            UiKit.Stretch(rt);
            return rt.gameObject;
        }

        void BuildHome()
        {
            _home = Panel("Home");
            // A soft paper band behind the title so it reads over the stage.
            Image band = UiKit.Box("Band", _home.transform, Palette.WithAlpha(Palette.Paper, 0.82f));
            UiKit.Place(band.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(960f, 200f));

            TextMeshProUGUI title = UiKit.Label("Title", _home.transform, "太空跳跳隊", 118f, Palette.Copper);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(960f, 136f));
            title.characterSpacing = 10f;
            TextMeshProUGUI sub = UiKit.Label("Subtitle", _home.transform, "跳一跳，開火箭機甲去太空", 36f, Palette.StoneDark);
            UiKit.Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -180f), new Vector2(960f, 50f));

            string[] labels = { "換裝", "圖鑑", "設定" };
            Menus.Screen[] screens = { Menus.Screen.Costume, Menus.Screen.Collection, Menus.Screen.Settings };
            for (int i = 0; i < labels.Length; i++)
            {
                Menus.Screen screen = screens[i];
                Button b = UiKit.TextButton(labels[i], _home.transform, labels[i], () => _menus.Show(screen), false);
                UiKit.Place((RectTransform)b.transform, new Vector2(0f, 0.5f), new Vector2(50f, 110f - i * 110f), new Vector2(230f, 90f));
            }

            Button start = UiKit.TextButton("Start", _home.transform, "開始", () => _menus.Show(Menus.Screen.Planets), true);
            UiKit.Place((RectTransform)start.transform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(360f, 110f));
            start.GetComponentInChildren<TextMeshProUGUI>().fontSize = 60f;

            // The hint sits over the Earth, so it gets a strip of paper to stay readable.
            Image promptBg = UiKit.Box("PromptBg", _home.transform, Palette.WithAlpha(Palette.Paper, 0.88f));
            UiKit.Place(promptBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 84f), new Vector2(420f, 54f));
            _homePrompt = UiKit.Label("Prompt", _home.transform, "按 Enter 或點「開始」", 34f, Palette.StoneDark);
            UiKit.Place(_homePrompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 88f), new Vector2(900f, 46f));
            _homeBest = UiKit.Label("Best", _home.transform, "", 34f, Palette.StoneDark, TextAlignmentOptions.TopRight);
            UiKit.Place(_homeBest.rectTransform, new Vector2(1f, 1f), new Vector2(-50f, -40f), new Vector2(600f, 100f));

            // Which input to use: the camera, or the keyboard stand-in for trying things at a desk.
            Button input = UiKit.TextButton("Input", _home.transform, "", ToggleInput, false);
            UiKit.Place((RectTransform)input.transform, new Vector2(1f, 0f), new Vector2(-50f, 50f), new Vector2(360f, 70f));
            _inputLabel = input.GetComponentInChildren<TextMeshProUGUI>();
            _inputLabel.fontSize = 32f;

            Button quit = UiKit.TextButton("Quit", _home.transform, "離開", Application.Quit, false);
            UiKit.Place((RectTransform)quit.transform, new Vector2(0f, 0f), new Vector2(50f, 50f), new Vector2(170f, 70f));
            quit.GetComponentInChildren<TextMeshProUGUI>().fontSize = 34f;
        }

        void BuildCalibration()
        {
            _calib = Panel("Calibration");
            Image band = UiKit.Box("Band", _calib.transform, Palette.WithAlpha(Palette.Paper, 0.88f));
            UiKit.Place(band.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(1200f, 210f));
            _calibText = UiKit.Label("Text", band.transform, "", 60f, Palette.Pencil);
            UiKit.Place(_calibText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(1150f, 80f));
            Image track = UiKit.Box("Track", band.transform, Palette.WithAlpha(Palette.StoneDark, 0.35f));
            UiKit.Place(track.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(800f, 26f));
            _calibFill = UiKit.Box("Fill", track.transform, Palette.Copper);
            _calibFill.rectTransform.anchorMin = Vector2.zero;
            _calibFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _calibFill.rectTransform.offsetMin = Vector2.zero;
            _calibFill.rectTransform.offsetMax = Vector2.zero;

            // The camera picture, mirrored, so the player can see where they are standing.
            Image frame = UiKit.Box("Preview", _calib.transform, Palette.Pencil);
            _previewRoot = frame.rectTransform;
            _previewRoot.anchorMin = _previewRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _previewRoot.pivot = new Vector2(0.5f, 0.5f);
            _previewRoot.anchoredPosition = new Vector2(0f, 110f);
            _previewRoot.sizeDelta = new Vector2(976f, 556f);
            RectTransform picture = UiKit.Rect("Picture", frame.transform);
            UiKit.Stretch(picture);
            picture.offsetMin = new Vector2(8f, 8f);
            picture.offsetMax = new Vector2(-8f, -8f);
            _preview = picture.gameObject.AddComponent<RawImage>();
            _preview.raycastTarget = false;
            _preview.uvRect = new Rect(1f, 0f, -1f, 1f);
            Sprite disc = UiKit.DiscIcon();
            for (int i = 0; i < _previewDots.Length; i++)
            {
                Image dot = UiKit.Box("Joint" + i, picture, Palette.Copper);
                dot.sprite = disc;
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = Vector2.zero;
                dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                dot.rectTransform.sizeDelta = new Vector2(26f, 26f);
                _previewDots[i] = dot.rectTransform;
            }
            // Where to stand: an outline that turns teal when the player is placed well.
            _standZone = new Image[4];
            Vector2[] zonePos = { new Vector2(0f, 250f), new Vector2(0f, -250f), new Vector2(-150f, 0f), new Vector2(150f, 0f) };
            Vector2[] zoneSize = { new Vector2(308f, 8f), new Vector2(308f, 8f), new Vector2(8f, 508f), new Vector2(8f, 508f) };
            for (int i = 0; i < 4; i++)
            {
                Image edge = UiKit.Box("StandZone" + i, picture, Palette.Paper);
                edge.rectTransform.anchorMin = edge.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                edge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                edge.rectTransform.anchoredPosition = zonePos[i];
                edge.rectTransform.sizeDelta = zoneSize[i];
                _standZone[i] = edge;
            }
            _previewRoot.gameObject.SetActive(false);

            // Which camera is in use, and a way to try the next one.
            _cameraName = UiKit.Label("CameraName", _calib.transform, "", 30f, Palette.StoneDark, TextAlignmentOptions.Right);
            UiKit.Place(_cameraName.rectTransform, new Vector2(1f, 1f), new Vector2(-270f, -52f), new Vector2(700f, 44f));
            Button next = UiKit.TextButton("NextCamera", _calib.transform, "換攝影機", () => { _boot.NextCamera(); _flow.Audio.Play(Sfx.Tick); }, false);
            UiKit.Place((RectTransform)next.transform, new Vector2(1f, 1f), new Vector2(-50f, -40f), new Vector2(200f, 70f));
            next.GetComponentInChildren<TextMeshProUGUI>().fontSize = 32f;
            _nextCamera = next.gameObject;
        }

        void BuildTutorial()
        {
            _tutorial = Panel("Tutorial");
            TextMeshProUGUI title = UiKit.Label("Title", _tutorial.transform, "先練習三個動作", 44f, Palette.StoneDark);
            // Under the energy bar at the left: the mecha stands in the middle of the screen.
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(45f, -176f), new Vector2(430f, 60f));
            Button skip = UiKit.TextButton("Skip", _tutorial.transform, "跳過練習", () => _flow.SkipTutorial(), false);
            UiKit.Place((RectTransform)skip.transform, new Vector2(1f, 0f), new Vector2(-50f, 50f), new Vector2(240f, 70f));
            skip.GetComponentInChildren<TextMeshProUGUI>().fontSize = 32f;
        }

        void OnTutorialPrompt(int step)
        {
            _tutorialPrompt = true;
            _promptPunch = 1f;
            _promptRoot.gameObject.SetActive(true);
            string count = "練習 " + (step + 1) + " / " + GameFlow.TutorialSteps;
            switch (step)
            {
                case 0: SetPrompt(_iconUp, "跳一下！", count); break;
                case 1: SetPrompt(_iconDown, "蹲下再站起來", count); break;
                default: SetPrompt(_iconHand, "舉手打招呼", count); break;
            }
            _promptText.fontSize = step == 0 ? 76f : 56f;
        }

        void ToggleInput()
        {
            _boot.SetUseCamera(!_boot.UsingCamera);
            _flow.Audio.Play(Sfx.Tick);
            RefreshHome();
        }

        void BuildPlay()
        {
            _play = Panel("Play");

            // Energy bar, top left.
            Image energyBg = UiKit.Box("Energy", _play.transform, Palette.WithAlpha(Palette.Paper, 0.85f));
            _energyBar = UiKit.Place(energyBg.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -44f), new Vector2(480f, 96f));
            _energyLabel = UiKit.Label("Label", energyBg.transform, "火箭能量", 32f, Palette.StoneDark, TextAlignmentOptions.Left);
            UiKit.Place(_energyLabel.rectTransform, new Vector2(0f, 1f), new Vector2(22f, -8f), new Vector2(430f, 40f));
            Image track = UiKit.Box("Track", energyBg.transform, Palette.WithAlpha(Palette.StoneDark, 0.3f));
            UiKit.Place(track.rectTransform, new Vector2(0f, 0f), new Vector2(22f, 16f), new Vector2(436f, 26f));
            _energyFill = UiKit.Box("Fill", track.transform, Palette.Copper);
            _energyFill.rectTransform.anchorMin = Vector2.zero;
            _energyFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _energyFill.rectTransform.offsetMin = Vector2.zero;
            _energyFill.rectTransform.offsetMax = Vector2.zero;

            // Jump count, top right: the number a child cares about most.
            Image jumpBg = UiKit.Box("Jumps", _play.transform, Palette.WithAlpha(Palette.Paper, 0.85f));
            UiKit.Place(jumpBg.rectTransform, new Vector2(1f, 1f), new Vector2(-50f, -44f), new Vector2(300f, 170f));
            TextMeshProUGUI jumpLabel = UiKit.Label("Label", jumpBg.transform, "跳了幾下", 30f, Palette.StoneDark);
            UiKit.Place(jumpLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(280f, 40f));
            _jumpCount = UiKit.Label("Count", jumpBg.transform, "0", 104f, Palette.Pencil);
            UiKit.Place(_jumpCount.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(280f, 120f));
            _jumpCount.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _jumpCount.rectTransform.anchoredPosition = new Vector2(0f, 62f);

            _scoreText = UiKit.Label("Score", _play.transform, "0 分", 40f, Palette.StoneDark, TextAlignmentOptions.Right);
            UiKit.Place(_scoreText.rectTransform, new Vector2(1f, 1f), new Vector2(-56f, -226f), new Vector2(300f, 50f));
            _comboText = UiKit.Label("Combo", _play.transform, "", 46f, Palette.Copper, TextAlignmentOptions.Left);
            UiKit.Place(_comboText.rectTransform, new Vector2(0f, 1f), new Vector2(56f, -150f), new Vector2(480f, 60f));
            _comboText.rectTransform.pivot = new Vector2(0f, 0.5f);
            _comboText.rectTransform.anchoredPosition = new Vector2(56f, -180f);

            // The journey from the Earth to where this level goes, along the bottom.
            RectTransform journey = UiKit.Rect("Journey", _play.transform);
            _journey = journey.gameObject;
            UiKit.Place(journey, new Vector2(0.5f, 0f), new Vector2(0f, 66f), new Vector2(700f, 70f));
            Image line = UiKit.Box("Line", journey, Palette.WithAlpha(Palette.StoneDark, 0.45f));
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(JourneyHalf * 2f, 5f));
            line.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            line.rectTransform.anchoredPosition = Vector2.zero;
            foreach ((string picture, float x) in new[] { ("PlanetEarth", -JourneyHalf - 44f), (_flow.Level.Info.Picture, JourneyHalf + 44f) })
            {
                RectTransform end = UiKit.Rect(picture, journey);
                end.anchorMin = end.anchorMax = end.pivot = new Vector2(0.5f, 0.5f);
                end.anchoredPosition = new Vector2(x, 0f);
                end.sizeDelta = new Vector2(66f, 66f);
                var raw = end.gameObject.AddComponent<RawImage>();
                raw.texture = Resources.Load<Texture2D>("Sky/" + picture);
                raw.raycastTarget = false;
            }
            Image marker = UiKit.Box("Marker", journey, Palette.Copper);
            marker.sprite = UiKit.ArrowIcon(true);
            _journeyMarker = marker.rectTransform;
            _journeyMarker.anchorMin = _journeyMarker.anchorMax = _journeyMarker.pivot = new Vector2(0.5f, 0.5f);
            _journeyMarker.sizeDelta = new Vector2(40f, 40f);
            _journeyMarker.localEulerAngles = new Vector3(0f, 0f, -90f);

            // The endless trip has nowhere to arrive: the wave and the battery are shown there instead.
            RectTransform endless = UiKit.Rect("Endless", _play.transform);
            UiKit.Place(endless, new Vector2(0.5f, 0f), new Vector2(0f, 66f), new Vector2(700f, 70f));
            _endless = endless.gameObject;
            // On a strip of paper, so that it can be read over the engines' fire.
            Image strip = UiKit.Box("Strip", endless, Palette.WithAlpha(Palette.Paper, 0.9f));
            UiKit.Place(strip.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 64f));
            strip.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            strip.rectTransform.anchoredPosition = new Vector2(20f, 0f);
            _waveText = UiKit.Label("Wave", endless, "", 44f, Palette.Copper, TextAlignmentOptions.Right);
            UiKit.Place(_waveText.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 60f));
            _waveText.rectTransform.pivot = new Vector2(1f, 0.5f);
            _waveText.rectTransform.anchoredPosition = new Vector2(-40f, 0f);
            TextMeshProUGUI power = UiKit.Label("Power", endless, "電力", 34f, Palette.StoneDark, TextAlignmentOptions.Left);
            UiKit.Place(power.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(90f, 50f));
            power.rectTransform.pivot = new Vector2(0f, 0.5f);
            power.rectTransform.anchoredPosition = new Vector2(20f, 0f);
            _cells = new Image[_flow.Rules.endlessLives];
            for (int i = 0; i < _cells.Length; i++)
            {
                _cells[i] = UiKit.Box("Cell" + i, endless, Palette.Copper);
                RectTransform cell = _cells[i].rectTransform;
                cell.anchorMin = cell.anchorMax = cell.pivot = new Vector2(0.5f, 0.5f);
                cell.anchoredPosition = new Vector2(128f + i * 62f, 0f);
                cell.sizeDelta = new Vector2(52f, 30f);
            }
            _journey.SetActive(!_flow.Level.endless);
            _endless.SetActive(_flow.Level.endless);

            // Keyboard reminder, for when no camera is in use.
            _timeText = UiKit.Label("Hint", _play.transform, "空白鍵 跳　S 蹲下　W 舉手　Esc 暫停", 26f, Palette.WithAlpha(Palette.StoneDark, 0.8f));
            UiKit.Place(_timeText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1200f, 36f));

            // The action prompt: a big icon and a few words, top centre.
            Image promptBg = UiKit.Box("Prompt", _play.transform, Palette.WithAlpha(Palette.Paper, 0.9f));
            _promptRoot = promptBg.rectTransform;
            _promptRoot.anchorMin = _promptRoot.anchorMax = new Vector2(0.5f, 1f);
            _promptRoot.pivot = new Vector2(0.5f, 0.5f);
            _promptRoot.anchoredPosition = new Vector2(0f, -130f);
            _promptRoot.sizeDelta = new Vector2(640f, 170f);
            _promptIcon = UiKit.Box("Icon", promptBg.transform, Palette.Copper);
            UiKit.Place(_promptIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(130f, 130f));
            _promptIcon.preserveAspect = true;
            _promptText = UiKit.Label("Text", promptBg.transform, "", 76f, Palette.Pencil, TextAlignmentOptions.Left);
            UiKit.Place(_promptText.rectTransform, new Vector2(0f, 1f), new Vector2(180f, -14f), new Vector2(450f, 96f));
            _promptSub = UiKit.Label("Sub", promptBg.transform, "", 36f, Palette.StoneDark, TextAlignmentOptions.Left);
            UiKit.Place(_promptSub.rectTransform, new Vector2(0f, 0f), new Vector2(184f, 14f), new Vector2(450f, 48f));
            // For a combo: its moves in a row, in the order to do them.
            for (int i = 0; i < _comboIcons.Length; i++)
            {
                _comboIcons[i] = UiKit.Box("Move" + i, promptBg.transform, Palette.StoneDark);
                UiKit.Place(_comboIcons[i].rectTransform, new Vector2(0f, 0f), new Vector2(188f + i * 92f, 6f), new Vector2(66f, 66f));
                _comboIcons[i].preserveAspect = true;
                _comboIcons[i].gameObject.SetActive(false);
            }
            _promptRoot.gameObject.SetActive(false);
        }

        void BuildPause()
        {
            _pause = Panel("Pause");
            Image scrim = UiKit.Box("Scrim", _pause.transform, Palette.WithAlpha(Palette.Pencil, 0.7f));
            UiKit.Stretch(scrim.rectTransform);
            scrim.raycastTarget = true;
            Image card = UiKit.Box("Card", _pause.transform, Palette.Paper);
            UiKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 660f));
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            _pauseTitle = UiKit.Label("Title", card.transform, "休息一下", 84f, Palette.Pencil);
            UiKit.Place(_pauseTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(660f, 110f));

            Button resume = UiKit.TextButton("Resume", card.transform, "繼續", () => _flow.Resume(), true);
            UiKit.Place((RectTransform)resume.transform, new Vector2(0.5f, 1f), new Vector2(0f, -180f), new Vector2(440f, 96f));
            Button restart = UiKit.TextButton("Restart", card.transform, "重新開始", () => _flow.Restart(), false);
            UiKit.Place((RectTransform)restart.transform, new Vector2(0.5f, 1f), new Vector2(0f, -296f), new Vector2(440f, 96f));
            Button home = UiKit.TextButton("Home", card.transform, "回首頁", () => _flow.GoHome(), false);
            UiKit.Place((RectTransform)home.transform, new Vector2(0.5f, 1f), new Vector2(0f, -412f), new Vector2(440f, 96f));

            // Volume: five steps, a minus and a plus.
            Button quieter = UiKit.TextButton("VolDown", card.transform, "－", () => ChangeVolume(-0.2f), false);
            UiKit.Place((RectTransform)quieter.transform, new Vector2(0.5f, 0f), new Vector2(-175f, 44f), new Vector2(90f, 80f));
            Button louder = UiKit.TextButton("VolUp", card.transform, "＋", () => ChangeVolume(0.2f), false);
            UiKit.Place((RectTransform)louder.transform, new Vector2(0.5f, 0f), new Vector2(175f, 44f), new Vector2(90f, 80f));
            _volumeText = UiKit.Label("Volume", card.transform, "", 38f, Palette.StoneDark);
            UiKit.Place(_volumeText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 58f), new Vector2(250f, 52f));
            RefreshVolume();
        }

        void BuildResult()
        {
            _result = Panel("Result");
            Image scrim = UiKit.Box("Scrim", _result.transform, Palette.WithAlpha(Palette.Pencil, 0.6f));
            UiKit.Stretch(scrim.rectTransform);
            scrim.raycastTarget = true;
            Image card = UiKit.Box("Card", _result.transform, Palette.Paper);
            UiKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 940f));
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            _resultTitle = UiKit.Label("Title", card.transform, "任務完成！", 96f, Palette.Copper);
            UiKit.Place(_resultTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(940f, 120f));

            for (int i = 0; i < 3; i++)
            {
                Image star = UiKit.Box("Star" + i, card.transform, Palette.WithAlpha(Palette.StoneDark, 0.25f));
                star.sprite = _iconStar;
                RectTransform rt = star.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2((i - 1) * 210f, -270f + (i == 1 ? 24f : 0f));
                rt.sizeDelta = new Vector2(190f, 190f);
                _resultStars[i] = star;
            }

            _resultWaves = UiKit.Label("Waves", card.transform, "", 150f, Palette.Copper);
            UiKit.Place(_resultWaves.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -180f), new Vector2(940f, 200f));
            _resultWaves.gameObject.SetActive(false);

            _resultStats = UiKit.Label("Stats", card.transform, "", 50f, Palette.Pencil);
            UiKit.Place(_resultStats.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -400f), new Vector2(940f, 150f));
            _resultStats.lineSpacing = 18f;
            _resultBadge = UiKit.Label("Badge", card.transform, "", 42f, Palette.Copper);
            UiKit.Place(_resultBadge.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -566f), new Vector2(940f, 60f));

            _resultAlien = UiKit.Rect("Alien", card.transform);
            UiKit.Place(_resultAlien, new Vector2(0.5f, 1f), new Vector2(0f, -640f), new Vector2(940f, 130f));

            Button again = UiKit.TextButton("Again", card.transform, "再玩一次", () => _flow.Restart(), true);
            UiKit.Place((RectTransform)again.transform, new Vector2(0.5f, 0f), new Vector2(-210f, 44f), new Vector2(380f, 100f));
            again.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            Button home = UiKit.TextButton("Home", card.transform, "回選星球", () => _flow.GoHome(true), false);
            UiKit.Place((RectTransform)home.transform, new Vector2(0.5f, 0f), new Vector2(210f, 44f), new Vector2(380f, 100f));
            home.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
        }

        // ── Flow events ──────────────────────────────────────────────────

        void OnRunCreated()
        {
            _runner = _flow.Runner;
            _score = _flow.Score;
            _runner.EventStarted += OnEventStarted;
            _runner.EventResolved += OnEventResolved;
            _runner.JumpCounted += _ => _jumpPunch = 1f;
            _score.BoostStarted += () => Pop("能量全開！", Palette.Copper, 110f, 1.1f, true);
            _shownCombo = 0;
            if (_runner.Endless)
            {
                _runner.WaveStarted += wave =>
                {
                    _waveText.text = "第 " + wave + " 波";
                    Pop("第 " + wave + " 波！", Palette.Copper, 130f, 1.4f, true);
                };
                _runner.LivesChanged += lost =>
                {
                    _cellPunch = 1f;
                    if (!lost) _flow.Audio.Play(Sfx.Star);
                };
                _waveText.text = "準備出發";
            }
        }

        void OnStateChanged(FlowState state)
        {
            bool inRun = _flow.Runner != null;
            _home.SetActive(state == FlowState.Home && _menus.Current == Menus.Screen.None);
            _tutorial.SetActive(state == FlowState.Tutorial);
            if (state != FlowState.Tutorial && _tutorialPrompt)
            {
                _tutorialPrompt = false;
                _promptText.fontSize = 76f;
                if (_promptEvent == null) _promptRoot.gameObject.SetActive(false);
            }
            _calib.SetActive(state == FlowState.Calibrating);
            _pause.SetActive(state == FlowState.Paused);
            _result.SetActive(state == FlowState.Result);
            _play.SetActive(inRun && state != FlowState.Home && state != FlowState.Result && state != FlowState.Landing);

            if (state == FlowState.Home) RefreshHome();
            if (state == FlowState.Paused) RefreshVolume();
            if (state == FlowState.Result) ShowResult();
            if (state != FlowState.Countdown && state != FlowState.Playing && state != FlowState.Tutorial && state != FlowState.Landing) _bigText.gameObject.SetActive(false);
            if (state == FlowState.Landing) Pop(_flow.Level.Info.DepartText, Palette.Copper, 110f, 1.8f);
        }

        void OnCountdownTick(int number)
        {
            if (number > 0) Pop(number.ToString(), Palette.Copper, 240f, 0.9f);
            else Pop("出發！", Palette.Copper, 170f, 0.8f);
        }

        void OnEventStarted(ActiveEvent e)
        {
            _promptEvent = e;
            _promptPunch = 1f;
            _restPrompt = false;
            _promptText.fontSize = 76f;
            _promptRoot.gameObject.SetActive(true);
            switch (e.Type)
            {
                case LevelEventType.Meteor: SetPrompt(_iconUp, "跳！", "擊碎隕石"); break;
                case LevelEventType.Satellite: SetPrompt(_iconDown, "蹲下！", "衛星飛過頭上"); break;
                case LevelEventType.Alien: SetPrompt(_iconHand, "舉手！", "邀請外星朋友一起飛"); break;
                case LevelEventType.BeatGroup: SetPrompt(_iconDisc, "跟著節拍跳！", "隕石進光圈就跳，擊碎它"); break;
                case LevelEventType.BlackHoleMonster: SetPrompt(_iconUp, "快跳！", "把" + MonsterName(e) + "跳小"); break;
                case LevelEventType.Sandstorm: SetPrompt(_iconStand, "站好別動！", "沙塵暴來了"); break;
                case LevelEventType.RingDive: SetPrompt(_iconDown, "蹲住！", "從土星環下面鑽過去"); break;
                case LevelEventType.Combo: ShowComboMove(e); break;
            }
        }

        string MonsterName(ActiveEvent e)
        {
            return Rewards.MonsterOf(e.Theme, e.Ordinal).Name;
        }

        void SetPrompt(Sprite icon, string text, string sub)
        {
            _promptIcon.sprite = icon;
            _promptText.text = text;
            _promptSub.text = sub;
            foreach (Image move in _comboIcons) move.gameObject.SetActive(false);
        }

        Sprite MoveIcon(ComboMove move)
        {
            return move == ComboMove.Jump ? _iconUp : move == ComboMove.Squat ? _iconDown : _iconHand;
        }

        // A combo shows the move to do now, big, and under it all of its moves in order: the
        // ones done faded, the one to do now in copper, the ones to come in grey.
        void ShowComboMove(ActiveEvent e)
        {
            ComboMove now = e.Moves[Mathf.Min(e.MovesDone, e.Moves.Length - 1)];
            SetPrompt(MoveIcon(now), now == ComboMove.Jump ? "跳！" : now == ComboMove.Squat ? "蹲下！" : "舉手！", "");
            for (int i = 0; i < _comboIcons.Length; i++)
            {
                bool used = i < e.Moves.Length;
                _comboIcons[i].gameObject.SetActive(used);
                if (!used) continue;
                _comboIcons[i].sprite = MoveIcon(e.Moves[i]);
                _comboIcons[i].color = i < e.MovesDone ? Palette.WithAlpha(Palette.Copper, 0.3f)
                    : i == e.MovesDone ? Palette.Copper : Palette.WithAlpha(Palette.StoneDark, 0.7f);
                _comboIcons[i].rectTransform.localScale = Vector3.one * (i == e.MovesDone ? 1.15f : 0.9f);
            }
        }

        void OnEventResolved(ActiveEvent e)
        {
            if (_promptEvent == e)
            {
                _promptEvent = null;
                _promptRoot.gameObject.SetActive(false);
            }
            if (e.Success)
            {
                string word = e.Type == LevelEventType.BlackHoleMonster ? MonsterName(e) + "變成星星了！"
                    : e.Type == LevelEventType.Alien ? "救到朋友了！"
                    : e.Type == LevelEventType.Sandstorm ? "沙塵暴過去了！"
                    : e.Type == LevelEventType.RingDive ? "鑽過去了！"
                    : e.Type == LevelEventType.Combo ? "黑洞鎖打開了！"
                    : e.Type == LevelEventType.BeatGroup ? "節拍高手！" : e.Type == LevelEventType.Meteor ? "擊碎了！" : "漂亮！";
                // A meteor shower's points were given rock by rock: it has nothing more to add.
                string points = e.PointsGained > 0 ? "　<size=70%>+" + e.PointsGained + "</size>" : "";
                Pop(word + points, Palette.Copper, e.Type == LevelEventType.BlackHoleMonster ? 84f : 100f, 0.9f);
            }
            else
            {
                string word = e.Type == LevelEventType.BlackHoleMonster ? MonsterName(e) + "睡著飄走了"
                    : e.Type == LevelEventType.Sandstorm ? "被風吹歪了，沒關係" : "沒關係，再試一次";
                Pop(word, Palette.StoneDark, 76f, 0.9f);
            }
        }

        // stepAside: a word that can come in the middle of an event gives way to the event's prompt.
        void Pop(string text, Color color, float size, float seconds, bool stepAside = false)
        {
            _bigText.text = text;
            _bigText.color = color;
            _bigText.fontSize = size;
            _bigText.gameObject.SetActive(true);
            _bigTextTimer = seconds;
            _bigText.rectTransform.localScale = Vector3.one * 1.35f;
            // To one side and smaller while a prompt is up, so that what to do can still be read.
            bool aside = stepAside && _promptRoot != null && _promptRoot.gameObject.activeSelf;
            _bigText.rectTransform.anchoredPosition = aside ? BigTextAside : BigTextPlace;
            if (aside) _bigText.fontSize = Mathf.Min(size, BigTextAsideSize);
        }

        void RefreshHome()
        {
            _inputLabel.text = _boot.UsingCamera ? "輸入：攝影機" : _boot.CameraAvailable ? "輸入：鍵盤" : "輸入：鍵盤（沒有攝影機）";
            _timeText.gameObject.SetActive(!_boot.UsingCamera);
            SaveData save = _flow.Save;
            int visited = 0;
            foreach (LevelInfo level in LevelDefinition.Catalogue) if (save.IsCompleted(level.Id)) visited++;
            _homeBest.text = visited > 0
                ? "去過 " + visited + " / " + LevelDefinition.Catalogue.Length + " 個地方\n累積星星 " + save.collection.total_stars_earned
                : "";
        }

        void ChangeVolume(float delta)
        {
            SettingsData s = _flow.Save.settings;
            s.master_volume = Mathf.Clamp01(Mathf.Round((s.master_volume + delta) * 5f) / 5f);
            AudioGain.Music = 0.55f * s.master_volume;
            AudioGain.Sfx = 0.9f * s.master_volume;
            SaveService.Save(_flow.Save);
            _flow.Audio.Play(Sfx.Tick);
            RefreshVolume();
        }

        void RefreshVolume()
        {
            if (_volumeText == null || _flow.Save == null) return;
            int steps = Mathf.RoundToInt(_flow.Save.settings.master_volume * 5f);
            _volumeText.text = "音量 " + new string('■', steps) + new string('□', 5 - steps);
        }

        void ShowResult()
        {
            int stars = _flow.LastStars;
            bool endless = _flow.Level.endless;
            _resultTitle.text = endless ? "無盡宇宙"
                : stars >= 3 ? "太厲害了！" : stars == 2 ? "任務完成！" : _flow.Level.Info.ArriveText;
            _resultStats.text = "跳了 " + _score.JumpCount + " 下　　" + _score.Score + " 分\n"
                + "完成 " + _score.EventsSucceeded + " / " + _score.EventsTotal + " 個任務　　最高連續 " + _score.BestCombo;
            string news = _flow.LastRunNewBadge ? "得到" + _flow.Level.Info.Title + "徽章！" : "";
            string more = _flow.LastRunFinishedAll ? "全部完成！無盡宇宙開放了！"
                : _flow.LastRunOpened != null ? LevelDefinition.InfoOf(_flow.LastRunOpened).Title + "可以去了！" : "";
            _resultBadge.text = news.Length > 0 && more.Length > 0 ? news + "　" + more : news + more;
            if (endless)
            {
                int best = _flow.Save.Level(LevelDefinition.EndlessId).best_waves;
                _resultBadge.text = _flow.LastRunRecord && _flow.LastWaves > 0 ? "新紀錄！" : best > 0 ? "最遠紀錄 " + best + " 波" : "下次飛更遠！";
                _resultWaves.text = "飛過 " + _flow.LastWaves + " 波";
            }
            _resultWaves.gameObject.SetActive(endless);
            // The endless trip gives no stars: how far it got stands in their place.
            foreach (Image star in _resultStars) star.gameObject.SetActive(!endless);
            for (int i = _resultAlien.childCount - 1; i >= 0; i--) Destroy(_resultAlien.GetChild(i).gameObject);
            if (_flow.LastAlienDrop != null && Rewards.TryGetAlien(_flow.LastAlienDrop, out Rewards.Alien alien))
            {
                RectTransform badge = UiKit.AlienBadge(_resultAlien, alien, true, 96f);
                badge.anchoredPosition = new Vector2(-230f, -8f);
                string words = "「" + alien.Name + "」又來找你玩了";
                if (_flow.LastAlienIsNew)
                {
                    // Every friend new to the picture book is named.
                    words = "新朋友";
                    for (int i = 0; i < _flow.LastNewAliens.Count; i++)
                        if (Rewards.TryGetAlien(_flow.LastNewAliens[i], out Rewards.Alien friend)) words += (i > 0 ? "和" : "") + "「" + friend.Name + "」";
                    words += "跟你回家了！";
                }
                TextMeshProUGUI text = UiKit.Label("Text", _resultAlien, words, _flow.LastNewAliens.Count > 1 ? 32f : 40f, Palette.Pencil, TextAlignmentOptions.Left);
                UiKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-150f, 0f), new Vector2(620f, 60f));
                text.rectTransform.pivot = new Vector2(0f, 0.5f);
            }
            for (int i = 0; i < 3; i++)
            {
                _resultStars[i].color = Palette.WithAlpha(Palette.StoneDark, 0.25f);
                _resultStars[i].rectTransform.localScale = Vector3.one;
            }
            _resultTimer = 0f;
            _resultStarsShown = 0;
        }

        // ── Per-frame ────────────────────────────────────────────────────

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            FlowState state = _flow.State;

            // Screen fade: in from the paper-dark value when a scene starts.
            _fadeAlpha = Mathf.MoveTowards(_fadeAlpha, 0f, dt / 0.3f);
            _fade.alpha = _fadeAlpha;

            if (state == FlowState.Home)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                {
                    if (_menus.Current == Menus.Screen.None) _menus.Show(Menus.Screen.Planets);
                    else if (_menus.Current == Menus.Screen.Planets || _menus.Current == Menus.Screen.Placement) _menus.ChooseDefault();
                }
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.6f);
                _homePrompt.alpha = pulse;
            }

            if (state == FlowState.Calibrating) UpdateCalibration();
            if (_score != null && _play.activeSelf) UpdatePlay(dt);
            if (state == FlowState.Result) UpdateResult(dt);
            if (state == FlowState.Landing && !_arrivalShown && _flow.LandingTime >= GameFlow.LandingTouchdown + 0.8f)
            {
                _arrivalShown = true;
                Pop(_flow.Level.Info.ArriveText, Palette.Copper, 150f, 2.6f);
            }

            if (_bigText.gameObject.activeSelf)
            {
                _bigTextTimer -= dt;
                RectTransform rt = _bigText.rectTransform;
                rt.localScale = Vector3.Lerp(rt.localScale, Vector3.one, 1f - Mathf.Exp(-14f * dt));
                _bigText.alpha = Mathf.Clamp01(_bigTextTimer / 0.25f);
                if (_bigTextTimer <= 0f) _bigText.gameObject.SetActive(false);
            }
        }

        void UpdateCalibration()
        {
            MotionDetector d = _flow.Detector;
            bool lost = _flow.PauseReason == PauseReason.TrackingLost;
            string text;
            switch (d.CalibrationStatus)
            {
                case CalibrationStatus.NoPerson: text = lost ? "找不到你了，回到鏡頭前面" : "站到鏡頭前面"; break;
                case CalibrationStatus.OutOfFrame: text = "整個人都要在畫面裡喔"; break;
                case CalibrationStatus.TooFar: text = "靠近一點"; break;
                case CalibrationStatus.TooClose: text = "往後退一步"; break;
                case CalibrationStatus.TooDark: text = "太暗了，開個燈吧"; break;
                case CalibrationStatus.Moving: text = "站好不要動"; break;
                case CalibrationStatus.Holding: text = "很好，站好不要動"; break;
                default: text = "準備好了！"; break;
            }
            var source = _flow.Source as IPosePreview;
            if (source != null && source.Problem != null) text = source.Problem;
            bool placed = d.CalibrationStatus == CalibrationStatus.Holding || d.CalibrationStatus == CalibrationStatus.Ready;
            foreach (Image edge in _standZone) edge.color = placed ? Palette.TrimTeal : Palette.Paper;
            _nextCamera.SetActive(source != null && _boot.CameraCount > 1);
            _cameraName.text = source != null ? source.CurrentDevice : "";
            _calibText.text = text;
            UpdatePreview(source);
            _calibFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(d.CalibrationProgress), 1f);
        }

        void UpdatePreview(IPosePreview source)
        {
            Texture picture = source != null ? source.PreviewTexture : null;
            _previewRoot.gameObject.SetActive(picture != null);
            if (picture == null) return;
            _preview.texture = picture;
            Rect area = _preview.rectTransform.rect;
            PoseFrame frame = source.LatestFrame;
            for (int i = 0; i < _previewDots.Length; i++)
            {
                bool show = frame != null && frame.HasPose && frame.Landmarks[PreviewJoints[i]].Visibility >= 0.5f;
                _previewDots[i].gameObject.SetActive(show);
                if (!show) continue;
                Landmark p = frame.Landmarks[PreviewJoints[i]];
                // Mirrored like the picture, and image y points down.
                _previewDots[i].anchoredPosition = new Vector2((1f - p.X) * area.width, (1f - p.Y) * area.height);
            }
        }

        void UpdatePlay(float dt)
        {
            // Energy bar, or the boost countdown while boosting.
            float fill = _score.IsBoosting
                ? _score.BoostRemaining / Mathf.Max(0.01f, _flow.Rules.boostSeconds)
                : _score.Energy / (float)Mathf.Max(1, _score.EnergyMax);
            Vector2 max = _energyFill.rectTransform.anchorMax;
            max.x = Mathf.Lerp(max.x, Mathf.Clamp01(fill), 1f - Mathf.Exp(-12f * dt));
            _energyFill.rectTransform.anchorMax = max;
            _energyFill.color = _score.IsBoosting ? Color.Lerp(Palette.Copper, Palette.Glow, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 14f)) : Palette.Copper;
            _energyLabel.text = _score.IsBoosting ? "火箭全速！分數 ×2" : "火箭能量　跳越多飛越快";
            // The journey: the marker travels from the Earth to the destination as the level goes on.
            float journey = Mathf.Clamp01((float)(_flow.LevelTime / Mathf.Max(1f, _flow.Level.duration)));
            _journeyMarker.anchoredPosition = new Vector2(Mathf.Lerp(-JourneyHalf, JourneyHalf, journey), 0f);
            if (_runner != null && _runner.Endless)
            {
                _cellPunch = Mathf.MoveTowards(_cellPunch, 0f, dt * 4f);
                for (int i = 0; i < _cells.Length; i++)
                {
                    bool full = i < _runner.Lives;
                    _cells[i].color = full ? Palette.Copper : Palette.WithAlpha(Palette.StoneDark, 0.25f);
                    // The cell just lost, or just given back, jumps.
                    bool changed = i == _runner.Lives || i == _runner.Lives - 1;
                    _cells[i].rectTransform.localScale = Vector3.one * (1f + (changed ? 0.5f * _cellPunch : 0f));
                }
            }
            _energyBar.localScale = Vector3.one * (_score.IsBoosting ? 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 14f) : 1f);

            _jumpCount.text = _score.JumpCount.ToString();
            _jumpPunch = Mathf.MoveTowards(_jumpPunch, 0f, dt * 6f);
            _jumpCount.rectTransform.localScale = Vector3.one * (1f + 0.28f * _jumpPunch);
            _scoreText.text = _score.Score + " 分";

            if (_score.Combo != _shownCombo)
            {
                if (_score.Combo > _shownCombo) _comboPunch = 1f;
                _shownCombo = _score.Combo;
            }
            _comboText.text = _score.Combo >= 2 ? "連續 " + _score.Combo + "　×" + _score.ComboMultiplier.ToString("0.#") : "";
            _comboPunch = Mathf.MoveTowards(_comboPunch, 0f, dt * 5f);
            _comboText.rectTransform.localScale = Vector3.one * (1f + 0.3f * _comboPunch);

            // The prompt pops in, then breathes.
            if (_tutorialPrompt && _promptEvent == null)
            {
                _promptPunch = Mathf.MoveTowards(_promptPunch, 0f, dt * 5f);
                _promptRoot.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(Time.unscaledTime * 9f) + 0.3f * _promptPunch);
            }
            if (_promptEvent != null)
            {
                _promptPunch = Mathf.MoveTowards(_promptPunch, 0f, dt * 5f);
                float breathe = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 9f);
                _promptRoot.localScale = Vector3.one * (breathe + 0.3f * _promptPunch);
                double now = _flow.LevelTime;
                if (_promptEvent.Type == LevelEventType.BlackHoleMonster)
                {
                    int left = Mathf.Max(0, Mathf.CeilToInt((float)(_promptEvent.WindowEnd - now)));
                    _promptSub.text = _promptEvent.Progress + " / " + _promptEvent.Target + "　剩 " + left + " 秒";
                }
                else if (_promptEvent.Type == LevelEventType.BeatGroup && now >= _promptEvent.FirstBeatTime - 0.2)
                {
                    _promptSub.text = "跳中 " + _promptEvent.BeatsHit + " 下";
                }
                else if ((_promptEvent.Type == LevelEventType.Sandstorm || _promptEvent.Type == LevelEventType.RingDive) && now >= _promptEvent.WindowStart)
                {
                    int left = Mathf.Max(1, Mathf.CeilToInt((float)(_promptEvent.HoldNeeded - _promptEvent.Held)));
                    _promptSub.text = (_promptEvent.Type == LevelEventType.Sandstorm ? "不要動　再撐 " : "蹲著　再撐 ") + left + " 秒";
                }
                else if (_promptEvent.Type == LevelEventType.Combo) ShowComboMove(_promptEvent);
            }

            // The breather in the middle of the level: nothing to do, and it says so.
            bool resting = _flow.State == FlowState.Playing && _promptEvent == null && _flow.Level.IsResting(_flow.LevelTime);
            if (resting)
            {
                if (!_restPrompt)
                {
                    _restPrompt = true;
                    _promptPunch = 1f;
                    _promptRoot.gameObject.SetActive(true);
                    SetPrompt(_iconStar, "休息一下", "");
                    _promptText.fontSize = 66f;
                }
                int left = Mathf.Max(1, Mathf.CeilToInt((float)_flow.Level.RestLeft(_flow.LevelTime)));
                _promptSub.text = "深呼吸　" + left + " 秒後繼續";
                _promptPunch = Mathf.MoveTowards(_promptPunch, 0f, dt * 5f);
                _promptRoot.localScale = Vector3.one * (1f + 0.02f * Mathf.Sin(Time.unscaledTime * 3f) + 0.3f * _promptPunch);
            }
            else if (_restPrompt && _flow.State == FlowState.Playing)
            {
                _restPrompt = false;
                _promptText.fontSize = 76f;
                if (_promptEvent == null) _promptRoot.gameObject.SetActive(false);
            }
        }

        void UpdateResult(float dt)
        {
            // Stars arrive one at a time.
            _resultTimer += dt;
            int due = Mathf.Min(_flow.LastStars, Mathf.FloorToInt((_resultTimer - 0.5f) / 0.45f) + 1);
            if (_resultTimer < 0.5f) due = 0;
            while (_resultStarsShown < due)
            {
                Image star = _resultStars[_resultStarsShown];
                star.color = Palette.Copper;
                star.rectTransform.localScale = Vector3.one * 1.6f;
                _flow.Audio.Play(Sfx.Star);
                _resultStarsShown++;
            }
            foreach (Image star in _resultStars)
            {
                RectTransform rt = star.rectTransform;
                rt.localScale = Vector3.Lerp(rt.localScale, Vector3.one, 1f - Mathf.Exp(-10f * dt));
            }
        }
    }
}
