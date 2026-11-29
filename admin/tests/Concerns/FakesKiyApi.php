<?php

namespace Tests\Concerns;

use App\Models\User;
use Illuminate\Http\Client\ConnectionException;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;

/**
 * Admin API fakes shaped like docs/ADMIN_API.md (and the live server's answers), plus assertions on what the panel sent.
 */
trait FakesKiyApi
{
    protected const TOKEN = 'test-token-1234567890';

    protected const ADMIN_EMAIL = 'operator@kiy.test';

    protected function signIn(): User
    {
        $user = User::factory()->create(['email' => self::ADMIN_EMAIL]);
        $this->actingAs($user);

        return $user;
    }

    /** Fakes every endpoint; $overrides win (put more specific patterns there). */
    protected function fakeKiy(array $overrides = []): void
    {
        Http::preventStrayRequests();
        Http::fake($overrides + [
            // writes (matched first: Http::fake checks patterns in order)
            'kiy.test/admin/players/p1/items/*' => Http::response(['ok' => true]),
            'kiy.test/admin/players/p1/items' => Http::response(['ok' => true]),
            'kiy.test/admin/players/p1/rename' => Http::response(['ok' => true]),
            'kiy.test/admin/players/p1/rating' => Http::response(['ok' => true]),
            'kiy.test/admin/players/p1/kick' => Http::response(['ok' => true, 'wasOnline' => true]),
            'kiy.test/admin/players/p1/grant' => Http::response(['balance' => 1500]),
            'kiy.test/admin/players/p1/ban' => Http::response([]),
            'kiy.test/admin/players/p1/unban' => Http::response([]),
            'kiy.test/admin/players/p1' => Http::response($this->profileFixture()),
            'kiy.test/admin/players*' => Http::response(['page' => 0, 'players' => $this->playersFixture()]),
            'kiy.test/admin/kpis*' => Http::response($this->kpisFixture()),
            'kiy.test/admin/system' => Http::response($this->systemFixture()),
            'kiy.test/admin/audit*' => Http::response(['page' => 0, 'rows' => [
                ['id' => 91, 'at' => '2026-11-28T11:00:00Z', 'user' => 'boss@kiy.test', 'action' => 'POST /admin/players/p1/grant', 'target' => 'p1', 'detail' => '{"currency":"gold","amount":50}'],
            ]]),
            'kiy.test/admin/live/room-1' => Http::response($this->liveRoomFixture()),
            'kiy.test/admin/live/*' => Http::response('', 404),
            'kiy.test/admin/live' => Http::response($this->liveFixture()),
            'kiy.test/admin/matches/m1/replay' => Http::response($this->replayFixture()),
            'kiy.test/admin/matches/m1' => Http::response($this->matchFixture()),
            'kiy.test/admin/matches/*' => Http::response('', 404),
            'kiy.test/admin/matches*' => Http::response(['page' => 0, 'matches' => [$this->matchFixture()['match']]]),
            'kiy.test/admin/flags/*' => Http::response([]),
            'kiy.test/admin/flags*' => Http::response(['flags' => [
                ['id' => 7, 'playerId' => 'p2', 'name' => 'Rauf', 'kind' => 'aim', 'detail' => 'pot rate 0.93', 'status' => 'open', 'at' => '2026-11-27T09:00:00Z', 'closedAt' => null, 'note' => null, 'matchIds' => ['m1', 'MATCH000002']],
            ]]),
            'kiy.test/admin/catalog/*/price' => Http::response(['ok' => true]),
            'kiy.test/admin/catalog/schema' => Http::response($this->catalogSchemaFixture()),
            'kiy.test/admin/catalog/items/*/hidden' => Http::response(['ok' => true]),
            'kiy.test/admin/catalog/items/cue_oak' => fn (\Illuminate\Http\Client\Request $r) => $r->method() === 'GET'
                ? Http::response(['item' => ['id' => 'cue_oak', 'type' => 'cue', 'slot' => 'cue', 'name' => 'Palıd', 'nameEn' => 'Oak', 'rarity' => 'common',
                    'acquisition' => 'shop', 'isDefault' => false, 'free' => false, 'earnOnly' => false, 'bundleOnly' => false, 'pack' => '', 'limited' => 0,
                    'numbered' => false, 'tags' => [], 'requires' => [], 'forearm' => '#4A2B17', 'shaft' => 'maple'],
                    'style' => ['id' => 'cue_oak', 'desc' => 'Köhnə mətn'], 'chalk' => 500, 'gold' => 0])
                : Http::response(['ok' => true]),
            'kiy.test/admin/catalog/items/*' => Http::response(['ok' => true, 'created' => true]),
            'kiy.test/admin/catalog/bundles/*/hidden' => Http::response(['ok' => true]),
            'kiy.test/admin/catalog/bundles/bundle_xezer' => fn (\Illuminate\Http\Client\Request $r) => $r->method() === 'GET'
                ? Http::response(['bundle' => ['id' => 'bundle_xezer', 'name' => 'Xəzər Gecəsi', 'rarity' => 'mythic', 'items' => ['cue_dragon', 'table_blue'],
                    'gold' => 0, 'availability' => 'event', 'event' => 'novruz_week', 'limited' => 0, 'follows' => '', 'product' => ''],
                    'style' => [], 'gold' => 2990, 'list' => 4120, 'usd' => 0])
                : Http::response(['ok' => true]),
            'kiy.test/admin/catalog/bundles/*' => Http::response(['ok' => true, 'created' => true]),
            'kiy.test/admin/content/*' => Http::response(['ok' => true]),
            'kiy.test/admin/catalog' => Http::response($this->catalogFixture()),
            'kiy.test/admin/ledger*' => Http::response(['page' => 0, 'rows' => [
                ['playerId' => 'p1', 'name' => 'Aysel', 'currency' => 'gold', 'amount' => -120, 'reason' => 'shop cue_oak', 'createdAt' => '2026-11-28T09:00:00Z'],
                ['playerId' => 'p2', 'name' => 'Rauf', 'currency' => 'chalk', 'amount' => 200, 'reason' => 'tutorial', 'createdAt' => '2026-11-28T08:00:00Z'],
            ]]),
            'kiy.test/admin/purchases*' => Http::response(['page' => 0, 'purchases' => []]),
            'kiy.test/admin/events*' => Http::response(['events' => []]),
            'kiy.test/admin/liveops/events' => Http::sequence()->whenEmpty(Http::response($this->liveopsFixture())),
            'kiy.test/admin/config/*/restore' => Http::response(['ok' => true]),
            'kiy.test/admin/config/economy' => Http::response($this->configFileFixture()),
            'kiy.test/admin/config/*' => Http::response(['name' => 'catalog', 'json' => "{\n  \"items\": []\n}\n", 'modifiedAt' => '2026-11-28T13:47:26Z', 'history' => []]),
            'kiy.test/admin/config' => Http::response(['files' => [
                ['name' => 'economy', 'modifiedAt' => '2026-11-28T15:14:42Z', 'size' => 6739],
                ['name' => 'catalog', 'modifiedAt' => '2026-11-28T13:47:26Z', 'size' => 51556],
                ['name' => 'progression', 'modifiedAt' => '2026-11-28T14:31:10Z', 'size' => 16801],
            ]]),
            'kiy.test/admin/leaderboard*' => Http::response(['page' => 0, 'rows' => [
                ['rank' => 1, 'id' => 'p1', 'name' => 'Aysel', 'rating' => 1450, 'wins' => 20, 'losses' => 9, 'country' => 'AZ', 'city' => 'Bakı'],
                ['rank' => 2, 'id' => 'p2', 'name' => 'Rauf', 'rating' => 1210, 'wins' => 3, 'losses' => 8, 'country' => 'TR', 'city' => ''],
            ]]),
            'kiy.test/admin/grandprix*' => Http::response($this->grandPrixFixture()),
            'kiy.test/admin/trophies*' => Http::response(['page' => 0, 'rows' => [
                ['playerId' => 'p1', 'name' => 'Aysel', 'kind' => 'daily_cup', 'place' => 1, 'label' => 'Günün kuboku', 'createdAt' => '2026-11-27T20:00:00Z'],
            ]]),
            'kiy.test/admin/season' => Http::response(['season' => 3, 'name' => 'Xəzər gecəsi', 'secondsLeft' => 173499, 'levels' => 20, 'passPlayers' => 40, 'premium' => 10, 'premiumPlus' => 2]),
            'kiy.test/admin/weeklyshot/preview' => Http::response(self::weeklyPuzzle(['seed' => 150_004, 'game' => 'snooker', 'kind' => 'escape', 'via' => 18])),
            'kiy.test/admin/weeklyshot*' => Http::response([
                'week' => '2026-11-23', 'current' => '2026-11-23', 'next' => '2026-11-30', 'source' => 'auto',
                'puzzle' => self::weeklyPuzzle(), 'players' => 80, 'solvers' => 12, 'attempts' => 410, 'solveRate' => 0.15,
                'top' => [
                    ['rank' => 1, 'playerId' => 'p1', 'name' => 'Aysel', 'attempts' => 2, 'solvedAt' => '2026-11-24T08:00:00Z', 'trophy' => true, 'item' => 'frame_tacli'],
                    ['rank' => 2, 'playerId' => 'p2', 'name' => 'Rauf', 'attempts' => 3, 'solvedAt' => '2026-11-24T09:30:00Z', 'trophy' => true, 'item' => null],
                ],
                'spread' => [['attempts' => 2, 'players' => 1], ['attempts' => 3, 'players' => 11]], 'paid' => null,
                'weeks' => [
                    ['week' => '2026-11-23', 'game' => '9ball', 'source' => 'auto', 'players' => 80, 'solvers' => 12, 'attempts' => 410, 'paid' => false],
                    ['week' => '2026-11-16', 'game' => 'snooker', 'source' => 'admin_new', 'players' => 64, 'solvers' => 16, 'attempts' => 300, 'paid' => true],
                ],
            ]),
            'kiy.test/admin/dailyshot*' => Http::response(['days' => [
                ['day' => '2026-11-27', 'players' => 40, 'attempts' => 95, 'solved' => 12],
                ['day' => '2026-11-28', 'players' => 50, 'attempts' => 120, 'solved' => 20, 'games' => [
                    '8ball' => ['players' => 30, 'attempts' => 70, 'solved' => 12],
                    'snooker' => ['players' => 20, 'attempts' => 50, 'solved' => 8],
                ]],
            ], 'today' => '2026-11-28', 'puzzles' => [
                ['game' => '8ball', 'kind' => 'pot', 'target' => 3, 'pocket' => 4, 'via' => -1, 'solutions' => 21, 'grid' => 39, 'difficulty' => 2, 'band' => 3, 'attempts' => 3, 'chalk' => 150, 'ms' => 180],
                ['game' => '9ball', 'kind' => 'combination', 'target' => 9, 'pocket' => 0, 'via' => 2, 'solutions' => 7, 'grid' => 39, 'difficulty' => 3, 'band' => 3, 'attempts' => 3, 'chalk' => 150, 'ms' => 1210],
                ['game' => 'pyramid', 'kind' => 'svoyak', 'target' => 0, 'pocket' => 1, 'via' => -1, 'solutions' => 17, 'grid' => 39, 'difficulty' => 2, 'band' => 3, 'attempts' => 4, 'chalk' => 170, 'ms' => 1964],
                ['game' => 'snooker', 'kind' => 'escape', 'target' => 1, 'pocket' => -1, 'via' => 18, 'solutions' => 14, 'grid' => 39, 'difficulty' => 2, 'band' => 3, 'attempts' => 3, 'chalk' => 170, 'ms' => 3370],
            ]]),
            'kiy.test/admin/clubs/1/members/*' => Http::response(['ok' => true]),
            'kiy.test/admin/clubs/1' => Http::response($this->clubFixture()),
            'kiy.test/admin/clubs/*' => Http::response('', 404),
            'kiy.test/admin/clubs*' => Http::response(['page' => 0, 'clubs' => [$this->clubFixture()['club']]]),
            'kiy.test/admin/push/preview' => Http::response(['players' => 120, 'reachable' => 80, 'devices' => 95]),
            'kiy.test/admin/push' => Http::response(['sent' => 95, 'apple' => true, 'google' => true]),
        ]);
    }

