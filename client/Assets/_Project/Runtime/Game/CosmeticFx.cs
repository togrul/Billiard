using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The pocket effects (design §3.4: a 0.6–1.2 s burst at the pocket, at most 60 sparks, one draw call each layer)
    /// and the break trails (§3.5: behind the cue ball on strokes of 70% power or more, at most 0.8 s). Drawn as
    /// one dynamic mesh of soft dots and one of hard shapes (rings, bolts, ribbons) on the overlay material, so a
    /// weak phone pays two draw calls and no particle system. Looks only: nothing here touches the simulation.
    /// </summary>
    public sealed class CosmeticFx
    {
        const int MaxSparks = 60;

        struct Spark { public Vector3 Pos, Vel; public float Age, Life, Size; public Color From, To; public float Drag, Rise; }
        sealed class Burst { public string Kind; public Vector3 At; public float Age, Life; public Color Colour; public int Seed; }

        readonly MeshKit _dots = new MeshKit(), _shapes = new MeshKit();
        readonly Mesh _dotMesh, _shapeMesh;
        readonly List<Spark> _sparks = new List<Spark>();
        readonly List<Burst> _bursts = new List<Burst>();
        readonly bool _low;
        // the trail
        Transform _follow;
        string _trail;
        Color _trailColour;
        float _trailAge;
        readonly List<Vector3> _path = new List<Vector3>();
        float _y;

        public CosmeticFx(GameArt art, Transform parent, float ballRadius)
        {
            _y = ballRadius;
            _low = SystemInfo.systemMemorySize < 3000;   // weaker phones: half the sparks (design §3.4)
            var dotMat = new Material(art.Overlay) { name = "FxDots" };
            dotMat.SetTexture("_MainTex", Dot());
            dotMat.renderQueue = 3090;
            var shapeMat = new Material(art.Overlay) { name = "FxShapes" };
            shapeMat.renderQueue = 3080;
            _dotMesh = new Mesh { name = "FxDots" }; _dotMesh.MarkDynamic();
            _shapeMesh = new Mesh { name = "FxShapes" }; _shapeMesh.MarkDynamic();
            MeshKit.Object("FxShapes", parent, _shapeMesh, shapeMat, false);
            MeshKit.Object("FxDots", parent, _dotMesh, dotMat, false);
        }

        static Texture2D Dot()
        {
            const int n = 32;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x / (n - 1f) - 0.5f, dy = y / (n - 1f) - 0.5f;
                    float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(1f - d, 1.6f)));
                }
            t.Apply();
            return t;
        }

        // ---------------------------------------------------------------- pocket

        /// <summary>The pocket effects with a motion of their own; any other is a ring and sparks in its colour.</summary>
        static readonly string[] PocketKinds = { "qizili_halqa", "alov", "buz", "neon", "ulduz_tozu", "nar_deneleri", "simsek", "qara_delik" };

        /// <summary>A ball dropped at <paramref name="at"/>: play the shooter's pocket effect there.</summary>
        public void Pocket(Vector3 at, string fxId)
        {
            CatalogEntry e = Catalog.Get(fxId);
            if (e == null || e.type != "pocket_effect") return;
            // the built-in effects move by their id ("pocket_alov"); one made in the admin's item studio has only a
            // colour and an id of its own, so it gets the plain colour burst instead of nothing
            string kind = fxId.StartsWith("pocket_") ? fxId.Substring("pocket_".Length) : fxId;
            if (System.Array.IndexOf(PocketKinds, kind) < 0) kind = "colour";
            at.y = _y * 0.4f;
            Color c = e.Primary;
            var b = new Burst { Kind = kind, At = at, Colour = c, Life = kind == "qara_delik" ? 1.2f : kind == "simsek" ? 0.6f : 0.9f, Seed = UnityEngine.Random.Range(0, 9999) };
            _bursts.Add(b);
            int n = _low ? 14 : 28;
            switch (kind)
            {
                case "qizili_halqa": Sparks(at, n / 2, c, Color.white, 0.25f, 0.6f, 0.006f, 3f, 0.05f); break;
                case "alov": Sparks(at, n, new Color(1f, 0.85f, 0.4f), new Color(0.9f, 0.2f, 0.05f, 0), 0.12f, 0.8f, 0.011f, 2f, 0.35f); break;
                case "buz": Sparks(at, n, new Color(0.9f, 0.98f, 1f), new Color(0.5f, 0.8f, 1f, 0), 0.45f, 0.6f, 0.007f, 5f, 0f); break;
                case "neon": Sparks(at, n, new Color(0.25f, 0.9f, 1f), new Color(1f, 0.3f, 0.85f, 0), 0.35f, 0.7f, 0.007f, 4f, 0f); break;
                case "ulduz_tozu": Sparks(at, n, Color.white, new Color(c.r, c.g, c.b, 0), 0.08f, 1.1f, 0.006f, 1f, 0.06f); break;
                case "nar_deneleri": Sparks(at, n, new Color(1f, 0.42f, 0.48f), new Color(0.55f, 0.05f, 0.12f, 0), 0.5f, 0.8f, 0.009f, 4.5f, 0f); break;
                case "simsek": Sparks(at, n / 3, new Color(1f, 1f, 0.85f), new Color(1f, 0.9f, 0.4f, 0), 0.3f, 0.4f, 0.006f, 6f, 0f); break;
                case "qara_delik": Inward(at, n, new Color(0.75f, 0.45f, 1f), new Color(0.2f, 0.05f, 0.4f, 0)); break;
                default: Sparks(at, n, Color.Lerp(c, Color.white, 0.35f), new Color(c.r, c.g, c.b, 0), 0.35f, 0.7f, 0.008f, 4f, 0.04f); break;
            }
        }

        void Sparks(Vector3 at, int n, Color from, Color to, float speed, float life, float size, float drag, float rise)
        {
            for (int i = 0; i < n && _sparks.Count < MaxSparks; i++)
            {
                float a = UnityEngine.Random.value * Mathf.PI * 2, s = speed * (0.4f + UnityEngine.Random.value * 0.8f);
                _sparks.Add(new Spark
                {
                    Pos = at, Vel = new Vector3(Mathf.Cos(a) * s, 0, Mathf.Sin(a) * s), Life = life * (0.6f + UnityEngine.Random.value * 0.5f),
                    Size = size * (0.7f + UnityEngine.Random.value * 0.6f), From = from, To = to, Drag = drag, Rise = rise,
                });
            }
        }

        void Inward(Vector3 at, int n, Color from, Color to)
        {
            for (int i = 0; i < n && _sparks.Count < MaxSparks; i++)
            {
                float a = UnityEngine.Random.value * Mathf.PI * 2, r = 0.06f + UnityEngine.Random.value * 0.05f;
                Vector3 p = at + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                // spiral in: towards the centre and round it
                Vector3 inward = (at - p).normalized * 0.12f, round = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.16f;
                _sparks.Add(new Spark { Pos = p, Vel = inward + round, Life = 0.9f + UnityEngine.Random.value * 0.3f, Size = 0.006f, From = from, To = to, Drag = 0.5f });
            }
        }

        // ---------------------------------------------------------------- trail

        /// <summary>A strong stroke (power ≥ 70%) starts the shooter's break trail behind the cue ball.</summary>
        public void Trail(Transform cueBall, string trailId, float power)
        {
            CatalogEntry e = Catalog.Get(trailId);
            if (e == null || e.type != "break_trail" || power < 0.7f) return;
            _follow = cueBall;
            // a built-in trail moves by its id; any other (one made in the item studio) is the comet in its own colour
            _trail = trailId.StartsWith("trail_") ? trailId.Substring("trail_".Length) : trailId;
            _trailColour = e.Primary;
            _trailAge = 0f;
            _path.Clear();
        }

        public void StopTrail() { _follow = null; _path.Clear(); }

        // ---------------------------------------------------------------- frame

        public void Tick(float dt)
        {
            _dots.Clear();
            _shapes.Clear();
            // sparks
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                Spark s = _sparks[i];
                s.Age += dt;
                if (s.Age >= s.Life) { _sparks.RemoveAt(i); continue; }
                s.Vel *= Mathf.Exp(-s.Drag * dt);
                s.Pos += s.Vel * dt + Vector3.up * s.Rise * dt * 0.1f;
                _sparks[i] = s;
                float k = s.Age / s.Life;
                Color c = Color.Lerp(s.From, s.To, k);
                c.a *= 1f - k * k;
                Quad(_dots, s.Pos, s.Size * (1f + k * 0.6f), c);
            }
            // shapes of the bursts
            for (int i = _bursts.Count - 1; i >= 0; i--)
            {
                Burst b = _bursts[i];
                b.Age += dt;
                if (b.Age >= b.Life) { _bursts.RemoveAt(i); continue; }
                float k = b.Age / b.Life;
                Shape(b, k);
            }
            // trail: the cue ball's last 0.8 s as a ribbon that thins and fades towards its tail
            if (_follow != null)
            {
                _trailAge += dt;
                Vector3 p = _follow.position; p.y = _y;
                if (_path.Count == 0 || (p - _path[_path.Count - 1]).sqrMagnitude > 0.0001f) _path.Add(p);
                int keep = 26;
                while (_path.Count > keep) _path.RemoveAt(0);
                if (_trailAge > 0.8f) { _path.RemoveAt(0); if (_path.Count < 2) _follow = null; }
                Ribbon();
            }
            _dots.BakeInto(_dotMesh);
            _shapes.BakeInto(_shapeMesh);
        }

        void Shape(Burst b, float k)
        {
            Color c = b.Colour;
            float fade = 1f - k;
            switch (b.Kind)
            {
                case "qizili_halqa":
                    for (int r = 0; r < 3; r++)
                    {
                        float kk = Mathf.Clamp01(k * 1.4f - r * 0.2f);
                        if (kk <= 0) continue;
                        float rad = 0.02f + kk * 0.08f;
                        Ring(b.At, rad, 0.0025f, new Color(c.r, c.g, c.b, (1f - kk) * 0.9f));
                    }
                    break;
                case "buz":
                case "neon":
                case "colour":
                    Ring(b.At, 0.02f + k * 0.07f, 0.003f, new Color(c.r, c.g, c.b, fade * 0.9f));
                    if (b.Kind == "neon") Ring(b.At, 0.015f + k * 0.05f, 0.0025f, new Color(1f, 0.3f, 0.85f, fade * 0.8f));
                    break;
                case "simsek":
                    // three forked bolts, redrawn every few frames
                    var rng = new System.Random(b.Seed + (int)(k * 12));
                    for (int bolt = 0; bolt < 3; bolt++)
                    {
                        float a = (float)rng.NextDouble() * Mathf.PI * 2;
                        Vector3 from = b.At;
                        for (int seg = 0; seg < 5; seg++)
                        {
                            a += ((float)rng.NextDouble() - 0.5f) * 1.2f;
                            Vector3 to = from + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.022f;
                            Line(_shapes, from, to, 0.0025f, new Color(1f, 1f, 0.9f, fade));
                            from = to;
                        }
                    }
                    break;
                case "qara_delik":
                    Disc(b.At, 0.028f * Mathf.Sin(Mathf.Min(1f, k * 2f) * Mathf.PI * 0.5f) * (k > 0.8f ? (1f - k) * 5f : 1f), new Color(0.02f, 0.01f, 0.04f, 0.95f));
                    Ring(b.At, 0.03f, 0.003f, new Color(c.r, c.g, c.b, fade * 0.8f));
                    break;
                case "alov":
                    Ring(b.At, 0.025f + k * 0.03f, 0.004f, new Color(1f, 0.55f, 0.15f, fade * 0.6f));
                    break;
            }
        }

        void Ribbon()
        {
            int n = _path.Count;
            if (n < 2) return;
            Color c = _trailColour;
            for (int i = 1; i < n; i++)
            {
                float t = i / (float)(n - 1);   // 0 tail … 1 head
                Vector3 a = _path[i - 1], b = _path[i];
                switch (_trail)
                {
                    case "aurora":
                        Line(_shapes, a + Side(a, b) * 0.009f, b + Side(a, b) * 0.009f, 0.016f * t, new Color(0.31f, 1f, 0.67f, t * 0.7f));
                        Line(_shapes, a - Side(a, b) * 0.009f, b - Side(a, b) * 0.009f, 0.016f * t, new Color(0.7f, 0.45f, 1f, t * 0.6f));
                        break;
                    case "qizil_toz":
                        if (i % 2 == 0) Quad(_dots, b + Jitter(i) * 0.012f, 0.010f * t + 0.003f, new Color(c.r, c.g, c.b, t));
                        break;
                    case "duman":
                        Quad(_dots, b, 0.032f * (0.5f + t), new Color(0.9f, 0.9f, 0.92f, t * 0.35f));
                        break;
                    case "elektrik":
                        Line(_shapes, a + Jitter(i) * 0.006f, b + Jitter(i + 7) * 0.006f, 0.005f, new Color(c.r, c.g, c.b, t));
                        break;
                    case "qor":
                        Line(_shapes, a, b, 0.022f * t, new Color(c.r, c.g * (0.6f + 0.4f * t), c.b, t * 0.8f));
                        if (i % 3 == 0) Quad(_dots, b + Jitter(i) * 0.012f, 0.004f, new Color(1f, 0.8f, 0.3f, t));
                        break;
                    default:   // kometa: a bright head fading to the colour
                        Line(_shapes, a, b, 0.024f * t, Color.Lerp(new Color(c.r, c.g, c.b, 0), new Color(1f, 1f, 1f, 0.85f), t));
                        break;
                }
            }
        }

        static Vector3 Side(Vector3 a, Vector3 b) { Vector3 d = (b - a); d.y = 0; return new Vector3(-d.z, 0, d.x).normalized; }

        static Vector3 Jitter(int i)
        {
            float a = Mathf.Sin(i * 12.9898f) * 43758.5453f;
            a -= Mathf.Floor(a);
            return new Vector3(Mathf.Cos(a * 6.283f), 0, Mathf.Sin(a * 6.283f));
        }

        // ---------------------------------------------------------------- shapes

        /// <summary>A soft dot (0..1 UVs over the dot texture).</summary>
        static void Quad(MeshKit kit, Vector3 c, float half, Color colour)
        {
            kit.Tint = colour;
            kit.FlatQuad(c, half, half);
        }

        void Ring(Vector3 c, float radius, float width, Color colour)
        {
            _shapes.Tint = colour;
            _shapes.Ring(c, Mathf.Max(0, radius - width), radius, 40);
        }

        void Disc(Vector3 c, float radius, Color colour)
        {
            if (radius <= 0) return;
            _shapes.Tint = colour;
            _shapes.Ring(c, 0, radius, 32);
        }

        static void Line(MeshKit kit, Vector3 a, Vector3 b, float width, Color colour)
        {
            Vector3 d = b - a; d.y = 0;
            if (d.sqrMagnitude < 1e-8f || width <= 0) return;
            Vector3 side = new Vector3(-d.z, 0, d.x).normalized * (width * 0.5f);
            kit.Tint = colour;
            kit.QuadUp(a - side, a + side, b + side, b - side);
        }
    }
}
