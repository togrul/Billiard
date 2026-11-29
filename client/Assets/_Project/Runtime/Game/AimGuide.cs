using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The aiming line: cue ball path up to the first contact, a ghost ball there, and short stubs
    /// showing where both balls leave. Its length is the same for every player and is never sold.
    /// Display only: it is computed in floats and has no say in the real result.
    /// </summary>
    public sealed class AimGuide
    {
        // scene3d/scene.html at this table's scale (0.724 of the designer's): a 2.5 mm white line, a thin ghost ring,
        // the object ball's way in white dashes, the cue ball's way in small gold dots
        const float LineWidth = 0.0026f, ObjectStub = 0.24f, CueStub = 0.14f;
        static readonly Color32 DotGold = new Color32(0xF0, 0xCE, 0x83, 230);
        readonly Mesh _mesh;
        readonly GameObject _go;
        readonly MeshKit _kit = new MeshKit();

        public AimGuide(GameArt art, Transform parent)
        {
            _mesh = new Mesh { name = "AimGuide" };
            _mesh.MarkDynamic();
            _go = MeshKit.Object("AimGuide", parent, _mesh, art.Overlay, false);
        }

        public void SetVisible(bool visible) { if (_go.activeSelf != visible) _go.SetActive(visible); }

        /// <summary>8-ball at the 8: draw the six pockets to call, the called one in gold.</summary>
        public bool CallMode;
        /// <summary>The pocket the player tapped (-1: follow <see cref="Predicted"/>).</summary>
        public int Called = -1;
        /// <summary>The pocket the object ball is heading for on the current aim (-1 none), from the last rebuild.</summary>
        public int Predicted { get; private set; } = -1;
        /// <summary>Ball in hand behind the head string (the break, 8-ball after a break foul): where the line is (NaN: no line).</summary>
        public float KitchenLine = float.NaN;

        // the line's style (kiy-cosmetics-handoff §3.6): colour, pattern and glow only; length, width and the ghost ball never change
        Color32 _colour = new Color32(255, 255, 255, 255);
        string _pattern = "solid";
        bool _glow;

        /// <summary>Wears an aim line style from the catalog (the shooter's own: the rival's live aim shows in theirs).</summary>
        public void Style(string id)
        {
            CatalogEntry e = Catalog.Get(id);
            _colour = e != null && !string.IsNullOrEmpty(e.primary) ? (Color32)Catalog.Hex(e.primary) : new Color32(255, 255, 255, 255);
            string kind = id != null && id.StartsWith("aim_") ? id.Substring(4) : "klassik";
            _pattern = kind == "qizili_noqte" ? "dots" : kind == "ipek_ip" ? "rope" : kind == "kristal" ? "segments" : "solid";
            _glow = kind == "neon" || kind == "lazer" || kind == "kristal";
        }

        Color32 Shade(byte alpha) { return new Color32(_colour.r, _colour.g, _colour.b, alpha); }

        public void Rebuild(Ball[] balls, TableSpec spec, float radius, float aim, int striker = Rack.CueBall)
        {
            Vector2 origin = new Vector2(balls[striker].Pos.X.ToFloat(), balls[striker].Pos.Y.ToFloat());
            Vector2 dir = new Vector2(Mathf.Cos(aim), Mathf.Sin(aim));

            // nearest ball along the line
            float best = float.MaxValue;
            int hit = -1;
            for (int i = 0; i < balls.Length; i++)
            {
                if (i == striker || !balls[i].OnTable) continue;
                Vector2 to = new Vector2(balls[i].Pos.X.ToFloat(), balls[i].Pos.Y.ToFloat()) - origin;
                float along = Vector2.Dot(to, dir);
                if (along <= 0) continue;
                float perpSq = to.sqrMagnitude - along * along, reach = 4 * radius * radius;
                if (perpSq >= reach) continue;
                float t = along - Mathf.Sqrt(reach - perpSq);
                if (t > 0 && t < best) { best = t; hit = i; }
            }
            // or the cushion line
            float hx = spec.HalfWidth.ToFloat() - radius, hy = spec.HalfLength.ToFloat() - radius;
            float wall = float.MaxValue;
            if (dir.x > 1e-5f) wall = Mathf.Min(wall, (hx - origin.x) / dir.x);
            if (dir.x < -1e-5f) wall = Mathf.Min(wall, (-hx - origin.x) / dir.x);
            if (dir.y > 1e-5f) wall = Mathf.Min(wall, (hy - origin.y) / dir.y);
            if (dir.y < -1e-5f) wall = Mathf.Min(wall, (-hy - origin.y) / dir.y);
            if (wall < best) { best = Mathf.Max(0, wall); hit = -1; }

            Vector2 ghost = origin + dir * best;
            _kit.Clear();
            _kit.Tint = Shade(235);
            Line(origin + dir * (radius * 1.15f), ghost - dir * radius, radius, true);
            _kit.Tint = Shade(235);
            _kit.Ring(new Vector3(ghost.x, radius, ghost.y), radius - LineWidth * 0.75f, radius, 48);
            if (_glow) { _kit.Tint = Shade(60); _kit.Ring(new Vector3(ghost.x, radius - 0.0002f, ghost.y), radius - LineWidth * 2.2f, radius + LineWidth * 1.2f, 36); }

            Predicted = -1;
            if (hit >= 0)
            {
                Vector2 obj = new Vector2(balls[hit].Pos.X.ToFloat(), balls[hit].Pos.Y.ToFloat());
                Vector2 n = (obj - ghost).normalized;
                // the pocket the object ball's way points at most closely (within ~25 degrees)
                float bestCos = 0.9f;
                for (int k = 0; k < spec.Pockets.Length; k++)
                {
                    Vector2 to = new Vector2(spec.Pockets[k].Center.X.ToFloat(), spec.Pockets[k].Center.Y.ToFloat()) - obj;
                    float c = Vector2.Dot(to.normalized, n);
                    if (c > bestCos) { bestCos = c; Predicted = k; }
                }
                float fullness = Mathf.Clamp01(Vector2.Dot(dir, n));
                // the object ball's way: white dashes, 17 mm on, 16 off
                _kit.Tint = Shade(120);
                float reach = ObjectStub * Mathf.Lerp(0.35f, 1f, fullness);
                for (float t = radius * 1.4f; t < radius + reach; t += 0.033f)
                    Bar(obj + n * t, obj + n * Mathf.Min(t + 0.017f, radius + reach), radius, LineWidth * 0.85f);
                // the cue ball's way: gold dots
                Vector2 tangent = dir - n * Vector2.Dot(dir, n);
                if (tangent.sqrMagnitude > 1e-4f)
                {
                    Vector2 tu = tangent.normalized;
                    _kit.Tint = DotGold;
                    float len = radius + CueStub * (1f - fullness * 0.6f);
                    for (float t = radius * 1.2f; t < len; t += 0.016f)
                    {
                        Vector2 p = ghost + tu * t;
                        _kit.Ring(new Vector3(p.x, radius, p.y), 0f, 0.002f, 10);
                    }
                }
            }
            if (CallMode)
            {
                int chosen = Called >= 0 ? Called : Predicted;
                for (int k = 0; k < spec.Pockets.Length; k++)
                {
                    Vector3 c = new Vector3(spec.Pockets[k].Center.X.ToFloat(), radius * 0.2f, spec.Pockets[k].Center.Y.ToFloat());
                    float r = spec.Pockets[k].Radius.ToFloat() + radius * 0.35f;
                    if (k == chosen)
                    {
                        _kit.Tint = new Color32(0xF0, 0xCE, 0x83, 255);
                        _kit.Ring(c, r - LineWidth * 1.6f, r + LineWidth * 0.6f, 48);
                        _kit.Tint = new Color32(0xF0, 0xCE, 0x83, 70);
                        _kit.Ring(c, r + LineWidth * 0.6f, r + LineWidth * 3f, 48);
                    }
                    else
                    {
                        _kit.Tint = new Color32(255, 255, 255, 90);
                        _kit.Ring(c, r - LineWidth * 0.7f, r, 40);
                    }
                }
            }
            if (!float.IsNaN(KitchenLine))
            {
                // the kitchen (where the cue ball may go) faintly lit, then the head string dashed across the bed
                float half = spec.HalfWidth.ToFloat();
                _kit.Tint = new Color32(255, 255, 255, 18);
                Bar(new Vector2(0f, -spec.HalfLength.ToFloat()), new Vector2(0f, KitchenLine), radius * 0.04f, half * 2f);
                _kit.Tint = new Color32(255, 255, 255, 110);
                for (float x = -half; x < half; x += 0.03f)
                    Bar(new Vector2(x, KitchenLine), new Vector2(Mathf.Min(x + 0.016f, half), KitchenLine), radius * 0.05f, LineWidth * 0.8f);
            }
            _kit.BakeInto(_mesh);
        }

        /// <summary>The main line in the worn pattern (dots, rope, segments) with its glow; the stubs stay plain.</summary>
        void Line(Vector2 a, Vector2 b, float y, bool styled = false)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            if (!styled || _pattern == "solid") Bar(a, b, y, LineWidth);
            else
            {
                Vector2 u = d / len;
                Color32 baseTint = _kit.Tint;
                float step = _pattern == "dots" ? 0.016f : _pattern == "rope" ? 0.012f : 0.03f;
                int i = 0;
                for (float t = 0; t < len; t += step, i++)
                {
                    float end = Mathf.Min(len, t + step * (_pattern == "dots" ? 0.45f : _pattern == "segments" ? 0.75f : 1f));
                    // the rope's twist: every other strand darker
                    _kit.Tint = _pattern == "rope" && i % 2 == 1 ? new Color32((byte)(baseTint.r * 0.55f), (byte)(baseTint.g * 0.45f), (byte)(baseTint.b * 0.3f), baseTint.a) : baseTint;
                    Bar(a + u * t, a + u * end, y, LineWidth);
                }
                _kit.Tint = baseTint;
            }
            if (styled && _glow) { Color32 t = _kit.Tint; _kit.Tint = Shade(55); Bar(a, b, y - 0.0002f, LineWidth * 3.2f); _kit.Tint = t; }
        }

        void Bar(Vector2 a, Vector2 b, float y, float width)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-8f) return;
            Vector2 side = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            _kit.QuadUp(new Vector3(a.x - side.x, y, a.y - side.y), new Vector3(a.x + side.x, y, a.y + side.y),
                new Vector3(b.x + side.x, y, b.y + side.y), new Vector3(b.x - side.x, y, b.y - side.y));
        }
    }
}
