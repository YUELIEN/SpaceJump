namespace SpaceJump.Motion
{
    public enum MotionType
    {
        /// <summary>Feet left the ground. Used for animation and for the meteor event.</summary>
        JumpStart,
        /// <summary>Back on the ground: one complete jump. This is what gets counted.</summary>
        JumpLand,
        /// <summary>Squat reached and held.</summary>
        SquatHold,
        /// <summary>Stood up again after a held squat.</summary>
        SquatDone,
        /// <summary>A hand was held above the nose.</summary>
        HandRaise,
        IdleEnter,
        /// <summary>First calibration finished.</summary>
        Calibrated,
        TrackingLost,
        /// <summary>Calibration finished again after tracking was lost.</summary>
        TrackingRecovered,
    }

    public struct MotionEvent
    {
        public MotionType Type;
        /// <summary>Pose timestamp of the event, in seconds.</summary>
        public double Time;
        /// <summary>For JumpLand: the pose timestamp of the take-off.</summary>
        public double StartTime;
    }

    public enum CalibrationStatus
    {
        NoPerson,
        OutOfFrame,
        TooFar,
        TooClose,
        TooDark,
        Moving,
        /// <summary>Position is good; waiting for the hold time to finish.</summary>
        Holding,
        Ready,
    }
}
