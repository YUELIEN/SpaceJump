using System.Collections.Generic;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// What the trip flies through, so that the picture keeps changing: the paper is washed with
    /// the colour of the sky outside (day blue, then deep space in three colours, then the Moon's
    /// silver), clouds rush past on the way up, and out in space there are bright stars in
    /// three layers, coloured washes, shooting stars, and streaks of speed.
    ///
    /// It is told how far the mecha has moved and paints accordingly. It decides nothing.
    /// </summary>
    public sealed class Scenery : MonoBehaviour
    {
        // The colour of the sky by the level clock, in seconds. The last stretch before landing
        // always clears to the Moon's sky.
        static readonly (float at, Color sky)[] Legs =
        {
            (0f, Color.white), (7f, Palette.SkyDay), (22f, Palette.SkyHigh), (44f, Palette.SpaceDeep),
            (112f, Palette.SpaceDeep), (120f, Palette.SpaceViolet), (150f, Palette.SpaceViolet),
            (160f, Palette.SpaceTeal), (198f, Palette.SpaceTeal), (206f, Palette.SpaceDeep),
        };
        const float ClearsBeforeEnd = 20f;
        const float CloudsUntil = 30f;

        static readonly Quaternion Facing = Quaternion.Euler(35.264f, 45f, 0f);
        static readonly Color[] StarColours = { Palette.Glow, Palette.Glow, Palette.StarGold, Palette.StarBlue, Palette.StarPink };
        static readonly Color[] WashColours = { Palette.WashPink, Palette.WashTeal, Palette.WashBlue, Palette.WashGold };

        enum Kind { Star, Wash, Cloud }

        sealed class Piece
        {
            public Transform T;
            public Renderer R;
            public Kind Kind;
            public float X, Y, Depth, Span, Factor, Phase, Alpha;
            public Color Colour;
        }

        readonly List<Piece> _pieces = new List<Piece>();
        Renderer _paper;
        MaterialPropertyBlock _block;
        ParticleSystem _lines;
        Color _sky = Color.white;
        float _nextStreak = 3f;

        /// <summary>How dark the sky is now, 0 on paper and 1 in deep space. Pencil sketches fade out as it rises.</summary>
        public float Darkness { get; private set; }

        public static Scenery Create(Transform parent, Renderer paper)
        {
            var go = new GameObject("Scenery");
            go.transform.SetParent(parent, false);
            var scenery = go.AddComponent<Scenery>();
            scenery._paper = paper;
            scenery._block = new MaterialPropertyBlock();
            scenery.BuildPieces();
            scenery.BuildSpeedLines();
            return scenery;
        }

        // ── Building ─────────────────────────────────────────────────────

        void BuildPieces()
        {
            var rnd = new System.Random(19);
            float Next(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }

            // Coloured washes, far away and slow.
            Material wash = Layer(MakeBlob(), -40);
            for (int i = 0; i < 6; i++)
            {
                float size = Next(12f, 20f);
                Add(Kind.Wash, wash, Next(-12f, 12f), -35f + i * 11.7f + Next(-3f, 3f), 54f, 70f, 0.15f,
                    new Vector2(size, size * Next(0.6f, 0.9f)), WashColours[i % WashColours.Length], Next(0.3f, 0.45f), Next(0f, 360f));
            }

            // Stars in three layers: the near ones are bigger and pass faster.
            Material star = Layer(MakeStar(), -30);
            (int count, float min, float max, float factor, float depth)[] bands =
            {
                (40, 0.2f, 0.36f, 0.3f, 50f), (28, 0.34f, 0.62f, 0.6f, 47f), (12, 0.7f, 1.15f, 1f, 44f),
            };
            foreach ((int count, float min, float max, float factor, float depth) in bands)
            {
                for (int i = 0; i < count; i++)
                {
                    float size = Next(min, max);
                    Add(Kind.Star, star, Next(-17f, 17f), Next(-14f, 14f), depth, 28f, factor,
                        new Vector2(size, size), StarColours[rnd.Next(StarColours.Length)], Next(0.7f, 1f), 0f);
                }
            }

            // Clouds on the way up, close behind the mecha and fast.
            Material cloud = Layer(MakeCloud(), -25);
            for (int i = 0; i < 8; i++)
            {
                float size = Next(5f, 9f);
                Add(Kind.Cloud, cloud, Next(-13f, 13f), -17f + i * 4.25f + Next(-1f, 1f), Next(14f, 20f), 34f, Next(2f, 2.8f),
                    new Vector2(rnd.Next(2) == 0 ? size : -size, size * 0.5f), Palette.Glow, Next(0.85f, 0.95f), 0f);
            }
        }

        static Material Layer(Texture2D texture, int queueOffset)
        {
            var material = new Material(Mats.Get("Sketch"));
            material.SetTexture("_BaseMap", texture);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + queueOffset;
            return material;
        }

        void Add(Kind kind, Material material, float x, float y, float depth, float span, float factor,
            Vector2 size, Color colour, float alpha, float turn)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = kind.ToString();
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(transform, false);
            quad.transform.rotation = Facing * Quaternion.Euler(0f, 0f, turn);
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            _pieces.Add(new Piece
            {
                T = quad.transform, R = r, Kind = kind, X = x, Y = y, Depth = depth, Span = span, Factor = factor,
                Phase = _pieces.Count * 1.7f, Alpha = alpha, Colour = colour,
            });
        }

        // Thin streaks falling past: a few when cruising, a storm of them at full energy.
        void BuildSpeedLines()
        {
            var go = new GameObject("SpeedLines");
            go.transform.SetParent(transform, false);
            go.transform.position = SpaceView.OnScreen(0f, 9f, 12f);
            go.transform.rotation = Facing;
            _lines = go.AddComponent<ParticleSystem>();
            _lines.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = _lines.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.9f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            main.startColor = Palette.WithAlpha(Palette.Glow, 0.32f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;

            ParticleSystem.EmissionModule emission = _lines.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = _lines.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(24f, 0.2f, 8f);

            Vector3 down = -SpaceView.OnScreen(0f, 1f, 0f) * 22f;
            ParticleSystem.VelocityOverLifetimeModule velocity = _lines.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = down.x;
            velocity.y = down.y;
            velocity.z = down.z;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.035f;
            renderer.lengthScale = 1f;
            renderer.sharedMaterial = Mats.Get("ParticleFx");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _lines.Play();
        }

        // ── Textures, painted once ───────────────────────────────────────

        static Texture2D Paint(int width, int height, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / width * 2f - 1f, (y + 0.5f) / height * 2f - 1f)));
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        // A bright point with a soft halo and four fine rays.
        static Texture2D MakeStar()
        {
            return Paint(64, 64, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float core = Mathf.Exp(-r * r * 60f);
                float halo = Mathf.Exp(-r * 5f) * 0.3f;
                float rays = (Mathf.Exp(-Mathf.Abs(u) * 34f) * Mathf.Exp(-Mathf.Abs(v) * 3.6f)
                    + Mathf.Exp(-Mathf.Abs(v) * 34f) * Mathf.Exp(-Mathf.Abs(u) * 3.6f)) * 0.8f;
                return (core + halo + rays) * Mathf.Clamp01((1f - r) * 5f);
            });
        }

        // A watercolour wash: soft, with a ragged edge.
        static Texture2D MakeBlob()
        {
            return Paint(128, 128, (u, v) =>
            {
                float d = Mathf.Sqrt(u * u + v * v)
                    + Mathf.PerlinNoise(u * 2.2f + 5f, v * 2.2f + 9f) * 0.34f + Mathf.PerlinNoise(u * 6f + 3f, v * 6f + 1f) * 0.1f;
                float k = Mathf.InverseLerp(1.05f, 0.3f, d);
                return k * k * (3f - 2f * k);
            });
        }

        // A cloud: a row of soft puffs sitting on a flat bottom.
        static Texture2D MakeCloud()
        {
            (float x, float y, float r)[] puffs =
            {
                (-0.58f, -0.2f, 0.34f), (-0.24f, 0.08f, 0.5f), (0.16f, 0.2f, 0.56f), (0.52f, -0.06f, 0.42f), (0f, -0.3f, 0.5f),
            };
            return Paint(256, 128, (u, v) =>
            {
                float best = 0f;
                foreach ((float x, float y, float r) in puffs)
                {
                    float dx = u - x, dy = (v - y) * 1.7f;
                    best = Mathf.Max(best, 1f - Mathf.Sqrt(dx * dx + dy * dy) / r);
                }
                float k = Mathf.Clamp01(best * 2.6f);
                float floor = Mathf.Clamp01((v + 0.62f) * 6f); // the flat bottom
                return k * k * (3f - 2f * k) * floor;
            });
        }

        // ── Every frame ──────────────────────────────────────────────────

        static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        static Color SkyAt(float t, float total)
        {
            Color sky = Legs[Legs.Length - 1].sky;
            for (int i = 1; i < Legs.Length; i++)
            {
                if (t > Legs[i].at) continue;
                sky = Color.Lerp(Legs[i - 1].sky, Legs[i].sky, Smooth(Mathf.InverseLerp(Legs[i - 1].at, Legs[i].at, t)));
                break;
            }
            return Color.Lerp(sky, Palette.MoonSky, Smooth((t - (total - ClearsBeforeEnd)) / 14f));
        }

        /// <param name="moved">How far the mecha travelled this frame, in screen units.</param>
        /// <param name="away">True from lift-off on: in flight, or arrived.</param>
        public void Tick(float dt, float moved, float thrust, bool away, bool flying, bool boosting, float t, float total)
        {
            // The sky's colour eases to where the trip has got to, and back to paper on the ground.
            Color target = away ? SkyAt(t, total) : Color.white;
            _sky = Color.Lerp(_sky, target, 1f - Mathf.Exp(-3f * dt));
            _paper.GetPropertyBlock(_block);
            _block.SetColor("_BaseColor", _sky);
            _paper.SetPropertyBlock(_block);
            Darkness = Mathf.InverseLerp(0.7f, 0.25f, _sky.r * 0.3f + _sky.g * 0.59f + _sky.b * 0.11f);
            float clouds = flying ? Smooth(t / 3f) * (1f - Smooth((t - CloudsUntil * 0.5f) / (CloudsUntil * 0.5f))) : 0f;

            foreach (Piece p in _pieces)
            {
                float a = p.Alpha;
                Color c = p.Colour;
                switch (p.Kind)
                {
                    case Kind.Star:
                        a *= Darkness * (0.6f + 0.4f * Mathf.Sin(Time.time * 2.3f + p.Phase));
                        c *= 1.9f; // bright enough to bloom
                        break;
                    case Kind.Wash: a *= Darkness; break;
                    case Kind.Cloud: a *= clouds; break;
                }
                bool seen = a > 0.01f;
                if (p.R.enabled != seen) p.R.enabled = seen;

                p.Y -= moved * p.Factor;
                if (p.Y < -p.Span * 0.5f) p.Y += p.Span;
                if (!seen) continue;
                p.T.position = SpaceView.OnScreen(p.X, p.Y, p.Depth);
                c.a = a;
                p.R.GetPropertyBlock(_block);
                _block.SetColor("_BaseColor", c);
                p.R.SetPropertyBlock(_block);
            }

            ParticleSystem.EmissionModule emission = _lines.emission;
            emission.rateOverTime = flying ? Mathf.Clamp01(thrust) * 3f + (boosting ? 20f : 0f) : 0f;

            // A shooting star every few seconds, out in the dark.
            if (flying && Darkness > 0.5f)
            {
                _nextStreak -= dt;
                if (_nextStreak <= 0f)
                {
                    _nextStreak = Random.Range(2.5f, 6f);
                    ShootingStar.Spawn(transform, StarColours[Random.Range(0, StarColours.Length)]);
                }
            }
        }

        /// <summary>
        /// Paint a model's parts in other colours: each named material is swapped for a copy in
        /// the colour given. The copies are shared between models painted alike.
        /// </summary>
        public static void Recolour(Transform model, params (string material, Color colour)[] swaps)
        {
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    foreach ((string material, Color colour) in swaps)
                    {
                        if (mats[i] == null || mats[i].name != material) continue;
                        mats[i] = Painted(material, colour);
                        break;
                    }
                }
                r.sharedMaterials = mats;
            }
        }

        static readonly Dictionary<string, Material> Paints = new Dictionary<string, Material>();

        static Material Painted(string material, Color colour)
        {
            string key = material + "#" + ColorUtility.ToHtmlStringRGB(colour);
            if (Paints.TryGetValue(key, out Material m) && m != null) return m;
            m = new Material(Mats.Get(material)) { name = key };
            m.SetColor("_BaseColor", colour);
            Paints[key] = m;
            return m;
        }

        /// <summary>A streak of light crossing the sky, down and to the left, and gone.</summary>
        sealed class ShootingStar : MonoBehaviour
        {
            Vector3 _velocity;
            float _age;

            public static void Spawn(Transform parent, Color colour)
            {
                var go = new GameObject("ShootingStar");
                go.transform.SetParent(parent, false);
                go.transform.position = SpaceView.OnScreen(Random.Range(-4f, 15f), 7.5f, 42f);
                var trail = go.AddComponent<TrailRenderer>();
                trail.sharedMaterial = Mats.Get("GlowFx");
                trail.time = 0.22f;
                trail.minVertexDistance = 0.1f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.09f), new Keyframe(1f, 0f));
                trail.startColor = Palette.WithAlpha(Palette.Glow, 1f);
                trail.endColor = Palette.WithAlpha(colour, 0f);
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                var star = go.AddComponent<ShootingStar>();
                star._velocity = SpaceView.OnScreen(-0.84f, -0.54f, 0f) * Random.Range(20f, 30f);
            }

            void Update()
            {
                _age += Time.deltaTime;
                transform.position += _velocity * Time.deltaTime;
                if (_age > 1.3f) Destroy(gameObject);
            }
        }
    }
}
