using System;
using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The social layer on the game side: quick phrases in a match (QuickChat), the friend-duel invite link
    /// (kiy://invite/&lt;code&gt;?ref=&lt;handle&gt;, with the server's https page as the link people tap) and bringing a friend
    /// (a link opening a new account records who sent it: the server checks that the account is new), the club feed.
    /// </summary>
    public sealed partial class MatchGame
    {
        string _pendingReferral;   // the inviter's handle from an invite link; the server decides whether it counts
        string _pendingJoin;       // the friend code from an invite link: joined as soon as we are online

        /// <summary>The phrase tray of a match that is starting (spectators get only the setting).</summary>
        void BeginChat()
        {
            _hud.Chat.Begin(_spectating, id =>
            {
                if (_mode == Mode.Online) _net.Send(new Msg { t = "phrase", code = id });
                else _hud.Chat.Show(0, id);   // practice: the bot doesn't read, but you see it
            });
        }

        /// <summary>Messages of the social layer (from Handle).</summary>
        void HandleSocial(Msg m)
        {
            switch (m.t)
            {
                case "phrase":
                    if (_ui.IsOn(MatchHud.Screen)) _hud.Chat.Show(m.by == (_spectating ? 0 : _you) ? 0 : 1, m.code);
                    break;
                case "invite":
                    OnInvite(m);
                    break;
                case "referral":
                    _ui.Toast(Loc.T("Dəvət qəbul olundu: 5 onlayn matçdan sonra ikinizə də «Dost» ad lövhəsi"), Notice.Kind.Info, 3.5f);
                    break;
                case "club_feed":
                    ClubFeedView.OnMessage(m);
                    break;
            }
        }

        /// <summary>Errors of the social layer; true when handled.</summary>
        bool SocialError(string error)
        {
            switch (error)
            {
                case "referral_closed": case "no_player" when _referralAsked: _referralAsked = false; return true;   // an old account: nothing to say
                case "bad_phrase": _ui.Toast(Loc.T("Bu ifadə yoxdur")); return true;
                default: return false;
            }
        }

        bool _referralAsked;

        /// <summary>kiy://invite/&lt;code&gt;?ref=&lt;handle&gt; (from a friend's link). True when the link was an invite.</summary>
        bool OnInviteLink(string url)
        {
            const string prefix = "kiy://invite/";
            int at = url.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            string rest = url.Substring(at + prefix.Length), query = "";
            int q = rest.IndexOf('?');
            if (q >= 0) { query = rest.Substring(q + 1); rest = rest.Substring(0, q); }
            string code = rest.Trim('/', ' ').ToUpperInvariant();
            foreach (string part in query.Split('&'))
                if (part.StartsWith("ref=", StringComparison.OrdinalIgnoreCase))
                {
                    string handle = part.Substring(4).Trim().ToLowerInvariant();
                    if (handle.Length == 12) _pendingReferral = handle;
                }
            if (code.Length == 5) _pendingJoin = code;
            if (_net.Status == GameClient.Link.Online) FlushInvite();
            return true;
        }

        /// <summary>Online (on hello, or at once): the referral goes to the server, the friend code is joined.</summary>
        void FlushInvite()
        {
            if (_pendingReferral != null)
            {
                _referralAsked = true;
                _net.Send(new Msg { t = "referral", code = _pendingReferral });
                _pendingReferral = null;
            }
            if (_pendingJoin != null)
            {
                string code = _pendingJoin;
                _pendingJoin = null;
                _ui.Toast(Loc.F("Dostunun duelinə qoşulursan · {0}", code), Notice.Kind.Info, 2.5f);
                _net.Send(new Msg { t = "friend_join", code = code });
            }
        }

        /// <summary>The share button of the friend duel: the server makes the invite (link with this player's handle).</summary>
        void ShareInvite(string code)
        {
            if (!Online()) return;
            _net.Send(new Msg { t = "invite", code = code });
        }

        [Serializable] sealed class InviteInfo { public string link, web, code, handle; }

        void OnInvite(Msg m)
        {
            InviteInfo inv = string.IsNullOrEmpty(m.data) ? null : JsonUtility.FromJson<InviteInfo>(m.data);
            if (inv == null) return;
            // messengers make https links tappable, not kiy://: the server's page opens the game (or says where to get it)
            string web = RemoteArt.HttpBase(_net.Url);
            string url = !string.IsNullOrEmpty(web) && !string.IsNullOrEmpty(inv.web) ? web + inv.web : inv.link;
            string text = string.IsNullOrEmpty(inv.code) ? Loc.T("Kiy-də mənimlə oyna") : Loc.F("Kiy-də mənimlə oyna: dost kodu {0}", inv.code);
            Track("invite", "code=" + (string.IsNullOrEmpty(inv.code) ? 0 : 1));
            if (!NativeShare.Share(text, url, url)) _ui.Toast(Loc.T("Link kopyalandı: dostuna göndər"), Notice.Kind.Info, 3f);
        }
    }
}
