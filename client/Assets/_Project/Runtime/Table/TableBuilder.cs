using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Builds the visible table from the same <see cref="TableSpec"/> the physics uses, so what the
    /// player sees is exactly what the balls collide with. Core X is world X, Core Y is world Z, up is Y.
    /// </summary>
    public static class TableBuilder
    {
        public const float NoseHeight = 0.036f, RailHeight = 0.041f, CushionDepth = 0.042f, RailWidth = 0.092f;
        const float Bevel = 0.016f, BevelDrop = 0.012f;
        const float ClothUv = 5f, WoodUv = 2.2f;

        public static Vector3 ToWorld(FxVec2 p, float y = 0f) { return new Vector3(p.X.ToFloat(), y, p.Y.ToFloat()); }

        public static Transform Build(TableSpec spec, GameArt art, Transform parent)
        {
            var root = new GameObject("Table").transform;
            root.SetParent(parent, false);
            float hx = spec.HalfWidth.ToFloat(), hy = spec.HalfLength.ToFloat();
            float ix = hx + CushionDepth, iy = hy + CushionDepth, ox = ix + RailWidth, oy = iy + RailWidth;

            // the club room's floor (design 05b) and the table's shadow on it
            Room(root, art, ox, oy);
            var drop = new MeshKit { Tint = new Color32(0, 0, 0, 215) };
            drop.FlatQuad(new Vector3(0.03f, -0.085f, -0.05f), ox + 0.42f, oy + 0.42f);
            MeshKit.Object("TableShadow", root, drop.Bake("TableShadow"), art.BlobShadow, false);

            // cloth
            var cloth = new MeshKit();
            cloth.Quad(new Vector3(-ix, 0, -iy), new Vector3(-ix, 0, iy), new Vector3(ix, 0, iy), new Vector3(ix, 0, -iy), ClothUv);
            MeshKit.Object("Cloth", root, cloth.Bake("Cloth"), art.Cloth, false);

            // the club lamp's pool of light on the cloth, towards the top left: the designer's scene has a warm spot there
            // (scene3d/scene.html: '#ffd9a0' from (-.95, .74, -.38)); extra lights are off in this project, so a soft
            // warm glow is laid on the cloth instead, under the spots and the balls' shadows
            var pool = new MeshKit { Tint = new Color32(255, 217, 160, 30) };
            pool.FlatQuad(new Vector3(-hx * 0.42f, 0.0003f, hy * 0.40f), hx * 1.25f, hy * 0.95f);
            MeshKit.Object("LampPool", root, pool.Bake("LampPool"), art.BlobShadow, false);

            // spots
            var marks = new MeshKit { Tint = new Color32(255, 255, 255, 46) };
            marks.Ring(new Vector3(0, 0.0006f, hy / 2), 0, 0.009f, 20);
            marks.Ring(new Vector3(0, 0.0006f, -hy / 2), 0, 0.009f, 20);
            MeshKit.Object("Spots", root, marks.Bake("Spots"), art.BlobShadow, false);

            // cushions: one sloped strip per physics segment
            var cushion = new MeshKit();
            foreach (var seg in spec.Cushions)
            {
                Vector3 a = ToWorld(seg.A), b = ToWorld(seg.B);
                Vector3 back = -new Vector3(seg.Normal.X.ToFloat(), 0, seg.Normal.Y.ToFloat());
                Vector3 up = Vector3.up;
                cushion.QuadUp(a + up * NoseHeight, b + up * NoseHeight, b + back * CushionDepth + up * RailHeight, a + back * CushionDepth + up * RailHeight, ClothUv);
                // the face under the nose
                Vector3 fa = a + back * 0.012f, fb = b + back * 0.012f;
                Vector3 n = Vector3.Cross(b - a, up);
                if (Vector3.Dot(n, back) > 0) cushion.Quad(a + up * NoseHeight, b + up * NoseHeight, fb, fa, ClothUv);
                else cushion.Quad(b + up * NoseHeight, a + up * NoseHeight, fa, fb, ClothUv);
            }
            MeshKit.Object("Cushions", root, cushion.Bake("Cushions"), art.Cushion);

            // the lamp lights the middle of the cloth more than its edges
            var shade = new MeshKit { Tint = new Color32(0, 0, 0, 255) };
            shade.FlatQuad(new Vector3(0, 0.0005f, 0), hx, hy);
            MeshKit.Object("ClothShade", root, shade.Bake("ClothShade"), art.ClothShade, false);

            // rails: one profile swept around the table (straight sides and rounded corners alike)
            var wood = new MeshKit();
            var gold = new MeshKit();
            float y = RailHeight, low = -0.08f, w = RailWidth;
            var origins = new System.Collections.Generic.List<Vector3>();
            var outs = new System.Collections.Generic.List<Vector3>();
            float[] cx = { ix, -ix, -ix, ix }, cz = { iy, iy, -iy, -iy };
            // square outer corners (design 05b): from each side's normal to the corner's diagonal and on to the next side
            for (int c = 0; c < 4; c++)
            {
                float a0 = c * Mathf.PI / 2, a1 = (c + 1) * Mathf.PI / 2;
                Vector3 n0 = new Vector3(Mathf.Round(Mathf.Cos(a0)), 0, Mathf.Round(Mathf.Sin(a0)));
                Vector3 n1 = new Vector3(Mathf.Round(Mathf.Cos(a1)), 0, Mathf.Round(Mathf.Sin(a1)));
                foreach (Vector3 d in new[] { n0, n0 + n1, n1 })
                {
                    origins.Add(new Vector3(cx[c], 0, cz[c]));
                    outs.Add(d);
                }
            }
            for (int s = 0; s < origins.Count; s++)
            {
                int n = (s + 1) % origins.Count;
                Vector3 o0 = origins[s], o1 = origins[n], d0 = outs[s], d1 = outs[n], up = Vector3.up;
                wood.SwapUv = Mathf.Abs(d0.z) > Mathf.Abs(d0.x);   // grain follows the rail
                wood.QuadUp(o0 + up * y, o1 + up * y, o1 + d1 * (w - Bevel) + up * y, o0 + d0 * (w - Bevel) + up * y, WoodUv);
                wood.QuadUp(o0 + d0 * (w - Bevel) + up * y, o1 + d1 * (w - Bevel) + up * y, o1 + d1 * w + up * (y - BevelDrop), o0 + d0 * w + up * (y - BevelDrop), WoodUv);
                Vector3 e0 = o0 + d0 * w, e1 = o1 + d1 * w;
                wood.Quad(e1 + up * (y - BevelDrop), e0 + up * (y - BevelDrop), e0 + up * low, e1 + up * low, WoodUv);
                // the inlaid line where the bevel starts
                float lift = y + 0.0005f;
                gold.QuadUp(o0 + d0 * (w - Bevel - 0.0045f) + up * lift, o1 + d1 * (w - Bevel - 0.0045f) + up * lift, o1 + d1 * (w - Bevel) + up * lift, o0 + d0 * (w - Bevel) + up * lift);
            }
            MeshKit.Object("Rails", root, wood.Bake("Rails"), art.Wood);
            MeshKit.Object("RailInlay", root, gold.Bake("RailInlay"), art.Gold, false);
            CornerOrnaments(root, art, ox, oy, y + 0.0008f);

            // pockets: a deep hole, a leather lip, and a gold iron on the outside
            var holes = new MeshKit();
            var irons = new MeshKit();
            var liners = new MeshKit();
            for (int k = 0; k < spec.Pockets.Length; k++)
            {
                Vector3 c = ToWorld(spec.Pockets[k].Center, RailHeight + 0.0012f);
                bool corner = k < 4;
                float radius = corner ? 0.054f : 0.050f;
                if (!corner) c.x += Mathf.Sign(c.x) * 0.006f;
                holes.Ring(c, 0, radius, 48);
                float outward = corner ? Mathf.Atan2(Mathf.Sign(c.z), Mathf.Sign(c.x)) : (c.x > 0 ? 0 : Mathf.PI);
                float half = corner ? 1.9f : 1.5f;
                liners.Arc(c + Vector3.up * 0.0004f, radius - 0.008f, radius + 0.001f, outward - half, outward + half, 40);
                // a thin bronze ring on the rail side only: over the cushion and felt, where the ball drops in, it
                // would stand out as a lump
                irons.Arc(c + Vector3.up * 0.0008f, radius - 0.0005f, radius + 0.0065f, outward - half, outward + half, 48);
            }
            MeshKit.Object("PocketHoles", root, holes.Bake("PocketHoles"), art.PocketHole, false);
            MeshKit.Object("PocketLiners", root, liners.Bake("PocketLiners"), art.PocketLiner, false);
            MeshKit.Object("PocketIrons", root, irons.Bake("PocketIrons"), art.Gold, false);

            // sights (diamonds) in mother-of-pearl
            var sights = new MeshKit();
            float mid = (0.0155f + w - Bevel - 0.0045f) * 0.5f, sy = RailHeight + 0.0008f;
            for (int i = 1; i <= 3; i++)
            {
                float z = hy * i / 4f;
                foreach (float sign in new[] { -1f, 1f })
                {
                    Diamond(sights, new Vector3(ix + mid, sy, sign * z), false);
                    Diamond(sights, new Vector3(-ix - mid, sy, sign * z), false);
                }
            }
            for (int i = -1; i <= 1; i++)
            {
                Diamond(sights, new Vector3(hx * i / 2f, sy, iy + mid), true);
                Diamond(sights, new Vector3(hx * i / 2f, sy, -iy - mid), true);
            }
            MeshKit.Object("Sights", root, sights.Bake("Sights"), art.Pearl, false);
            return root;
        }

        // where the table sits in the designer's room picture (Resources/Room/club, from tools/design/room.py):
        // the picture is 780 × 1688 inside a canvas 1.5 times bigger, the table's rails span 640 × 1127 of it
        // around the point (350, 846.5)
        const float RoomW = 780f, RoomH = 1688f, RoomPad = 1.5f, RoomTableLength = 1127f, RoomTableX = 350f, RoomTableY = 846.5f;
        const float FloorY = -0.09f;

        /// <summary>The floor of the club room at the design's scale, so the plant, lamp and carpet sit round the table as drawn.</summary>
        static void Room(Transform root, GameArt art, float ox, float oy)
        {
            Material mat = art.Floor;
            float s = 2f * oy / RoomTableLength;   // metres per pixel of the picture
            s *= 1.02f;                             // the floor lies lower than the rails: a little bigger, it looks the same from above
            var tex = Resources.Load<Texture2D>("Room/club");
            var floor = new MeshKit();
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                mat = new Material(art.Floor) { name = "RoomFloor" };
                mat.SetTexture("_BaseMap", tex);
                mat.mainTexture = tex;
                mat.SetColor("_BaseColor", Color.white);
                var centre = new Vector3((RoomW / 2f - RoomTableX) * s, FloorY, (RoomTableY - RoomH / 2f) * s);
                floor.FlatQuad(centre, RoomW * RoomPad / 2f * s, RoomH * RoomPad / 2f * s);
            }
            else floor.FlatQuad(new Vector3(0, FloorY, 0), 6f, 6f);
            MeshKit.Object("Floor", root, floor.Bake("Floor"), mat, false);
        }

        /// <summary>
        /// The gold drawing at each outer corner of the rails (scene3d/table.html, ornTex): a 0.34 m square in the
        /// designer's table, 0.724 of that here, laid on the rail top with the triangle in the outer corner.
        /// The picture is white (Resources/Table3D/ornament, tools/design/table3d.py); Looks tints it with the inlay's
        /// metal and shows it only on the tables that have it.
        /// </summary>
        static void CornerOrnaments(Transform root, GameArt art, float ox, float oy, float y)
        {
            var tex = Resources.Load<Texture2D>("Table3D/ornament");
            if (tex == null) return;
            var mat = new Material(art.BlobShadow) { name = "CornerOrnament" };
            mat.SetTexture("_MainTex", tex);
            mat.SetColor("_Color", new Color(0.85f, 0.667f, 0.333f, 1f));
            const float size = 0.34f * 0.724f;
            var kit = new MeshKit();
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    // the picture's top left (uv 0,1) at the outer corner, its x along the end rail, its y along the side rail
                    var p = new Vector3(sx * ox, y, sz * oy);
                    Vector3 ax = new Vector3(-sx * size, 0, 0), az = new Vector3(0, 0, -sz * size);
                    kit.UvQuad(p, p + ax, p + ax + az, p + az, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0));
                }
            MeshKit.Object("CornerOrnaments", root, kit.Bake("CornerOrnaments"), mat, false);
        }

        static void Diamond(MeshKit kit, Vector3 c, bool alongX)
        {
            float longHalf = 0.0095f, shortHalf = 0.0050f;
            Vector3 l = alongX ? Vector3.right * longHalf : Vector3.forward * longHalf;
            Vector3 s = alongX ? Vector3.forward * shortHalf : Vector3.right * shortHalf;
            kit.QuadUp(c - l, c + s, c + l, c - s);
        }
    }
}
