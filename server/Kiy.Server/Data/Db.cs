using Npgsql;

namespace Kiy.Server.Data;

/// <summary>PostgreSQL access. The schema is created and upgraded on start (one script per version, in order).</summary>
public sealed class Db
{
    public readonly NpgsqlDataSource Source;

    public Db(IConfiguration config)
    {
        string cs = config.GetConnectionString("Kiy") ?? "Host=localhost;Database=kiy";
        Source = NpgsqlDataSource.Create(cs);
    }

    public ValueTask<NpgsqlConnection> Open(CancellationToken ct = default) => Source.OpenConnectionAsync(ct);

    private static readonly string[] Migrations =
    {
        // 1: accounts, wallet ledger, cosmetics, store purchases
        """
        CREATE TABLE players (
            id          text PRIMARY KEY,
            secret_hash bytea NOT NULL,
            name        text NOT NULL,
            rating      int NOT NULL DEFAULT 1000,
            wins        int NOT NULL DEFAULT 0,
            losses      int NOT NULL DEFAULT 0,
            created_at  timestamptz NOT NULL DEFAULT now()
        );
        -- current balance per currency; every change also writes one ledger row in the same transaction
        CREATE TABLE wallets (
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            currency  text NOT NULL CHECK (currency IN ('chalk', 'gold')),
            balance   bigint NOT NULL DEFAULT 0,
            PRIMARY KEY (player_id, currency)
        );
        -- append only; idem_key makes a retried request a no-op
        CREATE TABLE ledger (
            id            bigserial PRIMARY KEY,
            player_id     text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            currency      text NOT NULL,
            amount        bigint NOT NULL,
            balance_after bigint NOT NULL,
            reason        text NOT NULL,
            idem_key      text NOT NULL UNIQUE,
            created_at    timestamptz NOT NULL DEFAULT now()
        );
        CREATE TABLE inventory (
            player_id   text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            item_id     text NOT NULL,
            serial      int NOT NULL DEFAULT 0,
            source      text NOT NULL,
            acquired_at timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (player_id, item_id)
        );
        CREATE TABLE equipped (
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            slot      text NOT NULL,
            item_id   text NOT NULL,
            PRIMARY KEY (player_id, slot)
        );
        -- numbered items: how many copies are gone
        CREATE TABLE editions (
            item_id text PRIMARY KEY,
            sold    int NOT NULL DEFAULT 0
        );
        -- one row per store transaction, ever: the same receipt can never be granted twice, not even to another account.
        -- Kept when the account is deleted (refund bookkeeping).
        CREATE TABLE purchases (
            store          text NOT NULL,
            transaction_id text NOT NULL,
            player_id      text REFERENCES players(id) ON DELETE SET NULL,
            product_id     text NOT NULL,
            gold           int NOT NULL,
            status         text NOT NULL DEFAULT 'granted',
            created_at     timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (store, transaction_id)
        );
        """,
        // 2: finished matches with their replay (the list of strokes; see Kiy.Core.Replay)
        """
        CREATE TABLE matches (
            id         text PRIMARY KEY,
            kind       text NOT NULL,
            player0    text REFERENCES players(id) ON DELETE SET NULL,
            player1    text REFERENCES players(id) ON DELETE SET NULL,
            winner     int NOT NULL,
            reason     text NOT NULL,
            replay     text NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE INDEX matches_player0 ON matches (player0, created_at DESC);
        CREATE INDEX matches_player1 ON matches (player1, created_at DESC);
        """,
        // 3: progression (career road, streaks, records), daily quests, achievements, Club Pass, trophies, Grand Prix
        """
        CREATE TABLE progress (
            player_id   text PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE,
            xp          bigint NOT NULL DEFAULT 0,
            streak      int NOT NULL DEFAULT 0,
            best_streak int NOT NULL DEFAULT 0,
            matches     int NOT NULL DEFAULT 0,
            pots        int NOT NULL DEFAULT 0,
            best_run    int NOT NULL DEFAULT 0,
            best_stroke int NOT NULL DEFAULT 0,
            best_break  int NOT NULL DEFAULT 0,
            clean_wins  int NOT NULL DEFAULT 0,
            cup_wins    int NOT NULL DEFAULT 0,
            max_rating  int NOT NULL DEFAULT 1000,
            week        text NOT NULL DEFAULT '',
            week_rating int NOT NULL DEFAULT 1000
        );
        CREATE TABLE quests (
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            day       text NOT NULL,
            idx       int NOT NULL,
            kind      text NOT NULL,
            target    int NOT NULL,
            progress  int NOT NULL DEFAULT 0,
            claimed   boolean NOT NULL DEFAULT false,
            PRIMARY KEY (player_id, day, idx)
        );
        CREATE TABLE achievements (
            player_id   text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            id          text NOT NULL,
            tier        int NOT NULL,
            unlocked_at timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (player_id, id, tier)
        );
        CREATE TABLE pass (
            player_id       text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            season          int NOT NULL,
            xp              int NOT NULL DEFAULT 0,
            premium         int NOT NULL DEFAULT 0,
            claimed_free    int[] NOT NULL DEFAULT '{}',
            claimed_premium int[] NOT NULL DEFAULT '{}',
            PRIMARY KEY (player_id, season)
        );
        CREATE TABLE trophies (
            id         bigserial PRIMARY KEY,
            player_id  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            kind       text NOT NULL,
            place      int NOT NULL,
            label      text NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE TABLE gp_scores (
            weekend   text NOT NULL,
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            match_id  text NOT NULL,
            points    int NOT NULL,
            PRIMARY KEY (weekend, player_id, match_id)
        );
        CREATE TABLE gp_paid (weekend text PRIMARY KEY, paid_at timestamptz NOT NULL DEFAULT now());
        CREATE INDEX players_rating ON players (rating DESC);
        """,
        // 4: daily login bonus
        """
        ALTER TABLE progress ADD COLUMN login_day text NOT NULL DEFAULT '';
        ALTER TABLE progress ADD COLUMN login_streak int NOT NULL DEFAULT 0;
        """,
        // 5: where a player is (country/city leaderboards), friends, clubs
        """
        ALTER TABLE players ADD COLUMN country text NOT NULL DEFAULT '';
        ALTER TABLE players ADD COLUMN city text NOT NULL DEFAULT '';
        CREATE INDEX players_country ON players (country, rating DESC);
        -- one row per pair, the smaller id first; made when a friend-code match starts between them
        CREATE TABLE friendships (
            a          text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            b          text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            created_at timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (a, b),
            CHECK (a < b)
        );
        CREATE INDEX friendships_b ON friendships (b);
        CREATE TABLE clubs (
            id         bigserial PRIMARY KEY,
            name       text NOT NULL,
            code       text NOT NULL UNIQUE,
            owner      text REFERENCES players(id) ON DELETE SET NULL,
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE UNIQUE INDEX clubs_name ON clubs (lower(name));
        CREATE TABLE club_members (
            club_id   bigint NOT NULL REFERENCES clubs(id) ON DELETE CASCADE,
            player_id text PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE,
            joined_at timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        CREATE INDEX club_members_club ON club_members (club_id, joined_at);
        """,
        // 6: the designer's cosmetics catalog replaced the first 21 items: old ids become the closest new ones.
        // Two old ids can meet in one new id (cue.champion, cue.legend): the player keeps one row (the numbered copy if any)
        // and the stock counters add up. The classic items are defaults now, owned by everyone: their rows go.
        // Emptied slots are stored as '' (an emptied emote slot must not fall back to its default emote).
        """
        CREATE TEMP TABLE item_map (old text PRIMARY KEY, new text NOT NULL) ON COMMIT DROP;
        INSERT INTO item_map VALUES
            ('cue.ebony', 'cue_gece_abanozu'), ('cue.crimson', 'cue_karbon_pro'), ('cue.ocean', 'cue_xezer_dalgasi'),
            ('cue.ivory', 'cue_gece_benovsesi'), ('cue.dragon', 'cue_sahdag_kehrebasi'), ('cue.aurum', 'cue_xezer_gecesi'),
            ('cue.champion', 'cue_qizil_dovr'), ('cue.elite', 'cue_mermer_saray'), ('cue.legend', 'cue_qizil_dovr'),
            ('cue.season', 'cue_nar'),
            ('table.royal', 'table_turnir_mavisi'), ('table.ice', 'table_gece_mavisi'), ('table.bordeaux', 'table_bordo_klub'),
            ('table.midnight', 'table_benovseyi_mexmer'), ('table.elite', 'table_mermer_saray'),
            ('balls.pastel', 'balls_pastel'), ('balls.royal', 'balls_xezer'), ('balls.noir', 'balls_noir');

        INSERT INTO inventory (player_id, item_id, serial, source, acquired_at)
        SELECT DISTINCT ON (i.player_id, m.new) i.player_id, m.new, i.serial, i.source, i.acquired_at
        FROM inventory i JOIN item_map m ON m.old = i.item_id
        ORDER BY i.player_id, m.new, i.serial DESC, i.acquired_at
        ON CONFLICT (player_id, item_id) DO NOTHING;
        DELETE FROM inventory WHERE item_id IN (SELECT old FROM item_map) OR item_id IN ('cue.classic', 'table.classic', 'balls.classic');

        UPDATE equipped e SET item_id = m.new FROM item_map m WHERE e.item_id = m.old;
        DELETE FROM equipped WHERE item_id IN ('cue.classic', 'table.classic', 'balls.classic');

        INSERT INTO editions (item_id, sold)
        SELECT m.new, sum(e.sold)::int FROM editions e JOIN item_map m ON m.old = e.item_id GROUP BY m.new
        ON CONFLICT (item_id) DO UPDATE SET sold = editions.sold + EXCLUDED.sold;
        DELETE FROM editions WHERE item_id IN (SELECT old FROM item_map) OR item_id IN ('cue.classic', 'table.classic', 'balls.classic');
        """,
        // 7: "Günün zərbəsi", the daily puzzle: tries and whether it was solved, per player and day
        """
        CREATE TABLE daily_shots (
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            day       int  NOT NULL,
            attempts  int  NOT NULL DEFAULT 0,
            solved    boolean NOT NULL DEFAULT false,
            PRIMARY KEY (player_id, day)
        );
        """,
        // 8: likes on a player's profile room; players are found by a public handle (the start of md5(id): no ids leave the server)
        """
        CREATE INDEX players_handle ON players ((substr(md5(id), 1, 12)));
        CREATE TABLE profile_likes (
            owner_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            liker_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            at       timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (owner_id, liker_id)
        );
        CREATE INDEX profile_likes_owner ON profile_likes (owner_id);
        """,
        // 9: operations: per-match numbers for anti-cheat and its review queue, bans, analytics events, push tokens
        """
        ALTER TABLE players ADD COLUMN banned_at timestamptz, ADD COLUMN ban_reason text;
        CREATE TABLE match_stats (
            match_id    text NOT NULL,
            player_id   text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            opponent_id text,
            kind        text NOT NULL,
            won         boolean NOT NULL,
            shots       int NOT NULL,
            pot_shots   int NOT NULL,
            pots        int NOT NULL,
            decide_ms   bigint NOT NULL,
            at          timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (match_id, player_id)
        );
        CREATE INDEX match_stats_player ON match_stats (player_id, at DESC);
        CREATE TABLE flags (
            id        bigserial PRIMARY KEY,
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            kind      text NOT NULL,
            detail    text NOT NULL,
            status    text NOT NULL DEFAULT 'open',
            at        timestamptz NOT NULL DEFAULT clock_timestamp(),
            closed_at timestamptz,
            note      text
        );
        CREATE UNIQUE INDEX flags_open ON flags (player_id, kind) WHERE status = 'open';
        CREATE TABLE events (
            id        bigserial PRIMARY KEY,
            player_id text REFERENCES players(id) ON DELETE CASCADE,
            name      text NOT NULL,
            props     text NOT NULL DEFAULT '',
            at        timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        CREATE INDEX events_at ON events (at);
        CREATE INDEX events_name_at ON events (name, at);
        CREATE TABLE push_tokens (
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            platform  text NOT NULL,
            token     text NOT NULL,
            at        timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (player_id, platform)
        );
        """,
        // 10: what was done from the admin panel, by whom (every change it makes)
        """
        CREATE TABLE admin_audit (
            id      bigserial PRIMARY KEY,
            at      timestamptz NOT NULL DEFAULT clock_timestamp(),
            usr     text NOT NULL DEFAULT '',
            action  text NOT NULL,
            target  text NOT NULL DEFAULT '',
            detail  text NOT NULL DEFAULT '',
            status  int NOT NULL
        );
        CREATE INDEX admin_audit_at ON admin_audit (at DESC);
        """,
        // 11: which game a match was (8-ball, 9-ball, free pyramid); every match before this was 8-ball
        """
        ALTER TABLE matches ADD COLUMN game text NOT NULL DEFAULT '8ball';
        """,
        // 12: crash reports from the phones (exceptions, and sessions that ended without a clean exit), grouped by fingerprint
        """
        CREATE TABLE crashes (
            id          bigserial PRIMARY KEY,
            player_id   text,
            fingerprint text NOT NULL,
            kind        text NOT NULL,
            message     text NOT NULL DEFAULT '',
            stack       text NOT NULL DEFAULT '',
            version     text NOT NULL DEFAULT '',
            platform    text NOT NULL DEFAULT '',
            device      text NOT NULL DEFAULT '',
            screen      text NOT NULL DEFAULT '',
            at          timestamptz NOT NULL DEFAULT now()
        );
        CREATE INDEX crashes_fingerprint ON crashes (fingerprint, at DESC);
        CREATE INDEX crashes_at ON crashes (at DESC);
        """,
        // 13: a rating per game type besides 8-ball (players.rating stays the 8-ball one: leagues, cups, the season)
        """
        CREATE TABLE game_ratings (
            player_id  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            game       text NOT NULL,
            rating     int NOT NULL DEFAULT 1000,
            wins       int NOT NULL DEFAULT 0,
            losses     int NOT NULL DEFAULT 0,
            max_rating int NOT NULL DEFAULT 1000,
            PRIMARY KEY (player_id, game)
        );
        CREATE INDEX game_ratings_board ON game_ratings (game, rating DESC);
        """,
        // 14: season end (each season closed once, what every qualified player got) and cue mastery (wins per cue)
        """
        CREATE TABLE seasons_closed (
            season    int PRIMARY KEY,
            players   int NOT NULL DEFAULT 0,
            closed_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE TABLE season_results (
            season    int NOT NULL,
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            league    text NOT NULL,
            rating    int NOT NULL,
            matches   int NOT NULL,
            PRIMARY KEY (season, player_id)
        );
        CREATE TABLE cue_mastery (
            player_id text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            item_id   text NOT NULL,
            wins      int NOT NULL DEFAULT 0,
            PRIMARY KEY (player_id, item_id)
        );
        CREATE INDEX match_stats_season ON match_stats (kind, at);
        """,
        // 15: shared strokes (a link to one stroke of a match), who watched them, and the admin's pick for the shot of the week
        """
        CREATE TABLE shares (
            id         text PRIMARY KEY,
            match_id   text NOT NULL REFERENCES matches(id) ON DELETE CASCADE,
            player_id  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            stroke     int NOT NULL,
            potted     int NOT NULL,
            game       text NOT NULL,
            views      int NOT NULL DEFAULT 0,
            featured   boolean NOT NULL DEFAULT false,
            created_at timestamptz NOT NULL DEFAULT now(),
            UNIQUE (match_id, player_id)
        );
        CREATE INDEX shares_week ON shares (created_at DESC, views DESC);
        CREATE TABLE share_views (
            share_id  text NOT NULL REFERENCES shares(id) ON DELETE CASCADE,
            player_id text NOT NULL,
            PRIMARY KEY (share_id, player_id)
        );
        """,
        // 16: "Günün zərbəsi" on every table: a puzzle per game a day (every row before this was the 8-ball one)
        """
        ALTER TABLE daily_shots ADD COLUMN game text NOT NULL DEFAULT '8ball';
        ALTER TABLE daily_shots DROP CONSTRAINT daily_shots_pkey;
        ALTER TABLE daily_shots ADD PRIMARY KEY (player_id, day, game);
        CREATE INDEX daily_shots_day ON daily_shots (day, game);
        """,
        // 17: "Ruh duel" (GhostDuels.cs): two solo runs on one seeded rack, played apart; each run is its stroke list (a replay)
        """
        CREATE TABLE ghost_duels (
            id          text PRIMARY KEY,
            game        text NOT NULL,
            seed        bigint NOT NULL,
            kind        text NOT NULL,                 -- friend, link, random
            challenger  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            opponent    text REFERENCES players(id) ON DELETE CASCADE,
            requester   text NOT NULL,                 -- who asked for it (the open-challenge cap)
            source_run  bigint,                        -- random: the stored run raced
            status      text NOT NULL DEFAULT 'open',  -- open, done, expired, pool
            winner      int NOT NULL DEFAULT -2,       -- -2 none, -1 draw, 0 challenger, 1 opponent
            created_at  timestamptz NOT NULL,
            sent_at     timestamptz,                   -- the challenger's run finished: the opponent's hours start
            expires_at  timestamptz NOT NULL,
            finished_at timestamptz
        );
        CREATE INDEX ghost_duels_challenger ON ghost_duels (challenger, created_at DESC);
        CREATE INDEX ghost_duels_opponent ON ghost_duels (opponent, created_at DESC);
        CREATE INDEX ghost_duels_open ON ghost_duels (status, expires_at);
        CREATE TABLE ghost_runs (
            id          bigserial PRIMARY KEY,
            duel_id     text NOT NULL REFERENCES ghost_duels(id) ON DELETE CASCADE,
            seat        int NOT NULL,
            player_id   text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            game        text NOT NULL,
            seed        bigint NOT NULL,
            rating      int NOT NULL DEFAULT 1000,
            replay      text NOT NULL,
            strokes     int NOT NULL DEFAULT 0,
            fouls       int NOT NULL DEFAULT 0,
            cleared     int NOT NULL DEFAULT 0,
            think_ms    bigint NOT NULL DEFAULT 0,
            done        boolean NOT NULL DEFAULT false,
            copied      boolean NOT NULL DEFAULT false, -- a stored run copied in as a random rival
            reward      int NOT NULL DEFAULT 0,
            started_at  timestamptz NOT NULL,
            last_at     timestamptz NOT NULL,
            finished_at timestamptz,
            UNIQUE (duel_id, seat)
        );
        CREATE INDEX ghost_runs_pool ON ghost_runs (game, rating) WHERE done AND NOT copied;
        CREATE INDEX ghost_runs_player ON ghost_runs (player_id, seed);
        """,
        // 18: bring a friend (who invited a new account, its online matches, the cosmetic paid once) and the club feed
        """
        CREATE TABLE referrals (
            player_id     text PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE,
            referrer_id   text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            matches       int NOT NULL DEFAULT 0,
            done_at       timestamptz,
            referrer_paid boolean NOT NULL DEFAULT false,
            created_at    timestamptz NOT NULL DEFAULT now(),
            CHECK (player_id <> referrer_id)
        );
        CREATE INDEX referrals_referrer ON referrals (referrer_id);
        CREATE TABLE club_feed (
            id        bigserial PRIMARY KEY,
            club_id   bigint NOT NULL REFERENCES clubs(id) ON DELETE CASCADE,
            player_id text REFERENCES players(id) ON DELETE CASCADE,
            name      text NOT NULL DEFAULT '',
            kind      text NOT NULL,
            args      text[] NOT NULL DEFAULT '{}',
            at        timestamptz NOT NULL DEFAULT now()
        );
        CREATE INDEX club_feed_club ON club_feed (club_id, id DESC);
        """,
        // 19: "Həftənin zərbəsi" contest: the week's puzzle (DailyPuzzle game + seed), every player's tries, weeks paid
        """
        CREATE TABLE weekly_shots (
            week       text PRIMARY KEY,
            game       text NOT NULL,
            seed       int NOT NULL,
            source     text NOT NULL DEFAULT 'auto',
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE TABLE weekly_shot_tries (
            week           text NOT NULL,
            player_id      text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            attempts       int NOT NULL DEFAULT 0,
            solve_attempts int,
            solved_at      timestamptz,
            PRIMARY KEY (week, player_id)
        );
        CREATE INDEX weekly_shot_rank ON weekly_shot_tries (week, solve_attempts, solved_at) WHERE solved_at IS NOT NULL;
        CREATE TABLE weekly_shot_paid (
            week      text PRIMARY KEY,
            solvers   int NOT NULL DEFAULT 0,
            paid_at   timestamptz NOT NULL DEFAULT now()
        );
        """,
        // 20: Bakı turu (offline career): every claimed match once (master and seed), and each master's best stars (Tour.cs)
        """
        CREATE TABLE tour_runs (
            player_id  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            seed       bigint NOT NULL,
            master     text NOT NULL,
            valid      boolean NOT NULL,
            stars      int NOT NULL,
            problem    text NOT NULL DEFAULT '',
            created_at timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (player_id, master, seed)
        );
        CREATE TABLE tour_stars (
            player_id  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            master     text NOT NULL,
            stars      int NOT NULL,
            updated_at timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (player_id, master)
        );
        """,
        // 21: VIP subscriptions (Vip.cs): one row per store subscription (Apple originalTransactionId, Google purchaseToken),
        // the entitlement runs until expires_at; a refund marks the row and ends it at once
        """
        CREATE TABLE vip_subscriptions (
            store       text NOT NULL,
            original_id text NOT NULL,
            player_id   text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            product_id  text NOT NULL,
            expires_at  timestamptz NOT NULL,
            auto_renew  boolean NOT NULL DEFAULT true,
            state       text NOT NULL DEFAULT 'active',
            last_tx     text,
            created_at  timestamptz NOT NULL DEFAULT now(),
            updated_at  timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (store, original_id)
        );
        CREATE INDEX vip_subscriptions_player ON vip_subscriptions (player_id, expires_at DESC);
        CREATE INDEX vip_subscriptions_expiry ON vip_subscriptions (expires_at) WHERE state <> 'refunded';
        """,
        // 22: server-issued tour seeds (Tour.cs: one open seed per player and master, used up by a verified win) and the
        // club weekly league (ClubWeek.cs: points per club and week from members' wins, a paid mark per closed week)
        """
        CREATE TABLE tour_seeds (
            player_id  text NOT NULL REFERENCES players(id) ON DELETE CASCADE,
            master     text NOT NULL,
            seed       bigint NOT NULL,
            issued_at  timestamptz NOT NULL DEFAULT now(),
            used_at    timestamptz,
            PRIMARY KEY (player_id, master, seed)
        );
        CREATE UNIQUE INDEX tour_seeds_open ON tour_seeds (player_id, master) WHERE used_at IS NULL;
        CREATE TABLE club_week_points (
            week       text NOT NULL,
            club_id    bigint NOT NULL REFERENCES clubs(id) ON DELETE CASCADE,
            points     int NOT NULL DEFAULT 0,
            wins       int NOT NULL DEFAULT 0,
            PRIMARY KEY (week, club_id)
        );
        CREATE INDEX club_week_points_rank ON club_week_points (week, points DESC);
        CREATE TABLE club_week_paid (
            week       text PRIMARY KEY,
            clubs      int NOT NULL DEFAULT 0,
            at         timestamptz NOT NULL DEFAULT now()
        );
        """,
    };

