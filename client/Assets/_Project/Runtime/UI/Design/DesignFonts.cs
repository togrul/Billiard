using System.Collections.Generic;
using UnityEngine;

namespace Kiy.Design
{
    /// <summary>The design's two families (Resources/Fonts): Inter 400–800 and Playfair Display 600/700, upright and italic.</summary>
    public static class DesignFonts
    {
        static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>();

        public static Font Get(string family, float weight, bool italic)
        {
            string file;
            if (family != null && family.StartsWith("Satoshi"))
                file = "SatoshiAZ-" + (weight >= 850 ? "Black" : "Bold");   // the match scoreboard's face (has ə)
            else if (family != null && family.StartsWith("Playfair"))
                file = "PlayfairDisplay-" + (weight >= 650 ? "Bold" : "SemiBold") + (italic ? "Italic" : "");
            else
                file = "Inter-" + (weight >= 750 ? "ExtraBold" : weight >= 650 ? "Bold" : weight >= 550 ? "SemiBold" : weight >= 450 ? "Medium" : "Regular");
            Font f;
            if (!Cache.TryGetValue(file, out f))
            {
                f = Resources.Load<Font>("Fonts/" + file);
                Cache[file] = f;
            }
            return f;
        }
    }
}
