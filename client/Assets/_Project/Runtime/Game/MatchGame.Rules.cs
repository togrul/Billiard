using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The rules of 9-ball, free pyramid and snooker, shown once before a player's first game of each (ranked, practice
    /// or a friend duel), and again whenever the rule line under the game tiles is tapped. 8-ball has the tutorial.
    /// Three short numbered cards and the game's own small table: what to hit, how to win, what a foul costs.
    /// </summary>
    public sealed partial class MatchGame
    {
        static string RulesSeenPref(GameMode m) { return "kiy.rules." + Games.Name(m); }

        static bool RulesSeen(GameMode m) { return m == GameMode.EightBall || PlayerPrefs.GetInt(RulesSeenPref(m), 0) == 1; }

        static string[][] RuleCards(GameMode m)
        {
            switch (m)
            {
                case GameMode.NineBall:
                    return new[]
                    {
                        new[] { "Ən kiçik nömrəyə dəy", "Hər zərbədə ağ top əvvəlcə stoldakı ən kiçik nömrəli topa dəyməlidir. Sonra istənilən top düşə bilər." },
                        new[] { "9-u salan qalib gəlir", "9 nömrəli top qaydaya uyğun zərbədə düşsə, oyun bitir: kombinasiya ilə də, qırışda da." },
                        new[] { "Faul: top əldə", "Ağ top düşsə, yanlış topa dəysə və ya heç bir top borta çatmasa, rəqib ağ topu istədiyi yerə qoyur." },
                    };
                case GameMode.Pyramid:
                    return new[]
                    {
                        new[] { "İstənilən daşla vur", "Qırışdan sonra stoldakı istənilən daşı vurucu seçə bilərsən: daşa toxun, sonra nişan al." },
                        new[] { "Hər düşən daş bir xaldır", "Qaydaya uyğun zərbədə düşən hər daş (vurduğun daş da) bir xaldır. 8 xala çatan qalib gəlir." },
                        new[] { "Dar luzalar, faulda cərimə", "Luzalar daşdan azca genişdir. Heç bir daşa dəyməsən və ya heç nə borta çatmasa, 1 xal itirirsən." },
                    };
                default:
                    return new[]
                    {
                        new[] { "Qırmızı, sonra rəngli", "Əvvəlcə qırmızı sal (1 xal), sonra istədiyin rəngli (2–7 xal). Rəngli yerinə qayıdır, yenə qırmızı vurursan." },
                        new[] { "Qırmızılar bitəndə", "Rənglilər ardıcıl düşür: sarı, yaşıl, qəhvəyi, göy, çəhrayı, qara. Ən çox xal toplayan freymi udur." },
                        new[] { "Faul rəqibə xal verir", "Səhv topa dəymək və ya ağ topun düşməsi rəqibə ən azı 4 xal verir. Qırışda ağ top D-dən vurulur." },
                    };
            }
        }

        /// <summary>Runs <paramref name="then"/> at once if the player knows this game, else after the rules page ("Başa düşdüm").</summary>
        void WithRules(GameMode m, Action then)
        {
            if (RulesSeen(m)) { then?.Invoke(); return; }
            ShowRules(m, then);
        }

        void ShowRules(GameMode m, Action then = null)
        {
            Track("rules_open", "game=" + Games.Name(m));
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T(TileName(m)), Loc.T("Oyunun"), Loc.T("qaydaları"), () => _ui.Pop(), out body);

            // the game's own small table, as on its tile
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            art.style.width = 120; art.style.height = 172;
            art.style.alignSelf = Align.Center;
            art.style.marginTop = 6; art.style.marginBottom = 18;
            art.generateVisualContent += ctx => DrawMiniTable(ctx.painter2D, art.contentRect, m);
            body.Add(art);

            string[][] cards = RuleCards(m);
            for (int i = 0; i < cards.Length; i++)
            {
                VisualElement card = Kit.Card(i == 0);
                card.style.position = Position.Relative;
                card.style.flexDirection = FlexDirection.Row;
                card.style.paddingLeft = 16; card.style.paddingRight = 16; card.style.paddingTop = 14; card.style.paddingBottom = 14;
                card.style.marginBottom = 10;
                Label n = Kit.Number((i + 1).ToString(), 15, Tokens.GoldHi, 30, 30);
                var badge = new VisualElement { pickingMode = PickingMode.Ignore };
                badge.style.width = 30; badge.style.height = 30; badge.style.flexShrink = 0; badge.style.marginRight = 14;
                Kit.Radius(badge, 15);
                Kit.Border(badge, 1, Tokens.Gold);
                badge.Add(n);
                card.Add(badge);
                var text = new VisualElement { pickingMode = PickingMode.Ignore };
                text.style.flexGrow = 1; text.style.flexShrink = 1;
                Label title = Kit.Text(Loc.T(cards[i][0]), 16, Tokens.Ivory, Kit.Inter(700));
                title.style.whiteSpace = WhiteSpace.Normal;
                text.Add(title);
                Label line = Kit.Text(Loc.T(cards[i][1]), 13.5f, Tokens.Ivory2, Kit.Inter(500));
                line.style.whiteSpace = WhiteSpace.Normal;
                line.style.marginTop = 5;
                text.Add(line);
                card.Add(text);
                body.Add(card);
                Tween.FadeIn(card, Tokens.MotionBase, 0.06f * (i + 1), 8f);
            }

            VisualElement ok = Kit.Button(Loc.T("Başa düşdüm"), "gold", () =>
            {
                PlayerPrefs.SetInt(RulesSeenPref(m), 1);
                PlayerPrefs.Save();
                Track("rules_done", "game=" + Games.Name(m));
                _ui.Pop();
                then?.Invoke();
            }, 52);
            ok.style.marginTop = 10;
            body.Add(ok);
            _ui.Push(page);
        }
    }
}