    /** Every API call is down. */
    protected function fakeKiyDown(): void
    {
        Http::fake(fn () => throw new ConnectionException('Connection refused'));
    }

    protected function assertSentToKiy(string $method, string $path, ?callable $check = null): void
    {
        Http::assertSent(fn (Request $r) => $r->method() === $method
            && parse_url($r->url(), PHP_URL_PATH) === $path
            && $r->hasHeader('Authorization', 'Bearer '.self::TOKEN)
            && $r->hasHeader('X-Admin-User', self::ADMIN_EMAIL)
            && ($check === null || $check($r)));
    }

    protected function assertNotSentToKiy(string $method, string $path): void
    {
        Http::assertNotSent(fn (Request $r) => $r->method() === $method && parse_url($r->url(), PHP_URL_PATH) === $path);
    }

    protected function query(Request $r): array
    {
        parse_str((string) parse_url($r->url(), PHP_URL_QUERY), $q);

        return $q;
    }

    // ---------------------------------------------------------------- fixtures

    protected function kpisFixture(): array
    {
        return [
            'days' => [['day' => '2026-11-28', 'dau' => 4321, 'newPlayers' => 77, 'sessions' => 9000, 'matches' => 812, 'purchases' => 9, 'revenueUsd' => 123.45, 'arpdau' => 0.0286]],
            'retention' => ['d1' => 0.412, 'd7' => 0.15],
            'online' => 37, 'rooms' => 12, 'players' => 98765, 'openFlags' => 4, 'activeVip' => 321,
        ];
    }

