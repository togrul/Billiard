using System.IO;
using UnityEditor;
using UnityEngine;

namespace Kiy.EditorTools
{
    /// <summary>
    /// Import settings for the baked design pictures and the item art (Resources/Design, DesignArt, AnimatedArt, and
    /// the same folders under RemoteArt, the pictures the phone downloads; the Editor shows them from there): crisp, no
    /// mip maps, kept at their own size (a power-of-two resize would squeeze a 720 x 400 table render square).
    ///
    /// Size on the phone (tools/content.py measure): ASTC 4x4 (8 bits a pixel) for everything small and for item art;
    /// the big baked screen pictures (a backdrop, a soft panel, a glow: <see cref="BigPicture"/> pixels or more) are
    /// ASTC 6x6 (3.6 bits), where the 6-pixel blocks are invisible. No picture keeps a CPU copy (not readable).
    /// </summary>
    public sealed class DesignImport : AssetPostprocessor
    {
        /// <summary>A baked screen picture this large (in pixels) is compressed as ASTC 6x6.</summary>
        public const int BigPicture = 512 * 512;

        // a new number re-imports every picture with these settings
        public override uint GetVersion() { return 5; }

        static bool In(string path, string folder) { return path.Contains("/Resources/" + folder + "/") || path.Contains("/RemoteArt/" + folder + "/"); }

        void OnPreprocessTexture()
        {
            if (In(assetPath, "Table3D")) { Table3D((TextureImporter)assetImporter); return; }
            bool screen = assetPath.Contains("/Resources/Design/");
            if (!screen && !In(assetPath, "DesignArt") && !In(assetPath, "AnimatedArt")) return;
            var t = (TextureImporter)assetImporter;
            t.textureType = TextureImporterType.Default;
            t.mipmapEnabled = false;
            t.isReadable = false;
            t.alphaIsTransparency = true;
            t.sRGBTexture = true;
            t.npotScale = TextureImporterNPOTScale.None;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            Vector2Int size = PngSize(assetPath);
            Phone(t, screen && size.x * size.y >= BigPicture ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_4x4);
        }

        /// <summary>
        /// The table's materials from the designer's 3D scenes (tools/design/table3d.py): tiling textures with mip maps,
        /// "*_n" as normal maps, the corner ornament as a transparent picture that does not tile. Felt and wood grain
        /// are ASTC 6x6 on the phone; the normal map keeps 4x4 (its noise is the felt's whole look).
        /// </summary>
        static void Table3D(TextureImporter t)
        {
            bool normal = t.assetPath.EndsWith("_n.png");
            bool ornament = t.assetPath.EndsWith("ornament.png");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.mipmapEnabled = true;
            t.isReadable = false;
            t.sRGBTexture = !normal;
            t.alphaIsTransparency = ornament;
            t.npotScale = TextureImporterNPOTScale.None;
            t.wrapMode = ornament ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            Phone(t, normal || ornament ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6);
        }

        /// <summary>The same explicit format on iOS and Android (no guessing from the quality setting).</summary>
        static void Phone(TextureImporter t, TextureImporterFormat format)
        {
            foreach (string platform in new[] { "iPhone", "Android" })
            {
                TextureImporterPlatformSettings s = t.GetPlatformTextureSettings(platform);
                s.overridden = true;
                s.maxTextureSize = 2048;
                s.format = format;
                s.compressionQuality = 50;
                t.SetPlatformTextureSettings(s);
            }
        }

        /// <summary>A PNG's width and height from its header (the importer has not read the picture yet); 0 × 0 otherwise.</summary>
        static Vector2Int PngSize(string assetPath)
        {
            try
            {
                using (var f = File.OpenRead(assetPath))
                {
                    var head = new byte[24];
                    if (f.Read(head, 0, 24) < 24 || head[0] != 0x89 || head[1] != 0x50) return Vector2Int.zero;
                    int w = (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
                    int h = (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
                    return new Vector2Int(w, h);
                }
            }
            catch (IOException) { return Vector2Int.zero; }
        }
    }
}
