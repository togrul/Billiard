using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// 09 Günün zərbəsi: today's puzzle from the server (Prog.DShot) on the designed screen: the number and date, the
    /// streak, the goal, the layout on the drawn table with the goal pocket lit, the tries left and what a solve pays.
    /// </summary>
    public static partial class Screens
    {
        // the design's nodes (Resources/Design/GununZerbesi.json)
        const int DsCloth = 25, DsTryFirst = 48;
        static readonly int[] DsPocketNode = { 36, 37, 32, 33, 34, 35 };   // TableSpec order: BL, BR, TL, TR, L, R
        static readonly int[] DsHide = { 38, 39, 40, 41, 42, 43, 17, 18, 19, 21, 22 };

        static readonly string[] PocketNames = { "sol aşağı künc", "sağ aşağı künc", "sol yuxarı künc", "sağ yuxarı künc", "sol yan", "sağ yan" };
        // the accusative ending a number takes in Azerbaijani ("3-ü", "8-i", "6-nı")
        static readonly string[] NumberEnding = { "", "i", "ni", "ü", "ü", "i", "nı", "ni", "i", "u", "u", "i", "ni", "ü", "ü", "i" };
        static readonly string[] Months = { "yanvar", "fevral", "mart", "aprel", "may", "iyun", "iyul", "avqust", "sentyabr", "oktyabr", "noyabr", "dekabr" };

        /// <summary>The goal in words: "Bir zərbə ilə 3-ü sol yan luzaya sal, ağ daş masada qalsın."</summary>
        public static string DailyGoal(DailyShotInfo d, bool rich)
        {
            string n = rich ? "<color=#F0CE83><b>" + d.target + "</b></color>" : d.target.ToString();
            string pocket = Loc.T(PocketNames[Mathf.Clamp(d.pocket, 0, 5)]);
            if (Loc.Lang == "az") return "Bir zərbə ilə " + n + "-" + NumberEnding[Mathf.Clamp(d.target, 0, 15)] + " " + pocket + " luzaya sal, ağ daş masada qalsın.";
            return Loc.F("Bir zərbə ilə {0} nömrəni {1} luzaya sal, ağ daş masada qalsın.", n, pocket);
        }

        public static void DailyShot(DesignView v)
        {
            DailyShotInfo d = Prog.DShot;
            foreach (int id in DsHide) v.Show(id, false);
            if (d == null || d.px.Length != 16)
            {
                v.SetText("Bir zərbə ilə", Loc.T("Tapmaca yüklənir…"));
                return;
            }
            DateTime date = new DateTime(1970, 1, 1).AddDays(d.day);
            string when = Loc.Lang == "az" ? date.Day + " " + Months[date.Month - 1]
                : date.ToString("d MMMM", new System.Globalization.CultureInfo(Loc.Lang == "tr" ? "tr-TR" : Loc.Lang == "ru" ? "ru-RU" : "en-GB"));
            v.SetText("№ 214 · 28 NOYABR", ("№ " + d.number + " · " + when).ToLocaleUpper());
            v.SetText("6 GÜN", Loc.F("{0} GÜN", d.streak));
            if (v.Data(9) != null) v.Show(9, d.streak > 0);

            Label goal = v.Text("Bir zərbə ilə");
            if (goal != null && goal.parent != null)
                foreach (VisualElement other in goal.parent.Children())
                    if (other != goal) other.style.display = DisplayStyle.None;
            if (goal != null)
            {
                goal.enableRichText = true;
                goal.text = DailyGoal(d, true);
                goal.style.whiteSpace = WhiteSpace.Normal;
                goal.style.width = 266;
            }

            // the layout on the drawn cloth: the table's metres onto its rectangle (the far end at the top)
            VisualElement cloth = v.Node(DsCloth);
            if (cloth != null)
            {
                VisualElement layer = cloth.Q("dshot-balls");
                if (layer == null)
                {
                    layer = new VisualElement { name = "dshot-balls", pickingMode = PickingMode.Ignore };
                    layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0; layer.style.right = 0; layer.style.bottom = 0;
                    cloth.Add(layer);
                }
                layer.Clear();
                DNode cn = v.Data(DsCloth);
                float w = cn != null ? cn.w : 262, h = cn != null ? cn.h : 392;
                TableSpec spec = TableSpec.Game();
                float hx = spec.HalfWidth.ToFloat(), hy = spec.HalfLength.ToFloat();
                Vector2 At(int i) => new Vector2((new Fx(d.px[i]).ToFloat() / hx * 0.5f + 0.5f) * w, (0.5f - new Fx(d.py[i]).ToFloat() / hy * 0.5f) * h);
                // the line the target should take, faint, to its pocket
                Vector2 tp = At(d.target);
                Vector2 pk = PocketOnCloth(d.pocket, w, h);
                var line = new DashLine(tp, pk) { pickingMode = PickingMode.Ignore };
                line.style.position = Position.Absolute; line.style.left = 0; line.style.top = 0; line.style.width = w; line.style.height = h;
                layer.Add(line);
                const float size = 17f;
                for (int i = 0; i < 16; i++)
                {
                    if (!d.on[i]) continue;
                    VisualElement b;
                    if (i == Rack.CueBall)
                    {
                        // the cue ball: an ivory sphere (the mini ball's 0 is the empty ring of a potted ball)
                        b = new VisualElement { pickingMode = PickingMode.Ignore };
                        b.style.backgroundImage = new StyleBackground(Kit.Radial(new Color(0.95f, 0.93f, 0.87f)));
                        Kit.Radius(b, size / 2f);
                    }
                    else { var mb = new MatchHud.MiniBall(); mb.Set(i); b = mb; }
                    Vector2 p = At(i);
                    Kit.Abs(b, p.x - size / 2f, p.y - size / 2f, size, size);
                    layer.Add(b);
                }
            }

            // every pocket plain (the design's two lit ones get the plain picture and size), then a gold ring on the goal
            for (int k = 0; k < 6; k++)
            {
                VisualElement pe = v.Node(DsPocketNode[k]);
                VisualElement plain = v.Node(k >= 4 ? 35 : 33);
                if (pe == null || plain == null) continue;
                VisualElement img = pe.Q("img"), model = plain.Q("img");
                if (img != null && model != null && pe != plain)
                {
                    img.style.backgroundImage = model.style.backgroundImage;
                    img.style.left = model.style.left; img.style.top = model.style.top;
                    img.style.width = model.style.width; img.style.height = model.style.height;
                }
                VisualElement ring = pe.Q("goal-ring");
                if (ring != null) ring.RemoveFromHierarchy();
                if (k != d.pocket) continue;
                ring = new VisualElement { name = "goal-ring", pickingMode = PickingMode.Ignore };
                DNode pn = v.Data(DsPocketNode[k]);
                float ps = pn != null ? pn.w : 28f, rs = ps + 14f;
                Kit.Abs(ring, (ps - rs) / 2f, (ps - rs) / 2f, rs, rs);
                Kit.Radius(ring, rs / 2f);
                Kit.Border(ring, 2f, Tokens.Gold);
                ring.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.89f, 0.74f, 0.42f, 0.45f)));
                pe.style.overflow = Overflow.Visible;
                pe.Add(ring);
                Tween.Run(1600, t => ring.style.opacity = 0.55f + 0.45f * Mathf.Sin(t * Mathf.PI), Tween.Linear, 0, null, ring);
            }

            // tries left: gold bars; used: dark
            for (int i = 0; i < 3; i++)
            {
                VisualElement bar = v.Node(DsTryFirst + i);
                if (bar == null) continue;
                VisualElement img = bar.Q("img");
                if (img != null) img.style.display = DisplayStyle.None;
                DNode bn = v.Data(DsTryFirst);
                bar.style.width = bn != null ? bn.w : 26; bar.style.height = bn != null ? bn.h : 6;
                bool left = i < d.maxAttempts - d.attempts && !d.solved;
                bar.style.backgroundImage = left ? new StyleBackground(Kit.Gradient(new Color(0.96f, 0.84f, 0.58f), new Color(0.76f, 0.58f, 0.27f), false)) : new StyleBackground((Texture2D)null);
                bar.style.backgroundColor = left ? Color.clear : new Color(1, 1, 1, 0.1f);
                Kit.Radius(bar, 3);
            }
            v.SetText("+150", "+" + Num(d.chalk));
            v.SetText("×1.6", d.mult > 1.001 ? "×" + d.mult.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "");

            string button = d.solved ? Loc.T("Həll olundu · sabah yenisi") : d.attempts >= d.maxAttempts ? Loc.T("Cəhdlər bitdi · sabah yenisi") : Loc.T("Zərbəni qur");
            v.SetText("Zərbəni qur", button);
            Label bl = v.Text("Zərbəni qur");
            if (bl != null && bl.parent != null) bl.parent.style.opacity = d.Open ? 1f : 0.55f;
        }

        /// <summary>Where a pocket's mouth is on the drawn cloth.</summary>
        static Vector2 PocketOnCloth(int k, float w, float h)
        {
            switch (k)
            {
                case 0: return new Vector2(0, h);
                case 1: return new Vector2(w, h);
                case 2: return new Vector2(0, 0);
                case 3: return new Vector2(w, 0);
                case 4: return new Vector2(-6, h / 2f);
                default: return new Vector2(w + 6, h / 2f);
            }
        }

        /// <summary>A faint dashed line (the design's .aim-d).</summary>
        sealed class DashLine : VisualElement
        {
            readonly Vector2 _a, _b;
            public DashLine(Vector2 a, Vector2 b)
            {
                _a = a; _b = b;
                generateVisualContent += mgc =>
                {
                    var p = mgc.painter2D;
                    p.strokeColor = new Color(0.96f, 0.93f, 0.87f, 0.55f);
                    p.lineWidth = 1.2f;
                    Vector2 d = _b - _a;
                    float len = d.magnitude;
                    if (len < 1f) return;
                    Vector2 u = d / len;
                    for (float t = 0; t < len; t += 7f)
                    {
                        p.BeginPath();
                        p.MoveTo(_a + u * t);
                        p.LineTo(_a + u * Mathf.Min(len, t + 3.5f));
                        p.Stroke();
                    }
                };
            }
        }
    }
}
