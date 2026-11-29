<?php

namespace Tests\Feature;

use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Facades\Http;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/** Every page renders (200, an Azerbaijani explanation) when the API is down, rejects the token, or does not know the endpoint. */
class ErrorStatesTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    private const PAGES = [
        '/admin', '/admin/matches', '/admin/matches/m1', '/admin/live', '/admin/live/room-1',
        '/admin/players', '/admin/players/p1', '/admin/flags', '/admin/clubs', '/admin/clubs/1',
        '/admin/catalog', '/admin/ledger', '/admin/purchases',
        '/admin/liveops/events', '/admin/liveops/config', '/admin/push',
        '/admin/economy/settings', '/admin/liveops/progression', '/admin/liveops/tournaments',
        '/admin/leaderboard', '/admin/grandprix', '/admin/season', '/admin/dailyshot', '/admin/weeklyshot',
        '/admin/audit', '/admin/events',
    ];

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_every_page_survives_the_server_being_down(): void
    {
        $this->fakeKiyDown();
        foreach (self::PAGES as $url) {
            $res = $this->get($url);
            $res->assertOk();
            if (! in_array($url, ['/admin/push', '/admin/live/room-1'], true)) {
                $this->assertStringContainsString('əlçatan deyil', $res->getContent(), $url);
            }
        }
    }

    public function test_every_page_explains_a_wrong_token(): void
    {
        Http::fake(['kiy.test/*' => Http::response('', 401)]);
        foreach (self::PAGES as $url) {
            $res = $this->get($url);
            $res->assertOk();
            if (! in_array($url, ['/admin/push', '/admin/live/room-1'], true)) {
                $this->assertStringContainsString('tokeni qəbul edilmədi', $res->getContent(), $url);
            }
        }
    }

    public function test_every_page_survives_endpoints_that_do_not_exist_yet(): void
    {
        Http::fake(['kiy.test/*' => Http::response('', 404)]);
        foreach (self::PAGES as $url) {
            $res = $this->get($url);
            $res->assertOk();
            if (! in_array($url, ['/admin/push', '/admin/live/room-1'], true)) {
                $this->assertStringContainsString('Tapılmadı', $res->getContent(), $url);
            }
        }
    }

    public function test_every_page_survives_a_server_error(): void
    {
        Http::fake(['kiy.test/*' => Http::response('oops', 500)]);
        foreach (self::PAGES as $url) {
            $this->get($url)->assertOk();
        }
    }

    public function test_guests_are_sent_to_login_from_every_page(): void
    {
        auth()->logout();
        Http::fake();
        foreach (self::PAGES as $url) {
            $this->get($url)->assertRedirect('/admin/login');
        }
        Http::assertNothingSent();
    }
}
