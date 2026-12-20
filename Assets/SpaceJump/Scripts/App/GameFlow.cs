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
        Countdown,
        Playing,
        Paused,
        Result,
    }

    public enum PauseReason { None, TrackingLost, Manual }

    /// <summary>
    /// The one owner of the run's state. Screens, views and audio listen to StateChanged
    /// instead of reaching into gameplay code.
    /// </summary>
    public sealed class GameFlow : MonoBehaviour, IMotionState
    {
        const float CountdownSeconds = 3f;
        const float MinBrightness = 0.12f;

        // Set before a scene reload so the new scene goes straight into a run ("play again").
        static bool s_startOnLoad;

        public FlowState State { get; private set; } = FlowState.Home;
        public PauseReason PauseReason { get; private set; }
        public event Action<FlowState> StateChanged;
        /// <summary>Raised every time the countdown shows a new number (3, 2, 1) and 0 for "go".</summary>
        public event Action<int> CountdownTick;
        /// <summary>A new run was created: subscribe to Runner and Score now.</summary>
        public event Action RunCreated;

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

        public float CountdownRemaining { get; private set; }
        public int LastStars { get; private set; }
        public bool LastRunNewBadge { get; private set; }

        // IMotionState
        public bool IsSquatting => Detector != null && Detector.IsSquatting;
        public bool IsHandRaised => Detector != null && Detector.IsHandRaised;

        IPoseSource _source;
        public IPoseSource Source => _source;
        double _levelStartDsp;
        double _frozenLevelTime;
        int _lastCountdownNumber;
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

        /// <summary>Swap where pose frames come from (camera or keyboard).</summary>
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
            Runner = new LevelRunner(Level, Rules, Score, this);
            Runner.Finished += OnLevelFinished;
            _frozenLevelTime = 0;
            RunCreated?.Invoke();
            Detector.Reset();
            Detector.BeginCalibration(MotionConfig.calibHoldSeconds);
            Set(FlowState.Calibrating);
        }

        /// <summary>Pause from the keyboard. Tracking loss pauses by itself.</summary>
        public void Pause()
        {
            if (State != FlowState.Playing && State != FlowState.Countdown && State != FlowState.Calibrating) return;
            if (Runner == null) return;
            EnterPause(PauseReason.Manual);
        }

        /// <summary>Leave a manual pause: stand in place again, count down, continue.</summary>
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

        public void GoHome()
        {
            s_startOnLoad = false;
            Reload();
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
                    if (State == FlowState.Home) StartRun();
                    else if (State == FlowState.Result) Restart();
                    else if (State == FlowState.Paused && PauseReason == PauseReason.Manual) Resume();
                }
            }

            switch (State)
            {
                case FlowState.Countdown:
                    UpdateCountdown();
                    break;
                case FlowState.Playing:
                    Runner.Tick(LevelTime);
                    break;
            }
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
                    if (State == FlowState.Calibrating) BeginCountdown();
                    break;

                case MotionType.TrackingLost:
                    if (State == FlowState.Playing || State == FlowState.Countdown)
                    {
                        // Freeze the level and ask the player to step back in and stand still.
                        // No button needed: standing still again continues the run.
                        _frozenLevelTime = LevelTime;
                        Audio.StopMusic();
                        PauseReason = PauseReason.TrackingLost;
                        Detector.BeginCalibration(MotionConfig.calibRecoverSeconds);
                        Set(FlowState.Calibrating);
                    }
                    break;

                default:
                    if (State == FlowState.Playing) Runner.OnMotion(e.Type, LevelTime);
                    break;
            }
        }

        void OnLevelFinished()
        {
            _frozenLevelTime = LevelTime;
            Audio.StopMusic();

            LastStars = Score.Stars;
            LevelProgress progress = Save.Level(Level.levelId);
            progress.completed = true;
            progress.best_stars = Mathf.Max(progress.best_stars, LastStars);
            progress.best_score = Mathf.Max(progress.best_score, Score.Score);
            progress.best_combo = Mathf.Max(progress.best_combo, Score.BestCombo);
            Save.collection.total_stars_earned += LastStars;
            LastRunNewBadge = false;
            if (LastStars >= Rules.badgeMinStars && !Save.collection.badges.Contains(Level.levelId))
            {
                Save.collection.badges.Add(Level.levelId);
                LastRunNewBadge = true;
            }
            SaveService.Save(Save);

            Set(FlowState.Result);
        }
    }
}
