using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// What a black hole looks like here: a flat black ball that no light comes back from, a
    /// bright rim round it, and a disc of light spinning round that, seen nearly face on so that
    /// it is a hole to go through and cannot be taken for a ringed planet. Its ball has radius
    /// 1; the owner sets the size and the place.
    /// </summary>
    public sealed class BlackHole : MonoBehaviour
    {
        Transform _disc;
        LineRenderer _rim;

        /// <summary>Degrees a second the disc turns.</summary>
        public float Spin = -70f;

        /// <summary>
        /// Made under a parent that is not turned. The one on the way home is in the colours of
        /// the sky (lemon, rose, lilac); copper is kept for what the child has to act on.
        /// </summary>
        public static BlackHole Create(Transform parent, string name = "BlackHole")
        {
            var hole = new GameObject(name).AddComponent<BlackHole>();
            hole.transform.SetParent(parent, false);

            Transform core = Build.Part(PrimitiveType.Sphere, "Core", hole.transform, "Void", Vector3.zero, Vector3.one * 2f);
            NoShadow(core.GetComponent<Renderer>());

            Transform tilt = Build.Group("DiscTilt", hole.transform);
            tilt.rotation = DiscTurn(36f, -12f);
            hole._disc = Build.Model("BlackHoleDisc", tilt, Vector3.zero, 1f);
            Scenery.Recolour(hole._disc, ("Glow", Palette.Lemon), ("Copper", Palette.Rose), ("CopperDark", Palette.LilacDark));
            foreach (Renderer r in hole._disc.GetComponentsInChildren<Renderer>()) NoShadow(r);

            hole._rim = Facing("Rim", hole.transform, 1.05f, 0.1f, Palette.Lemon);
            return hole;
        }

        /// <summary>
        /// How to turn a flat disc so that it faces the camera, less so many degrees (the more,
        /// the flatter the oval it is seen as), leaning to one side.
        /// </summary>
        public static Quaternion DiscTurn(float offFace, float lean)
        {
            return Quaternion.AngleAxis(lean, SpaceView.TowardCamera) * Quaternion.AngleAxis(offFace, SpaceView.Across)
                * Quaternion.FromToRotation(Vector3.up, SpaceView.TowardCamera);
        }

        /// <summary>A ring that faces the camera squarely, whichever way its parent is turned.</summary>
        public static LineRenderer Facing(string name, Transform parent, float radius, float width, Color colour)
        {
            LineRenderer ring = Build.Ring(name, parent, "Line", radius, width, 72);
            ring.transform.rotation = Quaternion.FromToRotation(Vector3.up, SpaceView.TowardCamera);
            ring.startColor = ring.endColor = colour;
            return ring;
        }

        static void NoShadow(Renderer r)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void Update()
        {
            _disc.Rotate(0f, Spin * Time.deltaTime, 0f, Space.Self);
            // A line's width does not grow with what it is drawn on.
            _rim.widthMultiplier = 0.1f * transform.lossyScale.x;
        }
    }
}
