using UnityEngine;

namespace SpaceJump.Motion
{
    /// <summary>
    /// Every threshold of the motion detector. Distances are in torso lengths
    /// (shoulder midpoint to hip midpoint) unless stated otherwise.
    /// </summary>
    [CreateAssetMenu(menuName = "SpaceJump/Motion Config", fileName = "MotionConfig")]
    public sealed class MotionConfig : ScriptableObject
    {
        [Header("Tracking")]
        [Tooltip("Landmarks below this visibility are treated as not seen.")]
        public float visibilityMin = 0.5f;
        [Tooltip("Seconds without shoulders or hips before tracking counts as lost.")]
        public float trackingLostSeconds = 0.5f;

        [Header("Calibration")]
        public float calibHoldSeconds = 2f;
        public float calibRecoverSeconds = 1f;
        [Tooltip("Key landmarks must stay this far inside the frame edge (fraction of the frame).")]
        public float calibFrameMargin = 0.05f;
        [Tooltip("Torso length as a fraction of frame height: below this the player is too far.")]
        public float calibTorsoMin = 0.12f;
        [Tooltip("Torso length as a fraction of frame height: above this the player is too close.")]
        public float calibTorsoMax = 0.35f;
        [Tooltip("Hip movement allowed while holding still for calibration.")]
        public float calibMoveMax = 0.08f;

        [Header("Smoothing")]
        [Tooltip("Hip height is averaged over this many seconds. By time, not by frames: children skip at 100 to 130 jumps a minute, and a slow camera must not blur that away.")]
        public float hipSmoothSeconds = 0.12f;

        [Header("Jump")]
        public float jumpRise = 0.12f;
        public float jumpReturn = 0.05f;
        public float jumpMinInterval = 0.25f;
        [Tooltip("Longer than this above the baseline is not a jump; the baseline is reset.")]
        public float jumpAirTimeout = 1f;
        public bool jumpRequireAnkle = false;
        public float jumpAnkleRise = 0.04f;

        [Header("Squat")]
        public float squatDrop = 0.25f;
        public float squatHold = 0.3f;
        public float squatReturn = 0.05f;
        [Tooltip("Seconds after standing up during which jumps are ignored.")]
        public float squatJumpLockout = 0.2f;

        [Header("Hand raise")]
        public float handHold = 0.3f;

        [Header("Standing still")]
        public float idleWindow = 1f;
        public float idleMoveMax = 0.03f;
        [Tooltip("How fast the baseline follows the hips while standing still (0..1 per frame).")]
        public float baselineEma = 0.1f;
    }
}
