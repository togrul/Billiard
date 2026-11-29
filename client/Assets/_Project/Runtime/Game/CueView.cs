using UnityEngine;

namespace Kiy
{
    /// <summary>The cue stick: a lathe mesh in five materials, pointing away from the aim direction.</summary>
    public sealed class CueView
    {
        public const float Length = 1.47f, Pitch = 4f, RestGap = 0.014f, MaxPull = 0.24f;
        readonly Transform _root;
        public Transform Root { get { return _root; } }
        // cue mastery: up to five gold engraving rings along the butt, the higher levels glowing
        readonly GameObject[] _rings = new GameObject[5];
        readonly Material _ringGlow, _ringPlain;

        public CueView(GameArt art, Transform parent)
        {
            _root = new GameObject("Cue").transform;
            _root.SetParent(parent, false);
            Part("Tip", art.CueTip, new Vector2(0f, 0.0058f), new Vector2(0.003f, 0.0064f), new Vector2(0.009f, 0.0065f));
            Part("Ferrule", art.CueFerrule, new Vector2(0.009f, 0.0065f), new Vector2(0.034f, 0.0066f));
            Part("Shaft", art.CueShaft, new Vector2(0.034f, 0.0066f), new Vector2(0.74f, 0.0106f));
            Part("Ring", art.CueRing, new Vector2(0.74f, 0.0110f), new Vector2(0.754f, 0.0110f));
            Part("Butt", art.CueButt, new Vector2(0.754f, 0.0108f), new Vector2(1.36f, 0.0143f));
            Part("Ring2", art.CueRing, new Vector2(1.36f, 0.0147f), new Vector2(1.372f, 0.0147f));
            Part("Cap", art.CueButt, new Vector2(1.372f, 0.0145f), new Vector2(1.455f, 0.0148f), new Vector2(Length, 0.012f));
            _ringPlain = art.CueRing;
            _ringGlow = new Material(art.CueRing) { name = "CueMasteryGlow" };
            if (_ringGlow.HasProperty("_EmissionColor"))
            {
                _ringGlow.EnableKeyword("_EMISSION");
                _ringGlow.SetColor("_EmissionColor", new Color(1f, 0.78f, 0.35f) * 1.6f);
            }
            for (int i = 0; i < _rings.Length; i++)
            {
                // just proud of the butt, spaced from the joint towards the cap
                float at = 0.86f + i * 0.085f, r = 0.0110f + (at - 0.754f) / (1.36f - 0.754f) * 0.0035f + 0.0005f;
                var kit = new MeshKit();
                kit.Lathe(new[] { new Vector2(at, r), new Vector2(at + 0.006f, r) }, 18);
                _rings[i] = MeshKit.Object("Mastery" + (i + 1), _root, kit.Bake("Mastery" + (i + 1)), art.CueRing);
                _rings[i].SetActive(false);
            }
        }

        /// <summary>Shows the cue's mastery: one gold ring a level, glowing from level 4.</summary>
        public void SetMastery(int level)
        {
            for (int i = 0; i < _rings.Length; i++)
            {
                _rings[i].SetActive(i < level);
                var mr = _rings[i].GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = level >= 4 ? _ringGlow : _ringPlain;
            }
        }

        void Part(string name, Material material, params Vector2[] profile)
        {
            var kit = new MeshKit();
            kit.Lathe(profile, 18);
            MeshKit.Object(name, _root, kit.Bake(name), material);
        }

        public void SetVisible(bool visible) { if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible); }

        /// <param name="ball">cue ball centre</param>
        /// <param name="dir">aim direction on the table plane</param>
        /// <param name="gap">distance from the ball surface to the tip</param>
        /// <param name="tipOffset">where on the ball the tip points (x = right, y = up), in metres</param>
        public void Place(Vector3 ball, Vector3 dir, float radius, float gap, Vector2 tipOffset)
        {
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            Quaternion rot = Quaternion.LookRotation(-dir, Vector3.up) * Quaternion.Euler(-Pitch, 0, 0);
            _root.rotation = rot;
            _root.position = ball - dir * (radius + gap) + right * tipOffset.x + Vector3.up * tipOffset.y;
        }
    }
}
