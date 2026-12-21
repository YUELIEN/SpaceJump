using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace SpaceJump.Input
{
    public enum RopeState
    {
        /// <summary>Not in use.</summary>
        Off,
        /// <summary>The helper program is not there to start.</summary>
        NoHelper,
        /// <summary>This PC has no Bluetooth, or it is switched off.</summary>
        NoBluetooth,
        /// <summary>Looking for a rope: none is switched on nearby.</summary>
        Scanning,
        Connecting,
        /// <summary>The rope is reporting its jumps.</summary>
        Ready,
    }

    /// <summary>
    /// The line to the Bluetooth skipping rope. The player cannot use Windows' Bluetooth itself,
    /// so a small helper program (RopeBridge, in StreamingAssets) does it and prints one line for
    /// every jump; this starts it hidden and reads what it prints. Nothing leaves the PC.
    ///
    /// It belongs to the application, not to a scene: the game loads its scene again for every
    /// run, and the rope should stay connected through that.
    /// </summary>
    public static class RopeLink
    {
        public static RopeState State { get; private set; } = RopeState.Off;
        /// <summary>The rope's own name ("ROPE_1A2B") once one is found.</summary>
        public static string DeviceName { get; private set; } = "";

        /// <summary>
        /// The only rope to connect to, by name. Empty: the nearest one, which then becomes it.
        /// Changing it takes effect the next time the helper starts.
        /// </summary>
        public static string Wanted { get; set; } = "";

        public static string HelperPath => Path.Combine(Application.streamingAssetsPath, "RopeBridge", "RopeBridge.exe");
        public static bool Available => File.Exists(HelperPath);

        static Process _process;
        static readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
        static bool _wanted;
        static int _jumps;
        static float _restartAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            Stop();
            Wanted = "";
            Application.quitting -= Stop;
            Application.quitting += Stop;
        }

        /// <summary>Start looking for the rope. Safe to call again while it is running.</summary>
        public static void Start()
        {
            _wanted = true;
            if (_process != null) return;
            Launch();
        }

        /// <summary>Let the rope go and end the helper.</summary>
        public static void Stop()
        {
            _wanted = false;
            Process p = _process;
            _process = null;
            State = RopeState.Off;
            DeviceName = "";
            _jumps = 0;
            while (Lines.TryDequeue(out _)) { }
            if (p == null) return;
            try
            {
                // Asked nicely, it tells the rope to stop reporting before it goes.
                if (!p.HasExited)
                {
                    p.StandardInput.WriteLine("quit");
                    p.StandardInput.Close();
                    if (!p.WaitForExit(1500)) p.Kill();
                }
            }
            catch { }
            try { p.Dispose(); } catch { }
        }

        /// <summary>Jumps the rope has reported since the last call.</summary>
        public static int TakeJumps()
        {
            int n = _jumps;
            _jumps = 0;
            return n;
        }

        /// <summary>Call every frame from the main thread: reads what the helper has said.</summary>
        public static void Pump()
        {
            if (!_wanted) return;
            if (_process == null)
            {
                if (Time.unscaledTime >= _restartAt) Launch();
                return;
            }
            while (Lines.TryDequeue(out string line))
            {
                if (line.StartsWith("J ", StringComparison.Ordinal)) _jumps++;
                else if (line.StartsWith("S ", StringComparison.Ordinal)) ReadState(line.Substring(2));
            }
            bool exited;
            try { exited = _process.HasExited; } catch { exited = true; }
            if (exited)
            {
                // It should never end by itself: start it again in a moment.
                try { _process.Dispose(); } catch { }
                _process = null;
                State = RopeState.Scanning;
                DeviceName = "";
                _restartAt = Time.unscaledTime + 2f;
            }
        }

        static void ReadState(string text)
        {
            int space = text.IndexOf(' ');
            string word = space < 0 ? text : text.Substring(0, space);
            string name = space < 0 ? "" : text.Substring(space + 1).Trim();
            switch (word)
            {
                case "scanning": State = RopeState.Scanning; DeviceName = ""; break;
                case "lost": State = RopeState.Scanning; DeviceName = ""; break;
                case "nobluetooth": State = RopeState.NoBluetooth; DeviceName = ""; break;
                case "connecting": State = RopeState.Connecting; DeviceName = name; break;
                case "ready": State = RopeState.Ready; DeviceName = name; Wanted = name; break;
            }
        }

        // A rope's name is "ROPE_" and a few letters and digits; anything else is not passed on.
        static bool IsRopeName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 24 || !name.StartsWith("ROPE_", StringComparison.Ordinal)) return false;
            foreach (char c in name)
                if (!(c == '_' || (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) return false;
            return true;
        }

        static void Launch()
        {
            if (!Available)
            {
                State = RopeState.NoHelper;
                return;
            }
            try
            {
                var info = new ProcessStartInfo(HelperPath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                if (IsRopeName(Wanted)) info.Arguments = Wanted;
                Process p = Process.Start(info);
                _process = p;
                State = RopeState.Scanning;
                var reader = new Thread(() =>
                {
                    try
                    {
                        string line;
                        while ((line = p.StandardOutput.ReadLine()) != null) Lines.Enqueue(line);
                    }
                    catch { }
                }) { IsBackground = true, Name = "RopeLink" };
                reader.Start();
            }
            catch (Exception)
            {
                _process = null;
                State = RopeState.NoHelper;
                _restartAt = Time.unscaledTime + 5f;
            }
        }
    }
}
