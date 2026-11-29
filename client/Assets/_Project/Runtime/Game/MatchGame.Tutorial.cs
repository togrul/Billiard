using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The first-time tutorial ("Təlim"): a coach card on the real table walks a new player through aiming, the power
    /// strip, spin and the camera, on simple layouts where one straight shot pots the ball. It starts by itself after
    /// the first "Qonaq kimi başla" (and from the practice card until finished); "Keç" skips it. Finishing pays a little
    /// chalk once per account (server "tutorial_done").
    /// </summary>
    public sealed partial class MatchGame
    {
        const string TutorialPref = "kiy.tutorial";
        enum Coach { None, Aim, Power, Spin, Camera, Done }
        Coach _coach = Coach.None;
        float _coachAimFrom;
        VisualElement _coachCard;
        Label _coachText, _coachStep, _coachSkip;
        VisualElement _coachPointer;

        static bool TutorialDone => PlayerPrefs.GetInt(TutorialPref, 0) == 1;

        /// <summary>Two easy layouts: the 1 in front of the left side pocket, the cue ball straight behind it.</summary>
        void TutorialLayout(int which)
        {
            ResetBalls();
            for (int i = 0; i < _balls.Length; i++) { _balls[i].OnTable = false; _balls[i].Pocket = -1; _balls[i].Vel = FxVec2.Zero; }
            // the spin layout keeps the cue ball close (~24 cm) so the draw still bites at contact
            _balls[Rack.CueBall] = new Ball { Pos = which == 0 ? new FxVec2(Fx.FromMicro(150000), Fx.Zero) : new FxVec2(Fx.FromMicro(-30000), Fx.FromMicro(219000)), OnTable = true, Pocket = -1 };
            _balls[1] = new Ball { Pos = new FxVec2(Fx.FromMicro(-250000), which == 0 ? Fx.Zero : Fx.FromMicro(120000)), OnTable = true, Pocket = -1 };
            SyncAfterRestore();
        }

        void StartTutorial()
        {
            _mode = Mode.Practice;
            _lastWasPractice = false;
            _you = 0;
            UseGame(GameMode.EightBall);
            _rules = Games.NewRules(_game);
            _rng = new Rng(1);
            TutorialLayout(0);
            ApplyMyLooks();
            _myCue = Me.Equipped("cue");
            _oppCue = Catalog.DefaultFor("cue");
            SetSeatLooks(new System.Collections.Generic.Dictionary<string, string>(Me.Loadout), new System.Collections.Generic.Dictionary<string, string>());
            EnterMatch(Loc.T("Məşqçi"));
            BeginTurn();
            _rules.BreakShot = false;
            _rules.BallInHand = false;
            _hud.SetStatus(Loc.T("Təlim"));
            // the cue starts a little off, so the first step has something to do
            _aim = Mathf.PI + 0.35f;
            Track("tutorial_start", "");
            ShowCoach(Coach.Aim);
        }

        void ShowCoach(Coach step)
        {
            _coach = step;
            if (_coachCard == null || _coachCard.panel == null) BuildCoach();
            int n = (int)step;
            _coachStep.text = step == Coach.Done ? "✓" : n + " / 4";
            _coachSkip.text = Loc.T(step == Coach.Done ? "Bitir" : "Keç");
            switch (step)
            {
                case Coach.Aim:
                    _coachAimFrom = _aim;
                    _coachText.text = Loc.T("Nişan al: barmağını masada sürüşdür, kiy ağ daşın ətrafında dönür. Xətti sarı 1-ə yönəlt.");
                    Point(null);
                    break;
                case Coach.Power:
                    _coachText.text = Loc.T("Zərbə: sağdakı güc zolağını aşağı çək və burax. Nə qədər çox çəksən, o qədər güclü.");
                    Point(_hud.PowerRect);
                    break;
                case Coach.Spin:
                    _coachText.text = Loc.T("Vint: sağ aşağıdakı ağ daşa toxunub nöqtəni sürüşdür. Aşağı vint ağ daşı geri qaytarır. Vint ver və 1-i sal.");
                    Point(_hud.SpinRect);
                    break;
                case Coach.Camera:
                    _coachText.text = Loc.T("Kamera: yuxarıdakı düymə görünüşü dəyişir, iki barmaqla yaxınlaşdırırsan. Görünüşü bir dəfə dəyiş.");
                    Point(_hud.ViewRect);
                    break;
                case Coach.Done:
                    _coachText.text = Loc.T("Hazırsan! İndi reytinqli duelə çıx və ya məşq et.");
                    Point(null);
                    break;
            }
            Tween.Pop(_coachCard, 360, 0, 0.92f);
        }

        void BuildCoach()
        {
            _coachCard = new VisualElement { name = "coach", pickingMode = PickingMode.Ignore };
            _coachCard.style.position = Position.Absolute;
            _coachCard.style.left = 16; _coachCard.style.right = 66; _coachCard.style.top = 196;   // clear of the power strip
            _coachCard.style.paddingLeft = 16; _coachCard.style.paddingRight = 16; _coachCard.style.paddingTop = 14; _coachCard.style.paddingBottom = 14;
            _coachCard.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.11f, 0.095f, 0.07f, 0.96f), new Color(0.05f, 0.045f, 0.04f, 0.96f), true));
            Kit.Radius(_coachCard, 18);
            Kit.Border(_coachCard, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.5f));
            var head = Kit.Row();
            head.style.justifyContent = Justify.SpaceBetween;
            head.Add(Kit.Caps("◆  " + Loc.T("Təlim"), Tokens.GoldText));
            _coachStep = Kit.Text("", 12, Tokens.TextMuted, Kit.Inter(700));
            head.Add(_coachStep);
            _coachCard.Add(head);
            _coachText = Kit.Text("", 15, Tokens.Ivory, Kit.Inter(600));
            _coachText.style.whiteSpace = WhiteSpace.Normal;
            _coachText.style.marginTop = 8;
            _coachCard.Add(_coachText);
            var foot = Kit.Row();
            foot.style.justifyContent = Justify.FlexEnd; foot.style.marginTop = 10;
            Label skip = _coachSkip = Kit.Text(Loc.T("Keç"), 13, Tokens.GoldText, Kit.Inter(700));
            skip.style.paddingLeft = 12; skip.style.paddingRight = 4; skip.style.paddingTop = 4; skip.style.paddingBottom = 4;
            Kit.Tap(skip, () => { if (_coach == Coach.Done) EndTutorial(true); else EndTutorial(false); });
            foot.Add(skip);
            _coachCard.Add(foot);
            _coachPointer = new VisualElement { name = "coach-pointer", pickingMode = PickingMode.Ignore };
            _coachPointer.style.position = Position.Absolute;
            Kit.Border(_coachPointer, 2.5f, Tokens.Gold);
            _ui.Layer.Add(_coachPointer);
            _ui.Layer.Add(_coachCard);
            // a soft pulse on whatever the step points at
            _coachPointer.schedule.Execute(() => _coachPointer.style.opacity = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f))).Every(33);
        }

        /// <summary>A pulsing ring round a part of the match screen (panel coordinates), or none.</summary>
        void Point(Rect? r)
        {
            if (_coachPointer == null) return;
            if (r == null) { _coachPointer.style.display = DisplayStyle.None; return; }
            Rect p = r.Value;
            float pad = 8;
            _coachPointer.style.display = DisplayStyle.Flex;
            _coachPointer.style.left = p.x - pad; _coachPointer.style.top = p.y - pad;
            _coachPointer.style.width = p.width + pad * 2; _coachPointer.style.height = p.height + pad * 2;
            Kit.Radius(_coachPointer, Mathf.Min(p.width, p.height) / 2f + pad);
        }

        /// <summary>Called every frame during the tutorial: the aim and spin steps finish by themselves.</summary>
        void TickTutorial()
        {
            if (_coach == Coach.Aim && Mathf.Abs(Mathf.DeltaAngle(_aim * Mathf.Rad2Deg, _coachAimFrom * Mathf.Rad2Deg)) > 12f && AimsAtTarget())
                ShowCoach(Coach.Power);
        }

        bool AimsAtTarget()
        {
            Vector3 to = BallWorld(1) - BallWorld(Rack.CueBall);
            return Mathf.Abs(Mathf.DeltaAngle(_aim * Mathf.Rad2Deg, Mathf.Atan2(to.z, to.x) * Mathf.Rad2Deg)) < 4f;
        }

        /// <summary>The balls stopped during the tutorial.</summary>
        void TutorialShotDone()
        {
            _sim = null;
            bool potted = !_balls[1].OnTable && _balls[Rack.CueBall].OnTable;
            bool spun = _spin.sqrMagnitude > 0.04f;
            if (_coach == Coach.Aim || _coach == Coach.Power)
            {
                if (potted) { _hud.Toast(Loc.T("Əla! Daş luzada")); Track("tutorial_step", "step=power"); TutorialLayout(1); BeginTurn(); _rules.BreakShot = false; _rules.BallInHand = false; _hud.SetStatus(Loc.T("Təlim")); ShowCoach(Coach.Spin); }
                else { _hud.Toast(Loc.T("Az qaldı: yenə cəhd et")); TutorialLayout(0); BeginTurn(); _rules.BreakShot = false; _rules.BallInHand = false; _hud.SetStatus(Loc.T("Təlim")); ShowCoach(Coach.Power); }
                return;
            }
            if (_coach == Coach.Spin)
            {
                if (!_balls[1].OnTable && spun) { _hud.Toast(Loc.T(potted ? "Vintli zərbə!" : "Vintli zərbə! Ağ daş da düşdü: daha güclü aşağı vint onu saxlayır")); Track("tutorial_step", "step=spin"); TutorialLayout(1); BeginTurn(); _rules.BreakShot = false; _rules.BallInHand = false; _hud.SetStatus(Loc.T("Təlim")); ShowCoach(Coach.Camera); }
                else { _hud.Toast(Loc.T(potted ? "Daş düşdü, amma vint vermədin" : "Yenə cəhd et")); TutorialLayout(1); BeginTurn(); _rules.BreakShot = false; _rules.BallInHand = false; _hud.SetStatus(Loc.T("Təlim")); ShowCoach(Coach.Spin); }
                return;
            }
            TutorialLayout(1); BeginTurn(); _rules.BreakShot = false; _rules.BallInHand = false; _hud.SetStatus(Loc.T("Təlim"));
        }

        /// <summary>The view button was used (the camera step).</summary>
        void TutorialViewChanged()
        {
            if (_coach != Coach.Camera) return;
            Track("tutorial_step", "step=camera");
            ShowCoach(Coach.Done);
            if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "tutorial_done" });
            PlayerPrefs.SetInt(TutorialPref, 1);
            PlayerPrefs.Save();
            Haptics.Play(Haptics.Kind.Success);
        }

        void EndTutorial(bool finished)
        {
            if (!finished) Track("tutorial_skip", "step=" + _coach.ToString().ToLowerInvariant());
            PlayerPrefs.SetInt(TutorialPref, 1);
            PlayerPrefs.Save();
            HideCoach();
            GoHome();
        }

        void HideCoach()
        {
            _coach = Coach.None;
            if (_coachCard != null) _coachCard.RemoveFromHierarchy();
            if (_coachPointer != null) _coachPointer.RemoveFromHierarchy();
            _coachCard = null; _coachPointer = null;
        }

        /// <summary>A product event for the analytics (server "track"); nothing personal.</summary>
        void Track(string name, string props)
        {
            if (_net != null && _net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "track", code = name, data = props });
        }
    }
}
