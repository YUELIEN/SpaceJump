using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// The ship: a stone deck carried by two rocket boosters, with a copper track for meteors,
    /// an overhead rail for satellites and a glowing gate for aliens. The boosters, the sky and
    /// the planets belong to SpaceView.
    ///
    /// Layout (the camera looks along +x +z, so +x is back-right and +z is back-left on screen):
    ///   meteors roll in along the x track from +x toward the astronaut at the centre;
    ///   satellites fly along the overhead rail from +z to -z;
    ///   aliens come out of the gate at the back corner (+x, +z).
    /// </summary>
    public static class StageView
    {
        public const float Half = 3.5f;
        public const float RailHeight = 1.32f;
        public const float PaperY = -40f;
        public static readonly Vector3 MeteorStart = new Vector3(3.3f, 0.5f, 0f);
        public static readonly Vector3 SatelliteStart = new Vector3(0f, RailHeight, 3.4f);
        public static readonly Vector3 AlienGate = new Vector3(2.5f, 0.75f, 2.5f);
        public static readonly Vector3 AlienHover = new Vector3(1.25f, 1.25f, 1.25f);
        public static readonly Vector3 MonsterSpot = new Vector3(2.7f, 2.0f, 0.5f);

        public static Transform BuildStage(Transform parent)
        {
            Transform root = Build.Group("Stage", parent);

            // The paper the model sits on, and the ink-wash shadow under the platform.
            // The paper lies far below so that planets can float between it and the ship. The view
            // has no perspective, so it looks the same at any distance; the wash is slid back along
            // the line of sight to stay behind the deck.
            Transform paper = Build.Part(PrimitiveType.Plane, "Paper", root, "Paper", new Vector3(0f, PaperY, 0f), new Vector3(30f, 1f, 30f));
            paper.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float slide = -0.81f - PaperY;
            Transform ink = Build.Part(PrimitiveType.Quad, "InkShadow", root, "InkShadow", new Vector3(0.5f + slide, PaperY + 0.02f, -0.5f + slide), new Vector3(13.5f, 13.5f, 1f), new Vector3(90f, 0f, 0f));
            MeshRenderer inkRenderer = ink.GetComponent<MeshRenderer>();
            inkRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            inkRenderer.material.SetTexture("_BaseMap", MakeInkBlob());

            // Platform: a slab on a darker plinth, with a thin trim line so the edge reads as built.
            Build.Part(PrimitiveType.Cube, "Plinth", root, "StoneDark", new Vector3(0f, -0.62f, 0f), new Vector3(Half * 2f + 0.5f, 0.36f, Half * 2f + 0.5f));
            Build.Part(PrimitiveType.Cube, "Slab", root, "Stone", new Vector3(0f, -0.22f, 0f), new Vector3(Half * 2f, 0.44f, Half * 2f));
            Build.Part(PrimitiveType.Cube, "SlabTrim", root, "StoneDark", new Vector3(0f, -0.02f, 0f), new Vector3(Half * 2f + 0.08f, 0.05f, Half * 2f + 0.08f));
            Build.Part(PrimitiveType.Cube, "SlabTop", root, "Stone", new Vector3(0f, -0.005f, 0f), new Vector3(Half * 2f - 0.16f, 0.03f, Half * 2f - 0.16f));

            // The meteor track along x, with two raised rails.
            Build.Part(PrimitiveType.Cube, "Track", root, "CopperDark", new Vector3(0f, 0.02f, 0f), new Vector3(Half * 2f - 0.3f, 0.03f, 0.92f));
            Build.Part(PrimitiveType.Cube, "TrackRailA", root, "Copper", new Vector3(0f, 0.06f, 0.5f), new Vector3(Half * 2f - 0.3f, 0.09f, 0.08f));
            Build.Part(PrimitiveType.Cube, "TrackRailB", root, "Copper", new Vector3(0f, 0.06f, -0.5f), new Vector3(Half * 2f - 0.3f, 0.09f, 0.08f));

            // A round pad where the astronaut stands.
            Build.Part(PrimitiveType.Cylinder, "Pad", root, "Stone", new Vector3(0f, 0.03f, 0f), new Vector3(1.5f, 0.03f, 1.5f));
            Build.Part(PrimitiveType.Cylinder, "PadRing", root, "Copper", new Vector3(0f, 0.025f, 0f), new Vector3(1.62f, 0.02f, 1.62f));

            // The overhead rail for satellites, on two posts.
            Build.Part(PrimitiveType.Cube, "Rail", root, "Copper", new Vector3(0f, RailHeight + 0.42f, 0f), new Vector3(0.07f, 0.07f, Half * 2f - 0.5f));
            BuildPost(root, "RailPostA", new Vector3(0f, 0f, Half - 0.3f), RailHeight + 0.42f);
            BuildPost(root, "RailPostB", new Vector3(0f, 0f, -Half + 0.3f), RailHeight + 0.42f);

            // The alien gate at the back corner.
            BuildGate(root, "AlienGate", new Vector3(2.7f, 0f, 2.7f), 45f, 1.0f, 1.5f);

            // Short corner posts with copper caps: the "architecture" part of the sheet.
            // The side corners carry the boosters and the back corner the alien gate, so only the front one gets a post.
            foreach (Vector3 corner in new[] { new Vector3(-1f, 0f, -1f) })
            {
                Vector3 p = corner * (Half - 0.35f);
                Build.Part(PrimitiveType.Cube, "CornerPost", root, "StoneDark", p + new Vector3(0f, 0.28f, 0f), new Vector3(0.36f, 0.56f, 0.36f));
                Build.Part(PrimitiveType.Cube, "CornerCap", root, "Copper", p + new Vector3(0f, 0.59f, 0f), new Vector3(0.44f, 0.07f, 0.44f));
            }

            // A gear set by the track: a nod to the machine that drives it.
            BuildGear(root, new Vector3(-2.4f, 0.05f, 1.9f), 0.55f);
            BuildGear(root, new Vector3(-1.72f, 0.05f, 2.35f), 0.32f);

            // A radar dish, turning slowly as it listens for the moon.
            Transform dish = Build.Model("Dish", root, new Vector3(2.35f, 0f, -2.25f), 1f, new Vector3(0f, 200f, 0f));
            dish.gameObject.AddComponent<Sway>();
            return root;
        }

        static void BuildPost(Transform root, string name, Vector3 basePos, float height)
        {
            Build.Part(PrimitiveType.Cube, name + "Base", root, "StoneDark", basePos + new Vector3(0f, 0.09f, 0f), new Vector3(0.42f, 0.18f, 0.42f));
            Build.Part(PrimitiveType.Cube, name, root, "Stone", basePos + new Vector3(0f, height * 0.5f, 0f), new Vector3(0.22f, height, 0.22f));
            Build.Part(PrimitiveType.Cube, name + "Cap", root, "Copper", basePos + new Vector3(0f, height + 0.04f, 0f), new Vector3(0.32f, 0.1f, 0.32f));
        }

        // A stone frame with a pane of white light: the place things come out of.
        static void BuildGate(Transform root, string name, Vector3 basePos, float yaw, float width, float height)
        {
            Transform gate = Build.Group(name, root, basePos);
            gate.localEulerAngles = new Vector3(0f, yaw, 0f);
            float post = 0.2f;
            Build.Part(PrimitiveType.Cube, "PostL", gate, "Stone", new Vector3(-(width + post) * 0.5f, height * 0.5f, 0f), new Vector3(post, height, 0.3f));
            Build.Part(PrimitiveType.Cube, "PostR", gate, "Stone", new Vector3((width + post) * 0.5f, height * 0.5f, 0f), new Vector3(post, height, 0.3f));
            Build.Part(PrimitiveType.Cube, "Lintel", gate, "StoneDark", new Vector3(0f, height + 0.1f, 0f), new Vector3(width + post * 2f + 0.12f, 0.2f, 0.36f));
            Transform pane = Build.Part(PrimitiveType.Cube, "Light", gate, "Glow", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, 0.05f));
            pane.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void BuildGear(Transform root, Vector3 pos, float radius)
        {
            Transform gear = Build.Group("Gear", root, pos);
            Build.Part(PrimitiveType.Cylinder, "Disc", gear, "Copper", Vector3.zero, new Vector3(radius * 2f, 0.05f, radius * 2f));
            Build.Part(PrimitiveType.Cylinder, "Hub", gear, "CopperDark", new Vector3(0f, 0.04f, 0f), new Vector3(radius * 0.6f, 0.06f, radius * 0.6f));
            int teeth = 10;
            for (int i = 0; i < teeth; i++)
            {
                float a = i * 360f / teeth;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Build.Part(PrimitiveType.Cube, "Tooth", gear, "Copper", dir * radius, new Vector3(radius * 0.28f, 0.09f, radius * 0.3f), new Vector3(0f, a, 0f));
            }
            gear.gameObject.AddComponent<Spin>().degreesPerSecond = radius > 0.4f ? 20f : -34f;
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

    /// <summary>Turns slowly from side to side, like a dish scanning the sky.</summary>
    public sealed class Sway : MonoBehaviour
    {
        public float degrees = 28f;
        public float period = 7f;
        float _baseYaw;

        void Start()
        {
            _baseYaw = transform.localEulerAngles.y;
        }

        void Update()
        {
            Vector3 e = transform.localEulerAngles;
            e.y = _baseYaw + Mathf.Sin(Time.time * Mathf.PI * 2f / period) * degrees;
            transform.localEulerAngles = e;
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