    /// <summary>The schema version once every migration has run.</summary>
    public static int LatestVersion => Migrations.Length;

    /// <param name="upTo">tests: stop after this version (null = all)</param>
    public async Task Migrate(CancellationToken ct = default, int? upTo = null)
    {
        await using var c = await Open(ct);
        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(7300511)", c)) await lockCmd.ExecuteNonQueryAsync(ct);
        try
        {
            await using (var cmd = new NpgsqlCommand("CREATE TABLE IF NOT EXISTS schema_version (version int NOT NULL)", c)) await cmd.ExecuteNonQueryAsync(ct);
            int version;
            await using (var cmd = new NpgsqlCommand("SELECT coalesce(max(version), 0) FROM schema_version", c)) version = (int)(await cmd.ExecuteScalarAsync(ct))!;
            for (int v = version; v < Math.Min(Migrations.Length, upTo ?? int.MaxValue); v++)
            {
                await using var tx = await c.BeginTransactionAsync(ct);
                await using (var cmd = new NpgsqlCommand(Migrations[v], c, tx)) await cmd.ExecuteNonQueryAsync(ct);
                await using (var cmd = new NpgsqlCommand($"INSERT INTO schema_version VALUES ({v + 1})", c, tx)) await cmd.ExecuteNonQueryAsync(ct);
                await tx.CommitAsync(ct);
            }
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(7300511)", c);
            await unlock.ExecuteNonQueryAsync(ct);
        }
    }
}