    protected function systemFixture(): array
    {
        return [
            'version' => '1.4.2', 'startedAt' => '2026-11-27T08:00:00Z', 'uptimeSeconds' => 93784, 'schemaVersion' => 10,
            'dbSizeBytes' => 9378839, 'online' => 37, 'rooms' => 12, 'queue' => 3, 'configDir' => '/srv/kiy/config', 'memoryMb' => 59,
            'push' => ['apple' => true, 'google' => false], 'store' => ['apple' => true, 'google' => true],
        ];
    }

    protected function playersFixture(): array
    {
        return [
            ['id' => 'p1', 'handle' => 'a1b2c3d4e5f6', 'name' => 'Aysel', 'rating' => 1450, 'wins' => 20, 'losses' => 9, 'createdAt' => '2026-11-01T10:00:00Z', 'bannedAt' => null, 'chalk' => 900, 'gold' => 35, 'online' => true, 'vipUntil' => '2099-01-01T00:00:00Z'],
            ['id' => 'p2', 'handle' => 'ffeeddccbbaa', 'name' => 'Rauf', 'rating' => 1210, 'wins' => 3, 'losses' => 8, 'createdAt' => '2026-11-02T10:00:00Z', 'bannedAt' => '2026-11-20T10:00:00Z', 'chalk' => 0, 'gold' => 0, 'online' => false, 'vipUntil' => null],
        ];
    }

