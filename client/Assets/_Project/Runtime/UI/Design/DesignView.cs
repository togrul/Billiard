using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy.Design
{
    /// <summary>
    /// One designed screen, rebuilt in UI Toolkit from the converter's tree: every element sits where the
    /// designer put it, text stays live (fonts, sizes, colours and spacing from the design), and what UI
    /// Toolkit cannot draw (gradients, shadows, glows, art) is the designer's own rendering, baked.
    /// Screens are drawn in the 390×844 reference frame; the panel scales them to the device.
    /// </summary>
    public sealed class DesignView
    {
        public const float FrameW = 390f, FrameH = 844f;

        public readonly string Screen;
        public readonly VisualElement Root;
        readonly DTree _tree;
        readonly Dictionary<int, VisualElement> _byId = new Dictionary<int, VisualElement>();
        readonly Dictionary<int, DNode> _nodes = new Dictionary<int, DNode>();
        readonly List<Label> _labels = new List<Label>();

        /// <summary>A link in the design was tapped: its target screen (e.g. "Magaza", "#" for none) and its first text.</summary>
        public event Action<string, string> Navigate;

        DesignView(string screen, DTree tree)
        {
            Screen = screen;
            _tree = tree;
            Root = new VisualElement { name = screen, pickingMode = PickingMode.Ignore };
            Root.style.position = Position.Absolute;
            Root.style.left = 0; Root.style.top = 0; Root.style.right = 0; Root.style.bottom = 0;
            Root.style.overflow = Overflow.Hidden;
            foreach (DNode n in tree.nodes) _nodes[n.id] = n;
            foreach (DNode n in tree.nodes) Add(n);
        }

        public static DesignView Load(string screen)
        {
            var json = Resources.Load<TextAsset>("Design/" + screen);
            if (json == null) throw new ArgumentException("no design for screen " + screen);
            return new DesignView(screen, JsonUtility.FromJson<DTree>(json.text));
        }

        // ---------------------------------------------------------------- building

        void Add(DNode n)
        {
            VisualElement parent = n.parent < 0 ? Root : (_byId.ContainsKey(n.parent) ? _byId[n.parent] : null);
            if (parent == null) return;
            DNode p = n.parent < 0 ? null : _nodes[n.parent];
            float px = p != null ? p.x : 0f, py = p != null ? p.y : 0f;

            if (n.kind == "text") { parent.Add(MakeLabel(n, px, py)); return; }
            VisualElement e = BuildElement(n, px, py);
            _byId[n.id] = e;
            parent.Add(e);
        }

        VisualElement BuildElement(DNode n, float px, float py)
        {
            var e = new VisualElement { name = "n" + n.id };
            if (!string.IsNullOrEmpty(n.cls)) foreach (string c in n.cls.Split(' ')) if (c.Length > 0) e.AddToClassList("d-" + c);
            Place(e, n.x - px, n.y - py, n.w, n.h);
            if (n.parent < 0)
            {
                // the screen itself fills the panel; its background stretches with it
                e.style.left = 0; e.style.top = 0; e.style.width = Length.Percent(100); e.style.height = Length.Percent(100);
            }
            else if (n.parent == RootNodeId && n.y + n.h / 2f > FrameH * 0.62f)
            {
                // things in the lower part of the frame (bottom bar, main buttons) stay with the bottom edge on taller screens
                e.style.top = StyleKeyword.Auto;
                e.style.bottom = FrameH - (n.y + n.h);
            }
            if (n.Opacity < 1f) e.style.opacity = n.Opacity;
            if (n.clip) e.style.overflow = Overflow.Hidden;

            if (n.kind == "box" || n.kind == "input")
            {
                if (n.bake == null)
                {
                    Color bg = CssColor.Parse(n.bg);
                    if (bg.a > 0f) e.style.backgroundColor = bg;
                    if (n.bw != null && n.bw.Length == 4)
                    {
                        e.style.borderTopWidth = n.bw[0]; e.style.borderRightWidth = n.bw[1]; e.style.borderBottomWidth = n.bw[2]; e.style.borderLeftWidth = n.bw[3];
                        e.style.borderTopColor = CssColor.Parse(n.bc[0]); e.style.borderRightColor = CssColor.Parse(n.bc[1]);
                        e.style.borderBottomColor = CssColor.Parse(n.bc[2]); e.style.borderLeftColor = CssColor.Parse(n.bc[3]);
                    }
                }
                if (n.br != null && n.br.Length == 4)
                {
                    e.style.borderTopLeftRadius = n.br[0]; e.style.borderTopRightRadius = n.br[1];
                    e.style.borderBottomRightRadius = n.br[2]; e.style.borderBottomLeftRadius = n.br[3];
                }
            }
            if (!string.IsNullOrEmpty(n.img)) e.Add(MakeImage(n));

            if (n.kind == "input") e.Add(MakeInput(n));

            if (!string.IsNullOrEmpty(n.href))
            {
                string target = n.href, label = n.label;
                e.pickingMode = PickingMode.Position;
                e.RegisterCallback<ClickEvent>(ev => { ev.StopPropagation(); if (Navigate != null) Navigate(target, label); });
                // pressed: a little smaller and darker (HANDOFF §5.1)
                e.RegisterCallback<PointerDownEvent>(ev => { e.style.scale = new Scale(new Vector3(0.97f, 0.97f, 1f)); e.style.unityBackgroundImageTintColor = new Color(0.94f, 0.94f, 0.94f); });
                e.RegisterCallback<PointerUpEvent>(ev => { e.style.scale = StyleKeyword.Null; e.style.unityBackgroundImageTintColor = StyleKeyword.Null; });
                e.RegisterCallback<PointerLeaveEvent>(ev => { e.style.scale = StyleKeyword.Null; e.style.unityBackgroundImageTintColor = StyleKeyword.Null; });
            }
            else e.pickingMode = PickingMode.Ignore;
            return e;
        }

        int RootNodeId { get { return _tree.nodes.Length > 0 ? _tree.nodes[0].id : 0; } }

        static void Place(VisualElement e, float x, float y, float w, float h)
        {
            e.style.position = Position.Absolute;
            e.style.left = x; e.style.top = y; e.style.width = w; e.style.height = h;
            e.style.marginLeft = 0; e.style.marginTop = 0; e.style.marginRight = 0; e.style.marginBottom = 0;
            e.style.paddingLeft = 0; e.style.paddingTop = 0; e.style.paddingRight = 0; e.style.paddingBottom = 0;
        }

        VisualElement MakeImage(DNode n)
        {
            // a picture several screens use is kept once, in Design/_shared (tools/content.py)
            string file = System.IO.Path.GetFileNameWithoutExtension(n.img);
            var tex = Resources.Load<Texture2D>("Design/" + Screen + "/" + file) ?? Resources.Load<Texture2D>("Design/_shared/" + file);
            var img = new VisualElement { name = "img", pickingMode = PickingMode.Ignore };
            DRect r = n.imgRect;
            Place(img, r.x - n.x, r.y - n.y, r.w, r.h);
            if (n.parent < 0) { img.style.left = 0; img.style.top = 0; img.style.width = Length.Percent(100); img.style.height = Length.Percent(100); }
            img.style.backgroundImage = new StyleBackground(tex);
            img.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(Length.Percent(100), Length.Percent(100)));
            return img;
        }

        Label MakeLabel(DNode n, float px, float py)
        {
            DFont f = n.font;
            // the design is in Azerbaijani; other languages look the same text up (Loc)
            var l = new Label(Decorate(Loc.T(n.text), f)) { name = "t" + n.id, pickingMode = PickingMode.Ignore };
            float slack = 6f;   // the game's text engine measures a hair differently from the browser
            float x = n.x - px, w = n.w + slack;
            TextAnchor anchor = TextAnchor.MiddleLeft;
            if (f != null && f.align == "center") { anchor = TextAnchor.MiddleCenter; x -= slack / 2f; }
            else if (f != null && (f.align == "right" || f.align == "end")) { anchor = TextAnchor.MiddleRight; x -= slack; }
            else if (Loc.Lang != "az" && n.x > 200f && n.x + n.w > 300f)
            {
                // a value at the right end of a row ("Bağla", "Matç, turnir"): translations are longer, so it keeps
                // its right edge and grows to the left instead of running off the card
                anchor = TextAnchor.MiddleRight;
                float grow = 160f;
                x -= grow; w += grow;
            }
            Place(l, x, n.y - py, w, n.h);
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.overflow = Overflow.Visible;
            l.style.unityTextAlign = anchor;
            if (f != null)
            {
                l.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get(f.family, f.weight, f.italic));
                l.style.fontSize = f.size;
                l.style.color = CssColor.Parse(f.color);
                // CSS spacing is in pixels; the game's text engine counts it in hundredths of the font size
                if (f.ls != 0f && f.size > 0f) l.style.letterSpacing = f.ls / f.size * 100f;
            }
            l.userData = n;
            _labels.Add(l);
            return l;
        }

        static string Decorate(string text, DFont f)
        {
            if (f == null) return text;
            if (f.strike) text = "<s>" + text + "</s>";
            if (f.underline) text = "<u>" + text + "</u>";
            return text;
        }

        /// <summary>
        /// A text field that looks like the design's: no box of its own (the design draws it), the design's
        /// font, and the placeholder drawn as a label in the design's placeholder colour.
        /// </summary>
        VisualElement MakeInput(DNode n)
        {
            var holder = new VisualElement { name = "input" };
            Place(holder, 0, 0, n.w, n.h);
            var field = new TextField { name = "field" };
            Place(field, n.padLeft, 0, n.w - n.padLeft, n.h);
            VisualElement box = field.Q(className: TextField.inputUssClassName);
            if (box != null)
            {
                box.style.backgroundColor = Color.clear;
                box.style.borderTopWidth = 0; box.style.borderRightWidth = 0; box.style.borderBottomWidth = 0; box.style.borderLeftWidth = 0;
                box.style.paddingLeft = 0; box.style.paddingRight = 0; box.style.marginLeft = 0; box.style.marginRight = 0;
                box.style.unityTextAlign = TextAnchor.MiddleLeft;
            }
            var placeholder = new Label(Loc.T(n.placeholder)) { name = "placeholder", pickingMode = PickingMode.Ignore };
            Place(placeholder, n.padLeft, 0, n.w - n.padLeft, n.h);
            placeholder.style.unityTextAlign = TextAnchor.MiddleLeft;
            placeholder.style.whiteSpace = WhiteSpace.NoWrap;
            if (n.font != null)
            {
                var font = FontDefinition.FromFont(DesignFonts.Get(n.font.family, n.font.weight, n.font.italic));
                field.style.unityFontDefinition = font; placeholder.style.unityFontDefinition = font;
                field.style.fontSize = n.font.size; placeholder.style.fontSize = n.font.size;
                field.style.color = CssColor.Parse(n.font.color);
                if (box != null) box.style.color = CssColor.Parse(n.font.color);
            }
            placeholder.style.color = CssColor.Parse(n.placeholderColor);
            field.RegisterValueChangedCallback(ev => placeholder.style.display = string.IsNullOrEmpty(ev.newValue) ? DisplayStyle.Flex : DisplayStyle.None);
            holder.Add(field);
            holder.Add(placeholder);
            holder.pickingMode = PickingMode.Ignore;
            return holder;
        }

        /// <summary>The text typed into the design's input field (the first one on the screen unless named).</summary>
        public TextField Input()
        {
            return Root.Q<TextField>("field");
        }

        // ---------------------------------------------------------------- finding things to bind live data to

        /// <summary>The label that shows <paramref name="sample"/> in the design (the n-th one if it appears more than once).</summary>
        public Label Text(string sample, int nth = 0)
        {
            foreach (Label l in _labels)
                if (((DNode)l.userData).text == sample && nth-- == 0) return l;
            return null;
        }

        /// <summary>Sets the text that reads <paramref name="sample"/> in the design. Returns false when there is none.</summary>
        public bool SetText(string sample, string value, int nth = 0)
        {
            Label l = Text(sample, nth);
            if (l == null) return false;
            l.text = Decorate(Loc.T(value), ((DNode)l.userData).font);
            return true;
        }

        /// <summary>
        /// Like <see cref="SetText"/>, for a label in a fixed box (a badge, a pill): when the live text (or a translation)
        /// is wider than the design's box, the font shrinks to fit, down to 70% of the design size.
        /// </summary>
        public bool FitText(string sample, string value, int nth = 0)
        {
            Label l = Text(sample, nth);
            if (l == null) return false;
            l.text = Decorate(Loc.T(value), ((DNode)l.userData).font);
            float size = ((DNode)l.userData).font != null ? ((DNode)l.userData).font.size : 0f;
            if (size <= 0f) return true;
            l.style.fontSize = size;
            if (l.userData is DNode && !_fitting.Contains(l))
            {
                _fitting.Add(l);
                l.RegisterCallback<GeometryChangedEvent>(_ => Fit(l, size));
            }
            l.schedule.Execute(() => Fit(l, size));
            return true;
        }

        readonly HashSet<Label> _fitting = new HashSet<Label>();

        /// <summary>Shrinks <paramref name="l"/>'s font (down to 70% of <paramref name="designSize"/>) until its text fits
        /// <paramref name="maxWidth"/> (its own box when 0); call again after the text changes.</summary>
        public static void FitLabel(Label l, float designSize, float maxWidth = 0f)
        {
            Fit(l, designSize, maxWidth);
            l.schedule.Execute(() => Fit(l, designSize, maxWidth));
        }

        static void Fit(Label l, float designSize, float maxWidth = 0f)
        {
            float box = maxWidth > 0f ? maxWidth : l.layout.width;   // a given width wins: centred labels may be narrower or wider than their text
            if (float.IsNaN(box) || box <= 0f) return;
            float now = l.resolvedStyle.fontSize > 0f ? l.resolvedStyle.fontSize : designSize;
            float need = l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            if (need <= 0f) return;
            // the size the text would need at the design size, then clamp; only shrink, never grow past the design
            float fit = Mathf.Clamp(designSize * box / (need * designSize / now) - 0.1f, designSize * 0.7f, designSize);
            if (Mathf.Abs(fit - now) > 0.25f) l.style.fontSize = fit;
        }

        public IEnumerable<Label> Labels { get { return _labels; } }

        public IEnumerable<DNode> Nodes { get { return _tree.nodes; } }

        /// <summary>The first element whose design rectangle matches (for parts that carry no class or text).</summary>
        public DNode Find(System.Func<DNode, bool> match)
        {
            foreach (DNode n in _tree.nodes) if (match(n)) return n;
            return null;
        }

        /// <summary>Swaps an element's baked picture for another texture (an item's art, another card style).</summary>
        public void SetPicture(int id, Texture texture)
        {
            VisualElement img = Picture(id);
            if (img != null && texture != null) img.style.backgroundImage = new StyleBackground(texture as Texture2D);
        }

        public DNode Data(int id) { DNode n; return _nodes.TryGetValue(id, out n) ? n : null; }

        public void Show(int id, bool visible)
        {
            VisualElement e = Node(id);
            if (e != null) e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The element of the link labelled <paramref name="label"/> (e.g. the "OYNA" button).</summary>
        public VisualElement Link(string label)
        {
            foreach (DNode n in _tree.nodes) if (n.href != null && n.label == label) return Node(n.id);
            return null;
        }

        /// <summary>The nearest element around a label (the box that holds it).</summary>
        public VisualElement Holder(string sample)
        {
            Label l = Text(sample);
            return l != null ? l.parent : null;
        }

        /// <summary>The baked picture of an element, to swap it (e.g. a gold card for a plain one).</summary>
        public VisualElement Picture(int id)
        {
            VisualElement e = Node(id);
            return e != null ? e.Q("img") : null;
        }

        /// <summary>
        /// Builds another copy of a designed element (with everything in it) under <paramref name="parent"/>,
        /// moved by (dx, dy): list rows and cards are drawn once in the design and repeated for real data.
        /// Returns the copy; its labels are found with <see cref="CopyText"/>.
        /// </summary>
        public VisualElement Clone(int id, VisualElement parent, float dx, float dy)
        {
            DNode n = Data(id);
            if (n == null) return null;
            var map = new Dictionary<int, VisualElement>();
            VisualElement copy = null;
            foreach (DNode m in _tree.nodes)
            {
                bool inside = m.id == id;
                for (int p = m.parent; !inside && p >= 0; p = _nodes[p].parent) if (p == id) inside = true;
                if (!inside) continue;
                VisualElement into = m.id == id ? parent : (map.ContainsKey(m.parent) ? map[m.parent] : null);
                if (into == null) continue;
                // the copy sits where the original sits inside the same parent, moved by (dx, dy); its insides keep their places
                DNode frame = m.id == id ? Data(n.parent) : _nodes[m.parent];
                float px = (frame != null ? frame.x : 0f) - (m.id == id ? dx : 0f);
                float py = (frame != null ? frame.y : 0f) - (m.id == id ? dy : 0f);
                if (m.kind == "text") { into.Add(MakeLabel(m, px, py)); continue; }
                var e = BuildElement(m, px, py);
                map[m.id] = e;
                into.Add(e);
                if (m.id == id) copy = e;
            }
            return copy;
        }

        public static Label CopyText(VisualElement copy, string sample)
        {
            foreach (Label l in copy.Query<Label>().ToList()) if (((DNode)l.userData).text == sample) return l;
            return null;
        }

        public VisualElement Node(int id) { VisualElement e; return _byId.TryGetValue(id, out e) ? e : null; }

        /// <summary>Elements carrying a design class, e.g. "pill" or "btn-gold", in document order.</summary>
        public List<VisualElement> ByClass(string cls) { return Root.Query(className: "d-" + cls).ToList(); }

        /// <summary>The element that contains the label reading <paramref name="sample"/> and has the design class <paramref name="cls"/>.</summary>
        public VisualElement Around(string sample, string cls)
        {
            VisualElement e = Text(sample);
            while (e != null && !e.ClassListContains("d-" + cls)) e = e.parent;
            return e;
        }

        /// <summary>Links whose target is <paramref name="screen"/>.</summary>
        public IEnumerable<DNode> LinksTo(string screen)
        {
            foreach (DNode n in _tree.nodes) if (n.href == screen) yield return n;
        }
    }
}
