using System;
using SpaceJump.Pose;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceJump.Input
{
    /// <summary>
    /// A stand-in for the camera: Space = jump, S = squat, W = raise a hand, X = step out of frame.
    /// It produces the same pose frames the camera would, so everything downstream is exercised
    /// without anyone having to actually jump.
    /// </summary>
    public sealed class KeyboardPoseSource : MonoBehaviour, IPoseSource
    {
        public event Action<PoseFrame> PoseFrameReady;
        public bool IsRunning { get; private set; }

        const float Torso = 0.22f;        // shoulder-to-hip distance in frame heights
        const float JumpPeak = 0.30f;     // torso lengths
        const float JumpSeconds = 0.36f;
        const float SquatDepth = 0.45f;   // torso lengths
        const float SquatSpeed = 6f;

        float _jumpT = -1f;
        float _squat;
        bool _spaceWasDown;

        public void StartSource() { IsRunning = true; }
        public void StopSource() { IsRunning = false; }

        void Update()
        {
            if (!IsRunning) return;
            Keyboard kb = Keyboard.current;
            float dt = Time.unscaledDeltaTime;

            bool squatKey = kb != null && kb.sKey.isPressed;
            bool handKey = kb != null && kb.wKey.isPressed;
            bool hidden = kb != null && kb.xKey.isPressed;
            // Compare with last frame ourselves: a press that arrives between frames still counts.
            bool spaceKey = kb != null && kb.spaceKey.isPressed;
            if (spaceKey && !_spaceWasDown && _jumpT < 0f && !squatKey) _jumpT = 0f;
            _spaceWasDown = spaceKey;

            float h = 0f;
            if (_jumpT >= 0f)
            {
                _jumpT += dt;
                if (_jumpT >= JumpSeconds) _jumpT = -1f;
                else h = JumpPeak * Mathf.Sin(Mathf.PI * _jumpT / JumpSeconds);
            }
            _squat = Mathf.MoveTowards(_squat, squatKey ? 1f : 0f, SquatSpeed * dt);
            if (_squat > 0f) h = -SquatDepth * _squat;

            PoseFrameReady?.Invoke(MakeFrame(Time.unscaledTimeAsDouble, h, handKey, !hidden));
        }

        static PoseFrame MakeFrame(double t, float h, bool handUp, bool visible)
        {
            var frame = new PoseFrame { Timestamp = t, HasPose = visible, AspectRatio = 16f / 9f };
            if (!visible) return frame;

            var lm = new Landmark[PoseLandmark.Count];
            float dy = -h * Torso; // image y points down
            for (int i = 0; i < lm.Length; i++) lm[i] = new Landmark(0.5f, 0.5f + dy, 0f, 0.99f);
            lm[PoseLandmark.Nose] = new Landmark(0.50f, 0.22f + dy, 0f, 0.99f);
            lm[PoseLandmark.LeftShoulder] = new Landmark(0.44f, 0.34f + dy, 0f, 0.99f);
            lm[PoseLandmark.RightShoulder] = new Landmark(0.56f, 0.34f + dy, 0f, 0.99f);
            lm[PoseLandmark.LeftHip] = new Landmark(0.46f, 0.56f + dy, 0f, 0.99f);
            lm[PoseLandmark.RightHip] = new Landmark(0.54f, 0.56f + dy, 0f, 0.99f);
            lm[PoseLandmark.LeftWrist] = new Landmark(0.40f, (handUp ? 0.12f : 0.58f) + dy, 0f, 0.99f);
            lm[PoseLandmark.RightWrist] = new Landmark(0.60f, 0.58f + dy, 0f, 0.99f);
            float ankleDy = h > 0f ? dy : 0f; // feet stay on the floor in a squat
            lm[PoseLandmark.LeftAnkle] = new Landmark(0.47f, 0.90f + ankleDy, 0f, 0.99f);
            lm[PoseLandmark.RightAnkle] = new Landmark(0.53f, 0.90f + ankleDy, 0f, 0.99f);
            frame.Landmarks = lm;
            return frame;
        }
    }
}
