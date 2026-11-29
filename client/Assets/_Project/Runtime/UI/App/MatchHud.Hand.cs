using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Left-hand mode (Ayarlar → Əlçatanlıq): the power bar, the spin ball, the emote button and the turn line swap
    /// sides, mirrored across the 390-wide design frame; the power percentage moves to the bar's other side. Touch
    /// zones follow by themselves (ZoneAt measures the elements where they are), and the camera shifts the table
    /// the other way (CameraRig, A11y.HandSign) so the floor beside it stays clear for the bar and fine aiming.
    /// </summary>
    public sealed partial class MatchHud
    {
        const float FrameWidth = 390f;

        /// <summary>The elements that change sides, with their place in the design (x = left edge, y = width).</summary>
        List<KeyValuePair<VisualElement, Vector2>> _sides;

        void Hand()
        {
            _sides = new List<KeyValuePair<VisualElement, Vector2>>();
            Side(_power, _powerNode);
            Side(_spin, _spinNode);
            Side(_emote, View.Find(n => n.parent == 0 && Mathf.Abs(n.w - 42) < 1 && Mathf.Abs(n.h - 42) < 1));
            // the turn line sits left of the spin ball in the design: it moves right of it
            DNode line = View.Find(n => n.parent == 0 && n.w > 200 && n.y > 700);
            if (line != null) Side(View.Node(line.id), line);
            A11y.Changed += ApplyHand;
            ApplyHand();
        }

        void Side(VisualElement e, DNode n)
        {
            if (e != null && n != null) _sides.Add(new KeyValuePair<VisualElement, Vector2>(e, new Vector2(n.x, n.w)));
        }

        /// <summary>Puts the controls on the side the player chose (called again whenever the setting changes).</summary>
        public void ApplyHand()
        {
            if (_sides == null) return;
            bool left = A11y.LeftHand;
            foreach (KeyValuePair<VisualElement, Vector2> s in _sides)
                s.Key.style.left = left ? FrameWidth - s.Value.x - s.Value.y : s.Value.x;
            if (_powerPercent != null)
            {
                // the percentage reads beside the bar, towards the table
                if (left) { _powerPercent.style.right = StyleKeyword.Null; _powerPercent.style.left = 34; }
                else { _powerPercent.style.left = StyleKeyword.Null; _powerPercent.style.right = 34; }
            }
            if (Chat != null) Chat.SetLeftHand(left);
            CloseTray();
        }
    }
}
