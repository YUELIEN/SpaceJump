using System.Collections.Generic;
using SpaceJump.Game;
using Unity.Cinemachine;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The journey: the rocket mecha stands on the Earth, lifts off when the level starts, flies
    /// up past pencilled stars and passing planets, and when the last event is over flies on
    /// to the Moon and sets down on it (the landing: a film, with nothing to do but watch).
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

        public const float WorldRadius = 10f;   // Earth and Moon, when the mecha stands on them
        const float CruiseSpeed = 1.3f;     // screen units per second at normal thrust
        const float SketchDepth = 50f;
        const float PlanetDepth = 30f;
        const float GridSize = 3f;          // one square of the paper's grid
        const float MoonAppears = 55f;      // seconds before the end of the level's clock
        const float MoonApproach = 30f;     // and this long coming closer
        const float BackdropSize = 0.15f;   // of the world's radius: a planet left hanging in the sky

        sealed class Drifter
        {
            public Transform T;
            public float X, Y, Depth, Span, Factor, Spin, Phase;
            public Renderer Twinkle;
        }

        GameFlow _flow;
        Transform _paper;
        Vector3 _paperBase;
        Transform _earth, _moon;
        Vector3 _parked;
        readonly List<Drifter> _drifters = new List<Drifter>();
        MechaView _mecha;
        AstronautView _astronaut;
        CinemachineImpulseSource _shake;
        MaterialPropertyBlock _block;
        Scenery _scenery;
        int _jumps;

        float _thrust, _kick, _travel;
        bool _launched, _departed, _landed, _cheered;
        Color _dust;            // what the landing kicks up
        Transform _backdrop;    // a planet that stays in the sky over the landing (Saturn); usually none
        BlackHole _hole;        // on the last trip: the way home is through it
        bool _through, _out;
        Transform _ink;         // the wash under the ship: it goes into the hole with it
        Vector3 _inkSize;

        /// <summary>How far the ship is into the black hole: 0 not at all, 1 gone.</summary>
        public static float Swallowed { get; private set; }
        static Vector3 _swallowPoint;   // where it goes in, or comes out
        static float _swallowTurn;      // degrees it has been turned round that point

        /// <summary>
        /// For the ship and whatever flies with it, once each has been put in its place for the
        /// frame, size included: draws it round and down into the hole, or back out of it.
        /// </summary>
        public static void Warp(Transform t)
        {
            if (Swallowed <= 0f) return;
            Quaternion turn = Quaternion.AngleAxis(_swallowTurn, TowardCamera);
            float left = Mathf.Max(0.0001f, 1f - Swallowed);
            t.position = _swallowPoint + turn * (t.position - _swallowPoint) * left;
            t.rotation = turn * t.rotation;
            t.localScale *= left;
        }

        public static SpaceView Create(Transform stage, GameFlow flow, MechaView mecha, AstronautView astronaut)
        {
            Swallowed = 0f;
            var go = new GameObject("Space");
            go.transform.SetParent(stage, false);
            var view = go.AddComponent<SpaceView>();
            view._flow = flow;
            view._mecha = mecha;
            view._ink = stage.Find("InkShadow");
            if (view._ink != null) view._inkSize = view._ink.localScale;
            view._astronaut = astronaut;
            view._block = new MaterialPropertyBlock();
            view._paper = stage.Find("Paper");
            view._paperBase = view._paper.localPosition;
            view._parked = new Vector3(0f, MechaView.FeetY - WorldRadius, 0f);
            view._scenery = Scenery.Create(go.transform);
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
            Color[] pops = { Palette.LemonDark, Palette.MintDark, Palette.RoseDark, Palette.LilacDark };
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
                        Twinkle = size < 1.6f ? r : null,
                    });
                }
            }
        }

        void BuildPlanets()
        {
            // Planets the mecha passes on the way. They start where the home screen can see them.
            Transform ringed = AddPlanet("PlanetSaturn", 1.2f, new Vector3(24f, 0f, -14f), -9.4f, 4.7f, 5f);
            Transform rock = AddPlanet("PlanetSmall", 0.95f, new Vector3(-20f, 40f, 10f), 8.3f, 2.2f, 7f);
            Transform pebble = AddPlanet("PlanetSmall", 0.5f, new Vector3(30f, 200f, -25f), -3.2f, 24f, -9f);
            // The planet this level flies to is not also one of those passed on the way.
            switch (_flow.Level.levelId)
            {
                case "mars":
                    Scenery.Recolour(rock, ("MeteorRock", Palette.Lilac), ("CopperDark", Palette.LilacDark));
                    Scenery.Recolour(pebble, ("MeteorRock", Palette.Lemon), ("CopperDark", Palette.LemonDark));
                    break;
                case "saturn":
                    Scenery.Recolour(ringed, ("Suit", Palette.Mint), ("Stone", Palette.MintDark), ("MoonDark", Palette.MintDark),
                        ("Copper", Palette.Rose), ("CopperDark", Palette.RoseDark));
                    break;
            }

            // And more, in brighter colours, spaced out so that one is always going by.
            Scenery.Recolour(AddPlanet("PlanetSaturn", 0.8f, new Vector3(-18f, 30f, 20f), 8.6f, 15f, 6f),
                ("Suit", Palette.Lilac), ("Stone", Palette.LilacDark), ("MoonDark", Palette.LilacDark), ("Copper", Palette.Lemon), ("CopperDark", Palette.LemonDark));
            Scenery.Recolour(AddPlanet("PlanetSmall", 1.35f, new Vector3(12f, 80f, -8f), -8.4f, -12f, -5f),
                ("MeteorRock", Palette.Mint), ("CopperDark", Palette.MintDark));
            Scenery.Recolour(AddPlanet("PlanetSmall", 0.8f, new Vector3(-22f, 10f, 14f), 9.3f, -23f, 8f),
                ("MeteorRock", Palette.Rose), ("CopperDark", Palette.RoseDark));
            Scenery.Recolour(AddPlanet("PlanetSaturn", 0.62f, new Vector3(20f, 120f, 26f), -9.8f, -30f, -7f),
                ("Suit", Palette.Lemon), ("Stone", Palette.LemonDark), ("MoonDark", Palette.LemonDark), ("Copper", Palette.Rose), ("CopperDark", Palette.RoseDark));

            _earth = Build.Model("PlanetEarth", transform, _parked, WorldRadius, new Vector3(-28f, 140f, 12f));
            _moon = BuildDestination();
            foreach (Transform world in new[] { _earth, _moon })
                foreach (Renderer r in world.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _moon.gameObject.SetActive(false);
        }

        // The world this level lands on (the field keeps the name of the first of them, the Moon).
        // Each is turned so that the ground under the mecha's feet is level and whole.
        Transform BuildDestination()
        {
            switch (_flow.Level.levelId)
            {
                case "mars":
                    _dust = Palette.Rust;
                    return Build.Model("PlanetSmall", transform, _parked, WorldRadius, MarsTurn);
                case "saturn":
                {
                    // Nobody can stand on Saturn. It is the planet that grows ahead; the landing is
                    // on a moon beside it, and the planet with its rings stays in the sky.
                    Color sand = Color.Lerp(Palette.MoonRock, Palette.Lemon, 0.5f);
                    _dust = sand;
                    _backdrop = Build.Model("PlanetSaturn", transform, _parked, WorldRadius, new Vector3(24f, 0f, -14f));
                    foreach (Renderer r in _backdrop.GetComponentsInChildren<Renderer>())
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _backdrop.gameObject.SetActive(false);
                    Transform moon = Build.Model("PlanetMoon", transform, _parked, WorldRadius, new Vector3(15f, 60f, -20f));
                    Scenery.Recolour(moon, ("MoonRock", sand), ("MoonDark", Color.Lerp(Palette.MoonDark, Palette.LemonDark, 0.5f)));
                    return moon;
                }
                case LevelDefinition.EndlessId:
                    // The endless trip ends where it began, when the battery is flat.
                    _dust = Palette.EarthLand;
                    return Build.Model("PlanetEarth", transform, _parked, WorldRadius, new Vector3(-28f, 140f, 12f));
                case "blackhole":
                    // Out of the far side of the black hole, and home: the same ground it left from.
                    _dust = Palette.EarthLand;
                    _hole = BlackHole.Create(transform);
                    _hole.gameObject.SetActive(false);
                    return Build.Model("PlanetEarth", transform, _parked, WorldRadius, new Vector3(-28f, 140f, 12f));
                default:
                    _dust = Palette.MoonRock;
                    return Build.Model("PlanetMoon", transform, _parked, WorldRadius, new Vector3(15f, 60f, -20f));
            }
        }

        // Mars is turned so that its ice cap sits on the horizon and the ground underfoot is red.
        static readonly Vector3 MarsTurn = new Vector3(0f, 24f, -50f);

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
            bool landing = state == FlowState.Landing;
            bool arrived = state == FlowState.Result;
            bool away = flying || landing || arrived;
            float t = away ? (float)_flow.LevelTime : 0f;
            float total = _flow.Level.duration;
            float film = landing ? _flow.LandingTime : arrived ? GameFlow.LandingSeconds : 0f;
            bool down = arrived || (landing && film >= GameFlow.LandingTouchdown);
            bool boosting = state == FlowState.Playing && _flow.Score != null && _flow.Score.IsBoosting;

            // Thrust: nothing on the ground, a pilot flame in the countdown, full once away, a
            // last hard burn toward the Moon in the landing, easing off to set down.
            float target = 0f;
            if (state == FlowState.Countdown) target = 0.2f;
            else if (flying) target = Smooth(t / 3f) * (boosting ? 1.9f : 1f) + _kick * Mathf.Clamp01(t);
            else if (landing && !down) target = Mathf.Lerp(1.9f, 0.3f, Smooth((film - 2.5f) / (GameFlow.LandingTouchdown - 2.5f)));
            _thrust = Mathf.MoveTowards(_thrust, target, dt * 2.5f);
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 1.4f);
            _travel += CruiseSpeed * _thrust * dt;

            if (flying && !_launched && t < 1f)
            {
                _launched = true;
                Build.Burst(_mecha.Feet, Palette.Glow, 70, 6f, 0.26f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.22f);
            }
            if (landing && !_departed)
            {
                // The machine takes over: the engines kick and it is away to the Moon.
                _departed = true;
                _mecha.Autopilot = true;
                Build.Burst(_mecha.Feet, Palette.Glow, 80, 7f, 0.28f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.3f);
            }
            if (landing && down && !_landed)
            {
                _landed = true;
                _mecha.Land();
                Build.Burst(_mecha.Feet, _dust, 90, 5f, 0.3f);
                Build.Burst(_mecha.Feet, Palette.Glow, 40, 7f, 0.2f);
                if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.5f);
                _flow.Audio.Play(SpaceJump.Audio.Sfx.Punch, 0.7f);
            }
            if (landing && !_cheered && film >= GameFlow.LandingTouchdown + 0.8f)
            {
                // Standing on new ground: arms up, and colours in the air.
                _cheered = true;
                _mecha.Cheer(3f);
                _astronaut.Cheer();
                _flow.Audio.Play(SpaceJump.Audio.Sfx.Success);
                Color[] confetti = { Palette.Lemon, Palette.Mint, Palette.Rose, Palette.Lilac, Palette.Copper, Palette.Glow };
                for (int i = 0; i < confetti.Length; i++)
                    Build.Burst(Beside(-5f + i * 2f, 4.2f + (i % 2) * 1.2f), confetti[i], 36, 6f, 0.22f);
            }

            _scenery.Tick(_thrust, flying || (landing && !down), boosting || (landing && film < 4.5f));
            UpdateSky(dt);
            UpdateWorlds(away, landing, arrived, t, total, film);
            UpdateEngines(flying, landing && !down, boosting);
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

        // The Earth falls away at the start. The destination (the Moon, on the first trip) grows from
        // a dot as the level goes on, and in the landing comes up under the mecha.
        void UpdateWorlds(bool away, bool landing, bool arrived, float t, float total, float film)
        {
            float fall = 0.5f * 0.3f * t * t;
            bool earthVisible = !away || fall < 45f;
            _earth.gameObject.SetActive(earthVisible);
            if (earthVisible)
            {
                _earth.localPosition = _parked - ScreenUp * fall;
                _earth.localScale = Vector3.one * WorldRadius * Mathf.Lerp(1f, 0.3f, Smooth(t / 22f));
            }

            if (_hole != null)
            {
                UpdateHole(away, landing, arrived, t, total, film);
                return;
            }

            float sinceAppear = t - (total - MoonAppears);
            bool moonVisible = landing || arrived || (away && sinceAppear > 0f);
            _moon.gameObject.SetActive(moonVisible);
            if (!moonVisible)
            {
                if (_backdrop != null) _backdrop.gameObject.SetActive(false);
                return;
            }

            Vector3 far = OnScreen(7.5f, 12f, PlanetDepth);
            Vector3 near = OnScreen(6.3f, 2.6f, PlanetDepth);
            float approach = Smooth(sinceAppear / MoonApproach);
            float descent = arrived ? 1f : landing ? Smooth((film - 0.8f) / (GameFlow.LandingTouchdown - 0.8f)) : 0f;
            Vector3 pos = Vector3.Lerp(far, near, approach);
            float scale = Mathf.Lerp(0.12f, 0.24f, approach);
            if (_backdrop != null)
            {
                // The planet ahead is the backdrop: it draws up into the sky, and the ground to
                // land on comes up from below the screen.
                _backdrop.gameObject.SetActive(true);
                _backdrop.localPosition = Vector3.Lerp(pos, OnScreen(7.4f, 4.4f, PlanetDepth), descent);
                _backdrop.localScale = Vector3.one * (WorldRadius * Mathf.Lerp(scale * 0.5f, BackdropSize, descent));
                _moon.gameObject.SetActive(landing || arrived);
                _moon.localPosition = Vector3.Lerp(_parked - ScreenUp * 26f, _parked, descent);
                _moon.localScale = Vector3.one * WorldRadius;
                return;
            }
            _moon.localPosition = Vector3.Lerp(pos, _parked, descent);
            _moon.localScale = Vector3.one * WorldRadius * Mathf.Lerp(scale, 1f, descent);
        }

        // Seconds into the landing:
        const float HoleArrives = 1.3f;     // the hole is right ahead
        const float HolePulls = 0.8f;       // the ship begins to go
        const float HoleSwallows = 2.4f;    // and is gone into it
        const float HoleShut = 3f;          // the hole has closed on itself
        const float ShipOut = 3.2f;         // the ship comes out of the far side, over the Earth
        const float ShipBack = 4.1f;        // and is itself again

        // The last trip. The black hole is ahead all the way, on the left (the monsters of this
        // place come on the right), and grows as it nears. In the landing it comes round in front
        // and pulls the ship in: the mecha and its escort are drawn round and down into the black,
        // smaller and smaller, and are gone. The hole shuts. Then the ship comes out, in a burst of
        // light, over the Earth, which comes up to meet it.
        void UpdateHole(bool away, bool landing, bool arrived, float t, float total, float film)
        {
            float approach = Smooth((t - 6f) / (total - 16f));
            // Nearer than the planets going by, which pass behind it.
            const float depth = PlanetDepth - 7f;
            Vector3 pos = Vector3.Lerp(OnScreen(-10.4f, 2.2f, depth), OnScreen(-7.5f, 0.9f, depth), approach);
            float size = Mathf.Lerp(0.2f, 0.88f, approach);   // its disc is four of its radii to either side
            bool visible = away && !arrived && t > 6f;
            _hole.Spin = 1f;
            Swallowed = 0f;
            if (landing)
            {
                // Ahead of the ship, a little above it, and big enough to take it.
                pos = Vector3.Lerp(pos, OnScreen(0f, 2.1f, depth), Smooth(film / HoleArrives));
                // It swells as the ship goes down it, then shuts.
                float gulp = Mathf.Sin(Mathf.Clamp01((film - HoleSwallows) / 0.35f) * Mathf.PI) * 0.22f;
                float shut = Smooth((film - HoleSwallows - 0.15f) / (HoleShut - HoleSwallows - 0.15f));
                size = Mathf.Lerp(size, 1.6f, Smooth(film / HoleArrives)) * (1f + gulp) * (1f - shut);
                visible = film < HoleShut;
                _hole.Spin = Mathf.Lerp(1f, 7f, Smooth(film / HoleSwallows));

                if (film < ShipOut)
                {
                    // In: slowly at first, then all at once, turning faster the nearer it is.
                    float into = Mathf.Clamp01((film - HolePulls) / (HoleSwallows - HolePulls));
                    Swallowed = into * into * (3f - 2f * into);
                    _swallowPoint = pos - Away * depth;   // the same place on the screen, where the ship is
                    _swallowTurn = -540f * into * into;
                }
                else
                {
                    // Out: where it was, unwinding.
                    float back = 1f - Mathf.Clamp01((film - ShipOut) / (ShipBack - ShipOut));
                    Swallowed = back * back * (3f - 2f * back);
                    _swallowPoint = Beside(0f, 1.6f);
                    _swallowTurn = 360f * back * back;
                }

                if (!_through && film >= HoleSwallows)
                {
                    _through = true;
                    Build.Burst(_swallowPoint, Palette.EmberHot, 70, 9f, 0.26f);
                    Build.Burst(_swallowPoint, Palette.Ember, 50, 7f, 0.22f);
                    Build.Burst(_swallowPoint, Palette.EmberDeep, 50, 6f, 0.22f);
                    if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.45f);
                    _flow.Audio.Play(SpaceJump.Audio.Sfx.Whoosh);
                }
                if (!_out && film >= ShipOut)
                {
                    _out = true;
                    Vector3 here = Beside(0f, 1.6f);
                    Build.Burst(here, Palette.Glow, 80, 9f, 0.28f);
                    Build.Burst(here, Palette.EmberHot, 50, 7f, 0.22f);
                    if (_shake != null) _shake.GenerateImpulse(Vector3.down * 0.3f);
                    _flow.Audio.Play(SpaceJump.Audio.Sfx.Star);
                }
            }
            _hole.gameObject.SetActive(visible);
            if (visible)
            {
                _hole.transform.localPosition = pos;
                _hole.transform.localScale = Vector3.one * Mathf.Max(0.001f, size);
            }

            if (_ink != null) _ink.localScale = _inkSize * Mathf.Max(0.0001f, 1f - Swallowed);

            // Home: the ground it left from comes up from below once the ship is out.
            float descent = arrived ? 1f : landing ? Smooth((film - ShipOut) / (GameFlow.LandingTouchdown - ShipOut)) : 0f;
            _moon.gameObject.SetActive(arrived || (landing && film > HoleShut));
            _moon.localPosition = Vector3.Lerp(_parked - ScreenUp * 26f, _parked, descent);
            _moon.localScale = Vector3.one * WorldRadius;
        }

        // The engines burn with the thrust, and the lamps on the cockpit sill show the stored energy.
        void UpdateEngines(bool flying, bool descending, bool boosting)
        {
            int lamps = 0;
            if (_flow.Score != null && flying)
            {
                lamps = boosting
                    ? (Mathf.Repeat(Time.time * 5f, 1f) < 0.6f ? 5 : 0)
                    : Mathf.CeilToInt(5f * _flow.Score.Energy / Mathf.Max(1, _flow.Score.EnergyMax));
            }
            else if (descending) lamps = 5;
            // It only floats once it has left the ground, and stands again when it is down.
            bool floating = (flying && _flow.LevelTime > 1.0) || descending;
            _mecha.SetEngines(_thrust, lamps, floating);
        }
    }
}
