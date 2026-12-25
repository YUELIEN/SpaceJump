using System;
using SpaceJump.Audio;
using SpaceJump.Data;
using SpaceJump.Game;
using SpaceJump.Motion;
using SpaceJump.Pose;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SpaceJump
{
    public enum FlowState
    {
        Home,
        Calibrating,
        Tutorial,
        Countdown,
        Playing,
        Paused,
        Result,
        /// <summary>The level is won: a short film of the flight to the planet and the landing, nothing to do but watch.</summary>
        Landing,
    }

    public enum PauseReason { None, TrackingLost, Manual }

    /// <summary>
    /// The one owner of the run's state. Screens, views and audio listen to StateChanged
    /// instead of reaching into gameplay code.
    /// </summary>
    public sealed class GameFlow : MonoBehaviour
    {
        const float CountdownSeconds = 3f;
        const float MinBrightness = 0.12f;

        const float TutorialReplaySeconds = 15f;
        public const int TutorialSteps = 3;

        // Set before a scene reload so the new scene goes straight into a run ("play again").
        static bool s_startOnLoad;
        // The level the scene is built for. It stays through scene reloads (play again, go home).
        static string s_levelId = LevelDefinition.Catalogue[0].Id;
        public static string SelectedLevelId => s_levelId;
        /// <summary>Set before a scene reload so the home screen opens on the planet list.</summary>
        public static bool OpenPlanetsOnLoad;

        public FlowState State { get; private set; } = FlowState.Home;
        public PauseReason PauseReason { get; private set; }
        public event Action<FlowState> StateChanged;
        /// <summary>Raised every time the countdown shows a new number (3, 2, 1) and 0 for "go".</summary>
        public event Action<int> CountdownTick;
        /// <summary>A new run was created: subscribe to Runner and Score now.</summary>
        public event Action RunCreated;
        /// <summary>The tutorial moved to a step (0 one jump, 1 a run of jumps, 2 standing still), or is showing it again.</summary>
        public event Action<int> TutorialPrompt;

        public MotionDetector Detector { get; private set; }
        public MotionConfig MotionConfig { get; private set; }
        public GameRules Rules { get; private set; }
        public LevelDefinition Level { get; private set; }
        public LevelRunner Runner { get; private set; }
        public ScoreKeeper Score { get; private set; }
        public SaveData Save { get; private set; }
        public AudioDirector Audio { get; private set; }

        /// <summary>Seconds since the countdown ended, not counting pauses.</summary>
        public double LevelTime => State == FlowState.Playing
            ? Math.Max(_frozenLevelTime, AudioSettings.dspTime - _levelStartDsp)
            : _frozenLevelTime;

        /// <summary>How long after the last event the landing begins: time for its ending to play out.</summary>
        public const float LandingDelay = 2f;
        public const float LandingSeconds = 10f;
        /// <summary>How far into the landing the feet touch the ground.</summary>
        public const float LandingTouchdown = 6f;
        /// <summary>Seconds into the landing. 0 before it.</summary>
        public float LandingTime { get; private set; }

        public float CountdownRemaining { get; private set; }
        public int LastStars { get; private set; }
        public bool LastRunNewBadge { get; private set; }
        /// <summary>The level this run opened by finishing its own for the first time, or null.</summary>
        public string LastRunOpened { get; private set; }
        /// <summary>True when this run finished the last level for the first time.</summary>
        public bool LastRunFinishedAll { get; private set; }
        /// <summary>The alien friend this run gave (the first new one, if any was new), or null.</summary>
        public string LastAlienDrop { get; private set; }
        public bool LastAlienIsNew { get; private set; }
        /// <summary>Every friend this run added to the picture book.</summary>
        public readonly System.Collections.Generic.List<string> LastNewAliens = new System.Collections.Generic.List<string>();
        public int TutorialStep { get; private set; }
        /// <summary>The tutorial's run of jumps: how many so far.</summary>
        public int TutorialRun { get; private set; }
        /// <summary>The tutorial's standing still: seconds so far.</summary>
        public float TutorialStill { get; private set; }
        /// <summary>The endless trip: waves cleared in the run just ended, and whether that beat the best before.</summary>
        public int LastWaves { get; private set; }
        public bool LastRunRecord { get; private set; }
        /// <summary>The run just ended in numbers, and two short lines about it for the child.</summary>
        public SessionStats LastStats { get; private set; }
        public string LastPraise { get; private set; }
        public string LastNext { get; private set; }

        IPoseSource _source;
        public IPoseSource Source => _source;
        double _levelStartDsp;
        double _frozenLevelTime;
        int _lastCountdownNumber;
        bool _tutorialPending;
        float _tutorialTimer;
        float _tutorialLastJump;
        readonly System.Collections.Generic.List<string> _rescued = new System.Collections.Generic.List<string>();
        readonly System.Collections.Generic.List<string> _beaten = new System.Collections.Generic.List<string>();
        bool _resumeAfterCountdown;

        public void Init(IPoseSource source, MotionConfig motionConfig, LevelDefinition level, GameRules rules, AudioDirector audio)
        {
            MotionConfig = motionConfig;
            Level = level;
            Rules = rules;
            Audio = audio;
            Save = SaveService.Load();
            AudioGain.Music = 0.55f * Save.settings.master_volume;
            AudioGain.Sfx = 0.9f * Save.settings.master_volume;
            Detector = new MotionDetector(motionConfig);
            Detector.MotionDetected += OnMotion;
            SetSource(source);
        }

        /// <summary>Swap where pose frames come from (the rope or the keyboard).</summary>
        public void SetSource(IPoseSource source)
        {
            if (_source != null)
            {
                _source.PoseFrameReady -= OnPoseFrame;
                _source.StopSource();
            }
            _source = source;
            if (_source != null)
            {
                _source.PoseFrameReady += OnPoseFrame;
                _source.StartSource();
            }
        }

        void Start()
        {
            Time.timeScale = 1f;
            if (s_startOnLoad)
            {
                s_startOnLoad = false;
                StartRun();
            }
        }

        void OnDestroy()
        {
            if (_source != null) _source.PoseFrameReady -= OnPoseFrame;
            Time.timeScale = 1f;
        }

        void OnPoseFrame(PoseFrame frame)
        {
            Detector.ImageTooDark = frame.Brightness < MinBrightness;
            Detector.Process(frame);
        }

        // ── Transitions ──────────────────────────────────────────────────

        /// <summary>Home → calibration → countdown → playing.</summary>
        public void StartRun()
        {
            if (State != FlowState.Home) return;
            Score = new ScoreKeeper(Rules);
            Runner = new LevelRunner(Level, Rules, Score, Environment.TickCount);
            Runner.Finished += OnLevelFinished;
            Runner.EventResolved += OnEventResolved;
            _rescued.Clear();
            _beaten.Clear();
            _frozenLevelTime = 0;
            LandingTime = 0f;
            // The first time, the three things a rope can say are taught before the level starts.
            _tutorialPending = !Save.Level("tutorial").completed;
            TutorialStep = 0;
            RunCreated?.Invoke();
            Detector.Reset();
            Detector.BeginCalibration(MotionConfig.calibHoldSeconds);
            Set(FlowState.Calibrating);
        }

        /// <summary>
        /// Start a run of the level with this id: at once when it is the one this scene was built
        /// for, otherwise after loading the scene again for it (its own music, its own planet).
        /// </summary>
        public void StartLevel(string id)
        {
            if (State != FlowState.Home || !IsOpen(id)) return;
            if (id == Level.levelId)
            {
                StartRun();
                return;
            }
            s_levelId = id;
            s_startOnLoad = true;
            Reload();
        }

        /// <summary>True when the level can be played: the first always, the others once the one before is finished.</summary>
        public bool IsOpen(string id)
        {
            return LevelDefinition.IsOpen(id, Save.IsCompleted);
        }

        /// <summary>Pause from the keyboard. Losing the rope pauses by itself.</summary>
        public void Pause()
        {
            if (State != FlowState.Playing && State != FlowState.Countdown && State != FlowState.Calibrating
                && State != FlowState.Tutorial) return;
            if (Runner == null) return;
            EnterPause(PauseReason.Manual);
        }

        /// <summary>Leave a manual pause: wait for the rope, count down, continue.</summary>
        public void Resume()
        {
            if (State != FlowState.Paused) return;
            PauseReason = PauseReason.None;
            Detector.BeginCalibration(MotionConfig.calibRecoverSeconds);
            Set(FlowState.Calibrating);
        }

        /// <summary>Play again: reload the scene for a clean run.</summary>
        public void Restart()
        {
            s_startOnLoad = true;
            Reload();
        }

        public void GoHome(bool openPlanets = false)
        {
            // Left before the end: the run so far still goes into the data, marked as not finished.
            if (Runner != null && !Runner.IsFinished && Score != null && Score.JumpCount > 0)
            {
                SessionStats stats = Runner.Measure();
                stats.date = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                WriteData(stats, false);
            }
            s_startOnLoad = false;
            OpenPlanetsOnLoad = openPlanets;
            Reload();
        }

        /// <summary>Leave the tutorial and go straight to the level (a button for the grown-up).</summary>
        public void SkipTutorial()
        {
            if (State != FlowState.Tutorial) return;
            FinishTutorial();
        }

        /// <summary>Another child takes over: their own progress and record. The sound and the rope stay as they are set on this computer.</summary>
        public void SwitchPlayer(string code)
        {
            if (State != FlowState.Home || code == SaveService.Players.current) return;
            SettingsData here = Save.settings;
            SaveService.Select(code);
            SaveData theirs = SaveService.Load();
            theirs.settings = here;
            SaveService.Save(theirs);
            s_levelId = LevelDefinition.Catalogue[0].Id;
            GoHome();
        }

        void WriteData(SessionStats stats, bool finished)
        {
            DataLog.Write(SaveService.Players.station, SaveService.Players.current, _source is IInputStatus ? "rope" : "keyboard", finished,
                _frozenLevelTime > 0 ? _frozenLevelTime : LevelTime, Level.endless ? Runner.WavesCleared : 0,
                Score.EventsTotal, Score.EventsSucceeded, stats, Runner.Records, Runner.TakeOffs);
        }

        public void ClearSave()
        {
            SaveService.Delete();
            s_levelId = LevelDefinition.Catalogue[0].Id;   // with nothing finished, only the first is open
            GoHome();
        }

        void Reload()
        {
            Time.timeScale = 1f;
            Audio?.StopMusic();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void EnterPause(PauseReason reason)
        {
            _frozenLevelTime = LevelTime;
            PauseReason = reason;
            Audio.StopMusic();
            Set(FlowState.Paused);
        }

        void Set(FlowState next)
        {
            State = next;
            Time.timeScale = next == FlowState.Paused ? 0f : 1f;
            StateChanged?.Invoke(next);
        }

        // ── Per-frame ────────────────────────────────────────────────────

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (State == FlowState.Paused && PauseReason == PauseReason.Manual) Resume();
                    else Pause();
                }
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
                {
                    if (State == FlowState.Result) Restart();
                    else if (State == FlowState.Paused && PauseReason == PauseReason.Manual) Resume();
                }
            }

            switch (State)
            {
                case FlowState.Countdown:
                    UpdateCountdown();
                    break;
                case FlowState.Tutorial:
                    if (TutorialStep == 1 && TutorialRun > 0 && Time.unscaledTime - _tutorialLastJump > Rules.runGap)
                    {
                        TutorialRun = 0;   // too long since the last jump: the run starts again
                    }
                    else if (TutorialStep == 2)
                    {
                        TutorialStill += Time.unscaledDeltaTime;
                        if (TutorialStill >= Rules.stillSeconds)
                        {
                            NextTutorialStep();
                            break;
                        }
                    }
                    // Nobody did it for a while: show it again.
                    _tutorialTimer += Time.unscaledDeltaTime;
                    if (_tutorialTimer >= TutorialReplaySeconds)
                    {
                        _tutorialTimer = 0f;
                        Audio.Play(Sfx.Tick);
                        TutorialPrompt?.Invoke(TutorialStep);
                    }
                    break;
                case FlowState.Playing:
                    Runner.Tick(LevelTime);
                    // The last event is over: the playing is done, and the landing is shown.
                    if (State == FlowState.Playing && Runner.AllEventsDone && LevelTime >= Runner.LastResolveTime + LandingDelay)
                    {
                        _frozenLevelTime = LevelTime;
                        LandingTime = 0f;
                        Audio.Play(Sfx.Boost);
                        Set(FlowState.Landing);
                    }
                    break;
                case FlowState.Landing:
                    LandingTime += Time.deltaTime;
                    if (LandingTime >= LandingSeconds) Runner.Finish();
                    break;
            }
        }

        void EnterTutorial()
        {
            _tutorialTimer = 0f;
            PauseReason = PauseReason.None;
            Set(FlowState.Tutorial);
            TutorialPrompt?.Invoke(TutorialStep);
        }

        // The three things the levels ask for, once each: one jump, a run of jumps with no
        // break, and standing still (which a jump starts again).
        void OnTutorialMotion(MotionType type)
        {
            if (type != MotionType.JumpLand) return;
            _tutorialTimer = 0f;
            switch (TutorialStep)
            {
                case 0:
                    NextTutorialStep();
                    break;
                case 1:
                    TutorialRun++;
                    _tutorialLastJump = Time.unscaledTime;
                    if (TutorialRun >= Rules.alienJumps) NextTutorialStep();
                    else Audio.Play(Sfx.Tick);
                    break;
                case 2:
                    TutorialStill = 0f;
                    break;
            }
        }

        void NextTutorialStep()
        {
            Audio.Play(Sfx.Success);
            TutorialStep++;
            TutorialRun = 0;
            TutorialStill = 0f;
            _tutorialTimer = 0f;
            if (TutorialStep >= TutorialSteps) FinishTutorial();
            else TutorialPrompt?.Invoke(TutorialStep);
        }

        void FinishTutorial()
        {
            _tutorialPending = false;
            TutorialStep = TutorialSteps;
            Save.Level("tutorial").completed = true;
            SaveService.Save(Save);
            BeginCountdown();
        }

        void BeginCountdown()
        {
            CountdownRemaining = CountdownSeconds;
            _lastCountdownNumber = 0;
            Set(FlowState.Countdown);
        }

        void UpdateCountdown()
        {
            CountdownRemaining -= Time.unscaledDeltaTime;
            int number = Mathf.CeilToInt(CountdownRemaining);
            if (number != _lastCountdownNumber && number > 0)
            {
                _lastCountdownNumber = number;
                Audio.Play(Sfx.Tick);
                CountdownTick?.Invoke(number);
            }
            if (CountdownRemaining > 0f) return;

            // Start (or continue) the level clock a moment from now, with the music scheduled on it.
            double startDsp = AudioSettings.dspTime + 0.1;
            _levelStartDsp = startDsp - _frozenLevelTime;
            Audio.StartMusic(startDsp, _frozenLevelTime);
            Audio.Play(Sfx.Go);
            CountdownTick?.Invoke(0);
            PauseReason = PauseReason.None;
            Set(FlowState.Playing);
        }

        void OnMotion(MotionEvent e)
        {
            switch (e.Type)
            {
                case MotionType.Calibrated:
                case MotionType.TrackingRecovered:
                    if (State == FlowState.Calibrating)
                    {
                        if (_tutorialPending) EnterTutorial();
                        else BeginCountdown();
                    }
                    break;

                case MotionType.TrackingLost:
                    if (State == FlowState.Playing || State == FlowState.Countdown || State == FlowState.Tutorial)
                    {
                        // The rope has gone (asleep, out of range): freeze the level and wait
                        // for it. No button needed: with the rope back the run continues.
                        _frozenLevelTime = LevelTime;
                        Audio.StopMusic();
                        PauseReason = PauseReason.TrackingLost;
                        Detector.BeginCalibration(MotionConfig.calibRecoverSeconds);
                        Set(FlowState.Calibrating);
                    }
                    break;

                default:
                    if (State == FlowState.Playing) Runner.OnMotion(e.Type, LevelTime);
                    else if (State == FlowState.Tutorial) OnTutorialMotion(e.Type);
                    break;
            }
        }

        // The friends pulled aboard and the monsters jumped down to stars go into the picture book.
        void OnEventResolved(ActiveEvent e)
        {
            if (!e.Success) return;
            if (e.Type == LevelEventType.Alien) _rescued.Add(Rewards.AlienOf(e.Theme, e.Ordinal).Id);
            else if (e.Type == LevelEventType.BlackHoleMonster) _beaten.Add(Rewards.MonsterOf(e.Theme, e.Ordinal).Id);
        }

        void OnLevelFinished()
        {
            _frozenLevelTime = LevelTime;
            Audio.StopMusic();

            LevelProgress progress = Save.Level(Level.levelId);
            LastRunNewBadge = false;
            LastRunRecord = false;
            if (Level.endless)
            {
                // No stars and no badge on the endless trip: how far it got is what counts.
                LastStars = 0;
                LastRunOpened = null;
                LastRunFinishedAll = false;
                LastWaves = Runner.WavesCleared;
                LastRunRecord = LastWaves > progress.best_waves || (LastWaves == progress.best_waves && Score.Score > progress.best_score);
                progress.completed = true;
                progress.best_waves = Mathf.Max(progress.best_waves, LastWaves);
            }
            else
            {
                LastStars = Score.Stars;
                string next = LevelDefinition.NextOf(Level.levelId);
                LastRunOpened = progress.completed ? null : next;
                LastRunFinishedAll = !progress.completed && next == null;
                progress.completed = true;
                progress.best_stars = Mathf.Max(progress.best_stars, LastStars);
                Save.collection.total_stars_earned += LastStars;
                if (LastStars >= Rules.badgeMinStars && !Save.collection.badges.Contains(Level.levelId))
                {
                    Save.collection.badges.Add(Level.levelId);
                    LastRunNewBadge = true;
                }
            }
            progress.best_score = Mathf.Max(progress.best_score, Score.Score);
            progress.best_combo = Mathf.Max(progress.best_combo, Score.BestCombo);

            // Every friend waved in during the run comes home; the result shows a new one first.
            LastAlienDrop = null;
            LastAlienIsNew = false;
            LastNewAliens.Clear();
            foreach (string id in _rescued)
            {
                if (Save.collection.aliens.Contains(id)) continue;
                Save.collection.aliens.Add(id);
                LastNewAliens.Add(id);
            }
            if (LastNewAliens.Count > 0)
            {
                LastAlienDrop = LastNewAliens[0];
                LastAlienIsNew = true;
            }
            else if (_rescued.Count > 0) LastAlienDrop = _rescued[UnityEngine.Random.Range(0, _rescued.Count)];
            foreach (string id in _beaten)
                if (!Save.collection.monsters.Contains(id)) Save.collection.monsters.Add(id);

            // The run in numbers goes into the record, with a few words about it for the child.
            LastStats = Runner.Measure();
            LastStats.date = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            LastStats.stars = LastStars;
            Analysis.ChildWords(LastStats, Save.sessions, out string praise, out string toTry);
            LastPraise = praise;
            LastNext = toTry;
            Save.sessions.Add(LastStats);
            WriteData(LastStats, true);
            if (Save.sessions.Count > SaveData.MaxSessions) Save.sessions.RemoveRange(0, Save.sessions.Count - SaveData.MaxSessions);
            SaveService.Save(Save);

            Set(FlowState.Result);
        }
    }
}
