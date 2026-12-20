using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJump.Motion;
using SpaceJump.Pose;
using UnityEngine;

namespace SpaceJump.Tests
{
    public class MotionDetectorTests
    {
        const float Fps = 30f;
        const float Torso = 0.22f;

        MotionConfig _cfg;
        MotionDetector _det;
        List<MotionEvent> _events;
        double _t;

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<MotionConfig>();
            _det = new MotionDetector(_cfg);
            _events = new List<MotionEvent>();
            _det.MotionDetected += _events.Add;
            _t = 0;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_cfg);
        }

        // A standing skeleton; h lifts or lowers the body in torso lengths, handUp raises one wrist.
        static PoseFrame Frame(double t, float h, bool handUp = false, bool visible = true)
        {
            var lm = new Landmark[PoseLandmark.Count];
            float dy = -h * Torso;
            float v = visible ? 0.99f : 0.1f;
            for (int i = 0; i < lm.Length; i++) lm[i] = new Landmark(0.5f, 0.5f, 0f, v);
            lm[PoseLandmark.Nose] = new Landmark(0.50f, 0.22f + dy, 0f, v);
            lm[PoseLandmark.LeftShoulder] = new Landmark(0.44f, 0.34f + dy, 0f, v);
            lm[PoseLandmark.RightShoulder] = new Landmark(0.56f, 0.34f + dy, 0f, v);
            lm[PoseLandmark.LeftHip] = new Landmark(0.46f, 0.56f + dy, 0f, v);
            lm[PoseLandmark.RightHip] = new Landmark(0.54f, 0.56f + dy, 0f, v);
            lm[PoseLandmark.LeftWrist] = new Landmark(0.40f, handUp ? 0.12f + dy : 0.58f + dy, 0f, v);
            lm[PoseLandmark.RightWrist] = new Landmark(0.60f, 0.58f + dy, 0f, v);
            float ankleDy = h > 0 ? dy : 0f; // feet stay on the floor in a squat
            lm[PoseLandmark.LeftAnkle] = new Landmark(0.47f, 0.90f + ankleDy, 0f, v);
            lm[PoseLandmark.RightAnkle] = new Landmark(0.53f, 0.90f + ankleDy, 0f, v);
            return new PoseFrame { Timestamp = t, HasPose = visible, Landmarks = lm, AspectRatio = 16f / 9f };
        }

        void Run(float seconds, Func<float, float> height, bool handUp = false, bool visible = true)
        {
            int frames = Mathf.RoundToInt(seconds * Fps);
            for (int i = 0; i < frames; i++)
            {
                float local = i / Fps;
                _det.Process(Frame(_t, height(local), handUp, visible));
                _t += 1.0 / Fps;
            }
        }

        void Stand(float seconds) => Run(seconds, _ => 0f);

        void Calibrate()
        {
            _det.BeginCalibration(_cfg.calibHoldSeconds);
            Stand(_cfg.calibHoldSeconds + 0.3f);
            Assert.IsTrue(_det.IsCalibrated, "calibration should finish while standing still");
            _events.Clear();
        }

        // One jump: a half sine of the given peak height and air time.
        void Jump(float peak = 0.3f, float air = 0.4f) => Run(air, x => peak * Mathf.Sin(Mathf.PI * x / air));

        int Count(MotionType type) => _events.FindAll(e => e.Type == type).Count;

        [Test]
        public void Calibration_FinishesAfterHoldingStill()
        {
            _det.BeginCalibration(2f);
            Stand(1f);
            Assert.IsFalse(_det.IsCalibrated);
            Assert.AreEqual(CalibrationStatus.Holding, _det.CalibrationStatus);
            Stand(1.3f);
            Assert.IsTrue(_det.IsCalibrated);
            Assert.AreEqual(1, Count(MotionType.Calibrated));
        }

        [Test]
        public void Calibration_ReportsNoPerson()
        {
            _det.BeginCalibration(2f);
            Run(0.5f, _ => 0f, visible: false);
            Assert.AreEqual(CalibrationStatus.NoPerson, _det.CalibrationStatus);
            Assert.IsFalse(_det.IsCalibrated);
        }

        [Test]
        public void SingleJump_CountsOnce_StartBeforeLand()
        {
            Calibrate();
            Jump();
            Stand(0.5f);
            Assert.AreEqual(1, Count(MotionType.JumpStart));
            Assert.AreEqual(1, Count(MotionType.JumpLand));
            Assert.AreEqual(1, _det.JumpCount);
            int start = _events.FindIndex(e => e.Type == MotionType.JumpStart);
            int land = _events.FindIndex(e => e.Type == MotionType.JumpLand);
            Assert.Less(start, land);
        }

        [Test]
        public void TenJumpsInARow_CountTen()
        {
            Calibrate();
            for (int i = 0; i < 10; i++)
            {
                Jump();
                Stand(0.2f);
            }
            Stand(0.5f);
            Assert.AreEqual(10, _det.JumpCount);
        }

        [Test]
        public void RisingWithoutComingDown_IsNotAJump()
        {
            Calibrate();
            Run(2f, _ => 0.3f); // up and staying up, like standing on tiptoes
            Assert.AreEqual(0, _det.JumpCount);
        }

        // Primary-school children skip rope at about 100 to 130 jumps a minute. Every one of those
        // quick small hops has to count, also when the camera only manages 15 pictures a second.
        [TestCase(100f, 30f)]
        [TestCase(130f, 30f)]
        [TestCase(100f, 20f)]
        [TestCase(130f, 20f)]
        [TestCase(100f, 15f)]
        [TestCase(130f, 15f)]
        public void SkippingRope_CountsEveryJump(float perMinute, float fps)
        {
            _det.BeginCalibration(_cfg.calibHoldSeconds);
            for (int i = 0; i < (int)((_cfg.calibHoldSeconds + 0.5f) * fps); i++) { _det.Process(Frame(_t, 0f)); _t += 1.0 / fps; }
            Assert.IsTrue(_det.IsCalibrated);

            // In the air for 60% of each cycle, a hop of a fifth of the torso (about 7 cm for a
            // child); on the ground, knees giving a little, for the rest.
            const int jumps = 20;
            const float peak = 0.2f;
            float cycle = 60f / perMinute, air = cycle * 0.6f;
            double start = _t;
            while (_t - start < jumps * cycle)
            {
                float x = (float)((_t - start) % cycle);
                float h = x < air ? peak * Mathf.Sin(Mathf.PI * x / air) : -0.04f * Mathf.Sin(Mathf.PI * (x - air) / (cycle - air));
                _det.Process(Frame(_t, h));
                _t += 1.0 / fps;
            }
            for (int i = 0; i < (int)(0.6f * fps); i++) { _det.Process(Frame(_t, 0f)); _t += 1.0 / fps; }
            Assert.AreEqual(jumps, _det.JumpCount);
        }

        [Test]
        public void SmallBounce_BelowThreshold_IsNotAJump()
        {
            Calibrate();
            Jump(peak: 0.06f);
            Stand(0.5f);
            Assert.AreEqual(0, _det.JumpCount);
            Assert.AreEqual(0, Count(MotionType.JumpStart));
        }

        [Test]
        public void Squat_HoldThenStand_GivesHoldAndDone_AndNoJump()
        {
            Calibrate();
            Run(0.2f, x => -0.4f * (x / 0.2f)); // going down
            Run(0.6f, _ => -0.4f);              // holding
            Assert.AreEqual(1, Count(MotionType.SquatHold));
            Assert.IsTrue(_det.IsSquatting);
            Run(0.2f, x => -0.4f * (1f - x / 0.2f)); // standing up
            Run(0.15f, x => 0.14f * Mathf.Sin(Mathf.PI * x / 0.15f)); // a rebound right after
            Stand(0.5f);
            Assert.AreEqual(1, Count(MotionType.SquatDone));
            Assert.IsFalse(_det.IsSquatting);
            Assert.AreEqual(0, _det.JumpCount, "standing up from a squat must not count as a jump");
        }

        [Test]
        public void QuickDip_ShorterThanHold_IsNotASquat()
        {
            Calibrate();
            Run(0.1f, _ => -0.4f);
            Stand(0.5f);
            Assert.AreEqual(0, Count(MotionType.SquatHold));
        }

        [Test]
        public void HandRaise_FiresOncePerRaise()
        {
            Calibrate();
            Run(1f, _ => 0f, handUp: true);
            Assert.AreEqual(1, Count(MotionType.HandRaise));
            Assert.IsTrue(_det.IsHandRaised);
            Stand(0.3f);
            Assert.IsFalse(_det.IsHandRaised);
            Run(1f, _ => 0f, handUp: true);
            Assert.AreEqual(2, Count(MotionType.HandRaise));
        }

        [Test]
        public void HandRaise_ShorterThanHold_DoesNotFire()
        {
            Calibrate();
            Run(0.15f, _ => 0f, handUp: true);
            Stand(0.3f);
            Assert.AreEqual(0, Count(MotionType.HandRaise));
        }

        [Test]
        public void LeavingTheFrame_LosesTracking_ThenRecalibrationRecovers()
        {
            Calibrate();
            Run(1f, _ => 0f, visible: false);
            Assert.AreEqual(1, Count(MotionType.TrackingLost));
            Assert.IsTrue(_det.IsTrackingLost);

            _det.BeginCalibration(_cfg.calibRecoverSeconds);
            Stand(_cfg.calibRecoverSeconds + 0.3f);
            Assert.AreEqual(1, Count(MotionType.TrackingRecovered));
            Assert.IsFalse(_det.IsTrackingLost);

            Jump();
            Stand(0.5f);
            Assert.AreEqual(1, _det.JumpCount);
        }

        [Test]
        public void StandingStill_NeverCounts()
        {
            Calibrate();
            Stand(10f);
            Assert.AreEqual(0, _det.JumpCount);
            Assert.GreaterOrEqual(Count(MotionType.IdleEnter), 1);
        }
    }
}
