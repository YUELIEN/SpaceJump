using System.Collections.Generic;
using SpaceJump.Game;
using Unity.Cinemachine;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The journey: the rocket mecha stands on the Earth, lifts off when the level starts, flies
    /// up past pencilled stars and passing planets, and sets down on the Moon at the end.
    /// Jumping is what drives it: every jump kicks the engines, and a full energy bar doubles
    /// the speed.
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

        /// <summary>A point beside the mecha: so far across the screen from it (right is positive), at a height in the world.</summary>
        public static Vector3 Beside(float across, float height)
        {
            return ScreenRight * across + Vector3.up * height;
        }

        /// <summary>The way across the screen, flat in the world: what a thing flying past the mecha moves along.</summary>
        public static Vector3 Across => ScreenRight;

        /// <summary>Straight at the camera: what a flat sign has to face to be seen square on.</summary>
        public static Vector3 TowardCamera => -Away;

        const float WorldRadius = 10f;      // Earth and Moon, when the mecha stands on them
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
            public Renderer Sketch;
            public bool Twinkles;
        }

        GameFlow _flow;
        Transform _paper;
        Vector3 _paperBase;
        Transform _earth, _moon;
        Vector3 _parked;
        readonly List<Drifter> _drifters = new List<Drifter>();
        MechaView _mecha;
        CinemachineImpulseSource _shake;
        MaterialPropertyBlock _block;
        Scenery _scenery;
        int _jumps;

        float _thrust, _kick, _travel;
        bool _launched, _landed;

        public static SpaceView Create(Transform stage, GameFlow flow, MechaView mecha)
        {
            var go = new GameObject("Space");
            go.transform.SetParent(stage, false);
            var view = go.AddComponent<SpaceView>();
            view._flow = flow;
            view._mecha = mecha;
            view._block = new MaterialPropertyBlock();
            view._paper = stage.Find("Paper");
            view._paperBase = view._paper.localPosition;
            view._parked = new Vector3(0f, MechaView.FeetY - WorldRadius, 0f);
            view._scenery = Scenery.Create(go.transform, view._paper.GetComponent<Renderer>());
            view.BuildSketches();
            view.BuildPlanets();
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
            // And a puff of colour under the feet, a different one each time.
            Color[] pops = { Palette.StarGold, Palette.Mint, Palette.StarPink, Palette.StarBlue };
            Build.Burst(_mecha.Feet, pops[_jumps++ % pops.Length], 12, 3.4f, 0.17f);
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
                        Sketch = r, Twinkles = size < 1.6f,
                    });
                }
            }
        }

        void BuildPlanets()
        {
            // Planets the mecha passes on the way. They start where the home screen can see them.
            AddPlanet("PlanetSaturn", 1.2f, new Vector3(24f, 0f, -14f), -9.4f, 4.7f, 5f);
            AddPlanet("PlanetSmall", 0.95f, new Vector3(-20f, 40f, 10f), 8.3f, 2.2f, 7f);
            AddPlanet("PlanetSmall", 0.5f, new Vector3(30f, 200f, -25f), -3.2f, 24f, -9f);

            // And more, in brighter colours, spaced out so that one is always going by.
            Scenery.Recolour(AddPlanet("PlanetSaturn", 0.8f, new Vector3(-18f, 30f, 20f), 8.6f, 15f, 6f),
                ("Suit", Palette.Lilac), ("Stone", Palette.LilacDark), ("MoonDark", Palette.LilacDark), ("Copper", Palette.StarGold), ("CopperDark", Palette.LemonDark));
            Scenery.Recolour(AddPlanet("PlanetSmall", 1.35f, new Vector3(12f, 80f, -8f), -8.4f, -12f, -5f),
                ("MeteorRock", Palette.Mint), ("CopperDark", Palette.MintDark));
            Scenery.Recolour(AddPlanet("PlanetSmall", 0.8f, new Vector3(-22f, 10f, 14f), 9.3f, -23f, 8f),
                ("MeteorRock", Palette.Rose), ("CopperDark", Palette.RoseDark));
            Scenery.Recolour(AddPlanet("PlanetSaturn", 0.62f, new Vector3(20f, 120f, 26f), -9.8f, -30f, -7f),
                ("Suit", Palette.Lemon), ("Stone", Palette.LemonDark), ("MoonDark", Palette.LemonDark), ("Copper", Palette.Rose), ("CopperDark", Palette.RoseDark));

            _earth = Build.Model("PlanetEarth", transform, _parked, WorldRadius, new Vector3(-28f, 140f, 12f));
            _moon = Build.Model("PlanetMoon", transform, _parked, WorldRadius, new Vector3(15f, 60f, -20f));
            foreach (Transform world in new[] { _earth, _moon })
                foreach (Renderer r in world.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _moon.gameObject.SetActive(false);
        }

        Transform AddPlanet(string model, float scale, Vector3 euler, float x, float y, float spin)
        {
            Transform t = Build.Model(model, transform, OnScreen(x, y, PlanetDepth), scale, euler);
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _drifters.Add(new Drifter { T = t, X = x, Y = y, Depth = PlanetDepth, Span = 64f, Factor = 1.35f, Spin = spin });
            return t;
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
                Build.Burst(_mecha.Feet, Palette.Glow, 70, 6f, 0.26f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.22f);
            }
            if (flying && !_landed && t > total - Touchdown)
            {
                _landed = true;
                Build.Burst(_mecha.Feet, Palette.MoonRock, 60, 4f, 0.26f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.16f);
            }

            _scenery.Tick(dt, CruiseSpeed * _thrust * dt, _thrust, flying || arrived, flying, boosting, t, total);
            UpdateSky(dt);
            UpdateWorlds(state, flying, arrived, t, total);
            UpdateEngines(state, flying, boosting);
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
                if (d.Sketch != null)
                {
                    // Pencil does not show on a dark sky: the sketches give way to the bright stars.
                    float a = (d.Twinkles ? 0.62f + 0.3f * Mathf.Sin(Time.time * 1.7f + d.Phase) : 1f) * (1f - _scenery.Darkness);
                    _block.SetColor("_BaseColor", new Color(1f, 1f, 1f, a));
                    d.Sketch.SetPropertyBlock(_block);
                }
            }

            // The paper's grid slides down the screen with the sketches drawn on it.
            float along = Mathf.Repeat(_travel / 0.57735f * 0.70711f, GridSize);
            _paper.localPosition = _paperBase - new Vector3(along, 0f, along);
        }

        // The Earth falls away at the start; the Moon grows from a dot and comes up under the mecha at the end.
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

        // The engines burn with the thrust, and the lamps on the cockpit sill show the stored energy.
        void UpdateEngines(FlowState state, bool flying, bool boosting)
        {
            int lamps = 0;
            if (_flow.Score != null && flying)
            {
                lamps = boosting
                    ? (Mathf.Repeat(Time.time * 5f, 1f) < 0.6f ? 5 : 0)
                    : Mathf.CeilToInt(5f * _flow.Score.Energy / Mathf.Max(1, _flow.Score.EnergyMax));
            }
            // It only floats once it has left the ground, and stands again when it is down.
            float t = (float)_flow.LevelTime;
            bool floating = flying && t > 1f && t < _flow.Level.duration - Touchdown;
            _mecha.SetEngines(_thrust, lamps, floating);
        }
    }
}
