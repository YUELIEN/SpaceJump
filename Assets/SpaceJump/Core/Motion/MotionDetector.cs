using System;
using System.Collections.Generic;
using SpaceJump.Pose;

namespace SpaceJump.Motion
{
    /// <summary>
    /// Turns pose frames into jump, squat and hand-raise events.
    /// It knows nothing about MediaPipe or the game: feed it PoseFrames, listen to MotionDetected.
    ///
    /// Hip height h = (baseline hip y - current hip y) / torso length, with image y pointing down,
    /// so h is positive in the air and negative in a squat.
    /// </summary>
    public sealed class MotionDetector
    {
        public event Action<MotionEvent> MotionDetected;

        public CalibrationStatus CalibrationStatus { get; private set; } = CalibrationStatus.NoPerson;
        /// <summary>0..1 while holding still during calibration.</summary>
        public float CalibrationProgress { get; private set; }
        public bool IsCalibrating { get; private set; }
        public bool IsCalibrated { get; private set; }
        public bool IsTrackingLost { get; private set; }
        /// <summary>Set by the camera layer when the image is too dark to track.</summary>
        public bool ImageTooDark { get; set; }

        /// <summary>Smoothed hip height in torso lengths. 0 while standing.</summary>
        public float HipHeight { get; private set; }
        public bool IsAirborne { get; private set; }
        /// <summary>True from SquatHold until the player stands up.</summary>
        public bool IsSquatting => _squat == SquatState.Held;
        /// <summary>True while a hand has been above the nose for the hold time.</summary>
        public bool IsHandRaised { get; private set; }
        /// <summary>True the moment a hand is above the nose, before the hold time. For animation only.</summary>
        public bool IsHandUpNow { get; private set; }
        public bool IsIdle { get; private set; }
        public int JumpCount { get; private set; }

        enum SquatState { Stand, Lowering, Held }

        readonly MotionConfig _cfg;

        // Calibration
        float _calibHold;
        bool _calibIsRecovery;
        double _calibAnchorTime = -1;
        float _calibAnchorX, _calibAnchorY;
        double _calibSumHipY, _calibSumTorso, _calibSumAnkleY;
        int _calibSamples;

        // Baseline
        float _baseHipY;
        float _baseAnkleY;
        float _torso = 1f;

        // Smoothing
        readonly Queue<KeyValuePair<double, float>> _hWindow = new Queue<KeyValuePair<double, float>>();

        // Tracking
        double _lostSince = -1;

        // Jump
        double _takeoffTime;
        double _lastTakeoff = double.NegativeInfinity;
        double _jumpLockUntil = double.NegativeInfinity;

        // Squat
        SquatState _squat = SquatState.Stand;
        double _squatStart;

        // Hand
        double _handSince = -1;

        // Idle
        readonly Queue<KeyValuePair<double, float>> _idleWindow = new Queue<KeyValuePair<double, float>>();

