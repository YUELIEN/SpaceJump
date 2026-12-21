using SpaceJump.Game;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// Mars: a dust storm blows across the mecha. Stand still until it has passed: a jump or a
    /// squat starts the wait again. The guard ring round the mecha fills as the stillness is kept.
    /// </summary>
    public sealed class SandstormActor : EventActor
    {
        const int Pebbles = 9;
        const float Start = -15f;      // off the left of the screen
        const float Span = 30f;        // and gone off the right
        const float Wind = 17f;        // how fast the storm crosses, in units a second

        ParticleSystem _dust;
        LineRenderer _guard;
        readonly Transform[] _pebbles = new Transform[Pebbles];
        readonly float[] _heights = new float[Pebbles];
        float _flash;

        public static SandstormActor Create(Transform stage, ActiveEvent e)
        {
            SandstormActor a = Make<SandstormActor>(stage, "Sandstorm", e);

            // Rust-coloured strokes of wind, drawn out along the way they blow.
            var go = new GameObject("Dust");
            go.transform.SetParent(a.transform, false);
            go.transform.position = SpaceView.Beside(Start, 1.4f);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.right, SpaceView.Across);
            a._dust = go.AddComponent<ParticleSystem>();
            a._dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = a._dust.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = Span / Wind;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(Palette.WithAlpha(Palette.Rust, 0.75f), Palette.WithAlpha(Palette.Copper, 0.5f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            ParticleSystem.EmissionModule emission = a._dust.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = a._dust.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1f, 9f, 5f);
            Vector3 wind = SpaceView.Across * Wind;
            ParticleSystem.VelocityOverLifetimeModule velocity = a._dust.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(wind.x * 0.8f, wind.x * 1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            velocity.z = new ParticleSystem.MinMaxCurve(wind.z * 0.8f, wind.z * 1.2f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.09f;
            renderer.lengthScale = 1f;
            renderer.sharedMaterial = Mats.Get("ParticleFx");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            a._dust.Play();

            // Pebbles the wind carries along with it.
            string[] shapes = { "MeteorA", "MeteorB", "MeteorC" };
            for (int i = 0; i < Pebbles; i++)
            {
                a._heights[i] = Mathf.Lerp(-2.2f, 5.2f, (i * 5 % Pebbles) / (float)(Pebbles - 1));
                a._pebbles[i] = Build.Model(shapes[i % shapes.Length], a.transform, Vector3.zero, Random.Range(0.3f, 0.55f),
                    new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f));
                a._pebbles[i].gameObject.SetActive(false);
            }

            // The guard: a ring standing round the mecha, faint at first, solid when the wait is done.
            a._guard = Build.Ring("Guard", a.transform, "GlowFx", 3.6f, 0.12f);
            a._guard.transform.position = SpaceView.Beside(0f, 0.9f);
            a._guard.transform.rotation = Quaternion.FromToRotation(Vector3.up, SpaceView.TowardCamera);
            return a;
        }

        /// <summary>The player moved: the guard drops and has to build again.</summary>
        public void Broken()
        {
            _flash = 1f;
            Build.Burst(SpaceView.Beside(0f, MechaView.FeetY + 0.4f), Palette.Rust, 14, 3f, 0.16f);
        }

        public override bool IsGone(double now) { return Resolved && now - ResolvedAt > 2.2; }

        public override void Tick(double now)
        {
            // Building through the warning, full while it has to be stood through, thinning after.
            float lead = Mathf.Clamp01((float)((now - Event.StartTime) / (Event.WindowStart - Event.StartTime)));
            float strength = Resolved ? Mathf.Clamp01(1f - (float)(now - ResolvedAt) / 0.8f) : Mathf.Lerp(0.25f, 1f, lead);
            ParticleSystem.EmissionModule emission = _dust.emission;
            emission.rateOverTime = 130f * strength;

            float along = Wind * 0.55f * (float)(now - Event.StartTime);
            for (int i = 0; i < Pebbles; i++)
            {
                float phase = along - i * (Span / Pebbles);
                bool show = phase > 0f && (!Resolved || Mathf.Repeat(phase, Span) > Wind * 0.55f * (float)(now - ResolvedAt));
                _pebbles[i].gameObject.SetActive(show);
                if (!show) continue;
                float across = Start + Mathf.Repeat(phase, Span);
                _pebbles[i].position = SpaceView.Beside(across, _heights[i] + Mathf.Sin(across * 0.9f + i) * 0.35f);
                _pebbles[i].Rotate(Vector3.Cross(SpaceView.Across, Vector3.up), -420f * Time.deltaTime, Space.World);
            }

            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 3f);
            float held = Event.HoldNeeded > 0 ? Mathf.Clamp01((float)(Event.Held / Event.HoldNeeded)) : 0f;
            bool open = !Resolved && now >= Event.WindowStart;
            _guard.gameObject.SetActive(open || (Resolved && Success && now - ResolvedAt < 0.6));
            float pulse = 1f + 0.03f * Mathf.Sin(Time.time * 9f);
            _guard.transform.localScale = Vector3.one * 3.6f * (Resolved ? 1f + (float)(now - ResolvedAt) * 1.2f : pulse);
            _guard.widthMultiplier = Mathf.Lerp(0.06f, 0.2f, held);
            Color c = Color.Lerp(Palette.Copper, Palette.CopperDark, _flash);
            c.a = Resolved ? Mathf.Clamp01(1f - (float)(now - ResolvedAt) / 0.6f) : Mathf.Lerp(0.25f, 1f, held) * (1f - 0.7f * _flash);
            _guard.startColor = c;
            _guard.endColor = c;
        }

        protected override void OnResolved()
        {
            if (Success) Build.Burst(SpaceView.Beside(0f, 1.2f), Palette.Glow, 50, 6f, 0.2f);
        }
    }

    /// <summary>
    /// Saturn: a stretch of the ring rolls by under the mecha's feet, rock after rock between
    /// two lines of ice. A run of jumps skips over it; a break in the run and the rocks knock
    /// on the feet.
    /// </summary>
    public sealed class RingDiveActor : EventActor
    {
        const int Rocks = 16;
        const float Start = -13.5f;
        const float Edge = 2.4f;        // the front reaches here, the side of the feet, as the window opens
        const float Spacing = 1.7f;
        const float Half = 0.5f;        // half the band's height
        const float Height = MechaView.FeetY - 0.15f;   // just under the soles: a hop clears it
        // In front of the legs, so the rocks are seen rolling past them and not through them.
        static Vector3 Near => SpaceView.TowardCamera * 1.6f;

        readonly Transform[] _rocks = new Transform[Rocks];
        readonly float[] _lift = new float[Rocks];
        readonly float[] _at = new float[Rocks];
        readonly bool[] _entered = new bool[Rocks];
        const float Loop = Rocks * Spacing;   // 27.2: just over the width of the screen
        readonly LineRenderer[] _edges = new LineRenderer[2];

        public static RingDiveActor Create(Transform stage, ActiveEvent e)
        {
            RingDiveActor a = Make<RingDiveActor>(stage, "RingDive", e);
            string[] shapes = { "MeteorA", "MeteorB", "MeteorC" };
            Color ice = Color.Lerp(Palette.MoonRock, Palette.Lemon, 0.5f);
            for (int i = 0; i < Rocks; i++)
            {
                a._lift[i] = Random.Range(-0.32f, 0.32f);
                a._rocks[i] = Build.Model(shapes[i % shapes.Length], a.transform, Vector3.zero, Random.Range(0.45f, 0.8f),
                    new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f));
                Scenery.Recolour(a._rocks[i], ("MeteorRock", i % 3 == 0 ? Palette.Mint : ice), ("CopperDark", Palette.LemonDark));
                a._rocks[i].gameObject.SetActive(false);
            }
            for (int k = 0; k < 2; k++)
            {
                var go = new GameObject("RingEdge");
                go.transform.SetParent(a.transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.widthMultiplier = 0.07f;
                lr.sharedMaterial = Mats.Get("GlowFx");
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.startColor = lr.endColor = Palette.WithAlpha(Palette.LemonDark, 0.85f);
                a._edges[k] = lr;
            }
            return a;
        }

        public override bool IsGone(double now) { return Resolved && now - ResolvedAt > 2.4; }

        public override void Tick(double now)
        {
            // The front of the band is at the side of the head as the window opens.
            float speed = (-Edge - Start) / (float)(Event.WindowStart - Event.StartTime);
            float front = Start + speed * (float)(now - Event.StartTime);
            // Once it is over, what is left of the band runs off quickly.
            float after = Resolved ? speed * 3f * (float)(now - ResolvedAt) : 0f;
            for (int i = 0; i < Rocks; i++)
            {
                if (!Resolved)
                {
                    float along = front - i * Spacing - Start;
                    _entered[i] = along > 0f;
                    // The band is longer than the screen is wide: a rock gone off the right comes round again.
                    _at[i] = Start + Mathf.Repeat(along, Loop);
                }
                float across = _at[i] + after;
                bool show = _entered[i] && across < 13.5f;
                _rocks[i].gameObject.SetActive(show);
                if (!show) continue;
                _rocks[i].position = SpaceView.Beside(across, Height + _lift[i]) + Near;
                _rocks[i].Rotate(Vector3.Cross(SpaceView.Across, Vector3.up), -200f * Time.deltaTime, Space.World);
            }

            float left = Start - 1f + after;
            float right = Mathf.Min(front + 0.8f, 14f);
            for (int k = 0; k < 2; k++)
            {
                bool show = left < right;
                _edges[k].gameObject.SetActive(show);
                if (!show) continue;
                float y = Height + (k == 0 ? Half : -Half);
                _edges[k].SetPosition(0, SpaceView.Beside(left, y) + Near);
                _edges[k].SetPosition(1, SpaceView.Beside(right, y) + Near);
            }
        }

        /// <summary>The run was broken: the rocks knock on the feet.</summary>
        public void Broken(Vector3 feet)
        {
            Build.Burst(feet, Palette.LemonDark, 16, 3.2f, 0.14f);
        }

        protected override void OnResolved()
        {
            if (Success) Build.Burst(SpaceView.Beside(0f, Height + 1f), Palette.Glow, 40, 6f, 0.18f);
        }
    }

    /// <summary>
    /// The black hole: a lock of gravity with a code of numbers, shown as groups of lamps over
    /// it (two, one, three). Every jump lights a lamp of the group being jumped; standing still
    /// after exactly that many sets the group in copper. With every group set the lock flies
    /// apart into stars.
    /// </summary>
    public sealed class ComboActor : EventActor
    {
        const float Size = 1.9f;
        const float LampSize = 0.26f;
        const float LampStep = 0.31f;    // from lamp to lamp in a group
        const float GroupGap = 0.3f;     // more, from group to group
        BlackHole _hole;
        Transform[] _lamps;
        Renderer[] _lampRenderers;
        int[] _group;      // which number of the code each lamp belongs to
        int[] _place;      // and which jump of that number it is
        float[] _pop;
        float _shake;

        public static ComboActor Create(Transform stage, ActiveEvent e)
        {
            ComboActor a = Make<ComboActor>(stage, "GravityLock", e);
            a.transform.localPosition = StageView.MonsterSpot + Vector3.up * 0.1f;
            a.transform.localEulerAngles = new Vector3(0f, 225f, 0f);
            a._hole = BlackHole.Create(a.transform, "Hole", 2.5f);
            a._hole.transform.localScale = Vector3.one * 0.6f;

            int n = 0;
            foreach (int count in e.Code) n += count;
            float width = (n - 1) * LampStep + (e.Code.Length - 1) * GroupGap;
            a._lamps = new Transform[n];
            a._lampRenderers = new Renderer[n];
            a._group = new int[n];
            a._place = new int[n];
            a._pop = new float[n];
            int at = 0;
            float x = width * 0.5f;   // in the order to jump them: left to right on the screen
            for (int g = 0; g < e.Code.Length; g++)
            {
                for (int k = 0; k < e.Code[g]; k++, at++)
                {
                    a._lamps[at] = Build.Part(PrimitiveType.Sphere, "Lamp" + at, a.transform, "StoneDark", new Vector3(x, 1.65f, 0f), Vector3.one * LampSize);
                    a._lampRenderers[at] = a._lamps[at].GetComponent<Renderer>();
                    a._lampRenderers[at].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    a._group[at] = g;
                    a._place[at] = k;
                    x -= LampStep;
                }
                x -= GroupGap;
            }
            return a;
        }

        /// <summary>A number was jumped and stood on: its lamps set.</summary>
        public void Step()
        {
            int done = Event.CodeDone - 1;
            for (int i = 0; i < _lamps.Length; i++)
            {
                if (_group[i] != done) continue;
                _pop[i] = 1f;
                Build.Burst(_lamps[i].position, Palette.Copper, 8, 3f, 0.14f);
            }
        }

        /// <summary>A number was jumped wrong: its lamps go out, to be jumped again.</summary>
        public void Broken()
        {
            _shake = 0.4f;
        }

        public override bool IsGone(double now) { return Resolved && now - ResolvedAt > 1.8; }

        public override void Tick(double now)
        {
            float appear = Mathf.Clamp01((float)(now - Event.StartTime) / 0.5f);
            // The lock turns faster with every number set.
            _hole.Spin = 1f + Event.CodeDone;
            _shake = Mathf.MoveTowards(_shake, 0f, Time.deltaTime);
            bool tooMany = !Resolved && Event.Progress > Event.Target;
            for (int i = 0; i < _lamps.Length; i++)
            {
                _pop[i] = Mathf.MoveTowards(_pop[i], 0f, Time.deltaTime * 4f);
                bool set = _group[i] < Event.CodeDone;
                bool current = !Resolved && _group[i] == Event.CodeDone;
                // Of the number being jumped: lit as far as it has been jumped, and all of them
                // blinking when it was one too many.
                bool lit = current && (tooMany ? Mathf.Repeat(Time.time * 8f, 1f) < 0.5f : _place[i] < Event.Progress);
                _lampRenderers[i].sharedMaterial = Mats.Get(set ? "Copper" : lit ? "Chrome" : "StoneDark");
                float beat = current && !lit ? 1f + 0.18f * Mathf.Abs(Mathf.Sin(Time.time * 6f)) : 1f;
                float wobble = current ? Mathf.Sin(Time.time * 60f) * 0.05f * (_shake / 0.4f) : 0f;
                _lamps[i].localScale = Vector3.one * LampSize * (beat + 0.6f * _pop[i]) + Vector3.up * wobble;
            }

            float bob = Mathf.Sin((float)now * 2.4f) * 0.1f;
            if (!Resolved)
            {
                transform.localPosition = StageView.MonsterSpot + Vector3.up * (0.1f + bob);
                transform.localScale = Vector3.one * Size * appear;
                return;
            }
            float t = (float)(now - ResolvedAt);
            if (Success)
            {
                transform.localScale = Vector3.one * Mathf.Max(0f, Size * (1f - t * 2.6f));
            }
            else
            {
                // Still locked: it sinks back into the dark.
                transform.localScale = Vector3.one * Size * Mathf.Clamp01(1f - t * 0.8f);
                transform.localPosition = ResolvedPos + (SpaceView.Across * 2f + Vector3.up * 1.2f) * t;
            }
        }

        protected override void OnResolved()
        {
            if (!Success) return;
            Build.Burst(transform.position, Palette.Glow, 60, 6f, 0.2f);
            Build.Burst(transform.position, Palette.LilacDark, 30, 4f, 0.16f);
        }
    }

    /// <summary>A coloured streak across the sky behind the mecha: something to watch in the breather.</summary>
    public sealed class ShootingStar : MonoBehaviour
    {
        Vector3 _velocity;
        float _life;

        public static void Launch(Transform parent, Color colour)
        {
            Transform head = Build.Part(PrimitiveType.Sphere, "ShootingStar", parent, "GlowFx", Vector3.zero, Vector3.one * 0.22f);
            head.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Build.SetColor(head.GetComponent<Renderer>(), colour);
            // From the top right down to the left, well behind the mecha.
            float x = Random.Range(-2f, 17f);
            head.position = SpaceView.OnScreen(x, 11f, 14f);
            var star = head.gameObject.AddComponent<ShootingStar>();
            star._velocity = SpaceView.OnScreen(-0.62f, -0.78f, 0f) * Random.Range(15f, 22f);
            star._life = 1.5f;
            var trail = head.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mats.Get("GlowFx");
            trail.time = 0.4f;
            trail.minVertexDistance = 0.08f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(1f, 0f));
            trail.startColor = Palette.WithAlpha(colour, 0.95f);
            trail.endColor = Palette.WithAlpha(colour, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }

        void Update()
        {
            transform.position += _velocity * Time.deltaTime;
            _life -= Time.deltaTime;
            if (_life <= 0f) Destroy(gameObject);
        }
    }
}
