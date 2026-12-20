using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The sheet of paper everything is drawn on, and where things happen around the mecha.
    /// The mecha, the sky and the planets are built by MechaView and SpaceView.
    ///
    /// The mecha stands in the middle facing the camera. Things that come at it travel straight
    /// across the screen, at the height of the part of the machine they are aimed at:
    ///   meteors come in from either side at the height of its fists (jump, and it smashes them);
    ///   satellites come in from the left at head height (duck under them);
    ///   aliens fly their saucers in at the top left, where the raised arm can reach, and once
    ///   waved in they circle the mecha as its escort;
    ///   the black hole monster floats at the right.
    /// </summary>
    public static class StageView
    {
        public const float PaperY = -40f;
        public const float MeteorHeight = 2.3f;
        public const float SatelliteHeight = 4.6f;
        public static readonly Vector3 AlienGate = SpaceView.Beside(-11.5f, 7.5f);
        public static readonly Vector3 AlienHover = SpaceView.Beside(-4.7f, 4.9f);
        public static readonly Vector3 MonsterSpot = SpaceView.Beside(6.6f, 0.9f);

        public static Transform BuildStage(Transform parent)
        {
            Transform root = Build.Group("Stage", parent);

            // The paper lies far below so that planets can float between it and the mecha. The view
            // has no perspective, so it looks the same at any distance; the ink wash is slid back
            // along the line of sight so that it shows behind the mecha's feet.
            Transform paper = Build.Part(PrimitiveType.Plane, "Paper", root, "Paper", new Vector3(0f, PaperY, 0f), new Vector3(30f, 1f, 30f));
            paper.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float slide = MechaView.FeetY - PaperY;
            Transform ink = Build.Part(PrimitiveType.Quad, "InkShadow", root, "InkShadow", new Vector3(0.4f + slide, PaperY + 0.02f, -0.4f + slide), new Vector3(9f, 9f, 1f), new Vector3(90f, 0f, 0f));
            MeshRenderer inkRenderer = ink.GetComponent<MeshRenderer>();
            inkRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            inkRenderer.material.SetTexture("_BaseMap", MakeInkBlob());
            return root;
        }

        // A soft dark blob, darkest in the middle: the watercolour wash under the model.
        internal static Texture2D MakeInkBlob()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            Color ink = Palette.Pencil;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    // A rounded square with a ragged edge from two layers of noise.
                    float d = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) * 0.75f + new Vector2(u, v).magnitude * 0.35f;
                    float n = Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.16f + Mathf.PerlinNoise(x * 0.19f, y * 0.19f) * 0.06f;
                    float k = Mathf.InverseLerp(0.86f, 0.42f, d + n); // 0 at the edge, 1 inside
                    float a = k * k * (3f - 2f * k);
                    pixels[y * size + x] = new Color(ink.r, ink.g, ink.b, a * 0.34f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }
    }

    public sealed class Spin : MonoBehaviour
    {
        public float degreesPerSecond = 20f;
        public Vector3 axis = Vector3.up;

        void Update()
        {
            transform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
