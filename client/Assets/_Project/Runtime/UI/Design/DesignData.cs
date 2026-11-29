using System;
using System.Globalization;
using UnityEngine;

namespace Kiy.Design
{
    // The shape of Resources/Design/<Screen>.json, written by tools/design/convert.mjs.

    [Serializable]
    public sealed class DRect { public float x, y, w, h; }

    [Serializable]
    public sealed class DFont
    {
        public string family, color, align, shadow;
        public float weight, size, ls;
        public bool italic, upper, strike, underline;
    }

    [Serializable]
    public sealed class DNode
    {
        public int id, parent;
        public string tag, cls, kind, bake, img, href, label, text, alt, bg, placeholder, placeholderColor;
        public float x, y, w, h, opacity, padLeft;
        public bool clip, deco;
        public float[] bw, br;
        public string[] bc;
        public DRect imgRect;
        public DFont font;

        public float Opacity { get { return opacity <= 0f ? 1f : opacity; } }   // the converter writes it only when below 1
        public bool HasClass(string c) { return cls != null && (" " + cls + " ").Contains(" " + c + " "); }
    }

    [Serializable]
    public sealed class DTree
    {
        public string screen, title;
        public float w, h, scale;
        public DNode[] nodes;
    }

    public static class CssColor
    {
        /// <summary>"rgb(7, 7, 8)", "rgba(255, 236, 200, 0.07)" or "#RRGGBB" → Color; anything else → clear.</summary>
        public static Color Parse(string css)
        {
            if (string.IsNullOrEmpty(css)) return Color.clear;
            css = css.Trim();
            if (css[0] == '#')
            {
                Color c;
                return ColorUtility.TryParseHtmlString(css, out c) ? c : Color.clear;
            }
            int open = css.IndexOf('('), close = css.LastIndexOf(')');
            if (open < 0 || close < open) return Color.clear;
            string[] p = css.Substring(open + 1, close - open - 1).Replace("/", ",").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 3) return Color.clear;
            float r = F(p[0]) / 255f, g = F(p[1]) / 255f, b = F(p[2]) / 255f, a = p.Length > 3 ? F(p[3]) : 1f;
            return new Color(r, g, b, a);
        }

        static float F(string s)
        {
            bool percent = s.EndsWith("%");
            float v = float.Parse(percent ? s.TrimEnd('%') : s, CultureInfo.InvariantCulture);
            return percent ? v / 100f : v;
        }
    }
}
