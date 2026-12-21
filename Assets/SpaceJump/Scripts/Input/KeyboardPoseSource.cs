using System;
using SpaceJump.Pose;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceJump.Input
{
    /// <summary>
    /// A stand-in for the skipping rope: Space = one jump, X = the rope is gone (as when it
    /// falls asleep or goes out of range). It produces the same pose frames the rope's source
    /// does, so everything downstream is exercised at a desk without anyone having to jump.
    /// </summary>
    public sealed class KeyboardPoseSource : MonoBehaviour, IPoseSource
    {
        public event Action<PoseFrame> PoseFrameReady;
        public bool IsRunning { get; private set; }

        const float Torso = 0.22f;        // shoulder-to-hip distance in frame heights

        readonly Hopper _hopper = new Hopper();
        bool _spaceWasDown;

        public void StartSource() { IsRunning = true; }
        public void StopSource() { IsRunning = false; }

        void Update()
        {
            if (!IsRunning) return;
            Keyboard kb = Keyboard.current;

            bool hidden = kb != null && kb.xKey.isPressed;
            // Compare with last frame ourselves: a press that arrives between frames still counts.
            bool spaceKey = kb != null && kb.spaceKey.isPressed;
            if (spaceKey && !_spaceWasDown) _hopper.Add(1);
            _spaceWasDown = spaceKey;
            float h = _hopper.Step(Time.unscaledDeltaTime);

            PoseFrameReady?.Invoke(MakeFrame(Time.unscaledTimeAsDouble, h, !hidden));
        }

        /// <summary>A figure standing in the middle of the picture, h torso lengths off the ground.</summary>
        internal static PoseFrame MakeFrame(double t, float h, bool visible)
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
            lm[PoseLandmark.LeftWrist] = new Landmark(0.40f, 0.58f + dy, 0f, 0.99f);
            lm[PoseLandmark.RightWrist] = new Landmark(0.60f, 0.58f + dy, 0f, 0.99f);
            lm[PoseLandmark.LeftAnkle] = new Landmark(0.47f, 0.90f + dy, 0f, 0.99f);
            lm[PoseLandmark.RightAnkle] = new Landmark(0.53f, 0.90f + dy, 0f, 0.99f);
            frame.Landmarks = lm;
            return frame;
        }
    }
}
