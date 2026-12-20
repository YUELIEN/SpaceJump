using SpaceJump.Audio;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceJump.View
{
    /// <summary>
    /// What makes a hit feel like a hit, kept in one place so the effects never fight each other:
    /// the freeze on contact, the comic burst, the shock ring, the camera's shake and punch-in,
    /// the flash and the thump.
    ///
    /// The level clock and the music never stop. The freeze only holds the pictures of the things
    /// that are touching, so the beat stays where it is.
    /// </summary>
    public sealed class Feel : MonoBehaviour
    {
        // Tunables, in one place.
        const float StopSeconds = 0.13f;     // the freeze at full strength
        const float ShakeAmount = 0.95f;
        const float ZoomKick = 0.42f;        // how far the view closes in, in orthographic size
        const float FlashAlpha = 0.2f;

        static Feel _instance;
        static float _frozenUntil;

        AudioDirector _audio;
        CinemachineImpulseSource _shake;
        CinemachineCamera _cam;
        float _baseSize, _kick;
        Image _flash;
        float _flashLeft;
        Material _starMaterial;

        /// <summary>True during the freeze on contact: whatever is touching holds its pose.</summary>
        public static bool Frozen => Time.unscaledTime < _frozenUntil;

        /// <summary>How long a hit of this strength freezes for.</summary>
        public static float StopTime(float strength) { return StopSeconds * Mathf.Clamp(strength, 0.5f, 1.2f); }

        public static Feel Create(AudioDirector audio)
        {
            var go = new GameObject("Feel");
            var feel = go.AddComponent<Feel>();
            feel._audio = audio;
            feel._shake = FindAnyObjectByType<CinemachineImpulseSource>();
            GameObject cam = GameObject.Find("IsoCam");
            if (cam != null)
            {
                feel._cam = cam.GetComponent<CinemachineCamera>();
                feel._baseSize = feel._cam.Lens.OrthographicSize;
            }

            // A sheet of white over the whole screen, for the instant of a big hit.
            var canvasGo = new GameObject("FlashCanvas");
            canvasGo.transform.SetParent(go.transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -5; // under the HUD
            var imageGo = new GameObject("Flash");
            imageGo.transform.SetParent(canvasGo.transform, false);
            feel._flash = imageGo.AddComponent<Image>();
            feel._flash.raycastTarget = false;
            feel._flash.color = new Color(1f, 1f, 1f, 0f);
            RectTransform rt = feel._flash.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;

            var texture = Resources.Load<Texture2D>("Sky/Impact");
            feel._starMaterial = new Material(Mats.Get("Sketch"));
            feel._starMaterial.SetTexture("_BaseMap", texture);
            feel._starMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;

            _instance = feel;
            _frozenUntil = 0f;
            return feel;
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        /// <summary>The swing: a rush of air as the fist goes out.</summary>
        public static void Whoosh(float volume = 0.7f)
        {
            if (_instance != null && _instance._audio != null) _instance._audio.Play(Sfx.Whoosh, volume);
        }

        /// <summary>
        /// The instant of contact: everything touching freezes, the burst flashes, the camera
        /// jolts in the direction of the blow and the thump lands.
        /// strength is 1 for a full hit; smaller hits get less of everything and no screen flash.
        /// </summary>
        public static void Strike(Vector3 at, Vector3 direction, float strength)
        {
            Feel f = _instance;
            if (f == null) return;
            _frozenUntil = Time.unscaledTime + StopTime(strength);
            if (f._audio != null) f._audio.Play(Sfx.Punch, Mathf.Lerp(0.6f, 1f, strength));
            if (f._shake != null) f._shake.GenerateImpulse((direction * 0.8f + Vector3.down * 0.4f) * ShakeAmount * strength);
            f._kick = Mathf.Max(f._kick, strength);
            if (strength >= 0.9f) f._flashLeft = FlashTime;
            Burst.Spawn(f._starMaterial, at, 4.6f * Mathf.Lerp(0.7f, 1f, strength));
        }

        /// <summary>After the freeze: the shock ring that runs out from where the blow landed.</summary>
        public static void Shock(Vector3 at, float strength)
        {
            if (_instance == null) return;
            ShockRing.Spawn(at, 5.5f * Mathf.Lerp(0.65f, 1f, strength));
        }

        const float FlashTime = 0.1f;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // The view closes in at the blow and eases back out.
            if (_cam != null)
            {
                _kick = Mathf.MoveTowards(_kick, 0f, dt / 0.22f);
                LensSettings lens = _cam.Lens;
                lens.OrthographicSize = _baseSize - ZoomKick * _kick * _kick;
                _cam.Lens = lens;
            }

            if (_flashLeft > 0f || _flash.color.a > 0f)
            {
                _flashLeft = Mathf.Max(0f, _flashLeft - dt);
                float k = _flashLeft / FlashTime;
                _flash.color = new Color(1f, 1f, 1f, FlashAlpha * k * k);
            }
        }

        /// <summary>The comic-book star at the point of contact: there at once, bigger for a beat, gone.</summary>
        sealed class Burst : MonoBehaviour
        {
            const float Life = 0.2f;
            float _age, _size;
            MeshRenderer _renderer;

            public static void Spawn(Material material, Vector3 at, float size)
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "ImpactStar";
                Destroy(quad.GetComponent<Collider>());
                // In front of the fist and the rock, square on to the camera, at any old angle.
                quad.transform.position = at + SpaceView.TowardCamera * 3f;
                quad.transform.rotation = Quaternion.LookRotation(-SpaceView.TowardCamera) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                var burst = quad.AddComponent<Burst>();
                burst._size = size;
                burst._renderer = quad.GetComponent<MeshRenderer>();
                burst._renderer.sharedMaterial = material;
                burst._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                burst._renderer.receiveShadows = false;
                quad.transform.localScale = Vector3.one * size * 0.55f;
            }

            void Update()
            {
                _age += Time.unscaledDeltaTime;
                float k = _age / Life;
                if (k >= 1f) { Destroy(gameObject); return; }
                // Out fast, then holding its size while it fades.
                float grow = 1f - (1f - Mathf.Clamp01(k / 0.35f)) * (1f - Mathf.Clamp01(k / 0.35f));
                transform.localScale = Vector3.one * _size * Mathf.Lerp(0.55f, 1f, grow);
                Build.SetColor(_renderer, new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((k - 0.45f) / 0.55f)));
            }
        }

        /// <summary>A ring of light running outward from the blow.</summary>
        sealed class ShockRing : MonoBehaviour
        {
            const float Life = 0.32f;
            float _age, _size;
            LineRenderer _line;

            public static void Spawn(Vector3 at, float size)
            {
                LineRenderer line = Build.Ring("ShockRing", null, "GlowFx", 1f, 0.3f, 48);
                line.transform.position = at + SpaceView.TowardCamera * 2f;
                line.transform.rotation = Quaternion.FromToRotation(Vector3.up, SpaceView.TowardCamera);
                var ring = line.gameObject.AddComponent<ShockRing>();
                ring._line = line;
                ring._size = size;
                line.transform.localScale = Vector3.one * 0.4f;
            }

            void Update()
            {
                _age += Time.deltaTime;
                float k = _age / Life;
                if (k >= 1f) { Destroy(gameObject); return; }
                float outward = 1f - (1f - k) * (1f - k) * (1f - k);
                transform.localScale = Vector3.one * Mathf.Lerp(0.4f, _size, outward);
                _line.widthMultiplier = Mathf.Lerp(0.34f, 0.03f, k);
                Color c = Palette.WithAlpha(Palette.Glow, 1f - k);
                _line.startColor = c;
                _line.endColor = c;
            }
        }
    }
}
