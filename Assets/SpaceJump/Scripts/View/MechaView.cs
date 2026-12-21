using SpaceJump.Motion;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The rocket mecha. Its body is a rocket with a section of the wall cut away, so the cockpit
    /// inside can be seen: the little astronaut stands on a motion pad there, and whatever the
    /// player does the astronaut does, and the mecha does it too. A jump fires the foot jets and
    /// lifts the whole machine, a squat folds its legs, a raised hand raises its arm. A jump timed
    /// to a meteor also throws the fist on that side, and the meteor is smashed.
    ///
    /// The model comes from Blender as loose parts with their origins at the joints; the
    /// hierarchy is put together here.
    /// </summary>
    public sealed class MechaView : MonoBehaviour
    {
        public const float FeetY = -2.8f;         // the soles, below the cockpit floor
        const float LegLength = 0.8f;             // hip to knee, and knee to ankle
        const float JumpScale = 2.2f;             // the same as the astronaut's
        const float MaxLift = 1.8f;
        const float MaxCrouch = 1.2f;
        static readonly Vector3 PadCentre = new Vector3(0f, 0.065f, 0.3f);

        sealed class Leg
        {
            public Transform Thigh, Shin, Foot, Jet;
        }

        sealed class Arm
        {
            public TrailRenderer Streak;
            public Transform Upper, Fore;
            public float Side;      // +1 or -1 along the mecha's own x
        }

        sealed class Engine
        {
            public Transform Flame, Halo;
            public ParticleSystem Exhaust;
        }

        MotionDetector _detector;
        Transform _body, _head;
        readonly Leg[] _legs = new Leg[2];
        readonly Arm[] _arms = new Arm[2];
        readonly Renderer[] _lamps = new Renderer[5];
        readonly Engine[] _engines = new Engine[3];
        LineRenderer[] _cables;
        Transform[] _cableEnds;
        Vector3[] _cableStarts;

        float _thrust;
        bool _flying;
        readonly float[] _punch = new float[2];  // seconds left of each arm's punch
        float _duck;                // seconds left of the helped duck
        float _wobble;              // seconds left of the shake after being hit
        float _cheer;
        float _armUp, _crouch, _lift;

        /// <summary>The middle of the motion pad on the cockpit floor. The crew stand here.</summary>
        public Transform Cockpit { get; private set; }

        /// <summary>Where the feet are now, in the world.</summary>
        public Vector3 Feet => transform.position + Vector3.up * FeetY;
        /// <summary>Where it stands or flies, whatever a black hole is doing to the look of it.</summary>
        public Vector3 Place { get; private set; }

        public static MechaView Create(Transform parent, MotionDetector detector)
        {
            Transform root = Build.Model("Mecha", parent, Vector3.zero, 1f, new Vector3(0f, 225f, 0f)); // facing the camera
            var view = root.gameObject.AddComponent<MechaView>();
            view._detector = detector;
            view.Assemble();
            return view;
        }

        // ── Building ─────────────────────────────────────────────────────

        void Assemble()
        {
            Transform root = transform;
            _body = Build.Group("Body", root);
            Transform torso = root.Find("Torso");
            torso.SetParent(_body, true);
            _head = root.Find("Head");
            _head.SetParent(_body, true);
            for (int i = 0; i < _lamps.Length; i++)
            {
                Transform lamp = root.Find("Lamp" + i);
                lamp.SetParent(_body, true);
                _lamps[i] = lamp.GetComponent<Renderer>();
            }

            string[] sides = { "L", "R" };
            for (int i = 0; i < 2; i++)
            {
                Transform upper = root.Find("UpperArm" + sides[i]);
                Transform fore = root.Find("Forearm" + sides[i]);
                upper.SetParent(_body, true);
                fore.SetParent(upper, true);
                _arms[i] = new Arm { Upper = upper, Fore = fore, Side = Mathf.Sign(upper.localPosition.x), Streak = MakeStreak(fore) };

                Transform thigh = root.Find("Thigh" + sides[i]);
                Transform shin = root.Find("Shin" + sides[i]);
                Transform foot = root.Find("Foot" + sides[i]);
                thigh.SetParent(_body, true);
                shin.SetParent(thigh, true);
                foot.SetParent(shin, true);
                Transform jet = Build.Model("Flame", foot, new Vector3(0f, -0.3f, 0.1f), 1f);
                Unshadowed(jet);
                _legs[i] = new Leg { Thigh = thigh, Shin = shin, Foot = foot, Jet = jet };
            }

            Cockpit = Build.Group("Cockpit", _body, PadCentre);

            // The main engine under the hips and the two boosters on the back.
            _engines[0] = MakeEngine(new Vector3(0f, -1.42f, 0f), 1.15f);
            _engines[1] = MakeEngine(new Vector3(1.22f, -0.15f, -1.75f), 1.1f);
            _engines[2] = MakeEngine(new Vector3(-1.22f, -0.15f, -1.75f), 1.1f);
        }

        // The streak a fist leaves behind it as it goes out.
        static TrailRenderer MakeStreak(Transform forearm)
        {
            Transform fist = Build.Group("FistStreak", forearm, new Vector3(0f, -1.34f, 0f));
            var trail = fist.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mats.Get("GlowFx");
            trail.time = 0.16f;
            trail.minVertexDistance = 0.05f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(1f, 0f));
            trail.startColor = Palette.WithAlpha(Palette.Glow, 0.9f);
            trail.endColor = Palette.WithAlpha(Palette.Copper, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            return trail;
        }

        static void Unshadowed(Transform t)
        {
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        Engine MakeEngine(Vector3 nozzle, float size)
        {
            var e = new Engine();
            Transform mount = Build.Group("Engine", _body, nozzle);
            mount.localScale = Vector3.one * size;
            e.Flame = Build.Model("Flame", mount, Vector3.zero);
            e.Halo = Build.Model("Flame", mount, Vector3.zero);
            Renderer halo = e.Halo.GetComponentInChildren<Renderer>();
            halo.sharedMaterial = Mats.Get("GlowFx");
            Build.SetColor(halo, Palette.WithAlpha(Palette.Copper, 0.4f));
            Unshadowed(mount);
            e.Exhaust = MakeExhaust(mount);
            return e;
        }

        static ParticleSystem MakeExhaust(Transform mount)
        {
            var go = new GameObject("Exhaust");
            go.transform.SetParent(mount, false);
            go.transform.localEulerAngles = new Vector3(90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.26f);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.18f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Palette.Glow, 0f), new GradientColorKey(Palette.Copper, 0.6f), new GradientColorKey(Palette.CopperDark, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Mats.Get("ParticleFx");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        /// <summary>
        /// The pilot's harness: two cables from the posts beside the pad to the given points on
        /// the pilot (its hands), so the link between pilot and machine can be seen.
        /// </summary>
        public void Harness(Transform left, Transform right)
        {
            _cableEnds = new[] { left, right };
            _cableStarts = new[] { new Vector3(-1f, 1.24f, -0.45f), new Vector3(1f, 1.24f, -0.45f) };
            _cables = new LineRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Cable");
                go.transform.SetParent(_body, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 8;
                lr.widthMultiplier = 0.035f;
                lr.sharedMaterial = Mats.Get("CopperLine");
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                _cables[i] = lr;
            }
        }

        // ── What the game tells it ───────────────────────────────────────

        /// <summary>How hard the engines burn (0 on the ground) and how many of the five energy lamps are lit.</summary>
        public void SetEngines(float thrust, int lamps, bool flying)
        {
            _thrust = thrust;
            _flying = flying;
            for (int i = 0; i < _lamps.Length; i++)
                _lamps[i].sharedMaterial = Mats.Get(i < lamps ? "Glow" : "StoneDark");
        }

        // The mecha faces the camera, so the right of the screen is its own -x.
        static float ArmSide(float across) { return across >= 0f ? -1f : 1f; }

        /// <summary>Throw the fist on that side of the screen (right is positive), out to PunchPoint.</summary>
        public void Punch(float across)
        {
            for (int i = 0; i < _arms.Length; i++)
            {
                if (_arms[i].Side != ArmSide(across)) continue;
                _punch[i] = PunchTime;
                // The rocket in the elbow kicks.
                Build.Burst(_arms[i].Fore.position, Palette.Glow, 24, 6f, 0.2f);
                Feel.Whoosh();
            }
        }

        /// <summary>Where the fist on that side lands at full reach: the meteor is smashed here.</summary>
        public Vector3 PunchPoint(float across)
        {
            return _body.TransformPoint(new Vector3(ArmSide(across) * 5.55f, 2.3f, -0.1f));
        }

        /// <summary>How long after Punch() the fist gets there.</summary>
        public const float PunchReach = 0.14f;

        /// <summary>A helped duck: the satellite passes over the head.</summary>
        public void Duck() { _duck = DuckTime; }
        /// <summary>Held down for as long as this is set: the machine gets its head under a satellite by itself while the pilot stands still.</summary>
        public bool Ducking { get; set; }

        /// <summary>Hit by something: a wobble, nothing breaks.</summary>
        public void Bump() { _wobble = 0.9f; }

        public void Cheer(float seconds = 1f) { _cheer = seconds; }

        /// <summary>On: the machine flies itself and no longer copies the pilot (the landing).</summary>
        public bool Autopilot { get; set; }

        /// <summary>The feet have come down: the knees take it.</summary>
        public void Land() { _land = LandTime; }

        const float PunchTime = 0.5f;
        const float DuckTime = 1.0f;
        const float LandTime = 0.8f;
        float _land;

        // ── Every frame ──────────────────────────────────────────────────

        // The punch: out fast, held a moment, back slower.
        static float PunchCurve(float left)
        {
            if (left <= 0f) return 0f;
            float since = PunchTime - left;
            return Mathf.Clamp01(since / PunchReach) * (1f - Mathf.SmoothStep(0f, 1f, (since - 0.3f) / (PunchTime - 0.3f)));
        }

        static float Bell(float left, float total)
        {
            if (left <= 0f) return 0f;
            float k = 1f - left / total;
            return Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI);
        }

        void Update()
        {
            // On contact everything holds for an instant: fist, arm and body, exactly as they are.
            if (Feel.Frozen) return;

            float dt = Time.unscaledDeltaTime;
            float time = Time.unscaledTime;
            bool tracking = !Autopilot && _detector != null && _detector.IsCalibrated && !_detector.IsTrackingLost;
            float h = tracking ? _detector.HipHeight : 0f;
            bool handUp = tracking && _detector.IsHandUpNow;

            for (int i = 0; i < _punch.Length; i++) _punch[i] = Mathf.Max(0f, _punch[i] - dt);
            _duck = Mathf.Max(0f, _duck - dt);
            _land = Mathf.Max(0f, _land - dt);
            _wobble = Mathf.Max(0f, _wobble - dt);
            if (_cheer > 0f) _cheer -= dt;
            // Leaning into whichever punch is out.
            float punchLean = 0f;
            for (int i = 0; i < _arms.Length; i++) punchLean -= _arms[i].Side * PunchCurve(_punch[i]);
            float duck = Ducking ? 1f : Bell(_duck, DuckTime);

            // The machine does what the pilot does, bigger.
            float lift = Mathf.Clamp(Mathf.Max(0f, h) * JumpScale, 0f, 1.5f);
            float squat = Mathf.Clamp01(-h / 0.45f);
            _lift = Mathf.Min(MaxLift, lift);
            _crouch = Mathf.MoveTowards(_crouch, Mathf.Max(squat, duck, Bell(_land, LandTime) * 0.8f) * MaxCrouch, dt * 6f);

            // In flight it floats a little; on the ground it stands still.
            float drift = _flying ? Mathf.Sin(time * 1.3f) * 0.1f : 0f;
            float lean = _wobble > 0f ? Mathf.Sin(_wobble * 22f) * 11f * (_wobble / 0.9f) : 0f;
            // The whole machine goes with the punch: a step toward it and a lean into it.
            transform.localPosition = new Vector3(0f, _lift + drift, 0f) + SpaceView.Across * (punchLean * 0.4f);
            transform.localEulerAngles = new Vector3(0f, 225f, lean + punchLean * 9f + (_flying ? Mathf.Sin(time * 0.9f) * 1.5f : 0f));
            transform.localScale = Vector3.one;
            Place = transform.position;
            SpaceView.Warp(transform);
            _body.localPosition = new Vector3(0f, -_crouch, 0f);

            // Legs: folding for a squat (the body comes down by as much, so the feet stay where
            // they are), and trailing a little in flight.
            float fold = _crouch;
            float knee = Mathf.Acos(Mathf.Clamp(1f - fold / (LegLength * 2f), -1f, 1f)) * Mathf.Rad2Deg;
            float trail = _flying && fold < 0.05f ? 7f + Mathf.Sin(time * 1.7f) * 2f : 0f;
            float air = Mathf.Clamp01(_lift / 0.4f);
            for (int i = 0; i < 2; i++)
            {
                Leg leg = _legs[i];
                float swing = trail * (i == 0 ? 1f : 0.6f);
                leg.Thigh.localEulerAngles = new Vector3(-knee + swing, 0f, 0f);
                leg.Shin.localEulerAngles = new Vector3(knee * 2f + swing, 0f, 0f);
                // The soles stay level in a squat and point down when it leaves the ground.
                leg.Foot.localEulerAngles = new Vector3(-knee - swing * 2f + 18f * air * (1f - Mathf.Clamp01(fold)), 0f, 0f);
                float jet = air;
                leg.Jet.gameObject.SetActive(jet > 0.05f);
                float flick = 0.85f + 0.3f * Mathf.PerlinNoise(time * 21f, i * 3.1f);
                leg.Jet.localScale = new Vector3(0.75f, (0.3f + 0.9f * jet) * flick, 0.75f);
            }

            // Arms: hanging, one up for a raised hand, both up to cheer, out a little in the air.
            bool cheering = _cheer > 0f;
            _armUp = Mathf.MoveTowards(_armUp, handUp || cheering ? 1f : 0f, dt * 6f);
            float wave = handUp ? Mathf.Sin(time * 10f) * 8f : 0f;
            for (int i = 0; i < _arms.Length; i++)
            {
                Arm arm = _arms[i];
                bool raised = arm.Side > 0f || cheering; // the same side as the astronaut's raised hand
                float rest = 9f + 26f * air + Mathf.Sin(time * 1.1f + arm.Side) * 2f;
                float up = Mathf.Lerp(rest, 158f + wave, raised ? _armUp : 0f);
                float bend = Mathf.Lerp(-16f, 0f, raised ? _armUp : 0f);
                float elbow = Mathf.Lerp(-6f, 12f, raised ? _armUp : 0f);
                // A punching fist goes straight out, arm level and locked.
                float p = PunchCurve(_punch[i]);
                up = Mathf.Lerp(up, 91f, p);
                arm.Upper.localEulerAngles = new Vector3(0f, 0f, arm.Side * up);
                arm.Fore.localEulerAngles = new Vector3(bend * (1f - p), 0f, arm.Side * elbow * (1f - p));
                // The fist swells as it lands, and leaves a streak on the way out.
                arm.Fore.localScale = Vector3.one * (1f + 0.22f * p);
                arm.Streak.emitting = _punch[i] > PunchTime - PunchReach - 0.03f;
            }

            // The head looks about a little, and shakes when hit.
            _head.localEulerAngles = new Vector3(0f, Mathf.Sin(time * 0.7f) * 5f + (_wobble > 0f ? Mathf.Sin(_wobble * 30f) * 14f : 0f), 0f);

            UpdateEngines(time);
            UpdateCables();
        }

        void UpdateEngines(float time)
        {
            bool lit = _thrust > 0.02f;
            for (int i = 0; i < _engines.Length; i++)
            {
                Engine e = _engines[i];
                e.Flame.gameObject.SetActive(lit);
                e.Halo.gameObject.SetActive(lit);
                if (lit)
                {
                    float flicker = 0.9f + 0.2f * Mathf.PerlinNoise(time * 18f, 0.3f + i);
                    float length = (0.3f + 1.7f * _thrust) * flicker;
                    float width = 0.85f + 0.28f * _thrust;
                    e.Flame.localScale = new Vector3(width, length, width);
                    e.Halo.localScale = new Vector3(width * 1.45f, length * 1.3f, width * 1.45f);
                }
                ParticleSystem.EmissionModule emission = e.Exhaust.emission;
                emission.rateOverTime = lit ? 40f * _thrust : 0f;
            }
        }

        // Each cable hangs in a shallow curve between its post and the pilot's hand.
        void UpdateCables()
        {
            if (_cables == null) return;
            for (int i = 0; i < 2; i++)
            {
                if (_cableEnds[i] == null) continue;
                Vector3 a = _body.TransformPoint(_cableStarts[i]);
                Vector3 b = _cableEnds[i].position;
                LineRenderer lr = _cables[i];
                int n = lr.positionCount;
                for (int k = 0; k < n; k++)
                {
                    float u = k / (float)(n - 1);
                    Vector3 p = Vector3.Lerp(a, b, u);
                    p.y -= Mathf.Sin(u * Mathf.PI) * 0.16f;
                    lr.SetPosition(k, p);
                }
            }
        }
    }
}
