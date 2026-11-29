<?php

namespace Tests\Feature;

use App\Services\KiyApi;
use App\Services\KiyApiException;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Factory;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/** The typed client: every endpoint's method, path, query and body; the auth and audit headers; error phrasing. */
class KiyApiClientTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    public function test_every_method_hits_its_endpoint_with_token_and_admin_user(): void
    {
        $this->signIn();
        Http::preventStrayRequests();
        Http::fake(['kiy.test/*' => Http::response(['ok' => true])]);
        $api = app(KiyApi::class);

        $calls = [
            ['GET', '/admin/kpis', fn () => $api->kpis(7), ['days' => '7']],
            ['GET', '/admin/system', fn () => $api->system(), []],
            ['GET', '/admin/audit', fn () => $api->audit(2), ['page' => '2']],
            ['GET', '/admin/events', fn () => $api->events(3), ['days' => '3']],
            ['GET', '/admin/players', fn () => $api->players('ays', 1, 'rating', true), ['q' => 'ays', 'page' => '1', 'sort' => 'rating', 'banned' => '1']],
            ['GET', '/admin/players/p%201', fn () => $api->player('p 1'), []],
            ['POST', '/admin/players/p1/items', fn () => $api->giveItem('p1', 'cue_oak', 'hədiyyə'), null],
            ['DELETE', '/admin/players/p1/items/cue_oak', fn () => $api->removeItem('p1', 'cue_oak'), null],
            ['POST', '/admin/players/p1/rename', fn () => $api->rename('p1', 'Yeni'), null],
            ['POST', '/admin/players/p1/rating', fn () => $api->setRating('p1', 1500, 'düzəliş'), null],
            ['POST', '/admin/players/p1/kick', fn () => $api->kick('p1'), null],
            ['GET', '/admin/matches', fn () => $api->matches('Aysel', 'ranked', 3), ['q' => 'Aysel', 'kind' => 'ranked', 'page' => '3']],
            ['GET', '/admin/matches/m1', fn () => $api->match('m1'), []],
            ['GET', '/admin/matches/m1/replay', fn () => $api->replay('m1'), []],
            ['GET', '/admin/live', fn () => $api->live(), []],
            ['GET', '/admin/live/room-1', fn () => $api->liveRoom('room-1'), []],
            ['GET', '/admin/catalog', fn () => $api->catalog(), []],
            ['POST', '/admin/catalog/cue_oak/price', fn () => $api->setPrice('cue_oak', 0, 250), null],
            ['GET', '/admin/ledger', fn () => $api->ledger('p1', 'gold', 4), ['playerId' => 'p1', 'currency' => 'gold', 'page' => '4']],
            ['GET', '/admin/liveops/events', fn () => $api->liveopsEvents(), []],
            ['PUT', '/admin/liveops/events', fn () => $api->saveLiveopsEvents(['a' => ['from' => 'x', 'to' => 'y']]), null],
            ['GET', '/admin/config', fn () => $api->configFiles(), []],
            ['GET', '/admin/config/economy', fn () => $api->configFile('economy'), []],
            ['PUT', '/admin/config/economy', fn () => $api->saveConfigFile('economy', '{}'), null],
            ['POST', '/admin/config/economy/restore', fn () => $api->restoreConfigFile('economy', 'S1'), null],
            ['GET', '/admin/leaderboard', fn () => $api->leaderboard('AZ', 1), ['country' => 'AZ', 'page' => '1']],
            ['GET', '/admin/grandprix', fn () => $api->grandPrix('2026-11-20'), ['weekend' => '2026-11-20']],
            ['GET', '/admin/trophies', fn () => $api->trophies(1), ['page' => '1']],
            ['GET', '/admin/season', fn () => $api->season(), []],
            ['GET', '/admin/dailyshot', fn () => $api->dailyShot(30), ['days' => '30']],
            ['GET', '/admin/clubs', fn () => $api->clubs('kiy', 2), ['q' => 'kiy', 'page' => '2']],
            ['GET', '/admin/clubs/1', fn () => $api->club('1'), []],
            ['DELETE', '/admin/clubs/1/members/p2', fn () => $api->removeClubMember('1', 'p2'), null],
            ['DELETE', '/admin/clubs/1', fn () => $api->closeClub('1'), null],
            ['POST', '/admin/push/preview', fn () => $api->pushPreview(null, ['country' => 'AZ']), null],
            ['POST', '/admin/push', fn () => $api->push('t', 'b', null, ['minRating' => 1000]), null],
        ];

        foreach ($calls as [$method, $path, $call, $query]) {
            $call();
            Http::assertSent(function (Request $r) use ($method, $path, $query) {
                if ($r->method() !== $method || parse_url($r->url(), PHP_URL_PATH) !== $path) {
                    return false;
                }
                $this->assertTrue($r->hasHeader('Authorization', 'Bearer '.self::TOKEN), "$method $path: token");
                $this->assertTrue($r->hasHeader('X-Admin-User', self::ADMIN_EMAIL), "$method $path: X-Admin-User");
                if ($query !== null) {
                    $q = $this->query($r);
                    ksort($q);
                    ksort($query);
                    $this->assertSame($query, $q, "$method $path: query");
                }

                return true;
            });
        }
        $this->assertCount(count($calls), Http::recorded());
    }

    public function test_write_bodies_match_the_contract(): void
    {
        $this->signIn();
        Http::fake(['kiy.test/*' => Http::response(['ok' => true])]);
        $api = app(KiyApi::class);

        $api->giveItem('p1', 'cue_oak', 'hədiyyə');
        $api->setRating('p1', 1500, 'düzəliş');
        $api->setPrice('cue_oak', 0, 250);
        $api->saveLiveopsEvents(['novruz' => ['from' => '2027-03-17T00:00:00Z', 'to' => '2027-03-24T00:00:00Z']]);
        $api->saveConfigFile('economy', "{\n}");
        $api->restoreConfigFile('economy', 'S1');
        $api->pushPreview(null, ['country' => 'AZ', 'minRating' => null, 'maxRating' => '', 'inactiveDays' => 7]);
        $api->push('Başlıq', 'Mətn', 'p9', null);

        $body = fn (string $method, string $path) => collect(Http::recorded())
            ->first(fn ($pair) => $pair[0]->method() === $method && parse_url($pair[0]->url(), PHP_URL_PATH) === $path)[0]->data();

        $this->assertSame(['itemId' => 'cue_oak', 'reason' => 'hədiyyə'], $body('POST', '/admin/players/p1/items'));
        $this->assertSame(['rating' => 1500, 'reason' => 'düzəliş'], $body('POST', '/admin/players/p1/rating'));
        $this->assertSame(['chalk' => 0, 'gold' => 250], $body('POST', '/admin/catalog/cue_oak/price'));
        $this->assertSame(['events' => ['novruz' => ['from' => '2027-03-17T00:00:00Z', 'to' => '2027-03-24T00:00:00Z']]], $body('PUT', '/admin/liveops/events'));
        $this->assertSame(['json' => "{\n}"], $body('PUT', '/admin/config/economy'));
        $this->assertSame(['stamp' => 'S1'], $body('POST', '/admin/config/economy/restore'));
        $this->assertSame(['segment' => ['country' => 'AZ', 'inactiveDays' => 7]], $body('POST', '/admin/push/preview'));
        $this->assertSame(['title' => 'Başlıq', 'body' => 'Mətn', 'playerId' => 'p9'], $body('POST', '/admin/push'));
    }

    public function test_empty_event_list_is_sent_as_an_object(): void
    {
        $this->signIn();
        Http::fake(['kiy.test/*' => Http::response(['ok' => true])]);
        app(KiyApi::class)->saveLiveopsEvents([]);

        Http::assertSent(fn (Request $r) => $r->body() === '{"events":{}}');
    }

    public function test_no_admin_user_header_without_a_signed_in_user(): void
    {
        Http::fake(['kiy.test/*' => Http::response([])]);
        app(KiyApi::class)->system();

        Http::assertSent(fn (Request $r) => $r->hasHeader('Authorization', 'Bearer '.self::TOKEN) && ! $r->hasHeader('X-Admin-User'));
    }

    public function test_errors_are_phrased_in_azerbaijani(): void
    {
        $cases = [
            [Http::response('', 401), 'tokeni qəbul edilmədi', 401],
            [Http::response('', 404), 'Tapılmadı', 404],
            [Http::response(['error' => 'already_owned'], 400), 'artıq var', 400],
            [Http::response(['error' => 'unknown_item'], 400), 'kataloqda yoxdur', 400],
            [Http::response(['error' => 'limited_sold_out'], 400), 'satılıb', 400],
            [Http::response(['error' => 'default_item'], 400), 'Standart əşyanı', 400],
            [Http::response(['error' => 'events.novruz: bundle_x needs a window'], 400), 'Yanlış sorğu: events.novruz', 400],
            [Http::response('boom', 500), 'HTTP 500', 500],
        ];
        foreach ($cases as [$response, $text, $status]) {
            Http::swap(new Factory);
            Http::fake(['kiy.test/*' => $response]);
            try {
                (new KiyApi('http://kiy.test', self::TOKEN))->system();
                $this->fail('expected an exception');
            } catch (KiyApiException $e) {
                $this->assertStringContainsString($text, $e->getMessage());
                $this->assertSame($status, $e->status);
            }
        }

        Http::swap(new Factory);
        Http::fake(['kiy.test/*' => Http::response(['error' => 'bad json at line 3'], 400)]);
        try {
            (new KiyApi('http://kiy.test', self::TOKEN))->saveConfigFile('economy', '{}');
        } catch (KiyApiException $e) {
            $this->assertSame('bad json at line 3', $e->serverError);
        }
    }

    public function test_missing_token_never_calls_the_server(): void
    {
        Http::fake();
        $this->expectException(KiyApiException::class);
        $this->expectExceptionMessage('KIY_API_TOKEN təyin edilməyib');
        try {
            (new KiyApi('http://kiy.test', 'short'))->system();
        } finally {
            Http::assertNothingSent();
        }
    }
}
