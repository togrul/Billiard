using System;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Accessibility settings, kept on the phone (PlayerPrefs): colour-blind ball markers (BallMarkers) and the
    /// left-hand match layout (MatchHud.Hand: power bar, spin ball and emote on the left, the table shifted right).
    /// Changed fires on every switch so an open match follows at once.
    /// </summary>
    public static class A11y
    {
        const string MarkersKey = "kiy.a11y.markers", LeftKey = "kiy.a11y.lefthand";

        public static event Action Changed;

        public static bool BallMarkers
        {
            get { return PlayerPrefs.GetInt(MarkersKey, 0) == 1; }
            set { Set(MarkersKey, value); }
        }

        public static bool LeftHand
        {
            get { return PlayerPrefs.GetInt(LeftKey, 0) == 1; }
            set { Set(LeftKey, value); }
        }

        /// <summary>+1 with the controls on the right (the design), −1 mirrored for the left hand.</summary>
        public static float HandSign { get { return LeftHand ? -1f : 1f; } }

        static void Set(string key, bool on)
        {
            PlayerPrefs.SetInt(key, on ? 1 : 0);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }

        // ================================================================ Ayarlar → Əlçatanlıq

        /// <summary>The settings screen's way in: a glass pill at the top right of "Ayarlar" (added once).</summary>
        public static void SettingsButton(DesignView v, UiApp ui)
        {
            if (v == null || v.Root.Q("a11y-button") != null) return;
            var pill = new VisualElement { name = "a11y-button" };
            pill.style.position = Position.Absolute;
            pill.style.right = Tokens.SpaceScreenX; pill.style.top = 60; pill.style.height = 34;
            pill.style.paddingLeft = 12; pill.style.paddingRight = 14;
            pill.style.flexDirection = FlexDirection.Row; pill.style.alignItems = Align.Center;
            pill.style.backgroundColor = Tokens.Surface2;
            Kit.Radius(pill, 17);
            Kit.Border(pill, 1f, Tokens.Hairline2);
            Label eye = Kit.Text("◐", 14, Tokens.GoldText, Kit.Inter(700), TextAnchor.MiddleCenter);
            eye.style.width = 16;
            pill.Add(eye);
            pill.Add(Kit.Gap(6));
            pill.Add(Kit.Text(Loc.T("Əlçatanlıq"), 13, Tokens.Ivory, Kit.Inter(600)));
            Kit.Tap(pill, () => Open(ui));
            v.Root.Add(pill);
        }

        /// <summary>The page with the two switches and what each does.</summary>
        public static void Open(UiApp ui)
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Ayarlar"), Loc.T("Əlçatanlıq"), null, () => ui.Pop(), out body);
            body.Add(Switch(Loc.T("Rəng korluğu üçün işarələr"),
                Loc.T("Hər topda iri nömrə; zolaqlılar qoşa halqalı, 8 qara. Snukerdə rəngli toplarda hərf: Y, G, Br, Bl, P, Bk."),
                () => BallMarkers, on => BallMarkers = on));
            body.Add(Switch(Loc.T("Sol əl rejimi"),
                Loc.T("Güc zolağı, fırlanma topu və emosiya düyməsi sola keçir, stol sağa sürüşür."),
                () => LeftHand, on => LeftHand = on));
            ui.Push(page);
        }

        /// <summary>A card: title, a line of explanation, and the switch on the right. The whole card toggles.</summary>
        static VisualElement Switch(string title, string text, Func<bool> get, Action<bool> set)
        {
            VisualElement card = Kit.Card();
            card.style.marginTop = Tokens.SpaceGap3;
            card.style.paddingLeft = 18; card.style.paddingRight = 84; card.style.paddingTop = 16; card.style.paddingBottom = 16;
            Label t = Kit.Text(title, 15, Tokens.Ivory, Kit.Inter(700));
            card.Add(t);
            Label s = Kit.Text(text, 12, Tokens.TextMuted, Kit.Inter(500));
            s.style.whiteSpace = WhiteSpace.Normal;
            s.style.marginTop = 6;
            card.Add(s);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.position = Position.Absolute;
            track.style.right = 18; track.style.top = 18; track.style.width = 48; track.style.height = 28;
            Kit.Radius(track, 14);
            var knob = new VisualElement { pickingMode = PickingMode.Ignore };
            knob.style.position = Position.Absolute;
            knob.style.top = 3; knob.style.width = 22; knob.style.height = 22;
            Kit.Radius(knob, 11);
            track.Add(knob);
            card.Add(track);

            Action<bool, bool> paint = (on, animate) =>
            {
                Color from = track.resolvedStyle.backgroundColor;
                Color to = on ? Tokens.Emerald : new Color(1f, 1f, 1f, 0.09f);
                float x0 = knob.resolvedStyle.left, x1 = on ? 23f : 3f;
                knob.style.backgroundColor = on ? Color.white : new Color(0.62f, 0.61f, 0.6f);
                if (!animate) { track.style.backgroundColor = to; knob.style.left = x1; return; }
                Tween.Run(Tokens.MotionFast, k => { track.style.backgroundColor = Color.Lerp(from, to, k); knob.style.left = Mathf.Lerp(x0, x1, k); }, Tween.EaseOut, 0f, null, knob);
            };
            paint(get(), false);
            Kit.Tap(card, () => { bool on = !get(); set(on); paint(on, true); });
            return card;
        }
    }
}
