using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The club feed on the club page: what members did (a cup won, a Grand Prix podium, a league promotion, a cue mastery level,
    /// joining and leaving) and the club's weekly result, newest first, a page at a time ("club_feed", code = the last id seen).
    /// The server sends a kind and arguments; the sentence is put together here, in the phone's language.
    /// </summary>
    public static class ClubFeedView
    {
        [Serializable] public sealed class FeedItem { public long id; public string kind, name, handle; public string[] args = new string[0]; public long at; }
        [Serializable] sealed class FeedPage { public FeedItem[] items = new FeedItem[0]; public bool more; }

        static readonly List<FeedItem> _items = new List<FeedItem>();
        static bool _more, _loading;
        static float _askedAt = -100f;
        static Action<Msg> _send;
        static VisualElement _list;

        /// <summary>The feed's block for the club page (asks the server for the newest page now and then).</summary>
        public static VisualElement Section(Action<Msg> send)
        {
            _send = send;
            var box = new VisualElement { name = "club-feed", pickingMode = PickingMode.Ignore };
            Label title = Kit.Caps("◆  " + Loc.T("Klub lenti"), Tokens.GoldText);
            title.style.marginTop = 22; title.style.marginBottom = 10;
            box.Add(title);
            _list = new VisualElement { pickingMode = PickingMode.Ignore };
            box.Add(_list);
            Paint();
            if (Time.unscaledTime - _askedAt > 5f) Ask("");
            return box;
        }

        static void Ask(string before)
        {
            if (_send == null) return;
            _askedAt = Time.unscaledTime;
            _loading = true;
            _send(new Msg { t = "club_feed", code = before });
        }

        /// <summary>A page came: the first page replaces the list, a later one goes under it.</summary>
        public static void OnMessage(Msg m)
        {
            _loading = false;
            FeedPage page = string.IsNullOrEmpty(m.data) ? null : JsonUtility.FromJson<FeedPage>(m.data);
            if (page == null) return;
            if (string.IsNullOrEmpty(m.code)) _items.Clear();
            foreach (FeedItem i in page.items) if (!_items.Exists(o => o.id == i.id)) _items.Add(i);
            _more = page.more;
            Paint();
        }

        static void Paint()
        {
            if (_list == null) return;
            _list.Clear();
            if (_items.Count == 0)
            {
                Label none = Kit.Text(Loc.T("Hələ heç nə olmayıb: ilk kuboku klubuna sən gətir"), 13, Tokens.TextMuted, Kit.Inter(500));
                none.style.whiteSpace = WhiteSpace.Normal;
                _list.Add(none);
                return;
            }
            foreach (FeedItem i in _items) _list.Add(Row(i));
            if (_more)
            {
                VisualElement more = Kit.Button(Loc.T("Daha çox"), "line", () =>
                {
                    if (!_loading && _items.Count > 0) Ask(_items[_items.Count - 1].id.ToString());
                }, 40);
                more.style.marginTop = 12;
                _list.Add(more);
            }
        }

        static VisualElement Row(FeedItem i)
        {
            var row = Kit.Row(Align.FlexStart);
            row.style.paddingTop = 10; row.style.paddingBottom = 10;
            row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.width = 8; dot.style.height = 8; dot.style.marginTop = 5; dot.style.marginRight = 12;
            Kit.Radius(dot, 4);
            dot.style.backgroundColor = Accent(i.kind);
            row.Add(dot);
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.style.flexGrow = 1; col.style.flexShrink = 1;
            Label text = Kit.Text(Line(i), 14, Tokens.Ivory, Kit.Inter(600));
            text.style.whiteSpace = WhiteSpace.Normal;
            col.Add(text);
            Label when = Kit.Text(Ago(i.at), 11, Tokens.TextMuted, Kit.Inter(500));
            when.style.marginTop = 2;
            col.Add(when);
            row.Add(col);
            if (!string.IsNullOrEmpty(i.handle)) Screens.TapVisit(row, i.handle, i.name == Me.Name);
            return row;
        }

        static Color Accent(string kind)
        {
            switch (kind)
            {
                case "cup": case "club_week": return Tokens.Gold;
                case "promo": return Tokens.Sapphire;
                case "mastery": return Tokens.Amber;
                case "join": return Tokens.Emerald;
                default: return Tokens.TextMuted2;
            }
        }

        static string Arg(FeedItem i, int n) { return i.args != null && n < i.args.Length ? i.args[n] : ""; }

        /// <summary>The sentence of one event in the phone's language (the Azerbaijani template is the key).</summary>
        public static string Line(FeedItem i)
        {
            string who = i.name ?? "";
            switch (i.kind)
            {
                case "join": return Loc.F("{0} kluba qoşuldu", who);
                case "leave": return Loc.F("{0} klubdan çıxdı", who);
                case "cup":
                    switch (Arg(i, 0))
                    {
                        case "daily": return Loc.F("{0} Günün kubokunu qazandı", who);
                        case "gp": return Loc.F("{0} Həftəsonu Qran-prisində {1}. yeri tutdu", who, Arg(i, 1));
                        default: return Loc.F("{0} Sürətli kuboku qazandı", who);
                    }
                case "promo": return Loc.F("{0} {1} liqasına yüksəldi", who, Loc.T(Arg(i, 1)));
                case "mastery":
                {
                    CatalogEntry cue = Catalog.Get(Arg(i, 0));
                    return Loc.F("{0} «{1}» kiyində ustalığın {2}. səviyyəsinə çatdı", who, cue != null ? cue.Name : Arg(i, 0), Arg(i, 1));
                }
                case "club_week": return Loc.F("Klub həftəlik liqanı {0}. yerdə bitirdi", Arg(i, 0));
                default: return who;
            }
        }

        static string Ago(long at)
        {
            long s = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at;
            if (s < 60) return Loc.T("indi");
            if (s < 3600) return Loc.F("{0} dəq əvvəl", s / 60);
            if (s < 86400) return Loc.F("{0} saat əvvəl", s / 3600);
            return Loc.F("{0} gün əvvəl", s / 86400);
        }
    }
}
