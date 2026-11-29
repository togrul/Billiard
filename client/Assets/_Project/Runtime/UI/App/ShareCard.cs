using System;
using System.Collections;
using System.IO;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Kiy
{
    /// <summary>
    /// The picture that goes with a shared stroke: a 1080×1350 (4:5) card of the match's last table view with the
    /// result over it (Qələbə / Məğlubiyyət, the two names, accuracy, best run, duration), in the design's tokens and
    /// fonts. It is drawn offscreen by a UI Toolkit panel into a RenderTexture (as Tests/PlayMode/DesignShots does),
    /// read back and written as a PNG to Application.temporaryCachePath/share, where NativeShare hands it to the
    /// phone's share sheet. Any failure gives null, and the share goes out as text and link only.
    /// </summary>
    public static class ShareCard
    {
        public const int Width = 1080, Height = 1350;
        const float FrameW = 360f, FrameH = 450f;   // laid out at 1/3 scale, drawn at 3x
        const float Pad = 24f;

        public sealed class Info
        {
            public bool Won;
            public string Me = "", Opponent = "", Game = "8ball";
            public int Shots, Potted, BestRun;
            public float Seconds;
            // another kind of result (Həftənin zərbəsi): its own title, and three (value, label) pairs for the stats row
            public string Title;
            public string[] Stats;
        }

        /// <summary>Accuracy as the result screen shows it ("82%").</summary>
        public static string Accuracy(Info i) { return (i.Shots > 0 ? Mathf.RoundToInt(100f * i.Potted / i.Shots) : 0) + "%"; }

        public static string Duration(Info i)
        {
            int secs = Mathf.Max(0, Mathf.RoundToInt(i.Seconds));
            return (secs / 60) + ":" + (secs % 60).ToString("00");
        }

        /// <summary>The card's elements at 360×450 (scaled 3x by the panel). <paramref name="table"/> may be null.</summary>
        public static VisualElement Build(Info info, Texture table)
        {
            var root = new VisualElement { name = "share-card", pickingMode = PickingMode.Ignore };
            Kit.Abs(root, 0, 0, FrameW, FrameH);
            root.style.backgroundColor = Tokens.Ink;
            root.style.overflow = Overflow.Hidden;

            // the table, full bleed (the match picture is portrait: its middle fills the card)
            var felt = new VisualElement { name = "table", pickingMode = PickingMode.Ignore };
            Kit.Abs(felt, 0, 0, FrameW, FrameH);
            if (table != null)
            {
                felt.style.backgroundImage = table is RenderTexture rt ? Background.FromRenderTexture(rt) : Background.FromTexture2D(table as Texture2D);
                felt.style.backgroundPositionX = BackgroundPropertyHelper.ConvertScaleModeToBackgroundPosition(ScaleMode.ScaleAndCrop);
                felt.style.backgroundPositionY = BackgroundPropertyHelper.ConvertScaleModeToBackgroundPosition(ScaleMode.ScaleAndCrop);
                felt.style.backgroundRepeat = BackgroundPropertyHelper.ConvertScaleModeToBackgroundRepeat(ScaleMode.ScaleAndCrop);
                felt.style.backgroundSize = BackgroundPropertyHelper.ConvertScaleModeToBackgroundSize(ScaleMode.ScaleAndCrop);
            }
            else felt.style.backgroundImage = new StyleBackground(Kit.Gradient(Tokens.FeltDark, Tokens.Ink, true));
            root.Add(felt);

            // ink rising from the bottom so the text reads; a lighter veil on top for the brand line
            var fade = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(fade, 0, FrameH * 0.38f, FrameW, FrameH * 0.62f);
            fade.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(Tokens.Ink.r, Tokens.Ink.g, Tokens.Ink.b, 0f), Tokens.Ink, true));
            root.Add(fade);
            var veil = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(veil, 0, 0, FrameW, 80);
            veil.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(Tokens.Ink.r, Tokens.Ink.g, Tokens.Ink.b, 0.75f), new Color(Tokens.Ink.r, Tokens.Ink.g, Tokens.Ink.b, 0f), true));
            root.Add(veil);

            // brand and game, top
            Label brand = Kit.Text("KİY", 22, Tokens.GoldHi, Kit.Serif());
            brand.style.letterSpacing = 8f;
            root.Add(Kit.Abs(brand, Pad, 18, 120, 30));
            Label game = Kit.Caps(Prog.GameName(info.Game), Tokens.GoldText, 10f);
            game.style.unityTextAlign = TextAnchor.MiddleRight;
            root.Add(Kit.Abs(game, FrameW - Pad - 180, 18, 180, 30));

            // the result, bottom
            float top = FrameH - 196;
            Label title = Kit.Text(info.Title ?? Loc.T(info.Won ? "Qələbə" : "Məğlubiyyət"), info.Title != null && info.Title.Length > 12 ? 32 : 40, info.Won ? Tokens.GoldHi : Tokens.Ivory, Kit.Serif());
            title.name = "title";
            root.Add(Kit.Abs(title, Pad, top, FrameW - 2 * Pad, 50));
            string names = string.IsNullOrEmpty(info.Opponent) ? info.Me : (string.IsNullOrEmpty(info.Me) ? "" : info.Me + "  ·  ") + "vs " + info.Opponent;
            Label who = Kit.Text(names ?? "", 14, Tokens.Ivory2, Kit.Inter(600));
            who.name = "names";
            who.style.overflow = Overflow.Hidden;
            who.style.textOverflow = TextOverflow.Ellipsis;
            root.Add(Kit.Abs(who, Pad, top + 52, FrameW - 2 * Pad, 20));

            var stats = Kit.Row(Align.FlexStart);
            stats.name = "stats";
            Kit.Abs(stats, Pad, top + 86, FrameW - 2 * Pad, 50);
            stats.style.justifyContent = Justify.SpaceBetween;
            if (info.Stats != null && info.Stats.Length >= 6)
                for (int i = 0; i < 3; i++) stats.Add(Stat(info.Stats[2 * i], info.Stats[2 * i + 1]));
            else
            {
                stats.Add(Stat(Accuracy(info), Loc.T("DƏQİQLİK")));
                stats.Add(Stat(info.BestRun.ToString(), Loc.T("SERİYA")));
                stats.Add(Stat(Duration(info), Loc.T("MÜDDƏT")));
            }
            root.Add(stats);

            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(line, Pad, top + 146, FrameW - 2 * Pad, 1);
            line.style.backgroundColor = Tokens.Hairline2;
            root.Add(line);
            Label cta = Kit.Text(Loc.T("Kiy-də bu zərbəyə bax") + "  ↗", 13, Tokens.GoldText, Kit.Inter(700));
            root.Add(Kit.Abs(cta, Pad, top + 156, FrameW - 2 * Pad, 24));

            // a thin gold edge, like the design's gold cards
            var edge = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(edge, 0, 0, FrameW, FrameH);
            Kit.Border(edge, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.45f));
            root.Add(edge);
            return root;
        }

        static VisualElement Stat(string value, string label)
        {
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.style.width = (FrameW - 2 * Pad) / 3f;
            Label v = Kit.Text(value, 26, Tokens.Ivory, Kit.Inter(800));
            v.style.height = 32;
            v.style.letterSpacing = -2f;
            col.Add(v);
            Label l = Kit.Caps(label, Tokens.TextMuted, 9f);
            l.style.height = 14;
            col.Add(l);
            return col;
        }

        /// <summary>
        /// Draws the card and writes it as a PNG (run as a coroutine; it needs a few frames for the panel to draw).
        /// <paramref name="done"/> gets the file's path, or null when anything failed.
        /// </summary>
        public static IEnumerator Render(Info info, Texture table, Action<string> done)
        {
            RenderTexture rt = null;
            PanelSettings settings = null;
            GameObject host = null;
            string path = null;
            bool ok = true;
            try
            {
                rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "ShareCard" };
                rt.Create();
                // the asset made by the scene builder carries the text-shaping data (as in UiApp)
                PanelSettings asset = Resources.Load<PanelSettings>("KiyPanel");
                settings = asset != null ? Object.Instantiate(asset) : ScriptableObject.CreateInstance<PanelSettings>();
                settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("KiyTheme");
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int((int)FrameW, (int)FrameH);
                settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                settings.match = 0.5f;
                settings.targetTexture = rt;
                settings.clearColor = true;
                settings.colorClearValue = Tokens.Ink;
                host = new GameObject("ShareCard");
                Object.DontDestroyOnLoad(host);
                var doc = host.AddComponent<UIDocument>();
                doc.panelSettings = settings;
                doc.rootVisualElement.Add(Build(info, table));
            }
            catch (Exception e)
            {
                Debug.LogWarning("ShareCard: " + e.Message);
                ok = false;
            }

            // layout, text shaping and the first repaint take a few frames
            if (ok) for (int i = 0; i < 4; i++) yield return null;
            if (ok) yield return new WaitForEndOfFrame();

            if (ok)
            {
                Texture2D tex = null;
                RenderTexture before = RenderTexture.active;
                try
                {
                    RenderTexture.active = rt;
                    tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    tex.Apply();
                    byte[] png = tex.EncodeToPNG();
                    if (png == null || png.Length < 1024) throw new InvalidOperationException("empty picture");
                    string dir = Path.Combine(Application.temporaryCachePath, "share");
                    Directory.CreateDirectory(dir);
                    // one file, written over each time: the cache never grows
                    path = Path.Combine(dir, "kiy-shot.png");
                    File.WriteAllBytes(path, png);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("ShareCard: " + e.Message);
                    path = null;
                }
                finally
                {
                    RenderTexture.active = before;
                    if (tex != null) Object.Destroy(tex);
                }
            }

            if (host != null) Object.Destroy(host);
            if (settings != null) Object.Destroy(settings);
            if (rt != null) { rt.Release(); Object.Destroy(rt); }
            done?.Invoke(path);
        }
    }
}
