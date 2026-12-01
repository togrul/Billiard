using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The long aim line switch: a small pill in the row of the exit and camera buttons, just left of the camera
    /// button, only in offline practice against the bot. That row is above the table in every view (under the camera
    /// button it covered the top right pocket in "Yuxarıdan"); the controls that swap sides in left-hand mode are
    /// all at the bottom, so it stays here in both hands.
    /// </summary>
    public sealed partial class MatchGame
    {
        VisualElement _longAimPill;
        Label _longAimLabel;

        /// <summary>The long line may be drawn now (see <see cref="LongAim.Allowed"/>): never online, daily shot, tutorial or replay.</summary>
        bool LongAimHere
        {
            get { return LongAim.Allowed(_mode == Mode.Online, _mode == Mode.Practice && _lastWasPractice, _puzzle != null, _coach != Coach.None, _spectating, MyTurn); }
        }

        /// <summary>Every frame: the switch shows where it applies (and nowhere else).</summary>
        void ApplyLongAim()
        {
            // the switch shows for the whole practice match (not only on the player's turn), never anywhere else
            bool pill = _mode == Mode.Practice && _lastWasPractice && _puzzle == null && _coach == Coach.None && !_spectating
                && _phase != Phase.Home && _phase != Phase.Over && _ui.IsOn(MatchHud.Screen);
            if (!pill) { if (_longAimPill != null) _longAimPill.style.display = DisplayStyle.None; return; }
            if (_longAimPill == null || _longAimPill.panel == null) BuildLongAimPill();
            _longAimPill.style.display = DisplayStyle.Flex;
            // beside the camera button, whose width follows its label (Bucaq, Kiy arxası, Yuxarıdan)
            Rect? view = _hud.ViewRect;
            _longAimPill.style.right = 14 + (view.HasValue ? view.Value.width + 8 : 0);
            bool on = LongAim.Enabled;
            _longAimLabel.text = Loc.T(on ? "Uzun xətt: açıq" : "Uzun xətt: bağlı");
            _longAimLabel.style.color = on ? (StyleColor)Tokens.GoldText : new Color(1f, 1f, 1f, 0.7f);
        }

        void BuildLongAimPill()
        {
            // the same round glass as the camera button beside it (MatchHud.SetViewButton)
            _longAimPill = new VisualElement { name = "long-aim" };
            _longAimPill.style.position = Position.Absolute;
            _longAimPill.style.right = 14; _longAimPill.style.top = 128; _longAimPill.style.height = 34;
            _longAimPill.style.paddingLeft = 12; _longAimPill.style.paddingRight = 12;
            _longAimPill.style.flexDirection = FlexDirection.Row; _longAimPill.style.alignItems = Align.Center;
            _longAimPill.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.78f);
            Kit.Radius(_longAimPill, 17);
            Kit.Border(_longAimPill, 0.75f, new Color(1f, 1f, 1f, 0.12f));
            _longAimLabel = Kit.Text("", 12.5f, new Color(1f, 1f, 1f, 0.88f), Kit.Inter(600));
            _longAimLabel.pickingMode = PickingMode.Ignore;
            _longAimPill.Add(_longAimLabel);
            Kit.Tap(_longAimPill, () =>
            {
                LongAim.Enabled = !LongAim.Enabled;
                Haptics.Play(Haptics.Kind.Light);
                Track("long_aim", LongAim.Enabled ? "on" : "off");
                ApplyLongAim();
                RefreshAim();
            });
            _ui.Layer.Add(_longAimPill);
        }

        /// <summary>A press on the switch: its own tap, not the start of an aim.</summary>
        bool OverLongAimPill(Vector2 screen)
        {
            return _longAimPill != null && _longAimPill.panel != null && _longAimPill.resolvedStyle.display != DisplayStyle.None
                && _ui.Over(_longAimPill, screen, 4);
        }
    }
}
