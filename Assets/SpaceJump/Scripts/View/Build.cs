using System.Collections.Generic;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>Materials by name. The assets live in Resources/Materials and are made by the editor setup.</summary>
    public static class Mats
    {
        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        public static Material Get(string name)
        {
            if (Cache.TryGetValue(name, out Material m) && m != null) return m;
            m = Resources.Load<Material>("Materials/" + name);
            if (m == null) Debug.LogError("Missing material: Resources/Materials/" + name + ". Run SpaceJump > Setup Project.");
            Cache[name] = m;
            return m;
        }
    }

    /// <summary>Small helpers for building placeholder models out of primitives.</summary>
    public static class Build
    {
        public static Transform Group(string name, Transform parent, Vector3 localPos = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        public static Transform Part(PrimitiveType type, string name, Transform parent, string material,
            Vector3 localPos, Vector3 localScale, Vector3 localEuler = default)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            // Colliders on scaled primitives are the wrong shape and nothing here uses physics.
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            Transform t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localScale = localScale;
            t.localEulerAngles = localEuler;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mats.Get(material);
            return t;
        }

        /// <summary>
        /// A model made in Blender (Resources/SpaceModels). Its material slots are named after
        /// the game's materials, which are swapped in here so the whole scene shares one set.
        /// </summary>
        public static Transform Model(string name, Transform parent, Vector3 localPos, float scale = 1f, Vector3 localEuler = default)
        {
            var prefab = Resources.Load<GameObject>("SpaceModels/" + name);
            if (prefab == null)
            {
                Debug.LogError("Missing model: Resources/SpaceModels/" + name);
                return Group(name, parent, localPos);
            }
            GameObject go = Object.Instantiate(prefab, parent, false);
            go.name = name;
            Transform t = go.transform;
            t.localPosition = localPos;
            t.localEulerAngles = localEuler;
            t.localScale = Vector3.one * scale;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null) mats[i] = Mats.Get(mats[i].name.Replace(" (Instance)", ""));
                r.sharedMaterials = mats;
            }
            return t;
        }

        /// <summary>A closed circle drawn with a LineRenderer, lying flat (XZ plane) in local space.</summary>
        public static LineRenderer Ring(string name, Transform parent, string material, float radius, float width, int segments = 64)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = segments;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
            }
            lr.widthMultiplier = width;
            lr.sharedMaterial = Mats.Get(material);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            go.transform.localScale = Vector3.one * radius;
            return lr;
        }

        public static void SetColor(Renderer r, Color c)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            r.SetPropertyBlock(block);
        }

        /// <summary>A one-shot burst of small glowing sparks.</summary>
        public static void Burst(Vector3 position, Color color, int count = 18, float speed = 2.5f, float size = 0.12f)
        {
            var go = new GameObject("Burst");
            go.transform.position = position;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = color;
            main.gravityModifier = 0.6f;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Mats.Get("ParticleFx");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Play();
            Object.Destroy(go, 1.5f);
        }
    }
}
