using System;
using System.Collections;
using Mediapipe.Tasks.Components.Containers;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using SpaceJump.Pose;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Landmark = SpaceJump.Pose.Landmark;
using MpImage = Mediapipe.Image;
using MpImageFormat = Mediapipe.ImageFormat.Types.Format;
using MpBaseOptions = Mediapipe.Tasks.Core.BaseOptions;
using MpRunningMode = Mediapipe.Tasks.Vision.Core.RunningMode;

namespace SpaceJump.Input
{
    /// <summary>
    /// The webcam, read with MediaPipe Pose (33 landmarks, on the CPU).
    /// The picture is only ever held in memory for the frame being analysed: nothing is saved or sent.
    ///
    /// One frame is analysed at a time. MediaPipe answers on its own thread; the answer is handed
    /// over to Update, so PoseFrameReady is always raised on the main thread.
    /// </summary>
    public sealed class MediaPipePoseSource : MonoBehaviour, IPoseSource, IPosePreview
    {
        const int InputWidth = 640;
        const float AnswerTimeout = 0.5f;
        const float StallSeconds = 2f;
        const float RetrySeconds = 5f;

        public event Action<PoseFrame> PoseFrameReady;
        public bool IsRunning { get; private set; }
        public Texture PreviewTexture => _cam != null && _cam.isPlaying && _ready ? _cam : null;
        public PoseFrame LatestFrame { get; private set; }
        public string Problem { get; private set; }

        /// <summary>Which camera to open. Empty means the first real (not virtual) one.</summary>
        public string DeviceName = "";
        /// <summary>The camera that is open, or being opened.</summary>
        public string CurrentDevice { get; private set; } = "";
        /// <summary>"pose_landmarker_lite" is fastest; "pose_landmarker_full" is steadier but slower.</summary>
        public string ModelName = "pose_landmarker_lite";

        WebCamTexture _cam;
        RenderTexture _small;
        NativeArray<byte> _pixels;
        PoseLandmarker _landmarker;
        Coroutine _run;
        bool _ready;
        int _width, _height;
        float _lastCameraFrame;

        // The frame MediaPipe is working on.
        bool _readbackPending;
        bool _inFlight;
        double _flightCaptureTime;
        float _flightStarted;
        float _flightBrightness = 1f;
        long _lastTimestampMs;

        // The answer, written on MediaPipe's thread and read in Update.
        readonly object _lock = new object();
        readonly Landmark[] _answer = new Landmark[PoseLandmark.Count];
        bool _answerReady;
        bool _answerHasPose;

        public void StartSource()
        {
            if (IsRunning) return;
            IsRunning = true;
            Problem = null;
            _run = StartCoroutine(Run());
        }

        public void StopSource()
        {
            if (!IsRunning) return;
            IsRunning = false;
            if (_run != null) StopCoroutine(_run);
            _run = null;
            Shutdown();
        }

        void OnDestroy()
        {
            IsRunning = false;
            Shutdown();
        }

        void Shutdown()
        {
            _ready = false;
            // Close MediaPipe first: it may still be reading the pixel buffer.
            if (_landmarker != null)
            {
                try { _landmarker.Close(); }
                catch (Exception e) { Debug.LogWarning("Closing the pose landmarker: " + e.Message); }
                _landmarker = null;
            }
            if (_cam != null)
            {
                _cam.Stop();
                Destroy(_cam);
                _cam = null;
            }
            if (_small != null)
            {
                _small.Release();
                Destroy(_small);
                _small = null;
            }
            if (_pixels.IsCreated) _pixels.Dispose();
            _inFlight = false;
            _readbackPending = false;
            lock (_lock) _answerReady = false;
        }

