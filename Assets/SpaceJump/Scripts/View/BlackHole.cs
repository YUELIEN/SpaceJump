using System.Collections.Generic;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// What a black hole looks like here, after the well-known picture of one, and in its
    /// proportions (measured off it; the black ball's radius is 1): a flat black ball that no
    /// light comes back from; a disc of fire four times as wide, seen nearly edge on, a long thin
    /// band across the front; the far side of that disc, bent by the hole, standing up over the
    /// top as an arch nearly twice the ball's height, which comes down and out into the disc like
    /// the crown of a hat into its brim; and a smaller ring under it. All of it is drawn in
    /// strokes, like the streaks in the fire. The owner sets the size and the place.
    /// </summary>
    public sealed class BlackHole : MonoBehaviour
    {
        sealed class Stroke
        {
            public LineRenderer Line;
            public float Width;     // at size 1, at its widest
            public float Turn;      // degrees a second round the disc; the arches stand still
            public float Phase;
        }

        const float Tilt = 85f;         // the disc, in degrees from face on
        const float Flare = 9.5f;       // degrees over which the arch comes down into the disc: the outermost stroke
        const float FlareInner = 2.5f;  // and the innermost
        const float DiscInner = 1.2f;
        const float Overlap = 1.25f;    // a stroke's width, in gaps to the next one

        readonly List<Stroke> _strokes = new List<Stroke>();

        /// <summary>How fast the disc turns: 1 is its usual speed.</summary>
        public float Spin = 1f;

        /// <summary>How high the arch stands over a disc that reaches so far: 1.9 radii over the full four.</summary>
        public static float TopOf(float reach) { return Mathf.Min(1.9f, 1f + 0.225f * reach); }

        /// <summary>
        /// Made under a parent that is not turned afterwards. The disc reaches so many radii out.
        /// With a clear face the whole disc is behind the ball, for a hole that has eyes.
        /// </summary>
        public static BlackHole Create(Transform parent, string name = "BlackHole", float reach = 4f, bool clearFace = false)
        {
            var hole = new GameObject(name).AddComponent<BlackHole>();
            hole.transform.SetParent(parent, false);

            Renderer core = Build.Part(PrimitiveType.Sphere, "Core", hole.transform, "Void", Vector3.zero, Vector3.one * 2f).GetComponent<Renderer>();
            core.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            core.receiveShadows = false;

            // Square on to the camera: across the screen is x, up the screen is z, toward the camera y.
            Vector3 up = Vector3.Cross(-SpaceView.TowardCamera, SpaceView.Across);
            Transform facing = Build.Group("Facing", hole.transform);
            facing.rotation = Quaternion.LookRotation(up, SpaceView.TowardCamera);

            // The last light to get round it: a thin ring inside the black. Not on a hole that has a face.
            if (!clearFace)
            {
                LineRenderer ring = Line("Ring", facing, Circle(0.78f, 0.78f, 0f, 360f, 72), true);
                ring.transform.localPosition = new Vector3(0f, 0.66f, 0f);   // on the ball's skin
                hole.Add(ring, 0.035f, Flat(Palette.Ember), 0f);
            }

            // The arch over the top, hottest next to the hole. Every stroke runs out to the tip of the
            // disc: the inner ones turn out sooner and lie lower in the brim. Each is as wide as the
            // gap to the next one, so that they close up where they run together.
            const int over = 9, steps = 128;
            float top = TopOf(reach);
            var paths = new Vector2[over][];
            for (int i = 0; i < over; i++)
            {
                float k = i / (over - 1f);
                float height = Mathf.Lerp(1.04f, top, k), foot = reach * 0.97f, flare = Mathf.Lerp(FlareInner, Flare, k);
                paths[i] = new Vector2[steps + 1];
                for (int j = 0; j <= steps; j++)
                {
                    float s = j / (float)steps;
                    float angle = 180f * (3f * s * s - 2f * s * s * s);   // closer together where it bends
                    float radius = height + (foot - height) * Mathf.Exp(-Mathf.Min(angle, 180f - angle) / flare);
                    paths[i][j] = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * radius;
                }
            }
            for (int i = over - 1; i >= 0; i--)
            {
                Color c = Fire(Mathf.Lerp(0.05f, 1f, i / (over - 1f)));
                if (i % 2 == 1) c = Color.Lerp(c, Palette.EmberHot, 0.18f);   // streaks in the fire
                LineRenderer line = Line("Over" + i, facing, paths[i], false);
                line.transform.localPosition = new Vector3(0f, 0.004f * (over - i), 0f);   // the hotter ones lie on top
                float widest = Fit(line, paths, i);
                hole.Add(line, widest, Streak(c, Color.Lerp(c, Palette.EmberDark, 0.45f)), 0f);
            }

            // The smaller ring under it: a little narrower than it is deep.
            const int under = 5;
            for (int i = under - 1; i >= 0; i--)
            {
                float k = i / (under - 1f);
                Color c = Fire(Mathf.Lerp(0.1f, 0.95f, k));
                LineRenderer line = Line("Under" + i, facing, Circle(1f + 0.36f * k, 1.02f + 0.55f * k, 180f, 360f, 48), false);
                line.transform.localPosition = new Vector3(0f, 0.004f * (under - i), 0f);
                hole.Add(line, 0.55f / (under - 1) * 1.3f, Flat(c), 0f);
            }

            // The disc itself, nearly edge on: rings that turn, the inner ones faster.
            Transform disc = Build.Group("Disc", hole.transform);
            disc.rotation = Quaternion.AngleAxis(Tilt, SpaceView.Across) * facing.rotation;
            if (clearFace) disc.localPosition = hole.transform.InverseTransformDirection(-SpaceView.TowardCamera) * 1.4f;
            const int rings = 10;
            for (int i = 0; i < rings; i++)
            {
                float k = i / (rings - 1f);
                float radius = Mathf.Lerp(DiscInner, reach, k);
                Color c = Fire(Mathf.Lerp(0.1f, 1f, k));
                Gradient g = Swirl(c, Color.Lerp(c, Palette.EmberHot, 0.6f), Color.Lerp(c, Palette.EmberDark, 0.5f));
                hole.Add(Line("Disc" + i, disc, Circle(radius, radius, 0f, 360f, 96), true), Mathf.Lerp(0.15f, 0.08f, k), g, -150f / Mathf.Pow(radius, 1.5f));
            }
            return hole;
        }

        /// <summary>The colours of the fire, from next to the hole (0) to the dark edge of it (1).</summary>
        static Color Fire(float k)
        {
            if (k < 0.2f) return Color.Lerp(Palette.EmberHot, Palette.Ember, k / 0.2f);
            if (k < 0.65f) return Color.Lerp(Palette.Ember, Palette.EmberDeep, (k - 0.2f) / 0.45f);
            return Color.Lerp(Palette.EmberDeep, Palette.EmberDark, (k - 0.65f) / 0.35f * 0.75f);
        }

        static Gradient Flat(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        /// <summary>An arch: bright over the top, darker where it runs out into the disc.</summary>
        static Gradient Streak(Color bright, Color dark)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(dark, 0f), new GradientColorKey(bright, 0.32f), new GradientColorKey(bright, 0.68f), new GradientColorKey(dark, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        /// <summary>A ring of the disc: a bright streak and a dark one in it, so that its turning shows.</summary>
        static Gradient Swirl(Color c, Color bright, Color dark)
        {
            var g = new Gradient();
            g.SetKeys(new[]
            {
                new GradientColorKey(c, 0f), new GradientColorKey(bright, 0.18f), new GradientColorKey(c, 0.36f),
                new GradientColorKey(dark, 0.6f), new GradientColorKey(c, 0.82f), new GradientColorKey(c, 1f),
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        /// <summary>Part of an ellipse, or all of it. Angles are in degrees from across toward up.</summary>
        static Vector2[] Circle(float across, float up, float from, float to, int segments)
        {
            bool whole = to - from >= 360f;
            var points = new Vector2[whole ? segments : segments + 1];
            for (int i = 0; i < points.Length; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)segments) * Mathf.Deg2Rad;
                points[i] = new Vector2(Mathf.Cos(a) * across, Mathf.Sin(a) * up);
            }
            return points;
        }

        /// <summary>A stroke through the points, in the parent's XZ plane.</summary>
        static LineRenderer Line(string name, Transform parent, Vector2[] points, bool closed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = closed;
            line.positionCount = points.Length;
            for (int i = 0; i < points.Length; i++) line.SetPosition(i, new Vector3(points[i].x, 0f, points[i].y));
            line.numCornerVertices = 2;
            line.sharedMaterial = Mats.Get("Line");
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            return line;
        }

        /// <summary>
        /// Gives stroke i a width, all the way along, that just closes the gap to the strokes on
        /// either side of it, and thins it to a point at its two ends. Returns the widest it gets.
        /// </summary>
        static float Fit(LineRenderer line, Vector2[][] paths, int i)
        {
            Vector2[] path = paths[i];
            var along = new float[path.Length];
            for (int j = 1; j < path.Length; j++) along[j] = along[j - 1] + Vector2.Distance(path[j - 1], path[j]);
            var wide = new float[path.Length];
            float widest = 0f;
            for (int j = 0; j < path.Length; j++)
            {
                float gap = 0f;
                if (i > 0) gap = Mathf.Max(gap, Away(path[j], paths[i - 1]));
                if (i < paths.Length - 1) gap = Mathf.Max(gap, Away(path[j], paths[i + 1]));
                float end = Mathf.Clamp01(Mathf.Min(j, path.Length - 1 - j) / 5f);
                wide[j] = Mathf.Max(0.05f, gap * Overlap) * Mathf.Lerp(0.15f, 1f, end);
                widest = Mathf.Max(widest, wide[j]);
            }
            var curve = new AnimationCurve();
            for (int j = 0; j < path.Length; j += 2) curve.AddKey(new Keyframe(along[j] / along[path.Length - 1], wide[j] / widest));
            for (int j = 0; j < curve.length; j++) curve.SmoothTangents(j, 0f);
            line.widthCurve = curve;
            return widest;
        }

        /// <summary>How far a point is from a stroke.</summary>
        static float Away(Vector2 p, Vector2[] path)
        {
            float best = float.MaxValue;
            for (int j = 0; j < path.Length - 1; j++)
            {
                Vector2 a = path[j], d = path[j + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-9f, d.sqrMagnitude));
                best = Mathf.Min(best, (p - a - d * t).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        void Add(LineRenderer line, float width, Gradient colours, float turn)
        {
            line.colorGradient = colours;
            _strokes.Add(new Stroke { Line = line, Width = width, Turn = turn, Phase = _strokes.Count * 1.7f });
        }

        void Update()
        {
            // A line's width does not grow with what it is drawn on, so it is set from the size here.
            float size = transform.lossyScale.x;
            foreach (Stroke s in _strokes)
            {
                if (s.Turn != 0f) s.Line.transform.Rotate(0f, s.Turn * Spin * Time.deltaTime, 0f, Space.Self);
                // The fire wavers.
                float waver = s.Turn != 0f ? 1f : 1f + 0.08f * Mathf.Sin(Time.time * 2.6f + s.Phase);
                s.Line.widthMultiplier = s.Width * waver * size;
            }
        }
    }
}
