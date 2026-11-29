using System.Collections;
using System.IO;
using Kiy.Design;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Kiy.Tests
{
    /// <summary>
    /// Draws every designed screen at 780×1688 (2× the 390×844 frame) into logs/ui/<Screen>.png, so
    /// tools/design/compare.py can lay it next to the designer's reference and measure the difference.
    /// </summary>
    public class DesignShots
    {
        static readonly string[] Screens = { "Splash", "Lobbi", "Rejimler", "VS", "Oyun", "OyunKlub", "Netice", "Liqalar", "Turnirler", "Magaza", "KiyDetal", "KlubPass", "ProfilOtagi", "GununZerbesi", "Dostlar", "Ayarlar" };

        [UnityTest]
        public IEnumerator Every_designed_screen_builds_and_renders()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "logs", "ui"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(780, 1688, 24, RenderTextureFormat.ARGB32);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("KiyTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(390, 844);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.black;

            var go = new GameObject("DesignShots");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            yield return null;

            foreach (string screen in Screens)
            {
                DesignView view = DesignView.Load(screen);
                doc.rootVisualElement.Clear();
                doc.rootVisualElement.Add(view.Root);
                for (int i = 0; i < 4; i++) yield return null;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, screen + ".png"), tex.EncodeToPNG());
                Object.Destroy(tex);
                Assert.Greater(view.Root.childCount, 0, screen);
            }
            Object.Destroy(go);
            rt.Release();
        }
    }
}
