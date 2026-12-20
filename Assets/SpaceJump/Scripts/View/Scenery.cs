using System.Collections.Generic;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// Small things that keep the paper from standing still: pencil strokes of speed falling past
    /// the mecha, and a way to paint the planets it passes in brighter colours.
    /// The paper itself stays paper.
    /// </summary>
    public sealed class Scenery : MonoBehaviour
    {
        static readonly Quaternion Facing = Quaternion.Euler(35.264f, 45f, 0f);

        ParticleSystem _lines;

        public static Scenery Create(Transform parent)
        {
            var go = new GameObject("Scenery");
            go.transform.SetParent(parent, false);
            var scenery = go.AddComponent<Scenery>();
            scenery.BuildSpeedLines();
            return scenery;
        }

        // Thin pencil strokes falling past: a few when cruising, many at full energy.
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
            main.startColor = Palette.WithAlpha(Palette.Pencil, 0.3f);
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

        public void Tick(float thrust, bool flying, bool boosting)
        {
            ParticleSystem.EmissionModule emission = _lines.emission;
            emission.rateOverTime = flying ? Mathf.Clamp01(thrust) * 3f + (boosting ? 20f : 0f) : 0f;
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
            // Light that is painted shines in its new colour.
            if (m.IsKeywordEnabled("_EMISSION")) m.SetColor("_EmissionColor", colour * 1.3f);
            Paints[key] = m;
            return m;
        }
    }
}
