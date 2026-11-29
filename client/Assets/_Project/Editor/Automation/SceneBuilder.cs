using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kiy.EditorTools
{
    /// <summary>
    /// Main.unity is generated, never edited by hand. Materials and textures are created here as assets
    /// (so their shader variants ship in the build); meshes are generated at run time from the physics table.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenesFolder = "Assets/_Project/Scenes";
        public const string MainScene = ScenesFolder + "/Main.unity";
        const string Gen = "Assets/_Project/Generated";
        const string BallsFolder = "Assets/_Project/Art/Balls";

        static readonly Color Room = new Color(0.018f, 0.020f, 0.026f);

        public static void BuildMain()
        {
            if (!AssetDatabase.IsValidFolder(ScenesFolder)) AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
            if (AssetDatabase.IsValidFolder(Gen)) AssetDatabase.DeleteAsset(Gen);
            AssetDatabase.CreateFolder("Assets/_Project", "Generated");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Room;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.None;

            // one lamp above the table, slightly off to the side so balls and cushions throw short soft shadows
            var lightGo = new GameObject("Lamp", typeof(Light));
            var light = lightGo.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.955f, 0.87f);
            light.intensity = 1.55f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.62f;
            lightGo.transform.rotation = Quaternion.Euler(63f, 24f, 0f);

            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.30f, 0.31f, 0.34f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = Save(RoomReflection(), "RoomReflection.asset");
            RenderSettings.reflectionIntensity = 1f;

            var volumeGo = new GameObject("Post", typeof(Volume));
            var volume = volumeGo.GetComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = PostProfile();

            var art = new GameObject("Art", typeof(GameArt)).GetComponent<GameArt>();
            FillArt(art);
            var game = new GameObject("Game", typeof(MatchGame)).GetComponent<MatchGame>();
            game.Art = art;
            game.Cam = camera;

            EditorSceneManager.SaveScene(scene, MainScene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScene, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[KIY] scene built: " + MainScene);
        }

        // ---------------------------------------------------------------- materials

        static void FillArt(GameArt art)
        {
            Texture2D clothTex = Save(ClothTexture(false), "Cloth.asset"), clothNormal = Save(ClothTexture(true), "ClothNormal.asset");
            Texture2D woodTex = Save(WoodTexture(), "Wood.asset");
            Texture2D blob = Save(BlobTexture(), "Blob.asset");
            Texture2D floorTex = Save(FloorTexture(), "FloorGlow.asset");

            art.Cloth = Lit("Cloth", new Color(0.020f, 0.38f, 0.285f), 0.06f, 0f, clothTex, clothNormal, 0.55f);
            art.Cushion = Lit("Cushion", new Color(0.030f, 0.45f, 0.335f), 0.08f, 0f, clothTex, clothNormal, 0.55f);
            art.Wood = Lit("Wood", new Color(0.215f, 0.092f, 0.048f), 0.8f, 0f, woodTex, null, 0f);
            art.WoodDark = Lit("WoodDark", new Color(0.22f, 0.12f, 0.08f), 0.68f, 0f, woodTex, null, 0f);
            art.Brass = Lit("Brass", new Color(0.80f, 0.60f, 0.30f), 0.62f, 1f, null, null, 0f);
            art.PocketLiner = Lit("PocketLiner", new Color(0.012f, 0.010f, 0.009f), 0.2f, 0f, null, null, 0f);
            art.PocketHole = Unlit("PocketHole", Color.white, Save(HoleTexture(), "Hole.asset"));
            art.Gold = Glow("Gold", new Color(0.95f, 0.60f, 0.20f), 0.45f, 0.35f, new Color(0.52f, 0.27f, 0.05f));
            art.Pearl = Glow("Pearl", new Color(0.92f, 0.90f, 0.84f), 0.8f, 0f, new Color(0.30f, 0.30f, 0.28f));
            art.ClothShade = Overlay("ClothShade", Save(ShadeTexture(), "ClothShade.asset"), CompareFunction.LessEqual);
            art.Floor = Unlit("Floor", Color.white, floorTex);

            art.BlobShadow = Overlay("BlobShadow", blob, CompareFunction.LessEqual);
            art.Overlay = Overlay("Overlay", null, CompareFunction.Always);

            art.CueShaft = Lit("CueShaft", new Color(0.88f, 0.72f, 0.47f), 0.6f, 0f, null, null, 0f);
            art.CueButt = Lit("CueButt", new Color(0.30f, 0.13f, 0.08f), 0.72f, 0f, woodTex, null, 0f);
            art.CueFerrule = Lit("CueFerrule", new Color(0.95f, 0.94f, 0.90f), 0.7f, 0f, null, null, 0f);
            art.CueTip = Lit("CueTip", new Color(0.16f, 0.36f, 0.72f), 0.12f, 0f, null, null, 0f);
            art.CueRing = art.Gold;

            art.Balls = new Material[16];
            for (int i = 0; i < 16; i++)
            {
                string path = $"{BallsFolder}/ball_{i:00}.png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer == null) throw new FileNotFoundException("ball texture missing (run `make balls`): " + path);
                if (importer.anisoLevel != 8 || importer.wrapModeU != TextureWrapMode.Repeat)
                {
                    importer.anisoLevel = 8;
                    importer.wrapModeU = TextureWrapMode.Repeat;
                    importer.wrapModeV = TextureWrapMode.Clamp;
                    importer.filterMode = FilterMode.Trilinear;
                    importer.mipmapEnabled = true;
                    importer.SaveAndReimport();
                }
                art.Balls[i] = Lit("Ball" + i, Color.white, 0.94f, 0f, AssetDatabase.LoadAssetAtPath<Texture2D>(path), null, 0f);
            }

            art.Font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/Fonts/Rubik-Bold.ttf");
            if (art.Font == null) throw new FileNotFoundException("Rubik-Bold.ttf not imported");

            // where the game finds the match server; set KIY_SERVER_URL when building for a phone
            string url = System.Environment.GetEnvironmentVariable("KIY_SERVER_URL");
            if (string.IsNullOrEmpty(url)) url = "ws://127.0.0.1:8787/ws";
            File.WriteAllText(Path.Combine(Application.dataPath, "_Project/Resources/server.txt"), url);
            AssetDatabase.ImportAsset("Assets/_Project/Resources/server.txt");

            // prices, rewards and the cosmetics catalog, as the server has them
            string config = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "shared", "config"));
            foreach (string name in new[] { "catalog.json", "economy.json", "progression.json" })
            {
                File.Copy(Path.Combine(config, name), Path.Combine(Application.dataPath, "_Project/Resources", name), true);
                AssetDatabase.ImportAsset("Assets/_Project/Resources/" + name);
            }
            // KIY_IAP=1 turns on the phone's real store (needs the products set up in Play Console / App Store Connect)
            File.WriteAllText(Path.Combine(Application.dataPath, "_Project/Resources/iap.txt"), System.Environment.GetEnvironmentVariable("KIY_IAP") == "1" ? "1" : "0");
            AssetDatabase.ImportAsset("Assets/_Project/Resources/iap.txt");
            ImportBallSets();
            EnsurePanelSettings();

            string golden = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "shared", "golden", "shots.txt"));
            File.Copy(golden, Path.Combine(Application.dataPath, "_Project/Generated/golden_shots.txt"), true);
            AssetDatabase.ImportAsset(Gen + "/golden_shots.txt");
            art.GoldenShots = AssetDatabase.LoadAssetAtPath<TextAsset>(Gen + "/golden_shots.txt");
        }

        /// <summary>
        /// The UI panel as an asset: created in the editor so Unity attaches its text-shaping data (ICU) to it,
        /// which a panel made at run time does not get.
        /// </summary>
        static void EnsurePanelSettings()
        {
            const string path = "Assets/_Project/Resources/KiyPanel.asset";
            var panel = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(path);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
                AssetDatabase.CreateAsset(panel, path);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>("Assets/_Project/Resources/KiyTheme.tss");
            panel.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(390, 844);
            panel.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            panel.sortingOrder = 10;
            EditorUtility.SetDirty(panel);
        }

        /// <summary>Ball sets in the app (Resources) and the downloaded ones the Editor shows (RemoteArt, tools/content.py).</summary>
        static string[] BallSetFolders()
        {
            var folders = new System.Collections.Generic.List<string>();
            foreach (string f in new[] { "Assets/_Project/Resources/BallSets", "Assets/_Project/RemoteArt/BallSets" })
                if (AssetDatabase.IsValidFolder(f)) folders.Add(f);
            return folders.ToArray();
        }

        /// <summary>Ball sets get the same import settings as the classic set.</summary>
        static void ImportBallSets()
        {
            string[] folders = BallSetFolders();
            if (folders.Length == 0) return;   // FindAssets with no folder would search the whole project
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", folders))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (importer.anisoLevel == 8 && importer.wrapModeU == TextureWrapMode.Repeat) continue;
                importer.anisoLevel = 8;
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Trilinear;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
        }

        static Material Lit(string name, Color color, float smoothness, float metallic, Texture2D map, Texture2D normal, float normalScale)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (map != null) m.SetTexture("_BaseMap", map);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", normalScale);
                m.EnableKeyword("_NORMALMAP");
            }
            AssetDatabase.CreateAsset(m, $"{Gen}/{name}.mat");
            return m;
        }

        /// <summary>Lit material that also glows a little, so trim stays bright whatever it reflects.</summary>
        static Material Glow(string name, Color color, float smoothness, float metallic, Color emission)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.SetColor("_EmissionColor", emission);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            AssetDatabase.CreateAsset(m, $"{Gen}/{name}.mat");
            return m;
        }

        static Material Unlit(string name, Color color, Texture2D map)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
            m.SetColor("_BaseColor", color);
            if (map != null) m.SetTexture("_BaseMap", map);
            AssetDatabase.CreateAsset(m, $"{Gen}/{name}.mat");
            return m;
        }

        static Material Overlay(string name, Texture2D map, CompareFunction zTest)
        {
            var shader = Shader.Find("Kiy/Overlay");
            if (shader == null) throw new FileNotFoundException("shader Kiy/Overlay not found");
            var m = new Material(shader) { name = name };
            if (map != null) m.SetTexture("_MainTex", map);
            m.SetFloat("_ZTest", (float)zTest);
            m.renderQueue = zTest == CompareFunction.Always ? 3100 : 3000;
            AssetDatabase.CreateAsset(m, $"{Gen}/{name}.mat");
            return m;
        }

        static VolumeProfile PostProfile()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, Gen + "/Post.asset");
            var tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);
            var bloom = Add<Bloom>(profile);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.32f);
            bloom.scatter.Override(0.62f);
            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.34f);
            vignette.smoothness.Override(0.55f);
            var colour = Add<ColorAdjustments>(profile);
            colour.contrast.Override(12f);
            colour.saturation.Override(7f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        // ---------------------------------------------------------------- textures (drawn on the CPU)

        static T Save<T>(T asset, string file) where T : Object
        {
            AssetDatabase.CreateAsset(asset, $"{Gen}/{file}");
            return asset;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        /// <summary>Tiling value noise, 0..1.</summary>
        static float Noise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int xa = ((x0 % period) + period) % period, xb = (xa + 1) % period, ya = ((y0 % period) + period) % period, yb = (ya + 1) % period;
            return Mathf.Lerp(Mathf.Lerp(Hash(xa, ya, seed), Hash(xb, ya, seed), fx), Mathf.Lerp(Hash(xa, yb, seed), Hash(xb, yb, seed), fx), fy);
        }

        static float ClothHeight(int x, int y, int size)
        {
            float u = x / (float)size, v = y / (float)size;
            float fibre = Hash(x, y, 1) * 0.55f + Noise(u * 64, v * 64, 64, 2) * 0.3f + Noise(u * 16, v * 16, 16, 3) * 0.15f;
            // a faint woven direction
            return fibre * 0.8f + (Mathf.Sin((x + y) * 1.9f) * 0.5f + 0.5f) * 0.2f;
        }

        static Texture2D ClothTexture(bool normalMap)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, normalMap) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 4, filterMode = FilterMode.Trilinear };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (normalMap)
                    {
                        float dx = ClothHeight((x + 1) % size, y, size) - ClothHeight((x + size - 1) % size, y, size);
                        float dy = ClothHeight(x, (y + 1) % size, size) - ClothHeight(x, (y + size - 1) % size, size);
                        Vector3 n = new Vector3(-dx * 1.4f, -dy * 1.4f, 1f).normalized;
                        px[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                    }
                    else
                    {
                        float h = 0.86f + ClothHeight(x, y, size) * 0.2f;
                        px[y * size + x] = new Color(h, h, h, 1f);
                    }
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Lacquered wood: long grain along V, a few darker figure bands.</summary>
        static Texture2D WoodTexture()
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float warp = Noise(u * 4, v * 2, 4, 11) * 0.35f + Noise(u * 8, v * 3, 8, 12) * 0.12f;
                    float rings = Mathf.Sin((u + warp) * Mathf.PI * 2 * 9f) * 0.5f + 0.5f;
                    float fine = Noise(u * 128, v * 6, 128, 13);
                    float pores = Noise(u * 256, v * 24, 256, 14);
                    float tone = 0.48f + rings * 0.32f + fine * 0.24f - pores * pores * 0.2f;
                    px[y * size + x] = new Color(tone, tone * 0.93f, tone * 0.86f, 1f);
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        static Texture2D BlobTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                    float a = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.25f, 1f, d));
                    tex.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            tex.Apply(true);
            return tex;
        }

        /// <summary>Pocket seen from above: black in the middle, a hint of the leather wall at the rim.</summary>
        static Texture2D HoleTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                    float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, d));
                    Color c = Color.Lerp(new Color(0.002f, 0.002f, 0.003f), new Color(0.055f, 0.042f, 0.034f), rim);
                    tex.SetPixel(x, y, new Color(c.r, c.g, c.b, 1f));
                }
            tex.Apply(true);
            return tex;
        }

        /// <summary>Darkening towards the cushions; white pixels, the alpha does the work.</summary>
        static Texture2D ShadeTexture()
        {
            const int w = 128, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / w * 2 - 1), v = Mathf.Abs((y + 0.5f) / h * 2 - 1);
                    float edge = Mathf.Max(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, u)), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, v)));
                    float round = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) - 0.55f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(edge * 0.30f + round * 0.22f)));
                }
            tex.Apply(true);
            return tex;
        }

        /// <summary>The pool of light the lamp throws on the floor around the table.</summary>
        static Texture2D FloorTexture()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - size / 2f) / (size / 2f), dy = (y + 0.5f - size / 2f) / (size / 2f);
                    float d = Mathf.Sqrt(dx * dx * 2.6f + dy * dy);
                    float glow = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.12f, 0.62f, d));
                    float grain = (Hash(x, y, 21) - 0.5f) * 0.012f;
                    Color c = Color.Lerp(new Color(0.020f, 0.022f, 0.030f), new Color(0.105f, 0.098f, 0.110f), glow);
                    tex.SetPixel(x, y, new Color(c.r + grain, c.g + grain, c.b + grain, 1f));
                }
            tex.Apply(true);
            return tex;
        }

        /// <summary>What the polished balls reflect: a dark room with long bright lamps overhead.</summary>
        static Cubemap RoomReflection()
        {
            const int size = 64;
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, true);
            var faces = new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };
            foreach (var face in faces)
            {
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size * 2 - 1, v = (y + 0.5f) / size * 2 - 1;
                        Color c;
                        if (face == CubemapFace.PositiveY)
                        {
                            // two lamp shades above the table, none straight overhead, so flat lacquer keeps its colour
                            float lamps = 0f;
                            foreach (float centre in new[] { -0.44f, 0.44f })
                                lamps = Mathf.Max(lamps, Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.13f, 0.21f, Mathf.Max(Mathf.Abs(u) * 0.42f, Mathf.Abs(v - centre)))));
                            c = Color.Lerp(new Color(0.05f, 0.05f, 0.06f), new Color(7.5f, 7.0f, 6.2f), lamps);
                        }
                        else if (face == CubemapFace.NegativeY) c = new Color(0.03f, 0.07f, 0.055f);   // the cloth
                        else
                        {
                            float up = Mathf.InverseLerp(1f, -1f, v);                                   // cube faces are stored top row first
                            c = Color.Lerp(new Color(0.035f, 0.035f, 0.045f), new Color(0.20f, 0.18f, 0.17f), up * up);
                        }
                        px[y * size + x] = c;
                    }
                cube.SetPixels(px, face);
            }
            cube.Apply(true);
            return cube;
        }
    }
}
