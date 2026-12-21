using SpaceJump.Audio;
using SpaceJump.Game;
using SpaceJump.Input;
using SpaceJump.Motion;
using SpaceJump.UI;
using SpaceJump.View;
using Unity.Cinemachine;
using UnityEngine;

namespace SpaceJump
{
    /// <summary>
    /// The scene's entry point: it creates the run-state owner, the mecha with the astronaut in
    /// its cockpit, the screens and the audio, and connects them. The scene itself only holds the camera,
    /// the light and the post-processing volume.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        public GameFlow Flow { get; private set; }
        public KeyboardPoseSource Keyboard { get; private set; }
        public AstronautView Astronaut { get; private set; }
        public MechaView Mecha { get; private set; }
        /// <summary>True when the skipping rope is the input, false for the keyboard stand-in.</summary>
        public bool UsingRope { get; private set; }
        /// <summary>The rope needs its helper program, which is built for Windows.</summary>
        public bool RopeAvailable => RopeLink.Available;

        RopePoseSource _rope;
        const float PilotSize = 1.3f;

        CinemachineImpulseSource _shake;
        CinemachineCamera _homeCam;
        CinemachineCamera _closeCam;
        bool _closeUp;
        CinemachineCamera _landCam;
        float _playSize;
        const float LandingSize = 7.2f;

        void Awake()
        {
#if !UNITY_EDITOR
            // Always the whole screen. Windows remembers how the window was the last time, also
            // from an older version that opened in a small one.
            if (Screen.fullScreenMode != FullScreenMode.FullScreenWindow || Screen.width != Display.main.systemWidth)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
#endif
            Application.targetFrameRate = 60;

            var motionConfig = ScriptableObject.CreateInstance<MotionConfig>();
            LevelDefinition level = LevelDefinition.Create(GameFlow.SelectedLevelId);
            var rules = new GameRules();

            var audioDirector = new GameObject("Audio").AddComponent<AudioDirector>();
            audioDirector.Init(level.BeatInterval);

            Keyboard = new GameObject("KeyboardPoseSource").AddComponent<KeyboardPoseSource>();

            Flow = new GameObject("GameFlow").AddComponent<GameFlow>();
            Flow.Init(Keyboard, motionConfig, level, rules, audioDirector);

            Transform stage = StageView.BuildStage(null);
            Feel.Create(audioDirector);
            Mecha = MechaView.Create(stage, Flow.Detector);
            // The pilot stands on the motion pad in the cockpit, facing the same way as the machine.
            Astronaut = AstronautView.Create(Mecha.Cockpit, Flow.Detector,
                Data.Rewards.Color(Flow.Save.profile.astronaut_color).Material, Flow.Save.profile.accessory);
            Astronaut.transform.localEulerAngles = Vector3.zero;
            Astronaut.transform.localScale = Vector3.one * PilotSize;
            Astronaut.JumpGain = 0.4f; // the machine does most of the rising; the cockpit has a ceiling
            Mecha.Harness(Astronaut.HandL, Astronaut.HandR);
            SpaceView.Create(stage, Flow, Mecha, Astronaut);
            EventDirector.Create(stage, Flow, Astronaut, Mecha);
            UsingRope = false;
            if (!Flow.Save.settings.use_keyboard && RopeAvailable) SwitchSource(true);
            Hud.Create(Flow, this);

            _shake = FindAnyObjectByType<CinemachineImpulseSource>();
            GameObject homeCam = GameObject.Find("HomeCam");
            if (homeCam != null) _homeCam = homeCam.GetComponent<CinemachineCamera>();
            MakeCloseCam();
            MakeLandCam();
            Flow.Detector.MotionDetected += OnMotion;
            Flow.StateChanged += OnStateChanged;
            OnStateChanged(Flow.State);
        }

        void OnDestroy()
        {
            if (Flow != null && Flow.Detector != null) Flow.Detector.MotionDetected -= OnMotion;
        }

        /// <summary>Choose between the rope and the keyboard stand-in, and remember the choice.</summary>
        public void SetUseRope(bool useRope)
        {
            SwitchSource(useRope && RopeAvailable);
            Flow.Save.settings.use_keyboard = !UsingRope;
            Data.SaveService.Save(Flow.Save);
        }

