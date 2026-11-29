using System.Collections.Generic;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Puts cosmetics on the scene (kiy-cosmetics-handoff §3): the table's felt, rails, pocket rings and sights
    /// (TableSkin), the cue in the designer's own drawing (CueSkin), the ball set's textures and finish (BallSetSkin).
    /// Only looks change; the physics never reads any of this.
    /// </summary>
    public sealed class Looks
    {
        readonly GameArt _art;
        readonly Texture[] _classicBalls;
        readonly Texture _clothMap, _woodMap;
        readonly Vector4 _clothSt, _woodSt;
        readonly Material _pocketRing, _cueSkin;
        readonly Dictionary<Renderer, Material> _cueParts = new Dictionary<Renderer, Material>();
        string _table, _balls, _cue;

        /// <summary>Half size of the cloth (metres), so a drawn felt (pattern, emblem) covers it exactly once.</summary>
        public Vector2 ClothHalf = new Vector2(0.5f, 0.96f);

        public Looks(GameArt art)
        {
            _art = art;
            RemoteArt.Updated += Arrived;   // a felt, ball set or cue skin that was still downloading
            // work on copies so the material assets are never changed (in the Editor they would stay changed)
            art.Cloth = new Material(art.Cloth); art.Cushion = new Material(art.Cushion); art.Wood = new Material(art.Wood); art.Gold = new Material(art.Gold);
            art.Pearl = new Material(art.Pearl);
            art.CueShaft = new Material(art.CueShaft); art.CueButt = new Material(art.CueButt); art.CueRing = new Material(art.CueRing);
            _clothMap = art.Cloth.GetTexture("_BaseMap");
            _clothSt = art.Cloth.GetVector("_BaseMap_ST");
            _woodMap = art.Wood.GetTexture("_BaseMap");
            _woodSt = art.Wood.GetVector("_BaseMap_ST");
            _pocketRing = new Material(art.Gold) { name = "PocketRing" };
            _cueSkin = new Material(art.CueShaft) { name = "CueSkin" };
            // the scene holds 16 ball materials; snooker needs 22: the extra ones start as copies of a red
            int scene = art.Balls.Length;
            if (scene < Kiy.Core.SnookerRules.BallCount) System.Array.Resize(ref art.Balls, Kiy.Core.SnookerRules.BallCount);
            _classicBalls = new Texture[art.Balls.Length];
            for (int i = 0; i < art.Balls.Length; i++)
            {
                art.Balls[i] = new Material(art.Balls[i < scene ? i : 1]);
                _classicBalls[i] = art.Balls[i].GetTexture("_BaseMap");
            }
        }

        // ---------------------------------------------------------------- table
        //
        // Every value here comes from the designer's 3D source, docs/design/kiy-cosmetics-handoff/scene3d/table.html
        // (CFG and its materials), which renders every 3D picture of the kit; the textures are the scene's own
        // (tools/design/table3d.py → Resources/Table3D). three.js roughness r is Unity smoothness 1 − r.

        // CFG[id].felt: the cloth colours the designer tuned for 3D (the catalog swatches are for 2D cards)
        static readonly Dictionary<string, string> Felt3D = new Dictionary<string, string>
        {
            { "table_klassik_zumrud", "#2f7a62" }, { "table_turnir_mavisi", "#3f7fc0" }, { "table_gece_mavisi", "#26508f" },
            { "table_bordo_klub", "#8a2a36" }, { "table_qum_sehrasi", "#b8935c" }, { "table_xezer", "#1a7686" },
            { "table_qrafit", "#3c3c44" }, { "table_benovseyi_mexmer", "#55307f" }, { "table_mermer_saray", "#295e4a" },
            { "table_neon_gece", "#231c55" }, { "table_xalca_sarayi", "#7a2030" }, { "table_qizil_dovr", "#155240" },
            { "table_semeni", "#3a6a34" },
        };

        // Unity lights the scene a little stronger than the designer's ACES render: textures and colours are scaled
        // down by these to land on the rendered picture (design 05b)
        // felt_g is light grey (about 0.8): its tint is taken down a little; at 0.62 every cloth came out about 1.5×
        // darker than its picture, and a light one (Qum Səhrası's sand) muddy brown (make art-check)
        const float FeltGrey = 0.74f, WoodLight = 0.64f;

        struct Surface { public Color Colour; public float Smooth, Metal; public Color Glow; public Surface(string hex, float s, float m) { Colour = Catalog.Hex(hex); Smooth = s; Metal = m; Glow = Color.black; } }

        /// <summary>The rail's wood texture in Resources/Table3D (railMat in table.html), or null for a plain material.</summary>
        static string RailTexture(string rail)
        {
            switch (rail)
            {
                // walnut as table.html draws it (the store picture); it was the match scene's greyed club wood
                // (wood_club), a near-black rail beside the card's warm walnut
                case "walnut": case "walnut_brass": return "wood_walnut";
                case "light_oak": return "wood_oak";
                case "white_oak": return "wood_whiteoak";
                case "mahogany": return "wood_mahogany";
                case "ebony": return "wood_ebony";
                case "white_marble": return "marble_white";
                default: return null;
            }
        }

        // railMat: wood is clearcoated (roughness .4, clearcoat .6); the plain ones as written there
        static Surface Rail(string id)
        {
            switch (id)
            {
                case "black_lacquer": return new Surface("#18181b", 0.9f, 0f);
                case "matte_black": return new Surface("#1a1a1d", 0.15f, 0f);
                case "black_neon_edge": return new Surface("#0f0f16", 0.85f, 0f);
                case "engraved_gold": return new Surface("#d4a24c", 0.72f, 1f);
                case "white_marble": return new Surface("#ffffff", 0.88f, 0f);
                default: return new Surface("#ffffff", 0.66f, 0f);   // a wood texture
            }
        }

        // ringCol: brass, chrome, black, rose; neon glows (the match scene's brass is the darker #6a5230)
        static Surface Ring(string id)
        {
            switch (id)
            {
                case "chrome": return new Surface("#d6dce4", 0.75f, 0.6f);
                case "black": return new Surface("#121214", 0.6f, 0.3f);
                case "rose_gold": return new Surface("#e0a890", 0.6f, 0.5f);
                case "neon": { var s = new Surface("#5ff0ff", 0.8f, 0f); s.Glow = new Color(0.37f, 0.94f, 1f); return s; }
                default: return new Surface("#6a5230", 0.4f, 0.35f);
            }
        }

        static void Put(Material m, Surface s, Color? glow = null)
        {
            m.SetColor("_BaseColor", s.Colour);
            m.SetFloat("_Smoothness", s.Smooth);
            m.SetFloat("_Metallic", s.Metal);
            Color g = glow ?? s.Glow;
            if (m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", g);
                if (g.maxColorComponent > 0.01f) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            }
        }

        // ---------------------------------------------------------------- pictures from the server
        //
        // A table's drawn felt and rail wood, a ball set and a cue skin may not be on the phone yet (ArtLoader): the
        // look is put together without it (the tinted felt, the plain wood, the classic balls, the plain cue) and put
        // on again when the picture arrives.

        readonly HashSet<string> _waiting = new HashSet<string>();
        string _wantTable, _wantBalls, _wantCue;

        Texture2D Pic(string path)
        {
            Texture2D t = ArtLoader.Load(path);
            if (t == null && RemoteArt.Knows(path)) _waiting.Add(path);
            return t;
        }

        void Arrived(string path, Texture2D before, Texture2D now, bool placeholder)
        {
            if (!_waiting.Remove(path)) return;
            if (path.StartsWith("Felts/") || path.StartsWith("Table3D/")) { _table = null; if (_wantTable != null) Table(_wantTable); }
            else if (path.StartsWith("BallSets/")) { _balls = null; if (_wantBalls != null) Balls(_wantBalls); }
            else if (path.StartsWith("CueSkins/")) { _cue = null; if (_wantCue != null) Cue(_wantCue); }
        }

        Texture2D Table3D(string name) { return string.IsNullOrEmpty(name) ? null : Pic("Table3D/" + name); }

        public void Table(string id)
        {
            _wantTable = id;
            CatalogEntry e = Catalog.Get(id) ?? Catalog.Get(Catalog.DefaultFor("table"));
            // the pocket irons share the inlay's material in the built table: give them their own ring material
            // (every time: the table may be built after the first call)
            GameObject irons = GameObject.Find("PocketIrons");
            if (irons != null) irons.GetComponent<Renderer>().sharedMaterial = _pocketRing;
            if (e == null || e.id == _table) return;
            _table = e.id;

            // felt: the designer's grey felt (felt_g, normal felt_n) tinted with the 3D colour; three.js repeats it
            // 3 × 6 over a 1.39 × 2.66 m bed, about 2.2 times a metre, our table is 0.724 of theirs → 3 a metre,
            // and the cloth's planar UVs run 5 a metre
            // every table, the house one too, is the designer's grey cloth tinted with its colour (table.html:
            // felt_g × felt), else sand, blue and bordo cloths all came out green. The house table used to wear the
            // already green felt_a tinted with table.html's green: green twice, a cloth near black-green, darker than
            // both its store picture and the match screen's design (make art-check)
            string hex;
            Color felt = Catalog.Hex(Felt3D.TryGetValue(e.id, out hex) ? hex : e.felt) * FeltGrey;
            felt.a = 1f;
            Texture2D feltMap = Table3D("felt_g") ?? Table3D("felt_a"), feltNormal = Table3D("felt_n");
            Vector4 feltSt = new Vector4(0.61f, 0.61f, 0f, 0f);
            // a felt with a pattern or a centre emblem wears the designer's drawn cloth, once across the table
            Texture drawn = !string.IsNullOrEmpty(e.feltPattern) || !string.IsNullOrEmpty(e.emblem) ? Felt(e.id) : null;
            if (drawn != null)
            {
                _art.Cloth.SetTexture("_BaseMap", drawn);
                _art.Cloth.SetColor("_BaseColor", new Color(0.78f, 0.78f, 0.78f, 1f));
                // planar UVs are world metres × 5 (TableBuilder): one copy over the cloth, centred
                _art.Cloth.SetVector("_BaseMap_ST", new Vector4(1f / (10f * ClothHalf.x), 1f / (10f * ClothHalf.y), 0.5f, 0.5f));
            }
            else if (feltMap != null)
            {
                _art.Cloth.SetTexture("_BaseMap", feltMap);
                _art.Cloth.SetVector("_BaseMap_ST", feltSt);
                _art.Cloth.SetColor("_BaseColor", felt);
            }
            else
            {
                _art.Cloth.SetTexture("_BaseMap", _clothMap);
                _art.Cloth.SetVector("_BaseMap_ST", _clothSt);
                _art.Cloth.SetColor("_BaseColor", felt);
            }
            _art.Cloth.SetFloat("_Smoothness", 0.05f);   // roughness .95
            if (feltNormal != null)
            {
                _art.Cloth.SetTexture("_BumpMap", feltNormal);
                _art.Cloth.SetFloat("_BumpScale", 0.35f);
                _art.Cushion.SetTexture("_BumpMap", feltNormal);
                _art.Cushion.SetFloat("_BumpScale", 0.35f);
            }
            // cushions: the same felt × 0.8
            if (feltMap != null) { _art.Cushion.SetTexture("_BaseMap", feltMap); _art.Cushion.SetVector("_BaseMap_ST", feltSt); }
            _art.Cushion.SetColor("_BaseColor", new Color(felt.r * 0.8f, felt.g * 0.8f, felt.b * 0.8f, 1f));
            _art.Cushion.SetFloat("_Smoothness", 0.1f);

            // rails: the wood texture (1 repeat a designer metre along and across → 1.38 a metre here; rail UVs run 2.2)
            bool neon = e.rail == "black_neon_edge";
            Surface rail = Rail(e.rail);
            Put(_art.Wood, rail);
            Texture2D wood = Table3D(RailTexture(e.rail));
            if (wood != null)
            {
                _art.Wood.SetTexture("_BaseMap", wood);
                _art.Wood.SetVector("_BaseMap_ST", new Vector4(0.63f, 0.63f, 0f, 0f));
                _art.Wood.SetColor("_BaseColor", Color.white * WoodLight);
                _art.Wood.SetFloat("_Smoothness", 0.72f);
            }
            else
            {
                // plain lacquer, matte black, gold: no grain
                _art.Wood.SetTexture("_BaseMap", RailTexture(e.rail) != null ? _woodMap : null);
                _art.Wood.SetVector("_BaseMap_ST", _woodSt);
            }

            // the inlaid line (goldM: #d9aa55, metal, roughness .28); none on the gold rail, a neon edge on the neon table
            Surface inlay = new Surface("#d9aa55", 0.55f, 0.4f);
            Put(_art.Gold, inlay, neon ? new Color(0.37f, 0.94f, 1f) * 1.2f : inlay.Colour * 0.22f);
            if (neon) _art.Gold.SetColor("_BaseColor", new Color(0.37f, 0.94f, 1f));
            // (found once and kept: an inactive object can no longer be found by name)
            if (_inlayLine == null) _inlayLine = GameObject.Find("RailInlay");
            if (_inlayLine != null) _inlayLine.SetActive(e.rail != "engraved_gold");

            // corner ornaments (the gold drawing) on the wooden and marble rails and the carpet table
            if (_corners == null) _corners = GameObject.Find("CornerOrnaments");
            GameObject corners = _corners;
            if (corners != null)
            {
                bool show = e.rail == "walnut" || e.rail == "white_marble" || e.rail == "mahogany" || e.rail == "ebony" || e.feltPattern == "carpet_border";
                corners.SetActive(show);
                corners.GetComponent<Renderer>().sharedMaterial.SetColor("_Color", Catalog.Hex("#d9aa55"));
            }

            Put(_pocketRing, Ring(e.pocketRing));
            // sights: pearl, gold, or neon (the pearl's iridescence is a soft glow here)
            Surface sight = e.diamonds == "gold" ? new Surface("#e3bc6a", 0.75f, 1f) : e.diamonds == "cyan_magenta" ? new Surface("#5ff0ff", 0.8f, 0f) : new Surface("#f4efe6", 0.85f, 0f);
            Put(_art.Pearl, sight, e.diamonds == "cyan_magenta" ? new Color(1f, 0.37f, 0.88f) : sight.Colour * 0.25f);
        }

        GameObject _corners, _inlayLine;

        static string BallPath(string set, int ball) { return "BallSets/" + set + "/ball_" + ball.ToString("00"); }

        /// <summary>One ball of a set (ArtLoader: the server's picture, the built-in, or null while it downloads).</summary>
        Texture2D BallArt(string set, int ball) { return Pic(BallPath(set, ball)); }

        /// <summary>The designer's cloth, already turned to lie along the table (tools/design/cosmetics_textures.py).</summary>
        Texture2D Felt(string id) { return Pic("Felts/" + id); }

        // ---------------------------------------------------------------- balls

        /// <summary>Russian pyramid is played with its own set (ivory, numbered in black, an amber striker), whatever is worn.</summary>
        public const string PyramidSet = "pyramid";

        /// <summary>Snooker is played with its own 22 plain balls: 15 reds, six colours and a white with red dots.</summary>
        public const string SnookerSet = "snooker";

        public void Balls(string id)
        {
            _wantBalls = id;
            if (id == PyramidSet || id == SnookerSet)
            {
                if (_balls == id) return;
                _balls = id;
                for (int i = 0; i < _art.Balls.Length; i++)
                {
                    Texture t = BallArt(id, i);
                    Material m = _art.Balls[i];
                    if (t != null) m.SetTexture("_BaseMap", t);
                    m.SetColor("_BaseColor", Color.white);   // after the neon set, which takes it down
                    m.SetFloat("_Metallic", 0f);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.8f);
                    if (m.HasProperty("_EmissionColor")) { m.SetTexture("_EmissionMap", null); m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
                }
                return;
            }
            CatalogEntry e = Catalog.Get(id) ?? Catalog.Get(Catalog.DefaultFor("balls"));
            if (e == null || e.id == _balls) return;
            _balls = e.id;
            // the finish (§3.3) as shader settings; glass and galaxy fall back to a clear varnish on every phone
            float smooth = 0.82f, metal = 0f;   // a little less mirror than before: the colours read under the lamp
            switch (e.finish)
            {
                case "satin": smooth = 0.55f; break;
                // brushed pastel metal (design K3): a fully metallic ball shows almost only what it reflects, and the
                // club room it reflects is dark, so at 0.9 the set came out nearly black; half metal keeps the metal's
                // own light colour and still gives it the tinted metal sheen
                case "metallic": smooth = 0.7f; metal = 0.45f; break;
                case "black_lacquer_gold": smooth = 0.95f; metal = 0.15f; break;
                case "glass_core": smooth = 0.86f; break;
            }
            // a set still downloading is played with the classic balls (never half one, half the other), as varnish
            var set = new Texture[_art.Balls.Length];
            bool waiting = false;
            for (int i = 0; i < set.Length && !e.isDefault; i++)
            {
                set[i] = BallArt(e.id, i);
                if (set[i] == null && RemoteArt.Knows(BallPath(e.id, i))) waiting = true;
            }
            if (waiting) { smooth = 0.82f; metal = 0f; }
            for (int i = 0; i < _art.Balls.Length; i++)
            {
                Texture t = e.isDefault || waiting ? _classicBalls[i] : set[i];
                if (t == null) t = _classicBalls[i];
                Material m = _art.Balls[i];
                m.SetTexture("_BaseMap", t);
                m.SetFloat("_Metallic", metal);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                // the neon set's rings and bands light up: the texture is its own glow map (the dark body stays dark).
                // They glow rather than catch the lamp: the lit colour is taken down, else lamp light plus glow on a
                // band facing up bloomed out to white (design K3: coloured light on a black glossy ball)
                bool glow = e.finish == "emissive_ring" && !waiting;
                m.SetColor("_BaseColor", glow ? new Color(0.3f, 0.3f, 0.3f, 1f) : Color.white);
                if (m.HasProperty("_EmissionColor"))
                {
                    m.SetTexture("_EmissionMap", glow ? t : null);
                    m.SetColor("_EmissionColor", glow ? Color.white * 0.8f : Color.black);
                    if (glow) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
                }
            }
        }

        /// <summary>A ball's texture as it looks in a set, for store previews.</summary>
        public Texture BallTexture(string setId, int ball)
        {
            CatalogEntry e = Catalog.Get(setId);
            if (e == null || e.isDefault) return _classicBalls[ball];
            return BallArt(e.id, ball) ?? _classicBalls[ball];
        }

        // ---------------------------------------------------------------- cue

        /// <summary>The cue's parts, so a skin can cover all of them (CueView builds them).</summary>
        public void UseCue(Transform root)
        {
            _cueParts.Clear();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true)) _cueParts[r] = r.sharedMaterial;
            _cue = null;
        }

        /// <summary>The cue is one object; it is re-skinned whenever the player to shoot changes.</summary>
        public void Cue(string id)
        {
            _wantCue = id;
            CatalogEntry e = Catalog.Get(id) ?? Catalog.Get(Catalog.DefaultFor("cue"));
            if (e == null || e.id == _cue) return;
            _cue = e.id;
            Texture2D skin = Pic("CueSkins/" + e.id);
            if (skin != null)
            {
                // the lathe's v runs along the cue in metres (0 at the tip): one copy of the drawing over its length
                _cueSkin.SetTexture("_BaseMap", skin);
                _cueSkin.SetColor("_BaseColor", Color.white);
                _cueSkin.SetVector("_BaseMap_ST", new Vector4(1f, 1f / CueView.Length, 0f, 0f));
                _cueSkin.SetFloat("_Smoothness", e.shaft == "carbon" ? 0.85f : 0.72f);
                Color glow = string.IsNullOrEmpty(e.glow) ? Color.black : Catalog.Hex(e.glow) * (e.Has("emissive") ? 0.45f : 0.12f);
                if (_cueSkin.HasProperty("_EmissionColor"))
                {
                    _cueSkin.SetTexture("_EmissionMap", e.Has("emissive") ? skin : null);
                    _cueSkin.SetColor("_EmissionColor", glow);
                    if (glow.maxColorComponent > 0.01f) _cueSkin.EnableKeyword("_EMISSION"); else _cueSkin.DisableKeyword("_EMISSION");
                }
                foreach (Renderer r in _cueParts.Keys) if (r != null) r.sharedMaterial = _cueSkin;
                return;
            }
            foreach (var kv in _cueParts) if (kv.Key != null) kv.Key.sharedMaterial = kv.Value;
            _art.CueButt.SetColor("_BaseColor", Catalog.Hex(e.butt));
            _art.CueRing.SetColor("_BaseColor", Catalog.Hex(e.accent));
        }
    }
}
