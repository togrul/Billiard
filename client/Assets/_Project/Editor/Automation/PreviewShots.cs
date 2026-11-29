using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kiy.EditorTools
{
    /// <summary>
    /// Renders the table to logs/shots/*.png without entering play mode, so the look can be
    /// reviewed from the command line. The HUD is an overlay canvas and is not part of these shots.
    /// </summary>
    public static class PreviewShots
    {
        public static void Render()
        {
            EditorSceneManager.OpenScene(SceneBuilder.MainScene, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<MatchGame>();
            game.BuildWorld();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "logs", "shots"));
            Directory.CreateDirectory(dir);

            Shoot(game, 1080, 2340, Path.Combine(dir, "table.png"), null);   // first render only warms the textures up
            Shoot(game, 1080, 2340, Path.Combine(dir, "table.png"), null);
            // close-ups: the rack, and a corner pocket
            Shoot(game, 1080, 1080, Path.Combine(dir, "rack.png"), new Vector3(0f, 1.0f, 0.52f));
            Shoot(game, 1080, 1080, Path.Combine(dir, "corner.png"), new Vector3(0.36f, 0.8f, -0.8f));
            Shoot(game, 1080, 1080, Path.Combine(dir, "cue.png"), new Vector3(0f, 0.9f, -0.56f));
            Debug.Log("[KIY] shots written to " + dir);
        }

        static void Shoot(MatchGame game, int width, int height, string file, Vector3? closeUp)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            Camera cam = game.Cam;
            cam.targetTexture = rt;
            cam.ResetAspect();
            game.FitCamera();
            if (closeUp.HasValue)
            {
                cam.transform.position = closeUp.Value;
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = closeUp.Value.y + 1f;
            }
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(file, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            rt.Release();
        }
    }
}
