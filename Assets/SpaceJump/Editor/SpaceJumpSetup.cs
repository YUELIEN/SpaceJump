using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceJump.EditorTools
{
    /// <summary>
    /// Builds everything the game needs that lives in assets rather than code: materials, the paper
    /// texture, the reflection cubemap, the post-processing profile and the Moon scene.
    /// Safe to run again: it overwrites what it made before.
    /// </summary>
    public static class SpaceJumpSetup
    {
        const string Root = "Assets/SpaceJump";
        const string MaterialDir = Root + "/Resources/Materials";
        const string ArtDir = Root + "/Art";
        const string SettingsDir = Root + "/Settings";
        const string ScenePath = Root + "/Scenes/Moon.unity";

        [MenuItem("SpaceJump/Setup Project")]
        public static void SetupAll()
        {
            Directory.CreateDirectory(MaterialDir);
            Directory.CreateDirectory(ArtDir);
            Directory.CreateDirectory(SettingsDir);
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.Refresh();

            BuildMaterials();
            Cubemap reflection = BuildReflection();
            VolumeProfile profile = BuildVolumeProfile();
            BuildScene(reflection, profile);
            BuildPencilPass();
            ApplyProjectSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("SpaceJump setup done.");
        }

        // ── Materials ────────────────────────────────────────────────────

        static void BuildMaterials()
        {
            Lit("Stone", Palette.Stone, 0f, 0.22f);
            Lit("StoneDark", Palette.StoneDark, 0f, 0.2f);
            Lit("Copper", Palette.Copper, 0.9f, 0.62f);
            Lit("CopperDark", Palette.CopperDark, 0.85f, 0.45f);
            Lit("Chrome", Palette.Chrome, 1f, 0.94f);
            Lit("Suit", Palette.Suit, 0f, 0.35f);
            Lit("Pencil", Palette.Pencil, 0f, 0.55f);
            Lit("TrimCopper", Palette.TrimCopper, 0.4f, 0.5f);
            Lit("TrimTeal", Palette.TrimTeal, 0.2f, 0.45f);
            Lit("TrimIndigo", Palette.TrimIndigo, 0.2f, 0.45f);
            Lit("TrimWine", Palette.TrimWine, 0.2f, 0.45f);

            // Planets and rocks: rough, so they read as stone next to the polished metal.
            Lit("MeteorRock", Palette.MeteorRock, 0.15f, 0.22f);
            Lit("MoonRock", Palette.MoonRock, 0f, 0.12f);
            Lit("MoonDark", Palette.MoonDark, 0f, 0.1f);
            Lit("EarthOcean", Palette.EarthOcean, 0f, 0.5f);
            Lit("EarthLand", Palette.EarthLand, 0f, 0.15f);

            // White light: bright enough to bloom.
            Material glow = Lit("Glow", Palette.Glow, 0f, 0.3f);
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor", Palette.Glow * 2.6f);
            glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(glow);

            // The paper: unlit so it stays exactly paper-coloured, with a faint pencil grid.
            Texture2D grid = BuildPaperTexture();
            Material paper = Make("Paper", "Universal Render Pipeline/Unlit");
            paper.SetColor("_BaseColor", Color.white);
            paper.SetTexture("_BaseMap", grid);
            paper.SetTextureScale("_BaseMap", new Vector2(100f, 100f));
            EditorUtility.SetDirty(paper);

            Material ink = Make("InkShadow", "Universal Render Pipeline/Unlit");
            ink.SetColor("_BaseColor", Color.white);
            MakeTransparent(ink);

            // Pencil sketches on the paper: stars, constellations, comets.
            Material sketch = Make("Sketch", "Universal Render Pipeline/Unlit");
            sketch.SetColor("_BaseColor", Color.white);
            MakeTransparent(sketch);
            sketch.renderQueue = (int)RenderQueue.Transparent - 20;
            EditorUtility.SetDirty(sketch);

            Material glowFx = Make("GlowFx", "Universal Render Pipeline/Particles/Unlit");
            glowFx.SetColor("_BaseColor", new Color(1.6f, 1.6f, 1.6f, 1f));
            MakeTransparent(glowFx);

            Material particle = Make("ParticleFx", "Universal Render Pipeline/Particles/Unlit");
            particle.SetColor("_BaseColor", new Color(1.4f, 1.4f, 1.4f, 1f));
            MakeTransparent(particle);

            Material copperLine = Make("CopperLine", "Universal Render Pipeline/Particles/Unlit");
            copperLine.SetColor("_BaseColor", Palette.Copper);
            EditorUtility.SetDirty(copperLine);

            // A line in whatever colour its renderer gives it.
            Material line = Make("Line", "Universal Render Pipeline/Particles/Unlit");
            line.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(line);

            // The inside of a black hole: unlit, so that it is a flat black with no shine on it.
            Material hole = Make("Void", "Universal Render Pipeline/Unlit");
            hole.SetColor("_BaseColor", Palette.Void);
            EditorUtility.SetDirty(hole);
        }

        static Material Make(string name, string shaderName)
        {
            string path = MaterialDir + "/" + name + ".mat";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new System.Exception("Shader not found: " + shaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = shader;
            }
            return m;
        }

        static Material Lit(string name, Color color, float metallic, float smoothness)
        {
            Material m = Make(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(m);
        }

        // Paper with a faint pencil grid and a little grain. One tile = one grid square.
        static Texture2D BuildPaperTexture()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var pixels = new Color[size * size];
            var rng = new System.Random(7);
            Color paper = Palette.Paper;
            Color pencil = Palette.Pencil;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float line = 0f;
                    if (x < 2 || y < 2) line = 0.16f;                        // main grid
                    else if (x % 64 < 1 || y % 64 < 1) line = 0.05f;          // subdivisions
                    float grain = ((float)rng.NextDouble() - 0.5f) * 0.018f;
                    Color c = Color.Lerp(paper, pencil, line);
                    pixels[y * size + x] = new Color(c.r + grain, c.g + grain, c.b + grain, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            string path = ArtDir + "/PaperGrid.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // What the chrome and copper reflect: a bright studio above, a dark band at the horizon
        // (it gives mirror surfaces their drawn-looking contrast) and warm paper below.
        static Cubemap BuildReflection()
        {
            const int size = 64;
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, true);
            Color top = new Color(1.25f, 1.22f, 1.15f);
            Color upper = new Color(0.82f, 0.84f, 0.88f);
            Color band = new Color(0.16f, 0.17f, 0.19f);
            Color ground = new Color(0.78f, 0.74f, 0.68f);
            foreach (CubemapFace face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
            {
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size * 2f - 1f;
                        float v = (y + 0.5f) / size * 2f - 1f;
                        Vector3 dir;
                        switch (face)
                        {
                            case CubemapFace.PositiveX: dir = new Vector3(1f, -v, -u); break;
                            case CubemapFace.NegativeX: dir = new Vector3(-1f, -v, u); break;
                            case CubemapFace.PositiveY: dir = new Vector3(u, 1f, v); break;
                            case CubemapFace.NegativeY: dir = new Vector3(u, -1f, -v); break;
                            case CubemapFace.PositiveZ: dir = new Vector3(u, -v, 1f); break;
                            default: dir = new Vector3(-u, -v, -1f); break;
                        }
                        float h = dir.normalized.y;
                        Color c;
                        if (h > 0.55f) c = Color.Lerp(upper, top, Mathf.InverseLerp(0.55f, 1f, h));
                        else if (h > 0.12f) c = Color.Lerp(band, upper, Mathf.InverseLerp(0.12f, 0.3f, h));
                        else if (h > -0.08f) c = band;
                        else c = Color.Lerp(band, ground, Mathf.InverseLerp(-0.08f, -0.3f, h));
                        c.a = 1f;
                        pixels[y * size + x] = c;
                    }
                }
                cube.SetPixels(pixels, face);
            }
            cube.Apply(true);
            string path = ArtDir + "/StudioReflection.cubemap";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(cube, path);
            return cube;
        }

        // ── Post-processing ──────────────────────────────────────────────

        static VolumeProfile BuildVolumeProfile()
        {
            string path = SettingsDir + "/MoonVolume.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            // No tonemapping: a tone curve grays the paper, and this is a drawing, not a photograph.
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.None);

            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.45f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.6f);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(Palette.CopperDark * 0.5f);

            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(8f);
            color.contrast.Override(5f);

            foreach (VolumeComponent c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        // ── Scene ────────────────────────────────────────────────────────

        static void BuildScene(Cubemap reflection, VolumeProfile profile)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Opening a new scene can unload what was just created, so load both again by path.
            reflection = AssetDatabase.LoadAssetAtPath<Cubemap>(ArtDir + "/StudioReflection.cubemap");
            profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SettingsDir + "/MoonVolume.asset");

            // Fixed isometric view: 45 degrees around, 35.264 degrees down, no perspective.
            Quaternion isoRotation = Quaternion.Euler(35.264f, 45f, 0f);
            Vector3 lookAt = new Vector3(0f, 1.3f, 0f);
            Vector3 camPos = lookAt - isoRotation * Vector3.forward * 30f;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = PlaySize;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = FarClip;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Paper;
            cam.transform.SetPositionAndRotation(camPos, isoRotation);
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            var brain = camGo.AddComponent<CinemachineBrain>();
            brain.IgnoreTimeScale = true;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.9f);

            // Two fixed views: a wider one behind the home screen, and the play view it zooms into.
            CinemachineCamera playCam = MakeIsoCam("IsoCam", camPos, isoRotation, PlaySize, 10);
            var listener = playCam.gameObject.AddComponent<CinemachineImpulseListener>();
            listener.Gain = 1f;
            MakeIsoCam("HomeCam", camPos, isoRotation, HomeSize, 20);

            var shakeGo = new GameObject("LandingShake");
            var impulse = shakeGo.AddComponent<CinemachineImpulseSource>();
            impulse.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            impulse.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
            impulse.ImpulseDefinition.ImpulseDuration = 0.18f;
            impulse.DefaultVelocity = Vector3.down * 0.06f;

            // One warm key light, like a desk lamp over the drawing board, angled across the stage.
            var lightGo = new GameObject("Key Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Palette.KeyLight;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.62f;
            lightGo.transform.rotation = Quaternion.Euler(44f, -32f, 0f);
            lightGo.AddComponent<UniversalAdditionalLightData>();

            var volumeGo = new GameObject("Global Volume");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            new GameObject("Game").AddComponent<GameBootstrap>();

            // Ambient: cool from above, warm from the paper below, so shadow sides stay alive.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflection;
            RenderSettings.reflectionIntensity = 1f;
            RenderSettings.fog = false;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        const float PlaySize = 5.2f;
        // Far enough to take in the planets and the paper behind them.
        const float FarClip = 170f;
        const float HomeSize = 7.4f;

        static CinemachineCamera MakeIsoCam(string name, Vector3 position, Quaternion rotation, float size, int priority)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(position, rotation);
            var vcam = go.AddComponent<CinemachineCamera>();
            LensSettings lens = LensSettings.Default;
            lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            lens.OrthographicSize = size;
            lens.NearClipPlane = 0.1f;
            lens.FarClipPlane = FarClip;
            vcam.Lens = lens;
            vcam.Priority = priority;
            return vcam;
        }

        // ── Hand-drawn layer ─────────────────────────────────────────────

        /// <summary>
        /// Adds the pencil outline and hatching as a full-screen pass on the desktop renderer.
        /// It needs the depth and normals textures, and runs before bloom so the lines stay crisp.
        /// </summary>
        static void BuildPencilPass()
        {
            const string featureName = "PencilOutline";
            string materialPath = ArtDir + "/PencilOutline.mat";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ArtDir + "/Shaders/PencilOutline.shader");
            if (shader == null) throw new System.Exception("PencilOutline shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else
            {
                material.shader = shader;
            }
            material.SetColor("_LineColor", Palette.Pencil);
            EditorUtility.SetDirty(material);

            const string rendererPath = "Assets/Settings/PC_Renderer.asset";
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null) throw new System.Exception("Renderer not found: " + rendererPath);

            FullScreenPassRendererFeature feature = null;
            foreach (ScriptableRendererFeature f in renderer.rendererFeatures)
                if (f is FullScreenPassRendererFeature full && f.name == featureName) feature = full;

            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                feature.name = featureName;
                AssetDatabase.AddObjectToAsset(feature, renderer);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

                // The renderer keeps the feature list and a parallel list of file ids.
                var so = new SerializedObject(renderer);
                SerializedProperty list = so.FindProperty("m_RendererFeatures");
                SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            feature.passMaterial = material;
            feature.passIndex = 0;
            feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
            feature.fetchColorBuffer = true;
            feature.requirements = ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal;
            feature.SetActive(true);
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(renderer);
        }

        // ── Project settings ─────────────────────────────────────────────

        static void ApplyProjectSettings()
        {
            PlayerSettings.productName = "太空跳跳隊";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;

            // Desktop quality tier, with shadows sized to the stage rather than the 50 m default.
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] != "PC") continue;
                QualitySettings.SetQualityLevel(i, true);
                var urp = QualitySettings.GetRenderPipelineAssetAt(i) as UniversalRenderPipelineAsset;
                if (urp != null)
                {
                    urp.shadowDistance = 60f;
                    urp.supportsHDR = true;
                    EditorUtility.SetDirty(urp);
                }
            }
        }
    }
}
