using System;

namespace Kiy.Core
{
    /// <summary>
    /// The one message shape that travels between client and server, as JSON. It is flat (every
    /// message type uses the fields it needs) so that both System.Text.Json on the server and
    /// Unity's JsonUtility on the client can read it. "t" says which message it is.
    ///
    /// Also: track(code = event, data = "k=v;…"), push_token(store = ios|android, code), tutorial_done → tutorial_reward(reward),
    /// dshot / dshot_try (the daily puzzle), visit / like(code = handle) → visit(data),
    /// phrase(code = QuickPhrases id) → phrase(code, by) to both seats and viewers, invite / referral / referral_status / club_feed (server Community.cs).
    /// Client to server: login(id, secret, name) first, then queue, cancel, friend_create,
    /// friend_join(code), aim, shot, leave, profile, catalog, buy(code=item, key), equip(code=item),
    /// iap(store, product, receipt), rename(name), replay(code = match id, empty = latest), delete_account, progress, quest_claim(code = index), pass_claim(code = "free:5"), pass_buy(code = premium|plus),
    /// leaderboard(code = scope: global|country|city|friends|club), cup_join, cup_leave,
    /// daily_join, daily_leave (the daily cup), live, spectate(code = room id, empty = the best), spectate_leave,
    /// set_place(country, city), friends, club, club_create(name), club_join(code), club_leave.
    /// Server to client: hello, queued, friend_code, match_start, aim, shot, timeout,
    /// opponent_status, match_end, profile(+ country, city), catalog(data), purchased, replay(data), deleted, progress(data = ProgressDto JSON),
    /// leaderboard(data), cup(items = names in bracket order, serials = place of those out, turn = round, winner = size),
    /// cup_end(code = cup, rating = place, winner = size), daily(data = DailyDto JSON), live(data), spectate_start (a viewer's
    /// match_start: name/rating = seat 0, opponentName/opponentRating = seat 1, code = room), friends(data), club(data), error.
    /// A spectator also gets the room's aim(by = seat), shot, timeout, opponent_status(by = seat) and match_end(winner, reason).
    /// </summary>
    [Serializable]
    public sealed class Msg
    {
        public string t;

        // account / lobby
        public string id, secret, name, code, error, reason;
        public int rating, delta, wins, losses;
        public string country, city; // set_place and profile: ISO 3166 alpha-2 ("AZ") and a city name

        // wallet, cosmetics, store
        public int chalk, gold, reward;   // profile: reward = how many times its gold the first gold pack gives (0 = used)
        public string[] items;        // owned cosmetics
        public int[] serials;         // numbered copy of each owned item (0 = not numbered)
        public string cue, table, balls, oppCue;   // equipped (in match_start: the table and balls in play)
        public string myBalls, oppBalls;           // match_start: each player's own ball set, for the versus cards
        public string[] loadout, oppLoadout;       // profile: everything worn, "slot=item" (cue, table, balls, pocket, trail, aim,
                                                   // victory, frame, nameplate, room_wall, room_light, room_floor, room_shelf,
                                                   // emote1..emote4, aura); match_start / spectate_start: the opponent's (seat 1's)
        public int likes;                          // profile: how many players like this profile room
        public string[] faces;                     // cup: each player's look, "avatar|frame", in the order of items (names)
        public string slot;                        // equip: the slot to put the item in (emotes: emote1..4); an empty code clears it
        public string key;            // idempotency key of a purchase
        public string store, product, receipt, data;

        // match
        public string opponentName;
        public int opponentRating, you, by;
        public bool bot, ranked, resume, connected;
        public int cup;               // match_start: the round of a quick cup this match belongs to (0 = not a cup match)
        public string game;           // queue, friend_create, match_start, spectate_start, match_end, leaderboard: "8ball" (default), "9ball", "pyramid", "snooker"
        public int[] ratings;         // hello, profile, match_end: the player's rating in each game (Games.All order: 8-ball, 9-ball, pyramid, snooker)
        public string[] mastery;      // profile: wins with each cue, "item=wins" (cue mastery)
        public int[] cueLevels;       // match_start / spectate_start: the mastery level of each seat's cue, in this message's order (me, opponent / seat 0, seat 1)

