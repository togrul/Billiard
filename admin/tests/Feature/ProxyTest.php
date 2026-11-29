<?php

namespace Tests\Feature;

use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Factory;
use Illuminate\Support\Facades\Http;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/** The JSON routes the browser-side table views read: authenticated, proxied with the token server-side, never leaking it. */
class ProxyTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    public function test_guests_cannot_read_the_proxy(): void
    {
        Http::fake();
        $this->get('/admin/kiy/matches/m1/replay')->assertRedirect('/admin/login');
        $this->get('/admin/kiy/live/room-1')->assertRedirect('/admin/login');
        $this->getJson('/admin/kiy/matches/m1/replay')->assertUnauthorized();
        $this->getJson('/admin/kiy/live/room-1')->assertUnauthorized();
        Http::assertNothingSent();
    }

    public function test_replay_proxy_passes_the_replay_through(): void
    {
        $this->signIn();
        $this->fakeKiy();

        $res = $this->getJson('/admin/kiy/matches/m1/replay')->assertOk()
            ->assertJsonPath('fps', 30)
            ->assertJsonPath('valid', false)
            ->assertJsonPath('mismatchAt', 1)
            ->assertJsonPath('steps.0.shot.power', 820)
            ->assertJsonCount(16, 'start')
            ->assertHeader('Cache-Control', 'no-store, private');
        $this->assertStringNotContainsString(self::TOKEN, $res->getContent());
        $this->assertSentToKiy('GET', '/admin/matches/m1/replay');
    }

    public function test_live_proxy_passes_the_room_through(): void
    {
        $this->signIn();
        $this->fakeKiy();

        $this->getJson('/admin/kiy/live/room-1')->assertOk()->assertJsonPath('turn', 0)->assertJsonPath('groups.0', 'Solids')->assertJsonCount(16, 'balls');
        $this->assertSentToKiy('GET', '/admin/live/room-1');
    }

    public function test_proxy_errors_are_json_with_a_message(): void
    {
        $this->signIn();
        $this->fakeKiy();
        $this->getJson('/admin/kiy/live/gone')->assertNotFound()->assertJsonPath('error', fn ($e) => str_contains($e, 'Tapılmadı'));
        $this->getJson('/admin/kiy/matches/nope/replay')->assertNotFound();

        Http::swap(new Factory);
        $this->fakeKiyDown();
        $this->getJson('/admin/kiy/matches/m1/replay')->assertStatus(502)->assertJsonPath('error', fn ($e) => str_contains($e, 'əlçatan deyil'));

        Http::swap(new Factory);
        Http::fake(['kiy.test/*' => Http::response('', 401)]);
        $this->getJson('/admin/kiy/live/room-1')->assertStatus(502)->assertJsonPath('error', fn ($e) => str_contains($e, 'tokeni'));
    }

    public function test_pages_with_table_views_do_not_contain_the_token(): void
    {
        $this->signIn();
        $this->fakeKiy();

        foreach (['/admin/matches/m1', '/admin/live/room-1'] as $url) {
            $html = $this->get($url)->assertOk()->getContent();
            $this->assertStringNotContainsString(self::TOKEN, $html, $url);
            $this->assertStringContainsString('js/kiy/table.js', $html);
        }
    }
}
