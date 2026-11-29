using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Kiy.Tests
{
    /// <summary>
    /// Draws the in-game look of every store item that has a designer picture, the way the game draws it, into
    /// logs/art/unity/, so tools/design/art_check.py can lay it next to the picture and measure how far apart they are
    /// (make art-check):
    ///   table_x.png         the match scene's table wearing the item (top-down camera, balls and cue hidden) + corners in meta
    ///   cue_x.b/.g.png      the 3D cue lying flat under the scene's lamp, on black and on grey (the two give its alpha)
    ///   balls_x-NN.b/.g.png each of the set's 16 balls, number towards the camera
    ///   frame_x.b/.g.png    the store's framed avatar (StorePages.FramedAvatar), the avatar disc the card's size
    /// Only runs from tools/unity.sh art (it is skipped unless KIY_ART_SHOTS=1).
    /// </summary>
    public class ArtShots
    {
        const int Layer = 31;
        static readonly Color Black = Color.black, Grey = new Color(0.5f, 0.5f, 0.5f, 1f);

        static string Dir { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "logs", "art", "unity")); } }

        [UnityTest]
        public IEnumerator Every_item_look_renders()
        {
            if (System.Environment.GetEnvironmentVariable("KIY_ART_SHOTS") != "1") { Assert.Ignore("make art-check only"); yield break; }
#if UNITY_EDITOR
            if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
            Directory.CreateDirectory(Dir);
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Main.unity", new LoadSceneParameters(LoadSceneMode.Single));
            for (int i = 0; i < 10; i++) yield return null;

            var game = Object.FindFirstObjectByType<MatchGame>();
            Assert.NotNull(game, "Main scene has no MatchGame (run ./tools/unity.sh scene)");
            const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
            var looks = (Looks)typeof(MatchGame).GetField("_looks", F).GetValue(game);
            var world = (Transform)typeof(MatchGame).GetField("_world", F).GetValue(game);
            var cue = (CueView)typeof(MatchGame).GetField("_cue", F).GetValue(game);
            Assert.NotNull(looks); Assert.NotNull(world); Assert.NotNull(cue);
            game.enabled = false;   // no Update: nothing puts the player's own looks back between our renders

            var meta = new StringBuilder("{\n");
            int count = 0;
            // a studio shot is a small picture of one object: the screen's vignette would darken its ends
            Vignette vignette = null;
            var volume = Object.FindFirstObjectByType<Volume>();
            if (volume != null && volume.sharedProfile != null) volume.sharedProfile.TryGet(out vignette);
            foreach (CatalogEntry e in Catalog.Items)
            {
                if (vignette != null) vignette.active = e.type == "table";
                bool done = true;
                switch (e.type)
                {
                    case "table": TableShot(game, looks, world, e, meta); break;
                    case "cue": CueShot(game, looks, cue, e); break;
                    case "ball_set": BallShots(game, looks, e); break;
                    default: done = false; break;
                }
                if (done) count++;
            }
            if (vignette != null) vignette.active = true;

            // frames: the store's framed avatar, drawn by UI Toolkit into a texture (as DesignShots does)
            var frames = new List<CatalogEntry>();
            foreach (CatalogEntry e in Catalog.Items) if (e.type == "avatar_frame") frames.Add(e);
            const int S = 400;
            var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("KiyTheme");
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 1f;
            settings.targetTexture = rt;
            settings.clearColor = true;
            var go = new GameObject("ArtShots");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            yield return null;
            foreach (CatalogEntry e in frames)
            {
                // the card's avatar is the frame picture's width less the 24 px of room each side and the ring's 4 px
                // padding, both CSS px at 2× (cosmetics.mjs): 248 → 136
                Texture2D ring = ArtLoader.Load("DesignArt/" + e.id);
                float inner = ring != null ? ring.width - 112 : 136;
                float d = inner / 0.9f;
                foreach (bool grey in new[] { false, true })
                {
                    settings.colorClearValue = grey ? Grey : Black;
                    doc.rootVisualElement.Clear();
                    VisualElement av = StorePages.FramedAvatar("T", d, e.id, new Color(0.118f, 0.227f, 0.416f), null);
                    Kit.Abs(av, (S - d) / 2f, (S - d) / 2f);
                    doc.rootVisualElement.Add(av);
                    for (int i = 0; i < 4; i++) yield return null;
                    Save(rt, e.id + (grey ? ".g" : ".b"));
                }
                meta.AppendFormat("  \"{0}\": {{\"inner\": {1}, \"centre\": [{2}, {2}]}},\n", e.id, inner, S / 2);
                count++;
            }
            Object.Destroy(go);
            rt.Release();

            meta.Append("  \"_count\": " + count + "\n}\n");
            File.WriteAllText(Path.Combine(Dir, "meta.json"), meta.ToString());
            Debug.Log("[KIY] art shots: " + count + " items → " + Dir);
#else
            yield break;
#endif
        }

        // ---------------------------------------------------------------- table

        static void TableShot(MatchGame game, Looks looks, Transform world, CatalogEntry e, StringBuilder meta)
        {
            Transform table = world.Find("Table");
            foreach (Renderer r in world.GetComponentsInChildren<Renderer>(true))
                if (table == null || !r.transform.IsChildOf(table)) r.enabled = false;
            looks.Table(e.id);
            const int W = 800, H = 1500;
            Camera cam = game.Cam;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.ResetAspect();
            game.FitCamera();
            cam.Render();
            Save(rt, e.id);
            // the rail's outer corners in the picture (x right, y down), at the rail's top
            float ox = looks.ClothHalf.x + TableBuilder.RailWidth, oy = looks.ClothHalf.y + TableBuilder.RailWidth;
            meta.AppendFormat("  \"{0}\": {{\"corners\": [", e.id);
            int k = 0;
            foreach (var c in new[] { new Vector3(-ox, TableBuilder.RailHeight, oy), new Vector3(ox, TableBuilder.RailHeight, oy), new Vector3(ox, TableBuilder.RailHeight, -oy), new Vector3(-ox, TableBuilder.RailHeight, -oy) })
            {
                Vector3 p = cam.WorldToScreenPoint(c);
                meta.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0}[{1:0.0}, {2:0.0}]", k++ > 0 ? ", " : "", p.x, H - p.y);
            }
            meta.Append("]},\n");
            cam.targetTexture = null;
            rt.Release();
        }

        // ---------------------------------------------------------------- cue and balls: a studio far from the table, same lamp

        static readonly Vector3 Studio = new Vector3(40f, 0f, 0f);

        static void CueShot(MatchGame game, Looks looks, CueView cue, CatalogEntry e)
        {
            looks.Cue(e.id);
            Transform root = cue.Root;
            bool was = root.gameObject.activeSelf;
            Vector3 pos = root.position; Quaternion rot = root.rotation;
            var layers = SetLayer(root.gameObject, Layer);
            root.gameObject.SetActive(true);
            // the lathe runs along local +z from the tip: lay it along world +x, tip left, centred in the studio
            root.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            root.position = Studio - Vector3.right * (CueView.Length / 2f);
            // 1600 px over 1.5 m; 48 px high
            StudioShot(game.Cam, 1600, 48, 0.75f, e.id);
            RestoreLayers(layers);
            root.position = pos; root.rotation = rot;
            root.gameObject.SetActive(was);
        }

        static void BallShots(MatchGame game, Looks looks, CatalogEntry e)
        {
            looks.Balls(e.id);
            const float R = 0.05f;   // any size: the camera frames it
            var kit = new MeshKit();
            kit.Sphere(R, 72, 40);
            Mesh mesh = kit.Bake("ArtBall");
            for (int n = 0; n < 16; n++)
            {
                GameObject ball = MeshKit.Object("ArtBall", null, mesh, game.Art.Balls[n], false);
                ball.layer = Layer;
                ball.transform.position = Studio;
                // the number's disc is on the sphere's ±x: turn +x up, towards the camera, the number upright
                ball.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 90f);
                StudioShot(game.Cam, 160, 160, R, e.id + "-" + n.ToString("00"));
                Object.DestroyImmediate(ball);
            }
        }

        /// <summary>Straight down on the studio with the game's own camera (its post-processing), on black and on grey.</summary>
        static void StudioShot(Camera cam, int w, int h, float halfWidth, string name)
        {
            Vector3 pos = cam.transform.position; Quaternion rot = cam.transform.rotation;
            bool ortho = cam.orthographic; float size = cam.orthographicSize, near = cam.nearClipPlane, far = cam.farClipPlane;
            int mask = cam.cullingMask; CameraClearFlags clear = cam.clearFlags; Color bg = cam.backgroundColor;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.ResetAspect();
            cam.orthographic = true;
            cam.orthographicSize = halfWidth * h / w;
            cam.transform.SetPositionAndRotation(Studio + Vector3.up * 2f, Quaternion.Euler(90f, 0f, 0f));
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 4f;
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            foreach (bool grey in new[] { false, true })
            {
                cam.backgroundColor = grey ? Grey : Black;
                cam.Render();
                Save(rt, name + (grey ? ".g" : ".b"));
            }
            cam.targetTexture = null;
            rt.Release();
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.orthographic = ortho; cam.orthographicSize = size; cam.nearClipPlane = near; cam.farClipPlane = far;
            cam.cullingMask = mask; cam.clearFlags = clear; cam.backgroundColor = bg;
            cam.ResetAspect();
        }

        static List<KeyValuePair<GameObject, int>> SetLayer(GameObject root, int layer)
        {
            var was = new List<KeyValuePair<GameObject, int>>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                was.Add(new KeyValuePair<GameObject, int>(t.gameObject, t.gameObject.layer));
                t.gameObject.layer = layer;
            }
            return was;
        }

        static void RestoreLayers(List<KeyValuePair<GameObject, int>> was) { foreach (var kv in was) kv.Key.layer = kv.Value; }

        static void Save(RenderTexture rt, string name)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
