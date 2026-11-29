using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The match camera. Three views of the same table: straight down (the whole table between the side controls),
    /// an angle from the player's end, and behind the cue ball looking down the aim line. The player can pinch to
    /// zoom and move the view with two fingers; a double tap brings back the whole table. The camera glides between
    /// poses and never changes what happens on the table: aiming goes through the same table point under the finger.
    /// </summary>
    public sealed class CameraRig
    {
        public enum View { Top, Angle, Cue }

        public View Mode = (View)Mathf.Clamp(PlayerPrefs.GetInt("kiy.view", 0), 0, 2);
        public float Zoom { get; private set; } = 1f;
        public Vector2 Pan { get; private set; }   // the point of the table at the centre of the view (x, z), metres

        public const float MaxZoom = 3.2f;
        const float TopFov = 26f, AngleFov = 32f, CueFov = 44f;

        readonly Camera _cam;
        Vector2 _half = new Vector2(0.6f, 1.06f);   // half the table with its rails
        float _baseHeight = 4.8f;
        Vector3 _pos;
        Quaternion _rot = Quaternion.Euler(90, 0, 0);
        float _fov = TopFov;
        bool _snap = true;
        float _shotZoom;   // the brief push-in at the moment of a stroke (Ayarlar → Zərbədə yaxınlaşma)
        float _shift;      // the top view moves the table left of centre by this much (metres at 1x), clear of the power bar

        // where design 05b puts the table on the 390 × 844 screen: its middle at x 174 of 390, its rails 564 of 844 high
        // and 331 of 390 wide; the picture is taken from a little towards the player's end (10° off straight down)
        const float FrameX = 174f / 390f, FrameHeight = 564f / 844f, FrameWidth = 331f / 390f, TopPitch = 80f;

        public CameraRig(Camera cam) { _cam = cam; }

        /// <summary>The table's size and the picture's shape: the top view's height keeps the whole table in frame.</summary>
        public void Fit(Vector2 tableHalf, float aspect)
        {
            _half = tableHalf;
            aspect = Mathf.Max(0.1f, aspect);
            float visibleHeight = Mathf.Max(2 * tableHalf.y / FrameHeight, 2 * tableHalf.x / (FrameWidth * aspect));
            _baseHeight = visibleHeight / (2f * Mathf.Tan(TopFov * 0.5f * Mathf.Deg2Rad));
            _shift = (0.5f - FrameX) * visibleHeight * aspect;
            _snap = true;
        }

        public void SetView(View v)
        {
            Mode = v;
            PlayerPrefs.SetInt("kiy.view", (int)v);
            PlayerPrefs.Save();
            Zoom = 1f; Pan = Vector2.zero;   // a new view starts from the whole table
        }

        public View Next() { SetView((View)(((int)Mode + 1) % 3)); return Mode; }

        public void Reset() { Zoom = 1f; Pan = Vector2.zero; }

        public void Snap() { _snap = true; }

        /// <summary>Pinch: a factor &gt; 1 brings the table closer.</summary>
        public void ZoomBy(float factor) { Zoom = Mathf.Clamp(Zoom * factor, 1f, MaxZoom); ClampPan(); }

        /// <summary>Pinch round a point of the table (x, z): that point stays under the fingers.</summary>
        public void ZoomAt(float factor, Vector2 point)
        {
            float before = Zoom;
            ZoomBy(factor);
            if (Mode == View.Cue || Zoom == before) return;
            float k = before / Zoom;
            Pan = point + (Pan - point) * k;
            ClampPan();
        }

        /// <summary>Two fingers moved by <paramref name="pixels"/> on a picture <paramref name="viewHeightPx"/> high: the table follows them.</summary>
        public void PanBy(Vector2 pixels, float viewHeightPx)
        {
            if (Mode == View.Cue || viewHeightPx <= 1f) return;
            // metres per pixel at the table, for the current height
            float visible = 2f * (_baseHeight / Zoom) * Mathf.Tan(TopFov * 0.5f * Mathf.Deg2Rad);
            float k = visible / viewHeightPx;
            Pan -= new Vector2(pixels.x, pixels.y) * k;
            ClampPan();
        }

        void ClampPan()
        {
            // zoomed in, the view may travel as far as the table's edge reaches the middle; at 1x it stays centred
            float free = 1f - 1f / Zoom;
            Pan = new Vector2(Mathf.Clamp(Pan.x, -_half.x * free, _half.x * free), Mathf.Clamp(Pan.y, -_half.y * free, _half.y * free));
        }

        /// <summary>A stroke was played: a short push towards the cue ball if the player wants it.</summary>
        public void Stroke() { if (PlayerPrefs.GetInt("kiy.zoom", 1) == 1) _shotZoom = 1f; }

        /// <param name="ball">cue ball centre</param>
        /// <param name="aim">aim angle on the table (radians, from +x towards +z)</param>
        /// <param name="rolling">balls are moving: the view behind the cue steps back to watch them</param>
        public void Tick(float dt, Vector3 ball, float aim, bool rolling)
        {
            View view = Mode == View.Cue && rolling ? View.Angle : Mode;
            float zoom = Mode == View.Cue && rolling ? 1f : Zoom;
            Vector2 pan = Mode == View.Cue && rolling ? Vector2.zero : Pan;
            // the push-in at a stroke: up to 1.35x towards the cue ball, easing out over ~0.8 s
            if (_shotZoom > 0f)
            {
                float k = Mathf.Sin(Mathf.Clamp01(_shotZoom) * Mathf.PI * 0.5f);
                if (view != View.Cue)
                {
                    zoom *= 1f + 0.35f * k;
                    pan = Vector2.Lerp(pan, new Vector2(ball.x, ball.z) * 0.5f, k * 0.6f);
                }
                _shotZoom -= dt / 0.8f;
            }

            Vector3 pos;
            Quaternion rot;
            float fov;
            Vector3 focus = new Vector3(pan.x, 0f, pan.y);
            switch (view)
            {
                case View.Angle:
                {
                    // from the player's end of the table (the bottom of the top view), 56° down
                    float d = _baseHeight * 0.86f / zoom;
                    float pitch = 56f * Mathf.Deg2Rad;
                    pos = focus + new Vector3(0f, Mathf.Sin(pitch) * d, -Mathf.Cos(pitch) * d);
                    rot = Quaternion.LookRotation(focus - pos, Vector3.up);
                    fov = AngleFov;
                    break;
                }
                case View.Cue:
                {
                    // behind the cue ball, low, looking along the aim; a pinch moves the camera closer to the ball
                    Vector3 dir = new Vector3(Mathf.Cos(aim), 0f, Mathf.Sin(aim));
                    float back = Mathf.Lerp(0.62f, 0.22f, (zoom - 1f) / (MaxZoom - 1f));
                    pos = ball - dir * back + Vector3.up * (back * 0.42f + 0.04f);
                    Vector3 look = ball + dir * 0.55f;
                    rot = Quaternion.LookRotation(look - pos, Vector3.up);
                    fov = CueFov;
                    break;
                }
                default:
                {
                    // nearly straight down from the player's end; the camera steps right so the table sits left of centre
                    float d = _baseHeight / zoom;
                    float pitch = TopPitch * Mathf.Deg2Rad;
                    pos = focus + new Vector3(0f, Mathf.Sin(pitch) * d, -Mathf.Cos(pitch) * d);
                    rot = Quaternion.LookRotation(focus - pos, Vector3.up);
                    pos += Vector3.right * (A11y.HandSign * _shift / zoom);   // left-hand mode: the table moves right, the bar left
                    fov = TopFov;
                    break;
                }
            }

            if (_snap) { _pos = pos; _rot = rot; _fov = fov; _snap = false; }
            else
            {
                float t = 1f - Mathf.Exp(-dt * 7f);
                _pos = Vector3.Lerp(_pos, pos, t);
                _rot = Quaternion.Slerp(_rot, rot, t);
                _fov = Mathf.Lerp(_fov, fov, t);
            }
            _pos = AboveRails(_pos);
            _cam.transform.SetPositionAndRotation(_pos, _rot);
            _cam.fieldOfView = _fov;
            // close views need a near plane at the ball; the top view keeps a slab round the table and the floor
            bool top = view == View.Top && _shotZoom <= 0f;
            _cam.nearClipPlane = top ? Mathf.Max(0.05f, _pos.y - 0.9f) : 0.02f;
            _cam.farClipPlane = top ? _pos.y + 1.2f : 12f;
        }

        /// <summary>
        /// A low camera (behind the cue, or gliding down to it after the balls stop) must never go behind or into the
        /// rails: from there the picture is the rail's dark side for a moment, a black flash. Past the cushions'
        /// edge the camera is kept above the rail, the higher the further out it is.
        /// </summary>
        Vector3 AboveRails(Vector3 p)
        {
            float ix = _half.x - TableBuilder.RailWidth - TableBuilder.CushionDepth, iz = _half.y - TableBuilder.RailWidth - TableBuilder.CushionDepth;
            float outBy = Mathf.Max(0f, Mathf.Max(Mathf.Abs(p.x) - ix, Mathf.Abs(p.z) - iz));
            if (outBy <= 0f) return p;
            p.y = Mathf.Max(p.y, TableBuilder.RailHeight + 0.06f + outBy * 0.9f);
            return p;
        }

        public static string Name(View v) { return Loc.T(v == View.Cue ? "Kiy arxası" : v == View.Angle ? "Bucaq" : "Yuxarıdan"); }
    }
}