    protected function profileFixture(): array
    {
        return [
            'player' => ['id' => 'p1', 'name' => 'Aysel', 'rating' => 1450, 'wins' => 20, 'losses' => 9, 'createdAt' => '2026-11-01T10:00:00Z', 'bannedAt' => null, 'banReason' => null, 'country' => 'AZ', 'city' => 'Bakı', 'handle' => 'a1b2c3d4e5f6'],
            'balances' => [['currency' => 'chalk', 'balance' => 900], ['currency' => 'gold', 'balance' => 35]],
            'items' => [
                ['item_id' => 'cue_oak', 'serial' => 0, 'source' => 'shop', 'acquired_at' => '2026-11-02T10:00:00Z'],
                ['item_id' => 'cue_dragon', 'serial' => 17, 'source' => 'admin', 'acquired_at' => '2026-11-03T10:00:00Z'],
            ],
            'equipped' => [['slot' => 'cue', 'item_id' => 'cue_oak']],
            'matches' => [['match_id' => 'm1', 'kind' => 'ranked', 'won' => true, 'shots' => 20, 'pot_shots' => 8, 'pots' => 9, 'decide_ms' => 50000, 'opponent_id' => 'p2', 'opponent_name' => 'Rauf', 'at' => '2026-11-27T10:00:00Z']],
            'purchases' => [],
            'flags' => [],
            'ledger' => [['currency' => 'gold', 'amount' => 100, 'reason' => 'purchase kiy.gold.small', 'created_at' => '2026-11-27T12:00:00Z']],
            'likes' => 3,
            'progress' => ['xp' => 12345, 'streak' => 2, 'bestStreak' => 7, 'matches' => 29, 'pots' => 210, 'bestRun' => 6, 'cleanWins' => 3, 'cupWins' => 1, 'maxRating' => 1502, 'loginStreak' => 4],
            'club' => ['id' => 1, 'name' => 'Kiy Ustaları', 'code' => 'PQXQUN', 'owner' => true],
            'pass' => ['season' => 3, 'xp' => 880, 'premium' => 1],
            'trophies' => [['kind' => 'daily_cup', 'place' => 1, 'label' => 'Günün kuboku', 'createdAt' => '2026-11-27T20:00:00Z']],
            'online' => true,
            'vip' => ['active' => true, 'store' => 'apple', 'originalId' => '2000001', 'product' => 'kiy.vip.monthly', 'expiresAt' => '2099-01-01T00:00:00Z', 'autoRenew' => false, 'state' => 'canceled', 'since' => '2026-11-01T10:00:00Z'],
        ];
    }