        /// <summary>Switch to the next camera in the list and open it.</summary>
        public void NextDevice()
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices.Length == 0) return;
            int index = Array.FindIndex(devices, d => d.name == CurrentDevice);
            DeviceName = devices[(index + 1) % devices.Length].name;
            if (!IsRunning) return;
            if (_run != null) StopCoroutine(_run);
            Shutdown();
            Problem = null;
            _run = StartCoroutine(Run());
        }

        // Virtual cameras (headset links, streaming tools) list themselves but show no person.
        static bool IsVirtual(string name)
        {
            foreach (string word in new[] { "virtual", "OBS", "Meta Quest", "Snap Camera", "NDI" })
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static string PickDevice(string wanted)
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            foreach (WebCamDevice d in devices)
                if (d.name == wanted) return d.name;
            foreach (WebCamDevice d in devices)
                if (!IsVirtual(d.name)) return d.name;
            return devices[0].name;
        }

        // Open the camera; if that fails or the picture stops, say why and try again every few seconds,
        // so plugging a camera in (or closing the program that held it) is enough to continue.
        IEnumerator Run()
        {
            while (IsRunning)
            {
                yield return Open();
                if (_ready)
                {
                    Problem = null;
                    _lastCameraFrame = Time.unscaledTime;
                    while (Time.unscaledTime - _lastCameraFrame < StallSeconds) yield return null;
                    Problem = "攝影機的畫面中斷了";
                }
                Shutdown();
                yield return new WaitForSecondsRealtime(RetrySeconds);
            }
        }

        IEnumerator Open()
        {
            if (WebCamTexture.devices.Length == 0)
            {
                Problem = "找不到攝影機";
                yield break;
            }
            yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                Problem = "沒有攝影機的使用權限";
                yield break;
            }

            CurrentDevice = PickDevice(DeviceName);
            _cam = new WebCamTexture(CurrentDevice, 1280, 720, 30);
            _cam.Play();
            float waited = 0f;
            // A camera that has not delivered a frame yet reports a 16 x 16 texture.
            while (_cam.width <= 16 && waited < 6f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_cam.width <= 16)
            {
                Problem = "攝影機打不開：" + CurrentDevice;
                yield break;
            }

            TextAsset model = Resources.Load<TextAsset>("Models/" + ModelName);
            if (model == null)
            {
                Problem = "找不到姿勢模型檔";
                Debug.LogError("Missing Resources/Models/" + ModelName + ".bytes");
                yield break;
            }

            _width = InputWidth;
            _height = Mathf.Max(2, Mathf.RoundToInt(InputWidth * (float)_cam.height / _cam.width / 2f) * 2);
            _small = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32);
            _pixels = new NativeArray<byte>(_width * _height * 4, Allocator.Persistent);

            try
            {
                // The model is passed as bytes, so no file path (and no non-ASCII path) is involved.
                var options = new PoseLandmarkerOptions(
                    new MpBaseOptions(MpBaseOptions.Delegate.CPU, modelAssetBuffer: model.bytes),
                    runningMode: MpRunningMode.LIVE_STREAM,
                    numPoses: 1,
                    minPoseDetectionConfidence: 0.5f,
                    minPosePresenceConfidence: 0.5f,
                    minTrackingConfidence: 0.5f,
                    outputSegmentationMasks: false,
                    resultCallback: OnAnswer);
                _landmarker = PoseLandmarker.CreateFromOptions(options);
            }
            catch (Exception e)
            {
                Problem = "姿勢偵測啟動失敗";
                Debug.LogError("Could not start MediaPipe Pose: " + e);
                yield break;
            }
            _ready = true;
        }

        void Update()
        {
            if (!IsRunning || !_ready) return;

            // 1. Hand over an answer that arrived since the last frame.
            PoseFrame frame = null;
            lock (_lock)
            {
                if (_answerReady)
                {
                    _answerReady = false;
                    frame = MakeFrame(_answerHasPose);
                    if (_answerHasPose) Array.Copy(_answer, frame.Landmarks, _answer.Length);
                }
            }
            if (frame == null && _inFlight && Time.unscaledTime - _flightStarted > AnswerTimeout)
            {
                // MediaPipe dropped the frame. Report "nobody there" so a lost player is noticed.
                frame = MakeFrame(false);
            }
            if (frame != null)
            {
                _inFlight = false;
                LatestFrame = frame;
                PoseFrameReady?.Invoke(frame);
            }

            // 2. Send the next camera frame when the last one is done.
            if (_cam.didUpdateThisFrame) _lastCameraFrame = Time.unscaledTime;
            if (_inFlight || _readbackPending || !_cam.didUpdateThisFrame) return;
            // Shrink the picture, and flip it so the top row comes first, as MediaPipe expects.
            bool flip = !_cam.videoVerticallyMirrored;
            Graphics.Blit(_cam, _small, new Vector2(1f, flip ? -1f : 1f), new Vector2(0f, flip ? 1f : 0f));
            _readbackPending = true;
            double captureTime = Time.unscaledTimeAsDouble;
            AsyncGPUReadback.Request(_small, 0, TextureFormat.RGBA32, request => OnPixels(request, captureTime));
        }

        PoseFrame MakeFrame(bool hasPose)
        {
            return new PoseFrame
            {
                Timestamp = _flightCaptureTime,
                HasPose = hasPose,
                Landmarks = hasPose ? new Landmark[PoseLandmark.Count] : null,
                AspectRatio = _width / (float)_height,
                Brightness = _flightBrightness,
            };
        }

        void OnPixels(AsyncGPUReadbackRequest request, double captureTime)
        {
            _readbackPending = false;
            if (!IsRunning || !_ready || _landmarker == null || request.hasError) return;
            NativeArray<byte> data = request.GetData<byte>();
            if (data.Length != _pixels.Length) return;
            _pixels.CopyFrom(data);

            // Average brightness from a sparse sample, for the "too dark" hint.
            long sum = 0;
            int count = 0;
            for (int i = 0; i < _pixels.Length; i += 4 * 61)
            {
                sum += _pixels[i] * 2 + _pixels[i + 1] * 5 + _pixels[i + 2];
                count++;
            }
            _flightBrightness = count > 0 ? sum / (count * 8f * 255f) : 1f;

            long ms = (long)(captureTime * 1000.0);
            if (ms <= _lastTimestampMs) ms = _lastTimestampMs + 1; // must always increase
            _lastTimestampMs = ms;
            _flightCaptureTime = captureTime;
            _flightStarted = Time.unscaledTime;
            _inFlight = true;
            try
            {
                // The image is handed over to MediaPipe, which releases it.
                var image = new MpImage(MpImageFormat.Srgba, _width, _height, _width * 4, _pixels);
                _landmarker.DetectAsync(image, ms);
            }
            catch (Exception e)
            {
                _inFlight = false;
                Debug.LogWarning("Pose detection failed for one frame: " + e.Message);
            }
        }

        // Runs on MediaPipe's thread: copy the numbers out and leave.
        void OnAnswer(PoseLandmarkerResult result, MpImage image, long timestampMs)
        {
            lock (_lock)
            {
                bool hasPose = result.poseLandmarks != null && result.poseLandmarks.Count > 0
                    && result.poseLandmarks[0].landmarks != null
                    && result.poseLandmarks[0].landmarks.Count >= PoseLandmark.Count;
                if (hasPose)
                {
                    var list = result.poseLandmarks[0].landmarks;
                    for (int i = 0; i < PoseLandmark.Count; i++)
                    {
                        NormalizedLandmark p = list[i];
                        _answer[i] = new Landmark(p.x, p.y, p.z, p.visibility ?? p.presence ?? 1f);
                    }
                }
                _answerHasPose = hasPose;
                _answerReady = true;
            }
        }
    }
}
