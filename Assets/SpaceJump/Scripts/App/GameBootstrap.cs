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
    /// The scene's entry point: it creates the run-state owner, the stage, the astronaut,
    /// the screens and the audio, and connects them. The scene itself only holds the camera,
    /// the light and the post-processing volume.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        public GameFlow Flow { get; private set; }
        public KeyboardPoseSource Keyboard { get; private set; }
        public AstronautView Astronaut { get; private set; }
        public bool UsingCamera { get; private set; }
        public bool CameraAvailable => WebCamTexture.devices.Length > 0;

        MediaPipePoseSource _camera;

        CinemachineImpulseSource _shake;
        CinemachineCamera _homeCam;
        bool _closeUp;

        void Awake()
        {
            Application.targetFrameRate = 60;

            var motionConfig = ScriptableObject.CreateInstance<MotionConfig>();
            LevelDefinition level = LevelDefinition.CreateMoon();
            var rules = new GameRules();

            var audioDirector = new GameObject("Audio").AddComponent<AudioDirector>();
            audioDirector.Init(level.BeatInterval);

            Keyboard = new GameObject("KeyboardPoseSource").AddComponent<KeyboardPoseSource>();

            Flow = new GameObject("GameFlow").AddComponent<GameFlow>();
            Flow.Init(Keyboard, motionConfig, level, rules, audioDirector);

            Transform stage = StageView.BuildStage(null);
            Astronaut = AstronautView.Create(stage, Flow.Detector,
                Data.Rewards.Color(Flow.Save.profile.astronaut_color).Material, Flow.Save.profile.accessory);
            SpaceView.Create(stage, Flow);
            EventDirector.Create(stage, Flow, Astronaut);
            UsingCamera = false;
            if (!Flow.Save.settings.use_keyboard && CameraAvailable) SwitchSource(true);
            Hud.Create(Flow, this);

            _shake = FindAnyObjectByType<CinemachineImpulseSource>();
            GameObject homeCam = GameObject.Find("HomeCam");
            if (homeCam != null) _homeCam = homeCam.GetComponent<CinemachineCamera>();
            Flow.Detector.MotionDetected += OnMotion;
            Flow.StateChanged += OnStateChanged;
            OnStateChanged(Flow.State);
        }

        void OnDestroy()
        {
            if (Flow != null && Flow.Detector != null) Flow.Detector.MotionDetected -= OnMotion;
        }

        /// <summary>Choose between the camera and the keyboard stand-in, and remember the choice.</summary>
        public void SetUseCamera(bool useCamera)
        {
            SwitchSource(useCamera && CameraAvailable);
            Flow.Save.settings.use_keyboard = !UsingCamera;
            Data.SaveService.Save(Flow.Save);
        }

        public int CameraCount => WebCamTexture.devices.Length;

        /// <summary>Try the next camera (for when the wrong one, or a broken one, was picked).</summary>
        public void NextCamera()
        {
            if (!UsingCamera || _camera == null) return;
            _camera.NextDevice();
            Flow.Save.settings.camera_device = _camera.DeviceName;
            Data.SaveService.Save(Flow.Save);
        }

        void SwitchSource(bool useCamera)
        {
            if (useCamera)
            {
                if (_camera == null) _camera = new GameObject("CameraPoseSource").AddComponent<MediaPipePoseSource>();
                _camera.DeviceName = Flow.Save.settings.camera_device;
                Flow.SetSource(_camera);
            }
            else
            {
                Flow.SetSource(Keyboard);
            }
            UsingCamera = useCamera;
        }

        // The home screen uses the wider view; starting a run zooms in to the play view.
        void OnStateChanged(FlowState state)
        {
            if (_homeCam != null) _homeCam.Priority = state == FlowState.Home && !_closeUp ? 20 : 0;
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
