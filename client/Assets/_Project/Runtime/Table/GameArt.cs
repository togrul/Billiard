using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Every material and font the game uses. Filled in by the editor script that generates the scene,
    /// so the shaders ship in the build. Later this is where a player's table, cue and ball skins plug in.
    /// </summary>
    public sealed class GameArt : MonoBehaviour
    {
        public Material Cloth, Cushion, Wood, WoodDark, Brass, PocketHole, PocketLiner, Floor;
        public Material BlobShadow, Overlay, ClothShade, Gold, Pearl;
        public Material CueShaft, CueButt, CueFerrule, CueTip, CueRing;
        public Material[] Balls;
        public Font Font;
        public TextAsset GoldenShots;
    }
}