        // a stroke (also used for live aiming)
        public int angle, power, spinX, spinY, ball;   // ball: the struck ball (free pyramid; 0 = the cue ball)
        public int call;            // 8-ball, at the 8: 1 + the called pocket (0 = none); also on "shot" broadcasts and "aim"
        public bool hasCue;
        public long cueX, cueY;     // raw fixed-point
        public string hash;         // table fingerprint after the stroke, hex

        // table and rules after the event
        public long[] px, py;
        public bool[] on;
        public int[] pk;
        public int turn, g0, g1, winner, foul, s0, s1, phase;   // s0/s1: pyramid and snooker points; phase: snooker on a colour
        public bool breakShot, ballInHand, keptTurn;
        public bool handKitchen;    // 8-ball: ball in hand behind the head string only (after a foul on the break)
        public int kitchenBalls;    // with handKitchen: object balls behind the line then (bit per ball), not to be hit first
        public int deadlineMs;      // time the player to shoot has left (the shot's own clock plus their time bank)
        public int shotMs;          // of that, what is left of the shot's own clock (0 = the time bank is running)
        public int[] banks;         // each seat's time bank left, ms, in seat order (seat 0, seat 1)
        public int seq;             // ping / pong: the probe's number (the client answers a ping with a pong of the same seq at once)
        public int rollMs;          // how long the stroke takes to play out

        public Shot ToShot() { return new Shot(angle, power, spinX, spinY, ball, call); }

        public void SetShot(Shot s) { angle = s.Angle; power = s.Power; spinX = s.SpinX; spinY = s.SpinY; ball = s.Ball; call = s.Call; }

        /// <summary>The game type this message names (8-ball when it names none).</summary>
        public GameMode Game { get { return Games.Parse(game); } }

        /// <summary>Copies the table and the rules into this message.</summary>
        public void Capture(Ball[] balls, Rules rules)
        {
            int n = balls.Length;
            px = new long[n]; py = new long[n]; on = new bool[n]; pk = new int[n];
            for (int i = 0; i < n; i++)
            {
                px[i] = balls[i].Pos.X.Raw; py[i] = balls[i].Pos.Y.Raw;
                on[i] = balls[i].OnTable; pk[i] = balls[i].Pocket;
            }
            turn = rules.Turn; g0 = (int)rules.Groups[0]; g1 = (int)rules.Groups[1];
            winner = rules.Winner; foul = (int)rules.LastFoul; s0 = rules.Score[0]; s1 = rules.Score[1]; phase = rules.Phase;
            breakShot = rules.BreakShot; ballInHand = rules.BallInHand; keptTurn = rules.LastShotKeptTurn;
            handKitchen = rules.HandInKitchen; kitchenBalls = rules.KitchenBalls;
        }

        /// <summary>Overwrites the table and the rules with what this message carries.</summary>
        public void Restore(Ball[] balls, Rules rules)
        {
            if (px == null || px.Length != balls.Length) return;
            for (int i = 0; i < balls.Length; i++)
            {
                balls[i].Pos = new FxVec2(new Fx(px[i]), new Fx(py[i]));
                balls[i].Vel = FxVec2.Zero;
                balls[i].Wx = balls[i].Wy = balls[i].Wz = Fx.Zero;
                balls[i].OnTable = on[i]; balls[i].Pocket = pk[i];
            }
            rules.Turn = turn; rules.Groups[0] = (BallGroup)g0; rules.Groups[1] = (BallGroup)g1;
            rules.Winner = winner; rules.LastFoul = (Foul)foul; rules.Score[0] = s0; rules.Score[1] = s1; rules.Phase = phase;
            rules.BreakShot = breakShot; rules.BallInHand = ballInHand; rules.LastShotKeptTurn = keptTurn;
            rules.HandInKitchen = handKitchen; rules.KitchenBalls = kitchenBalls;
        }
    }
}