        /// <summary>Forget which rope is this PC's, and take the nearest one again.</summary>
        public void ForgetRope()
        {
            Flow.Save.settings.rope_name = "";
            Data.SaveService.Save(Flow.Save);
            RopeLink.Wanted = "";
            if (!UsingRope) return;
            RopeLink.Stop();    // the helper keeps to the rope it has; a new one starts free
            RopeLink.Start();
        }

        /// <summary>The name of the rope this PC keeps to; empty before the first one has connected.</summary>
        public string RopeName => Flow.Save.settings.rope_name ?? "";

        void SwitchSource(bool useRope)
        {
            if (useRope)
            {
                if (_rope == null)
                {
                    _rope = new GameObject("RopePoseSource").AddComponent<RopePoseSource>();
                    // The first rope to connect is this PC's from then on.
                    _rope.Connected = name =>
                    {
                        if (Flow.Save.settings.rope_name == name) return;
                        Flow.Save.settings.rope_name = name;
                        Data.SaveService.Save(Flow.Save);
                    };
                }
                RopeLink.Wanted = RopeName;
                Flow.SetSource(_rope);
            }
            else
            {
                Flow.SetSource(Keyboard);   // leaving the rope's source lets the rope go
            }
            UsingRope = useRope;
        }

        // The home screen uses the wider view; starting a run zooms in to the play view.
        void OnStateChanged(FlowState state)
        {
            if (_homeCam != null) _homeCam.Priority = state == FlowState.Home && !_closeUp ? 20 : 0;
            if (_closeCam != null) _closeCam.Priority = state == FlowState.Home && _closeUp ? 30 : 0;
            if (_landCam != null) _landCam.Priority = state == FlowState.Landing ? 25 : 0;
        }

        // A third view, in through the cut-away wall to the pilot: for choosing the costume.
        void MakeCloseCam()
        {
            GameObject playCam = GameObject.Find("IsoCam");
            if (playCam == null) return;
            GameObject go = Instantiate(playCam);
            go.name = "CloseCam";
            _closeCam = go.GetComponent<CinemachineCamera>();
            LensSettings lens = _closeCam.Lens;
            lens.OrthographicSize = 2.5f;
            _closeCam.Lens = lens;
            _closeCam.Priority = 0;
            // Aimed below the pilot, so the pilot shows above the chooser along the bottom of the screen.
            Vector3 target = Astronaut.transform.position + Vector3.up * 1.15f - go.transform.up * 0.9f;
            go.transform.position = target - go.transform.forward * 30f;
        }

        // A fourth view, for the landing: it draws back to take in the Moon coming up and the
        // saucers alongside, and closes in again as the feet touch down.
        void MakeLandCam()
        {
            GameObject playCam = GameObject.Find("IsoCam");
            if (playCam == null) return;
            GameObject go = Instantiate(playCam);
            go.name = "LandCam";
            _landCam = go.GetComponent<CinemachineCamera>();
            _playSize = _landCam.Lens.OrthographicSize;
            _landCam.Priority = 0;
        }

        void Update()
        {
            if (_landCam == null || Flow.State != FlowState.Landing) return;
            float film = Flow.LandingTime;
            float wide = Mathf.SmoothStep(0f, 1f, film / 2.5f) * (1f - 0.5f * Mathf.SmoothStep(0f, 1f, (film - (GameFlow.LandingTouchdown - 1f)) / 2.4f)); // not all the way back: the saucers on the ground stay in the picture
            LensSettings lens = _landCam.Lens;
            lens.OrthographicSize = Mathf.Lerp(_playSize, LandingSize, wide);
            _landCam.Lens = lens;
        }

        // A very small camera nudge on landing: enough to feel the ground, gentle enough for children.
        void OnMotion(MotionEvent e)
        {
            if (e.Type != MotionType.JumpLand || _shake == null) return;
            if (Flow.State != FlowState.Playing) return;
            _shake.GenerateImpulse(Vector3.down * 0.06f);
        }

        /// <summary>Wear a colour and an accessory, and remember them.</summary>
        public void SetCostume(string colorId, string accessory)
        {
            Flow.Save.profile.astronaut_color = colorId;
            Flow.Save.profile.accessory = accessory;
            Data.SaveService.Save(Flow.Save);
            Astronaut.ApplyCostume(Data.Rewards.Color(colorId).Material, accessory);
        }

        /// <summary>Bring the camera in close while the home screen is showing the costume chooser.</summary>
        public void SetCloseUp(bool on)
        {
            _closeUp = on;
            OnStateChanged(Flow.State);
        }
    }
}