    protected function matchFixture(): array
    {
        return [
            'match' => ['id' => 'm1', 'kind' => 'ranked', 'at' => '2026-11-27T10:00:00Z', 'players' => [['id' => 'p1', 'name' => 'Aysel'], ['id' => 'p2', 'name' => 'Rauf']], 'winner' => 0, 'reason' => 'eight', 'shots' => 31],
            'stats' => [
                ['playerId' => 'p1', 'name' => 'Aysel', 'won' => true, 'shots' => 20, 'potShots' => 8, 'pots' => 9, 'decideMs' => 50000],
                ['playerId' => 'p2', 'name' => 'Rauf', 'won' => false, 'shots' => 11, 'potShots' => 2, 'pots' => 2, 'decideMs' => 33000],
            ],
            'replayText' => "kiy-replay 1\ns 0 4191791 966 0 0 fb015c9a3daeb82a\n",
        ];
    }

    protected function replayFixture(): array
    {
        $start = array_merge([[0, -460]], array_map(fn ($n) => [($n % 5) * 60 - 120, 460 + intdiv($n, 5) * 52], range(1, 15)));
        $after = $start;
        $after[0] = [10, 300];
        $after[3] = null;

        return [
            'id' => 'm1', 'fps' => 30, 'valid' => false, 'mismatchAt' => 1,
            'table' => ['halfWidth' => 460, 'halfLength' => 920, 'ballRadius' => 29,
                'pockets' => [['x' => -472, 'y' => -932, 'r' => 40]], 'cushions' => [['ax' => 0, 'ay' => -920, 'bx' => -386, 'by' => -920]]],
            'players' => [['id' => 'p1', 'name' => 'Aysel'], null],
            'start' => $start,
            'steps' => [
                ['i' => 0, 'by' => 0, 'kind' => 'shot', 'shot' => ['angle' => 1.5708, 'power' => 820, 'spinX' => 0, 'spinY' => -300], 'placeCue' => null,
                    'frames' => [$start, $after], 'events' => [['t' => 0.1, 'type' => 'ball', 'a' => 0, 'b' => 1]],
                    'potted' => [3], 'foul' => 'None', 'keptTurn' => true, 'turnAfter' => 0, 'groups' => ['None', 'None'], 'winner' => -1],
                ['i' => 1, 'by' => 0, 'kind' => 'timeout', 'shot' => null, 'placeCue' => null, 'frames' => [$after], 'events' => [],
                    'potted' => [], 'foul' => 'Timeout', 'keptTurn' => false, 'turnAfter' => 1, 'groups' => ['None', 'None'], 'winner' => -1],
            ],
        ];
    }

