using System.Collections.Generic;
using SpaceJump.Game;
using Unity.Cinemachine;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The journey: the ship sits on the Earth, lifts off on its two boosters when the level
    /// starts, flies up past pencilled stars and passing planets, and sets down on the Moon at
    /// the end. Jumping is what drives it: every jump kicks the engines, and a full energy bar
    /// doubles the speed.
    ///
    /// Everything here follows the level clock and the game state. It decides nothing.
    /// </summary>
    public sealed class SpaceView : MonoBehaviour
    {
        // The fixed camera's axes. Sky things are placed by where they should appear on screen
        // (in world units from the middle of the stage) and how far behind the stage they are.
        static readonly Quaternion Iso = Quaternion.Euler(35.264f, 45f, 0f);
        static readonly Vector3 ScreenRight = Iso * Vector3.right;
        static readonly Vector3 ScreenUp = Iso * Vector3.up;
        static readonly Vector3 Away = Iso * Vector3.forward;

        public static Vector3 OnScreen(float x, float y, float depth)
        {
            return ScreenRight * x + ScreenUp * y + Away * depth;
        }

        const float WorldRadius = 10f;      // Earth and Moon, when the ship stands on them
        const float DeckBottom = -0.82f;
        const float CruiseSpeed = 1.3f;     // screen units per second at normal thrust
        const float SketchDepth = 50f;
        const float PlanetDepth = 30f;
        const float GridSize = 3f;          // one square of the paper's grid
        const float MoonAppears = 55f;      // seconds before the end
        const float DescentStarts = 25f;
        const float Touchdown = 2.5f;

        sealed class Drifter
        {
            public Transform T;
            public float X, Y, Depth, Span, Factor, Spin, Phase;
            public Renderer Twinkle;
        }

        sealed class Booster
        {
            public Transform Flame, Halo;
            public Renderer[] Lights;
            public ParticleSystem Exhaust;
            public Vector3 Nozzle;
        }

        GameFlow _flow;
        Transform _paper;
        Vector3 _paperBase;
        Transform _earth, _moon;
        Vector3 _parked;
        readonly List<Drifter> _drifters = new List<Drifter>();
        readonly List<Booster> _boosters = new List<Booster>();
        CinemachineImpulseSource _shake;
        MaterialPropertyBlock _block;

        float _thrust, _kick, _travel;
        bool _launched, _landed;

        public static SpaceView Create(Transform stage, GameFlow flow)
        {
            var go = new GameObject("Space");
            go.transform.SetParent(stage, false);
            var view = go.AddComponent<SpaceView>();
            view._flow = flow;
            view._block = new MaterialPropertyBlock();
            view._paper = stage.Find("Paper");
            view._paperBase = view._paper.localPosition;
            view._parked = new Vector3(0f, DeckBottom - WorldRadius, 0f);
            view.BuildSketches();
            view.BuildPlanets();
            view.BuildBoosters(stage);
            view._shake = FindAnyObjectByType<CinemachineImpulseSource>();
            flow.RunCreated += view.OnRunCreated;
            return view;
        }

        void OnDestroy()
        {
            if (_flow != null) _flow.RunCreated -= OnRunCreated;
        }

        void OnRunCreated()
        {
            _flow.Runner.JumpCounted += OnJumpCounted;
        }

        // Every counted jump is a push on the engines.
        void OnJumpCounted(int points)
        {
            _kick = Mathf.Min(_kick + 0.35f, 0.8f);
        }

        // ── Building ─────────────────────────────────────────────────────

        // Stars, constellations and a comet, sketched on the paper far behind everything.
        void BuildSketches()
        {
            var rnd = new System.Random(7);
            float Next(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }

            var kinds = new List<(string name, int count, float min, float max)>
            {
                ("Star1", 7, 0.7f, 1.5f), ("Star2", 7, 0.6f, 1.3f),
                ("Sparkle1", 8, 0.6f, 1.4f), ("Sparkle2", 8, 0.5f, 1.1f),
                ("Dots1", 5, 2.2f, 3f), ("Dots2", 5, 2.2f, 3f),
                ("Constellation1", 1, 5.5f, 5.5f), ("Constellation2", 1, 5.5f, 5.5f),
                ("Comet", 1, 3.6f, 3.6f), ("Orbit", 2, 4f, 5f),
            };
            const float span = 30f;
            foreach ((string name, int count, float min, float max) in kinds)
            {
                var texture = Resources.Load<Texture2D>("Sky/" + name);
                if (texture == null) { Debug.LogError("Missing sketch: Resources/Sky/" + name); continue; }
                var material = new Material(Mats.Get("Sketch"));
                material.SetTexture("_BaseMap", texture);
                for (int i = 0; i < count; i++)
                {
                    GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = name;
                    Destroy(quad.GetComponent<Collider>());
                    quad.transform.SetParent(transform, false);
                    quad.transform.rotation = Iso;
                    float size = Next(min, max);
                    quad.transform.localScale = new Vector3(rnd.Next(2) == 0 ? size : -size, size, 1f);
                    var r = quad.GetComponent<MeshRenderer>();
                    r.sharedMaterial = material;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    _drifters.Add(new Drifter
                    {
                        T = quad.transform, X = Next(-16f, 16f), Y = Next(-span * 0.5f, span * 0.5f),
                        Depth = SketchDepth, Span = span, Factor = 1f, Phase = Next(0f, 6.28f),
                        Twinkle = size < 1.6f ? r : null,
                    });
                }
            }
        }

        void BuildPlanets()
        {
            // Planets the ship passes on the way. They start where the home screen can see them.
            AddPlanet("PlanetSaturn", 1.2f, new Vector3(24f, 0f, -14f), -9.4f, 4.7f, 5f);
            AddPlanet("PlanetSmall", 0.95f, new Vector3(-20f, 40f, 10f), 8.3f, 2.2f, 7f);
            AddPlanet("PlanetSmall", 0.5f, new Vector3(30f, 200f, -25f), -3.2f, 24f, -9f);

            _earth = Build.Model("PlanetEarth", transform, _parked, WorldRadius, new Vector3(-28f, 140f, 12f));
            _moon = Build.Model("PlanetMoon", transform, _parked, WorldRadius, new Vector3(15f, 60f, -20f));
            foreach (Transform world in new[] { _earth, _moon })
                foreach (Renderer r in world.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _moon.gameObject.SetActive(false);
        }

        void AddPlanet(string model, float scale, Vector3 euler, float x, float y, float spin)
        {
            Transform t = Build.Model(model, transform, OnScreen(x, y, PlanetDepth), scale, euler);
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _drifters.Add(new Drifter { T = t, X = x, Y = y, Depth = PlanetDepth, Span = 64f, Factor = 1.35f, Spin = spin });
        }

        // Two boosters bolted to the side corners of the deck (left and right on screen).
        void BuildBoosters(Transform stage)
        {
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 outward = new Vector3(side, 0f, -side).normalized;
                Vector3 corner = new Vector3(side * StageView.Half, 0f, -side * StageView.Half);
                Vector3 pos = corner + outward * 0.95f;

                Build.Part(PrimitiveType.Cube, "BoosterArm", stage, "StoneDark", corner + outward * 0.35f + Vector3.up * -0.42f, new Vector3(1.5f, 0.3f, 0.44f), new Vector3(0f, 45f, 0f));
                Build.Part(PrimitiveType.Cylinder, "BoosterClamp", stage, "Copper", pos + Vector3.up * -0.3f, new Vector3(1.04f, 0.06f, 1.04f));
                // The porthole is on the model's +z side: turn it to face the camera.
                Transform rocket = Build.Model("Rocket", stage, pos, 1f, new Vector3(0f, 225f, 0f));

                var booster = new Booster { Nozzle = pos + Vector3.up * -0.74f };
                // A column of lamps up the body: the energy the jumps have stored.
                booster.Lights = new Renderer[5];
                for (int i = 0; i < 5; i++)
                {
                    const float turn = -40f;
                    Vector3 dir = Quaternion.Euler(0f, turn, 0f) * Vector3.forward;
                    Transform lamp = Build.Part(PrimitiveType.Cube, "Lamp" + i, rocket, "StoneDark", dir * 0.468f + Vector3.up * (0.37f + i * 0.105f), new Vector3(0.13f, 0.07f, 0.05f), new Vector3(0f, turn, 0f));
                    booster.Lights[i] = lamp.GetComponent<Renderer>();
                }

                booster.Flame = Build.Model("Flame", stage, booster.Nozzle);
                booster.Halo = Build.Model("Flame", stage, booster.Nozzle);
                Renderer halo = booster.Halo.GetComponentInChildren<Renderer>();
                halo.sharedMaterial = Mats.Get("GlowFx");
                Build.SetColor(halo, Palette.WithAlpha(Palette.Copper, 0.4f));
                foreach (Transform flame in new[] { booster.Flame, booster.Halo })
                {
                    Renderer r = flame.GetComponentInChildren<Renderer>();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                booster.Exhaust = MakeExhaust(stage, booster.Nozzle);
                _boosters.Add(booster);
            }
        }

        static ParticleSystem MakeExhaust(Transform stage, Vector3 nozzle)
        {
            var go = new GameObject("Exhaust");
            go.transform.SetParent(stage, false);
            go.transform.localPosition = nozzle;
            go.transform.localEulerAngles = new Vector3(90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.16f;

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

        // ── Every frame ──────────────────────────────────────────────────

        static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        void Update()
        {
            float dt = Time.deltaTime; // zero while paused, so the whole journey holds still
            FlowState state = _flow.State;
            bool flying = state == FlowState.Playing || state == FlowState.Paused;
            bool arrived = state == FlowState.Result;
            float t = flying || arrived ? (float)_flow.LevelTime : 0f;
            float total = _flow.Level.duration;
            bool boosting = state == FlowState.Playing && _flow.Score != null && _flow.Score.IsBoosting;

            // Thrust: nothing on the ground, a pilot flame in the countdown, full once away, and
            // easing off through the descent.
            float target = 0f;
            if (state == FlowState.Countdown) target = 0.2f;
            else if (flying)
            {
                float cruise = Smooth(t / 3f) * (1f - Smooth((t - (total - DescentStarts)) / (DescentStarts - Touchdown - 1f)));
                target = cruise * (boosting ? 1.9f : 1f) + _kick * Mathf.Clamp01(cruise * 2f);
            }
            _thrust = Mathf.MoveTowards(_thrust, target, dt * 2.5f);
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 1.4f);
            _travel += CruiseSpeed * _thrust * dt;

            if (flying && !_launched && t < 1f)
            {
                _launched = true;
                foreach (Booster b in _boosters) Build.Burst(b.Nozzle + Vector3.down * 0.2f, Palette.Glow, 40, 5f, 0.2f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.22f);
            }
            if (flying && !_landed && t > total - Touchdown)
            {
                _landed = true;
                foreach (Booster b in _boosters) Build.Burst(b.Nozzle + Vector3.down * 0.1f, Palette.MoonRock, 36, 3f, 0.22f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.16f);
            }

            UpdateSky(dt);
            UpdateWorlds(state, flying, arrived, t, total);
            UpdateBoosters(state, boosting);
        }

        void UpdateSky(float dt)
        {
            float moved = CruiseSpeed * _thrust * dt;
            foreach (Drifter d in _drifters)
            {
                d.Y -= moved * d.Factor;
                if (d.Y < -d.Span * 0.5f) d.Y += d.Span;
                d.T.position = OnScreen(d.X, d.Y, d.Depth);
                if (d.Spin != 0f) d.T.Rotate(0f, d.Spin * Time.deltaTime, 0f, Space.Self);
                if (d.Twinkle != null)
                {
                    float a = 0.62f + 0.3f * Mathf.Sin(Time.time * 1.7f + d.Phase);
                    _block.SetColor("_BaseColor", new Color(1f, 1f, 1f, a));
                    d.Twinkle.SetPropertyBlock(_block);
                }
            }

            // The paper's grid slides down the screen with the sketches drawn on it.
            float along = Mathf.Repeat(_travel / 0.57735f * 0.70711f, GridSize);
            _paper.localPosition = _paperBase - new Vector3(along, 0f, along);
        }

        // The Earth falls away at the start; the Moon grows from a dot and comes up under the ship at the end.
        void UpdateWorlds(FlowState state, bool flying, bool arrived, float t, float total)
        {
            float fall = 0.5f * 0.3f * t * t;
            bool earthVisible = !(flying || arrived) || fall < 45f;
            _earth.gameObject.SetActive(earthVisible);
            if (earthVisible)
            {
                _earth.localPosition = _parked - ScreenUp * fall;
                _earth.localScale = Vector3.one * WorldRadius * Mathf.Lerp(1f, 0.3f, Smooth(t / 22f));
            }

            float sinceAppear = t - (total - MoonAppears);
            bool moonVisible = (flying || arrived) && sinceAppear > 0f;
            _moon.gameObject.SetActive(moonVisible);
            if (!moonVisible) return;

            Vector3 far = OnScreen(7.5f, 12f, PlanetDepth);
            Vector3 near = OnScreen(6.3f, 2.6f, PlanetDepth);
            float approach = Smooth(sinceAppear / (MoonAppears - DescentStarts));
            float descent = Smooth((t - (total - DescentStarts)) / (DescentStarts - Touchdown));
            Vector3 pos = Vector3.Lerp(far, near, approach);
            float scale = Mathf.Lerp(0.12f, 0.24f, approach);
            _moon.localPosition = Vector3.Lerp(pos, _parked, descent);
            _moon.localScale = Vector3.one * WorldRadius * Mathf.Lerp(scale, 1f, descent);
        }

        void UpdateBoosters(FlowState state, bool boosting)
        {
            float flicker = 0.9f + 0.2f * Mathf.PerlinNoise(Time.time * 18f, 0.3f);
            bool lit = _thrust > 0.02f;
            int lamps = 0;
            if (_flow.Score != null && (state == FlowState.Playing || state == FlowState.Paused))
            {
                lamps = boosting
                    ? (Mathf.Repeat(Time.time * 5f, 1f) < 0.6f ? 5 : 0)
                    : Mathf.CeilToInt(5f * _flow.Score.Energy / Mathf.Max(1, _flow.Score.EnergyMax));
            }

            foreach (Booster b in _boosters)
            {
                b.Flame.gameObject.SetActive(lit);
                b.Halo.gameObject.SetActive(lit);
                if (lit)
                {
                    float length = (0.25f + 1.5f * _thrust) * flicker;
                    float width = 0.85f + 0.28f * _thrust;
                    b.Flame.localScale = new Vector3(width, length, width);
                    b.Halo.localScale = new Vector3(width * 1.45f, length * 1.3f, width * 1.45f);
                }
                ParticleSystem.EmissionModule emission = b.Exhaust.emission;
                emission.rateOverTime = lit ? 45f * _thrust : 0f;
                for (int i = 0; i < b.Lights.Length; i++)
                    b.Lights[i].sharedMaterial = Mats.Get(i < lamps ? "Glow" : "StoneDark");
            }
        }
    }
}
