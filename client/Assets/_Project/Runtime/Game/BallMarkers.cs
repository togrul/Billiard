using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Colour-blind ball markers (Ayarlar → Əlçatanlıq): a decal layer over the balls, never part of a ball set, so
    /// every cosmetic set keeps its own look. Each ball gets a small camera-facing disc on the side towards the
    /// camera: pool balls a high-contrast number (stripes ringed twice, the 8 inverted), snooker colours a letter
    /// (Y, G, Br, Bl, P, Bk). The disc stays upright while the ball rolls under it. Atlas: tools/gen_ball_markers.py.
    /// </summary>
    public sealed class BallMarkers
    {
        const int Cols = 8, Rows = 4;
        const float Size = 1.3f;   // the disc's width in ball radii (the ball is 2)

        readonly Transform[] _marks;
        readonly float _radius;

        BallMarkers(Transform[] marks, float radius) { _marks = marks; _radius = radius; }

        /// <summary>Markers for the balls of one game (null when the atlas is missing). Children of the world: they go with it.</summary>
        public static BallMarkers Build(Transform world, GameMode game, int balls, float radius, Material overlay)
        {
            var atlas = Resources.Load<Texture2D>("A11y/ball-markers");
            if (atlas == null || overlay == null) return null;
            var mat = new Material(overlay) { name = "BallMarkers" };
            mat.SetTexture("_MainTex", atlas);
            mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);   // a ball in front hides it
            mat.renderQueue = 3050;
            var marks = new Transform[balls];
            for (int i = 0; i < balls; i++)
            {
                int cell = Cell(game, i);
                if (cell <= 0) continue;
                GameObject go = MeshKit.Object("BallMarker" + i, world, Quad(cell), mat, false);
                go.SetActive(false);
                marks[i] = go.transform;
            }
            return new BallMarkers(marks, radius);
        }

        /// <summary>The atlas cell of a ball (0: no marker). Pool and pyramid: its number; snooker: the colours only.</summary>
        public static int Cell(GameMode game, int ball)
        {
            if (ball == Rack.CueBall) return 0;
            if (game == GameMode.Snooker) return SnookerRules.IsColour(ball) ? ball : 0;
            return ball >= 1 && ball <= 15 ? ball : 0;
        }

        static Mesh Quad(int cell)
        {
            float u0 = (cell % Cols) / (float)Cols, u1 = u0 + 1f / Cols;
            float v1 = 1f - (cell / Cols) / (float)Rows, v0 = v1 - 1f / Rows;
            var m = new Mesh { name = "BallMarker" + cell };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            m.colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Each frame after the balls moved: follow every ball that is on show, facing the camera.</summary>
        public void Sync(Transform[] balls, Camera cam)
        {
            bool on = A11y.BallMarkers && cam != null;
            Transform eye = on ? cam.transform : null;
            for (int i = 0; i < _marks.Length && i < balls.Length; i++)
            {
                Transform m = _marks[i];
                if (m == null) continue;
                Transform b = balls[i];
                bool show = on && b.gameObject.activeInHierarchy;
                if (m.gameObject.activeSelf != show) m.gameObject.SetActive(show);
                if (!show) continue;
                Vector3 c = b.position;
                Vector3 to = eye.position - c;
                to = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.up;
                float scale = b.localScale.x;   // a ball dropping into a pocket shrinks; its marker with it
                m.SetPositionAndRotation(c + to * (_radius * 1.03f * scale), Quaternion.LookRotation(-to, eye.up));
                m.localScale = Vector3.one * (_radius * Size * scale);
            }
        }
    }
}