    protected function liveFixture(): array
    {
        return [
            'online' => 37, 'queue' => 3,
            'rooms' => [['id' => 'room-1', 'kind' => 'ranked', 'round' => null, 'startedAt' => '2026-11-28T10:00:00Z', 'turn' => 0, 'shots' => 14, 'spectators' => 2,
                'seats' => [
                    ['playerId' => 'p1', 'name' => 'Aysel', 'rating' => 1450, 'bot' => false, 'connected' => true],
                    ['playerId' => null, 'name' => 'Bot Nərgiz', 'rating' => 1300, 'bot' => true, 'connected' => true],
                ]]],
            'cups' => [['id' => 'cup-9', 'kind' => 'daily', 'size' => 8, 'round' => 2, 'rounds' => 3, 'started' => true, 'entries' => [
                ['playerId' => 'p1', 'name' => 'Aysel', 'bot' => false, 'out' => false, 'place' => null],
                ['playerId' => 'p2', 'name' => 'Rauf', 'bot' => false, 'out' => true, 'place' => 5],
            ]]],
        ];
    }

    protected function liveRoomFixture(): array
    {
        return [
            'id' => 'room-1', 'kind' => 'ranked', 'round' => null, 'startedAt' => '2026-11-28T10:00:00Z', 'turn' => 0, 'shots' => 14, 'spectators' => 2,
            'finished' => false, 'winner' => -1, 'seats' => $this->liveFixture()['rooms'][0]['seats'],
            'table' => $this->replayFixture()['table'], 'balls' => $this->replayFixture()['start'],
            'groups' => ['Solids', 'Stripes'], 'ballInHand' => false, 'breakShot' => false, 'secondsLeft' => 21,
        ];
    }

    protected function catalogFixture(): array
    {
        return [
            'items' => [
                ['id' => 'cue_oak', 'name' => 'Palıd', 'slot' => 'cue', 'type' => 'cue', 'rarity' => 'common', 'chalk' => 500, 'gold' => 0, 'limited' => 0, 'sold' => 0, 'owners' => 120, 'earnOnly' => false, 'free' => false, 'isDefault' => false],
                ['id' => 'cue_dragon', 'name' => 'Əjdaha', 'slot' => 'cue', 'type' => 'cue', 'rarity' => 'legendary', 'chalk' => 0, 'gold' => 900, 'limited' => 100, 'sold' => 100, 'owners' => 100, 'earnOnly' => false, 'free' => false, 'isDefault' => false],
                ['id' => 'table_blue', 'name' => 'Gecə mavisi', 'slot' => 'table', 'type' => 'cloth', 'rarity' => 'rare', 'chalk' => 0, 'gold' => 300, 'limited' => 0, 'sold' => 0, 'owners' => 7, 'earnOnly' => false, 'free' => false, 'isDefault' => false],
                ['id' => 'aim_klassik', 'name' => 'Klassik', 'slot' => 'aim', 'type' => 'aim_line_style', 'rarity' => 'common', 'chalk' => 0, 'gold' => 0, 'limited' => 0, 'sold' => 0, 'owners' => 0, 'earnOnly' => false, 'free' => true, 'isDefault' => true],
            ],
            'bundles' => [['id' => 'bundle_xezer', 'name' => 'Xəzər Gecəsi', 'items' => ['cue_dragon', 'table_blue'], 'priceGold' => 2990, 'listGold' => 4120, 'priceUsd' => 0, 'availability' => 'event', 'event' => 'novruz_week', 'product' => '']],
            'goldPacks' => [['product' => 'kiy.gold.80', 'gold' => 80, 'priceUsd' => 0.99]],
            'events' => ['novruz_week' => ['from' => '2027-03-17T00:00:00+00:00', 'to' => '2027-03-24T00:00:00+00:00']],
        ];
    }

