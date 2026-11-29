using UnityEditor;
using UnityEngine;

namespace Kiy.EditorTools
{
    /// <summary>
    /// Import settings for the baked design pictures and the item art (Resources/Design, Resources/DesignArt): crisp,
    /// no mip maps, full quality on the phone, and kept at their own size (a power-of-two resize would squeeze a
    /// 720 x 400 table render square).
    /// </summary>
    public sealed class DesignImport : AssetPostprocessor
    {
        // a new number re-imports every picture with these settings
        public override uint GetVersion() { return 4; }

        void OnPreprocessTexture()
        {
            if (assetPath.Contains("/Resources/Table3D/")) { Table3D((TextureImporter)assetImporter); return; }
            if (!assetPath.Contains("/Resources/Design/") && !assetPath.Contains("/Resources/DesignArt/") && !assetPath.Contains("/Resources/AnimatedArt/")) return;
            var t = (TextureImporter)assetImporter;
            t.textureType = TextureImporterType.Default;
            t.mipmapEnabled = false;
            t.alphaIsTransparency = true;
            t.sRGBTexture = true;
            t.npotScale = TextureImporterNPOTScale.None;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        /// <summary>
        /// The table's materials from the designer's 3D scenes (tools/design/table3d.py): tiling textures with mip maps,
        /// "*_n" as normal maps, the corner ornament as a transparent picture that does not tile.
        /// </summary>
        static void Table3D(TextureImporter t)
        {
            bool normal = t.assetPath.EndsWith("_n.png");
            bool ornament = t.assetPath.EndsWith("ornament.png");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.mipmapEnabled = true;
            t.sRGBTexture = !normal;
            t.alphaIsTransparency = ornament;
            t.npotScale = TextureImporterNPOTScale.None;
            t.wrapMode = ornament ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
