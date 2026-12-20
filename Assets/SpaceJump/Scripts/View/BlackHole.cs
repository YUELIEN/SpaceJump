using System.Collections.Generic;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// What a black hole looks like here, after the well-known picture of one: a flat black ball
    /// that no light comes back from; a disc of fire seen nearly edge on, a long thin band
    /// across the middle; and the far side of that disc, bent by the hole, standing up over the
    /// top as an arch, with a smaller arch under it. All of it is drawn in strokes, like the
    /// streaks in the fire. The ball has radius 1; the owner sets the size and the place.
    /// </summary>
    public sealed class BlackHole : MonoBehaviour
    {
        sealed class Stroke
        {
            public LineRenderer Line;
            public float Width;     // at size 1
            public float Turn;      // degrees a second round the disc; the arches stand still
            public float Phase;
        }

        readonly List<Stroke> _strokes = new List<Stroke>();

        /// <summary>How fast the disc turns: 1 is its usual speed.</summary>
        public float Spin = 1f;

        /// <summary>
        /// Made under a parent that is not turned afterwards. The disc reaches so many radii out.
        /// With a clear face the whole disc is behind the ball, for a hole that has eyes.
        /// </summary>
        public static BlackHole Create(Transform parent, string name = "BlackHole", float reach = 3.6f, bool clearFace = false)
        {
            var hole = new GameObject(name).AddComponent<BlackHole>();
            hole.transform.SetParent(parent, false);

            Renderer core = Build.Part(PrimitiveType.Sphere, "Core", hole.transform, "Void", Vector3.zero, Vector3.one * 2f).GetComponent<Renderer>();
            core.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            core.receiveShadows = false;

            // Square on to the camera: across the screen is x, up the screen is z.
            Vector3 up = Vector3.Cross(-SpaceView.TowardCamera, SpaceView.Across);
            Transform facing = Build.Group("Facing", hole.transform);
            facing.rotation = Quaternion.LookRotation(up, SpaceView.TowardCamera);

            // The last light to get round it: a thin ring hard against the black.
            hole.Add(Arc("Ring", facing, 1.045f, 0f, 360f, 72), 0.04f, Flat(Palette.EmberHot), 0f, false);

            // The arch over the top, hottest next to the hole, and the smaller one under it.
            const int over = 7;
            for (int i = 0; i < over; i++)
            {
                float k = i / (over - 1f);
                Color c = Fire(Mathf.Lerp(0.05f, 0.95f, k));
                hole.Add(Arc("Over" + i, facing, Mathf.Lerp(1.15f, 1.86f, k), 0f, 180f, 48), 0.15f, Streak(c, Color.Lerp(c, Palette.EmberDark, 0.55f)), 0f, true);
            }
            const int under = 4;
            for (int i = 0; i < under; i++)
            {
                float k = i / (under - 1f);
                Color c = Fire(Mathf.Lerp(0.15f, 0.9f, k));
                hole.Add(Arc("Under" + i, facing, Mathf.Lerp(1.13f, 1.5f, k), 180f, 360f, 40), 0.13f, Streak(c, Color.Lerp(c, Palette.EmberDark, 0.55f)), 0f, true);
            }

            // The disc itself, nearly edge on: rings that turn, the inner ones faster.
            Transform disc = Build.Group("Disc", hole.transform);
            disc.rotation = Quaternion.AngleAxis(-3f, SpaceView.TowardCamera) * Quaternion.AngleAxis(84f, SpaceView.Across) * facing.rotation;
            if (clearFace) disc.localPosition = hole.transform.InverseTransformDirection(-SpaceView.TowardCamera) * 1.4f;
            const int rings = 10;
            for (int i = 0; i < rings; i++)
            {
                float k = i / (rings - 1f);
                float radius = Mathf.Lerp(1.28f, reach, k);
                Color c = Fire(Mathf.Lerp(0.1f, 1f, k));
                Gradient g = Swirl(c, Color.Lerp(c, Palette.EmberHot, 0.6f), Color.Lerp(c, Palette.EmberDark, 0.5f));
                hole.Add(Arc("Disc" + i, disc, radius, 0f, 360f, 96), Mathf.Lerp(0.17f, 0.1f, k), g, -150f / Mathf.Pow(radius, 1.5f), false);
            }
            return hole;
        }

        /// <summary>The colours of the fire, from next to the hole (0) to the edge of the disc (1).</summary>
        static Color Fire(float k)
        {
            return k < 0.5f ? Color.Lerp(Palette.EmberHot, Palette.Ember, k * 2f) : Color.Lerp(Palette.Ember, Palette.EmberDeep, k * 2f - 1f);
        }

        static Gradient Flat(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        /// <summary>An arch: bright over the top, darker where it comes down into the disc.</summary>
        static Gradient Streak(Color bright, Color dark)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(dark, 0f), new GradientColorKey(bright, 0.3f), new GradientColorKey(bright, 0.7f), new GradientColorKey(dark, 1f) },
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

        /// <summary>Part of a circle, or all of it, in the parent's XZ plane. Angles are in degrees from x toward z.</summary>
        static LineRenderer Arc(string name, Transform parent, float radius, float from, float to, int segments)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            bool whole = to - from >= 360f;
            line.useWorldSpace = false;
            line.loop = whole;
            line.positionCount = whole ? segments : segments + 1;
            for (int i = 0; i < line.positionCount; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)segments) * Mathf.Deg2Rad;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            line.numCornerVertices = 2;
            line.sharedMaterial = Mats.Get("Line");
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            return line;
        }

        void Add(LineRenderer line, float width, Gradient colours, float turn, bool tapered)
        {
            line.colorGradient = colours;
            // An arch thins a little where it comes down to the disc.
            if (tapered) line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(0.2f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0.85f));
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
                float waver = s.Turn != 0f ? 1f : 1f + 0.12f * Mathf.Sin(Time.time * 2.6f + s.Phase);
                s.Line.widthMultiplier = s.Width * waver * size;
            }
        }
    }
}