    protected function catalogSchemaFixture(): array
    {
        return [
            'types' => [
                'cue' => ['slot' => 'cue', 'slots' => ['cue'], 'count' => 2, 'style' => ['desc' => 'text', 'specs' => 'list'], 'fields' => [
                    'forearm' => ['kind' => 'color', 'values' => ['#4A2B17']],
                    'shaft' => ['kind' => 'word', 'values' => ['carbon', 'maple']],
                ]],
                'ball_set' => ['slot' => 'balls', 'slots' => ['balls'], 'count' => 1, 'style' => [], 'fields' => [
                    'palette' => ['kind' => 'list', 'values' => ['#FFFFFF']],
                ]],
                'nameplate' => ['slot' => 'nameplate', 'slots' => ['nameplate'], 'count' => 1, 'fields' => [], 'style' => ['color' => 'text', 'italic' => 'bool']],
            ],
            'packs' => ['emote_pack_1'],
            'events' => ['novruz_week'],
        ];
    }

    protected function liveopsFixture(): array
    {
        return ['events' => ['novruz_week' => ['from' => '2027-03-17T00:00:00+00:00', 'to' => '2027-03-24T00:00:00+00:00']], 'now' => '2026-11-28T19:48:20Z'];
    }

    protected function configFileFixture(): array
    {
        return ['name' => 'economy', 'json' => "{\n  \"startChalk\": 400\n}\n", 'modifiedAt' => '2026-11-28T15:14:42Z',
            'history' => [['stamp' => '20261128T140000Z', 'size' => 6700]]];
    }

    /** A weekly-shot puzzle as the server's PuzzleInfo gives it (metres; $over replaces fields). */
    protected static function weeklyPuzzle(array $over = []): array
    {
        return $over + [
            'game' => '9ball', 'seed' => 120_334, 'kind' => 'combination', 'target' => 9, 'pocket' => 0, 'via' => 2,
            'difficulty' => 3, 'solutions' => 7, 'grid' => 39, 'halfWidth' => 0.635, 'halfLength' => 1.27, 'radius' => 0.028575,
            'balls' => [['i' => 0, 'x' => 0.1, 'y' => -0.5, 'on' => true], ['i' => 2, 'x' => 0.0, 'y' => 0.1, 'on' => true], ['i' => 9, 'x' => -0.5, 'y' => -1.1, 'on' => true]],
        ];
    }

    protected function grandPrixFixture(): array
    {
        $top = [['playerId' => 'p1', 'name' => 'Aysel', 'points' => 480, 'matches' => 10, 'place' => 1], ['playerId' => 'p2', 'name' => 'Rauf', 'points' => 60, 'matches' => 3, 'place' => 2]];

        return ['weekend' => '2026-11-27', 'current' => '2026-11-27', 'weekends' => ['2026-11-27', '2026-11-20'], 'top' => $top, 'paid' => false, 'finalSize' => 16, 'finalists' => $top, 'closesAt' => '2026-11-29T16:00:00Z'];
    }

    protected function clubFixture(): array
    {
        return [
            'club' => ['id' => 1, 'name' => 'Kiy Ustaları', 'code' => 'PQXQUN', 'owner' => ['id' => 'p1', 'name' => 'Aysel'], 'members' => 2, 'createdAt' => '2026-11-28T09:27:17Z'],
            'members' => [
                ['id' => 'p1', 'name' => 'Aysel', 'rating' => 1450, 'joinedAt' => '2026-11-28T09:27:17Z'],
                ['id' => 'p2', 'name' => 'Rauf', 'rating' => 1210, 'joinedAt' => '2026-11-28T10:00:00Z'],
            ],
        ];
    }
}