        public MotionDetector(MotionConfig config)
        {
            _cfg = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>Start (or restart) calibration. The player must stand still for holdSeconds.</summary>
        public void BeginCalibration(float holdSeconds)
        {
            _calibIsRecovery = IsCalibrated;
            _calibHold = Math.Max(0.05f, holdSeconds);
            IsCalibrating = true;
            IsTrackingLost = false;
            CalibrationProgress = 0f;
            CalibrationStatus = CalibrationStatus.NoPerson;
            _calibAnchorTime = -1;
            ResetMotionState();
        }

        public void Reset()
        {
            IsCalibrating = false;
            IsCalibrated = false;
            IsTrackingLost = false;
            CalibrationProgress = 0f;
            CalibrationStatus = CalibrationStatus.NoPerson;
            JumpCount = 0;
            _lostSince = -1;
            ResetMotionState();
        }

        /// <summary>Call once for every pose frame.</summary>
        public void Process(PoseFrame frame)
        {
            if (frame == null) return;
            double t = frame.Timestamp;
            bool core = frame.HasPose && frame.Landmarks != null
                && Seen(frame, PoseLandmark.LeftShoulder) && Seen(frame, PoseLandmark.RightShoulder)
                && Seen(frame, PoseLandmark.LeftHip) && Seen(frame, PoseLandmark.RightHip);

            if (IsCalibrating)
            {
                UpdateCalibration(frame, t, core);
                return;
            }
            if (!IsCalibrated) return;

            if (!core)
            {
                if (_lostSince < 0) _lostSince = t;
                if (!IsTrackingLost && t - _lostSince >= _cfg.trackingLostSeconds)
                {
                    IsTrackingLost = true;
                    ResetMotionState();
                    Emit(MotionType.TrackingLost, t);
                }
                return;
            }
            _lostSince = -1;
            if (IsTrackingLost) return; // waits for BeginCalibration

            float hipY = MidY(frame, PoseLandmark.LeftHip, PoseLandmark.RightHip);
            float raw = (_baseHipY - hipY) / _torso;
            HipHeight = Smooth(t, raw);

            UpdateIdle(t, hipY);
            UpdateSquat(t);
            UpdateJump(t, frame, hipY);
            UpdateHand(t, frame);
        }

        // ── Calibration ──────────────────────────────────────────────────

        void UpdateCalibration(PoseFrame f, double t, bool core)
        {
            CalibrationStatus status = EvaluatePosition(f, core, out float hipX, out float hipY, out float torso, out float ankleY);
            if (status != CalibrationStatus.Holding)
            {
                CalibrationStatus = status;
                CalibrationProgress = 0f;
                _calibAnchorTime = -1;
                return;
            }

            if (_calibAnchorTime < 0)
            {
                StartCalibrationHold(t, hipX, hipY);
            }
            else
            {
                float dx = (hipX - _calibAnchorX) * f.AspectRatio;
                float dy = hipY - _calibAnchorY;
                if (Math.Sqrt(dx * dx + dy * dy) > _cfg.calibMoveMax * torso)
                {
                    CalibrationStatus = CalibrationStatus.Moving;
                    CalibrationProgress = 0f;
                    StartCalibrationHold(t, hipX, hipY);
                    return;
                }
            }

            _calibSumHipY += hipY;
            _calibSumTorso += torso;
            _calibSumAnkleY += ankleY;
            _calibSamples++;

            CalibrationStatus = CalibrationStatus.Holding;
            CalibrationProgress = (float)Math.Min(1.0, (t - _calibAnchorTime) / _calibHold);
            if (CalibrationProgress < 1f) return;

            _baseHipY = (float)(_calibSumHipY / _calibSamples);
            _torso = Math.Max(1e-4f, (float)(_calibSumTorso / _calibSamples));
            _baseAnkleY = (float)(_calibSumAnkleY / _calibSamples);
            IsCalibrating = false;
            IsCalibrated = true;
            IsTrackingLost = false;
            _lostSince = -1;
            CalibrationStatus = CalibrationStatus.Ready;
            ResetMotionState();
            Emit(_calibIsRecovery ? MotionType.TrackingRecovered : MotionType.Calibrated, t);
        }

        void StartCalibrationHold(double t, float hipX, float hipY)
        {
            _calibAnchorTime = t;
            _calibAnchorX = hipX;
            _calibAnchorY = hipY;
            _calibSumHipY = 0;
            _calibSumTorso = 0;
            _calibSumAnkleY = 0;
            _calibSamples = 0;
        }

        CalibrationStatus EvaluatePosition(PoseFrame f, bool core, out float hipX, out float hipY, out float torso, out float ankleY)
        {
            hipX = hipY = torso = ankleY = 0f;
            if (ImageTooDark) return CalibrationStatus.TooDark;
            if (!core) return CalibrationStatus.NoPerson;

            int[] keys =
            {
                PoseLandmark.Nose, PoseLandmark.LeftShoulder, PoseLandmark.RightShoulder,
                PoseLandmark.LeftHip, PoseLandmark.RightHip, PoseLandmark.LeftAnkle, PoseLandmark.RightAnkle,
            };
            float m = _cfg.calibFrameMargin;
            foreach (int k in keys)
            {
                Landmark lm = f.Landmarks[k];
                if (lm.Visibility < _cfg.visibilityMin) return CalibrationStatus.OutOfFrame;
                if (lm.X < m || lm.X > 1f - m || lm.Y < m || lm.Y > 1f - m) return CalibrationStatus.OutOfFrame;
            }

            hipX = MidX(f, PoseLandmark.LeftHip, PoseLandmark.RightHip);
            hipY = MidY(f, PoseLandmark.LeftHip, PoseLandmark.RightHip);
            ankleY = MidY(f, PoseLandmark.LeftAnkle, PoseLandmark.RightAnkle);
            float shX = MidX(f, PoseLandmark.LeftShoulder, PoseLandmark.RightShoulder);
            float shY = MidY(f, PoseLandmark.LeftShoulder, PoseLandmark.RightShoulder);
            float dx = (shX - hipX) * f.AspectRatio;
            float dy = shY - hipY;
            torso = (float)Math.Sqrt(dx * dx + dy * dy); // in frame heights

            if (torso < _cfg.calibTorsoMin) return CalibrationStatus.TooFar;
            if (torso > _cfg.calibTorsoMax) return CalibrationStatus.TooClose;
            return CalibrationStatus.Holding;
        }

        // ── Motions ──────────────────────────────────────────────────────

        void UpdateJump(double t, PoseFrame f, float rawHipY)
        {
            if (_squat != SquatState.Stand || t < _jumpLockUntil)
            {
                IsAirborne = false;
                return;
            }

            float h = HipHeight;
            if (!IsAirborne)
            {
                if (h >= _cfg.jumpRise && t - _lastTakeoff >= _cfg.jumpMinInterval && AnkleLeftGround(f))
                {
                    IsAirborne = true;
                    _takeoffTime = t;
                    _lastTakeoff = t;
                    Emit(MotionType.JumpStart, t);
                }
            }
            else if (h <= _cfg.jumpReturn)
            {
                IsAirborne = false;
                JumpCount++;
                Emit(MotionType.JumpLand, t, _takeoffTime);
            }
            else if (t - _takeoffTime > _cfg.jumpAirTimeout)
            {
                // Up for too long: tiptoes or the player walked closer. Not a jump; take a new baseline.
                IsAirborne = false;
                _baseHipY = rawHipY;
                ClearSmoothing();
                HipHeight = 0f;
            }
        }

        bool AnkleLeftGround(PoseFrame f)
        {
            if (!_cfg.jumpRequireAnkle) return true;
            if (!Seen(f, PoseLandmark.LeftAnkle) || !Seen(f, PoseLandmark.RightAnkle)) return true;
            float ankleY = MidY(f, PoseLandmark.LeftAnkle, PoseLandmark.RightAnkle);
            return (_baseAnkleY - ankleY) / _torso >= _cfg.jumpAnkleRise;
        }

        void UpdateSquat(double t)
        {
            float h = HipHeight;
            switch (_squat)
            {
                case SquatState.Stand:
                    if (h <= -_cfg.squatDrop)
                    {
                        _squat = SquatState.Lowering;
                        _squatStart = t;
                    }
                    break;
                case SquatState.Lowering:
                    if (h > -_cfg.squatDrop)
                    {
                        _squat = SquatState.Stand;
                        _jumpLockUntil = t + _cfg.squatJumpLockout;
                    }
                    else if (t - _squatStart >= _cfg.squatHold)
                    {
                        _squat = SquatState.Held;
                        Emit(MotionType.SquatHold, t);
                    }
                    break;
                case SquatState.Held:
                    if (h >= -_cfg.squatReturn)
                    {
                        _squat = SquatState.Stand;
                        _jumpLockUntil = t + _cfg.squatJumpLockout;
                        Emit(MotionType.SquatDone, t);
                    }
                    break;
            }
        }

        void UpdateHand(double t, PoseFrame f)
        {
            bool up = false;
            if (Seen(f, PoseLandmark.Nose))
            {
                float noseY = f.Landmarks[PoseLandmark.Nose].Y;
                up = (Seen(f, PoseLandmark.LeftWrist) && f.Landmarks[PoseLandmark.LeftWrist].Y < noseY)
                  || (Seen(f, PoseLandmark.RightWrist) && f.Landmarks[PoseLandmark.RightWrist].Y < noseY);
            }
            IsHandUpNow = up;

            if (!up)
            {
                _handSince = -1;
                IsHandRaised = false;
                return;
            }
            if (_handSince < 0) _handSince = t;
            if (!IsHandRaised && t - _handSince >= _cfg.handHold)
            {
                IsHandRaised = true;
                Emit(MotionType.HandRaise, t);
            }
        }

        void UpdateIdle(double t, float hipY)
        {
            _idleWindow.Enqueue(new KeyValuePair<double, float>(t, hipY));
            while (_idleWindow.Count > 0 && t - _idleWindow.Peek().Key > _cfg.idleWindow) _idleWindow.Dequeue();

            bool idle = false;
            if (_idleWindow.Count > 1 && t - _idleWindow.Peek().Key >= _cfg.idleWindow * 0.9f)
            {
                float min = float.MaxValue, max = float.MinValue;
                foreach (var kv in _idleWindow)
                {
                    if (kv.Value < min) min = kv.Value;
                    if (kv.Value > max) max = kv.Value;
                }
                idle = (max - min) < _cfg.idleMoveMax * _torso;
            }

            if (idle && !IsIdle) Emit(MotionType.IdleEnter, t);
            IsIdle = idle;

            // Standing still near the baseline: let the baseline follow slowly, so drifting
            // a little toward or away from the camera does not break the thresholds.
            if (idle && !IsAirborne && _squat == SquatState.Stand && Math.Abs(HipHeight) < 0.1f)
            {
                _baseHipY += (hipY - _baseHipY) * _cfg.baselineEma;
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────

        // The average of the last moments' readings: by time, so that it takes out the same
        // jitter and no more whether the camera gives 30 pictures a second or 15.
        float Smooth(double t, float raw)
        {
            _hWindow.Enqueue(new KeyValuePair<double, float>(t, raw));
            while (_hWindow.Count > 1 && t - _hWindow.Peek().Key > _cfg.hipSmoothSeconds) _hWindow.Dequeue();
            float sum = 0f;
            foreach (KeyValuePair<double, float> sample in _hWindow) sum += sample.Value;
            return sum / _hWindow.Count;
        }

        void ClearSmoothing()
        {
            _hWindow.Clear();
        }

        void ResetMotionState()
        {
            ClearSmoothing();
            HipHeight = 0f;
            IsAirborne = false;
            IsHandRaised = false;
            IsHandUpNow = false;
            IsIdle = false;
            _squat = SquatState.Stand;
            _handSince = -1;
            _idleWindow.Clear();
            _jumpLockUntil = double.NegativeInfinity;
            _lastTakeoff = double.NegativeInfinity;
        }

        bool Seen(PoseFrame f, int index)
        {
            return f.Landmarks[index].Visibility >= _cfg.visibilityMin;
        }

        static float MidX(PoseFrame f, int a, int b)
        {
            return (f.Landmarks[a].X + f.Landmarks[b].X) * 0.5f;
        }

        static float MidY(PoseFrame f, int a, int b)
        {
            return (f.Landmarks[a].Y + f.Landmarks[b].Y) * 0.5f;
        }

        void Emit(MotionType type, double time, double startTime = 0)
        {
            MotionDetected?.Invoke(new MotionEvent { Type = type, Time = time, StartTime = startTime });
        }
    }
}
