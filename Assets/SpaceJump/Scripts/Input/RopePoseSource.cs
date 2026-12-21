using System;
using SpaceJump.Pose;
using UnityEngine;

namespace SpaceJump.Input
{
    /// <summary>
    /// The skipping rope as the player: every jump the rope reports becomes a hop of a standing
    /// figure, in the same pose frames a camera would give, so the mecha jumps with the child
    /// and everything downstream is the same. While no rope is connected there is nobody in the
    /// picture, which holds the game exactly as stepping out of a camera's view would.
    /// </summary>
    public sealed class RopePoseSource : MonoBehaviour, IPoseSource, IInputStatus
    {
        public event Action<PoseFrame> PoseFrameReady;
        public bool IsRunning { get; private set; }

        readonly Hopper _hopper = new Hopper();

        public void StartSource()
        {
            IsRunning = true;
            RopeLink.Start();
            RopeLink.TakeJumps();   // whatever was jumped before now is not for this scene
        }

        public void StopSource()
        {
            IsRunning = false;
            RopeLink.Stop();
        }

        public string Problem
        {
            get
            {
                switch (RopeLink.State)
                {
                    case RopeState.Ready: return null;
                    case RopeState.Connecting: return "找到跳繩了，連線中…";
                    case RopeState.NoBluetooth: return "請打開電腦的藍牙";
                    case RopeState.NoHelper: return "找不到跳繩連線程式";
                    default: return RopeLink.Wanted.Length > 0 ? "打開跳繩 " + RopeLink.Wanted.Substring(5) + " 的電源，拿到電腦旁邊" : "打開跳繩的電源，拿到電腦旁邊";
                }
            }
        }

        public string DeviceLabel => RopeLink.State == RopeState.Ready ? RopeLink.DeviceName : "";

        /// <summary>Called with the name of the rope that has connected, to be remembered as this PC's rope.</summary>
        public Action<string> Connected;
        string _told = "";

        void Update()
        {
            if (!IsRunning) return;
            RopeLink.Pump();
            bool ready = RopeLink.State == RopeState.Ready;
            if (!ready) _told = "";
            else if (_told != RopeLink.DeviceName)
            {
                _told = RopeLink.DeviceName;
                Connected?.Invoke(_told);
            }
            int jumps = RopeLink.TakeJumps();
            if (ready) _hopper.Add(jumps);
            else _hopper.Clear();
            float h = _hopper.Step(Time.unscaledDeltaTime);
            PoseFrameReady?.Invoke(KeyboardPoseSource.MakeFrame(Time.unscaledTimeAsDouble, h, ready));
        }
    }
}
