using System.Collections.Generic;
using SpaceJump.Motion;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The little astronaut. It mirrors the player directly: its height follows the player's
    /// hip height, so a jump shows the moment the player leaves the ground.
    /// </summary>
    public sealed class AstronautView : MonoBehaviour
    {
        const float JumpScale = 2.2f;     // world units per torso length of hip rise
        const float MaxJump = 1.5f;

        /// <summary>How much of the jump shows on the astronaut itself. Inside the cockpit the machine does most of the rising.</summary>
        public float JumpGain = 1f;

        /// <summary>The gloves, for the harness cables.</summary>
        public Transform HandL => _armL.Find("Glove");
        public Transform HandR => _armR.Find("Glove");

        MotionDetector _detector;
        Transform _body;      // everything above the feet; squashes for squats and landings
        Transform _feet;      // the boots: they leave the ground with the legs, but never squash
        Transform _bootL, _bootR;
        Transform _armL, _armR;
        Transform _orb;
        TrailRenderer _trail;
        readonly List<MeshRenderer> _trimParts = new List<MeshRenderer>();
        GameObject _accAntenna, _accCape, _accStarPack;

        float _squash;        // landing squash, springs back to 0
        float _squashVel;
        float _spin;          // degrees left to spin after being bumped
        float _armUp;
        float _orbAngle;
        float _jumpRate;      // recent jumps per second, drives the rope of light
        float _cheer;

        public Vector3 HeadPosition => transform.TransformPoint(Vector3.up * 1.25f + _body.localPosition);

        /// <summary>Change the suit's trim colour and the accessory ("", "antenna", "cape", "star_pack").</summary>
        public void ApplyCostume(string trimMaterial, string accessory)
        {
            Material m = Mats.Get(trimMaterial);
            foreach (MeshRenderer r in _trimParts) r.sharedMaterial = m;
            _accAntenna.SetActive(accessory == "antenna");
            _accCape.SetActive(accessory == "cape");
            _accStarPack.SetActive(accessory == "star_pack");
        }

        Transform Trim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Vector3 euler = default)
        {
            Transform t = Build.Part(type, name, parent, "TrimCopper", pos, scale, euler);
            _trimParts.Add(t.GetComponent<MeshRenderer>());
            return t;
        }

        public static AstronautView Create(Transform parent, MotionDetector detector, string trimMaterial, string accessory)
        {
            var go = new GameObject("Astronaut");
            go.transform.SetParent(parent, false);
            go.transform.localEulerAngles = new Vector3(0f, 225f, 0f); // facing the camera
            var view = go.AddComponent<AstronautView>();
            view._detector = detector;
            view.BuildModel();
            view.ApplyCostume(trimMaterial, accessory);
            detector.MotionDetected += view.OnMotion;
            return view;
        }

        void OnDestroy()
        {
            if (_detector != null) _detector.MotionDetected -= OnMotion;
        }

        void BuildModel()
        {
            Transform root = transform;
            // The boots go up with the legs in a jump; in a squat they stay put and the body
            // squashes above them.
            _feet = Build.Group("Feet", root);
            _bootL = Build.Part(PrimitiveType.Sphere, "BootL", _feet, "StoneDark", new Vector3(-0.13f, 0.07f, 0.03f), new Vector3(0.2f, 0.14f, 0.27f));
            _bootR = Build.Part(PrimitiveType.Sphere, "BootR", _feet, "StoneDark", new Vector3(0.13f, 0.07f, 0.03f), new Vector3(0.2f, 0.14f, 0.27f));

            _body = Build.Group("Body", root);
            Build.Part(PrimitiveType.Capsule, "LegL", _body, "Suit", new Vector3(-0.13f, 0.26f, 0f), new Vector3(0.17f, 0.17f, 0.17f), new Vector3(0f, 0f, -4f));
            Build.Part(PrimitiveType.Capsule, "LegR", _body, "Suit", new Vector3(0.13f, 0.26f, 0f), new Vector3(0.17f, 0.17f, 0.17f), new Vector3(0f, 0f, 4f));
            Build.Part(PrimitiveType.Sphere, "Torso", _body, "Suit", new Vector3(0f, 0.66f, 0f), new Vector3(0.56f, 0.6f, 0.48f));
            Trim(PrimitiveType.Cylinder, "Belt", _body, new Vector3(0f, 0.5f, 0f), new Vector3(0.53f, 0.035f, 0.46f));
            Trim(PrimitiveType.Cube, "ChestPanel", _body, new Vector3(0f, 0.74f, 0.21f), new Vector3(0.2f, 0.12f, 0.06f), new Vector3(-12f, 0f, 0f));
            Build.Part(PrimitiveType.Cube, "Pack", _body, "StoneDark", new Vector3(0f, 0.72f, -0.26f), new Vector3(0.38f, 0.44f, 0.2f), new Vector3(4f, 0f, 0f));
            Trim(PrimitiveType.Cube, "PackBand", _body, new Vector3(0f, 0.72f, -0.27f), new Vector3(0.4f, 0.07f, 0.22f), new Vector3(4f, 0f, 0f));

            // Accessories, shown one at a time.
            Transform cape = Trim(PrimitiveType.Cube, "Cape", _body, new Vector3(0f, 0.5f, -0.4f), new Vector3(0.56f, 0.7f, 0.04f), new Vector3(-14f, 0f, 0f));
            _accCape = cape.gameObject;
            Transform star = Build.Group("StarPack", _body, new Vector3(0f, 0.74f, -0.38f));
            Build.Part(PrimitiveType.Sphere, "Star", star, "Glow", Vector3.zero, new Vector3(0.24f, 0.24f, 0.07f));
            Build.Part(PrimitiveType.Cube, "RayA", star, "Copper", Vector3.zero, new Vector3(0.44f, 0.07f, 0.05f), new Vector3(0f, 0f, 45f));
            Build.Part(PrimitiveType.Cube, "RayB", star, "Copper", Vector3.zero, new Vector3(0.44f, 0.07f, 0.05f), new Vector3(0f, 0f, -45f));
            _accStarPack = star.gameObject;

            // A big head: the helmet is ~30% larger than it "should" be so the silhouette reads.
            Transform head = Build.Group("Head", _body, new Vector3(0f, 1.18f, 0.02f));
            head.localEulerAngles = new Vector3(6f, 0f, 0f);
            Build.Part(PrimitiveType.Sphere, "Helmet", head, "Chrome", Vector3.zero, new Vector3(0.66f, 0.62f, 0.64f));
            Build.Part(PrimitiveType.Sphere, "Visor", head, "Pencil", new Vector3(0f, -0.01f, 0.13f), new Vector3(0.5f, 0.38f, 0.44f));
            Build.Part(PrimitiveType.Sphere, "EyeL", head, "Glow", new Vector3(-0.1f, 0.02f, 0.335f), new Vector3(0.085f, 0.11f, 0.04f));
            Build.Part(PrimitiveType.Sphere, "EyeR", head, "Glow", new Vector3(0.1f, 0.02f, 0.335f), new Vector3(0.085f, 0.11f, 0.04f));
            Trim(PrimitiveType.Cylinder, "Collar", _body, new Vector3(0f, 0.93f, 0f), new Vector3(0.4f, 0.03f, 0.38f));
            Transform antenna = Build.Group("Antenna", head);
            Build.Part(PrimitiveType.Cylinder, "Rod", antenna, "StoneDark", new Vector3(0.16f, 0.4f, -0.05f), new Vector3(0.03f, 0.15f, 0.03f), new Vector3(0f, 0f, -12f));
            Trim(PrimitiveType.Sphere, "Tip", antenna, new Vector3(0.195f, 0.57f, -0.05f), new Vector3(0.12f, 0.12f, 0.12f));
            _accAntenna = antenna.gameObject;

            _armL = BuildArm("ArmL", -1f);
            _armR = BuildArm("ArmR", 1f);

            // The rope of light: an orb circling the astronaut with a trail.
            _orb = Build.Part(PrimitiveType.Sphere, "RopeOrb", root, "Glow", new Vector3(0.8f, 0.7f, 0f), Vector3.one * 0.11f);
            _orb.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail = _orb.gameObject.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = Mats.Get("GlowFx");
            _trail.time = 0.35f;
            _trail.minVertexDistance = 0.04f;
            _trail.numCapVertices = 4;
            _trail.startWidth = 0.1f;
            _trail.endWidth = 0f;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.startColor = Palette.Glow;
            _trail.endColor = Palette.WithAlpha(Palette.Glow, 0f);
        }

        Transform BuildArm(string name, float side)
        {
            Transform pivot = Build.Group(name, _body, new Vector3(0.3f * side, 0.86f, 0f));
            Build.Part(PrimitiveType.Capsule, "Upper", pivot, "Suit", new Vector3(0f, -0.17f, 0f), new Vector3(0.15f, 0.17f, 0.15f));
            Build.Part(PrimitiveType.Sphere, "Glove", pivot, "StoneDark", new Vector3(0f, -0.36f, 0f), new Vector3(0.14f, 0.14f, 0.14f));
            return pivot;
        }

        void OnMotion(MotionEvent e)
        {
            switch (e.Type)
            {
                case MotionType.JumpLand:
                    _squash = 0.22f;
                    _squashVel = 0f;
                    _jumpRate = Mathf.Min(3.5f, _jumpRate + 1f);
                    break;
            }
        }

        /// <summary>A gentle bump when an event is missed: one spin, nobody gets hurt.</summary>
        public void Bump()
        {
            _spin = 360f;
        }

        public void Cheer()
        {
            _cheer = 1f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool tracking = _detector != null && _detector.IsCalibrated && !_detector.IsTrackingLost;
            float h = tracking ? _detector.HipHeight : 0f;
            bool handUp = tracking && _detector.IsHandUpNow;

            // Height and squat come straight from the player's hips.
            float lift = Mathf.Clamp(Mathf.Max(0f, h) * JumpScale, 0f, MaxJump) * JumpGain;
            float squat = Mathf.Clamp01(-h / 0.45f);

            // Landing squash: a critically damped spring back to rest.
            _squash = Mathf.SmoothDamp(_squash, 0f, ref _squashVel, 0.09f, Mathf.Infinity, dt);
            float breathe = Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * 0.6f) * 0.015f;
            float yScale = 1f - 0.42f * squat - _squash + breathe;
            float xzScale = 1f + 0.18f * squat + _squash * 0.6f;

            _body.localPosition = new Vector3(0f, lift, 0f);
            _body.localScale = new Vector3(xzScale, yScale, xzScale);
            // The boots stay on the ends of the legs, toes pointing down while in the air.
            _feet.localPosition = new Vector3(0f, lift, 0f);
            _feet.localScale = new Vector3(xzScale, 1f, xzScale);
            float toes = 24f * Mathf.Clamp01(lift / (0.5f * Mathf.Max(0.01f, JumpGain)));
            _bootL.localEulerAngles = _bootR.localEulerAngles = new Vector3(toes, 0f, 0f);

            // Arms: down by default, one up to wave, both out in the air.
            _armUp = Mathf.MoveTowards(_armUp, handUp || _cheer > 0f ? 1f : 0f, dt * 7f);
            float air = Mathf.Clamp01(lift / 0.5f);
            float wave = handUp ? Mathf.Sin(Time.unscaledTime * 12f) * 14f : 0f;
            _armL.localEulerAngles = new Vector3(0f, 0f, -Mathf.Lerp(12f + 45f * air, 165f + wave, _cheer > 0f ? _armUp : 0f));
            _armR.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(12f + 45f * air, 165f + wave, _armUp));
            if (_cheer > 0f) _cheer -= dt;

            // A missed event spins the astronaut once.
            if (_spin > 0f)
            {
                float step = Mathf.Min(_spin, 720f * dt);
                _spin -= step;
                transform.Rotate(0f, step, 0f, Space.Self);
            }

            // The rope of light speeds up and brightens with the jumping rate.
            _jumpRate = Mathf.MoveTowards(_jumpRate, 0f, dt * 0.9f);
            float speed = 90f + 260f * _jumpRate;
            _orbAngle += speed * dt;
            float rad = _orbAngle * Mathf.Deg2Rad;
            _orb.localPosition = new Vector3(Mathf.Cos(rad) * 0.7f, 0.62f + lift * 0.6f + Mathf.Sin(rad * 2f) * 0.2f, Mathf.Sin(rad) * 0.7f);
            float glow = Mathf.Clamp01(0.25f + _jumpRate * 0.35f);
            _trail.time = 0.12f + 0.16f * glow;
            _trail.startWidth = 0.06f + 0.1f * glow;
            _orb.localScale = Vector3.one * (0.08f + 0.08f * glow);
        }
    }
}
