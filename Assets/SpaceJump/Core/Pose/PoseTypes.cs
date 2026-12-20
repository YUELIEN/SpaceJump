using System;

namespace SpaceJump.Pose
{
    /// <summary>One body landmark in normalized image coordinates (x, y in 0..1, y pointing down).</summary>
    public struct Landmark
    {
        public float X;
        public float Y;
        public float Z;
        public float Visibility;

        public Landmark(float x, float y, float z, float visibility)
        {
            X = x;
            Y = y;
            Z = z;
            Visibility = visibility;
        }
    }

    /// <summary>Indices of the MediaPipe Pose landmarks this game reads.</summary>
    public static class PoseLandmark
    {
        public const int Nose = 0;
        public const int LeftShoulder = 11;
        public const int RightShoulder = 12;
        public const int LeftWrist = 15;
        public const int RightWrist = 16;
        public const int LeftHip = 23;
        public const int RightHip = 24;
        public const int LeftAnkle = 27;
        public const int RightAnkle = 28;
        public const int Count = 33;
    }

    /// <summary>One pose result. Landmarks is null when no person was found.</summary>
    public sealed class PoseFrame
    {
        /// <summary>Capture time in seconds. Only differences between frames matter.</summary>
        public double Timestamp;
        public bool HasPose;
        public Landmark[] Landmarks;
        /// <summary>Image width divided by height, used to compare horizontal and vertical distances.</summary>
        public float AspectRatio = 16f / 9f;
        /// <summary>Average image brightness, 0 (black) to 1 (white). 1 when the source has no image.</summary>
        public float Brightness = 1f;
    }

    /// <summary>
    /// Anything that produces pose frames: the webcam with MediaPipe, or the keyboard stand-in.
    /// PoseFrameReady is always raised on the main thread.
    /// </summary>
    public interface IPoseSource
    {
        event Action<PoseFrame> PoseFrameReady;
        bool IsRunning { get; }
        void StartSource();
        void StopSource();
    }

    /// <summary>A pose source that has a picture to show (the camera image for the calibration screen).</summary>
    public interface IPosePreview
    {
        /// <summary>Null until the camera is delivering frames.</summary>
        UnityEngine.Texture PreviewTexture { get; }
        /// <summary>The newest pose, for drawing the skeleton over the preview. May be null.</summary>
        PoseFrame LatestFrame { get; }
        /// <summary>Why the source is not working, in words for the player. Null when it is fine.</summary>
        string Problem { get; }
        /// <summary>The name of the camera in use.</summary>
        string CurrentDevice { get; }
    }
}
