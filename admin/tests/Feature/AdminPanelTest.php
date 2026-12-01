<?php

namespace Tests\Feature;

use App\Filament\Pages\Content;
use App\Filament\Pages\Flags;
use App\Filament\Pages\Players;
use App\Filament\Pages\PlayerView;
use App\Filament\Pages\Push;
use App\Models\User;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\ConnectionException;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\TestCase;

class AdminPanelTest extends TestCase
{
    use RefreshDatabase;

    private const TOKEN = 'test-token-1234567890';

    protected function setUp(): void
    {
        parent::setUp();
        $this->actingAs(User::factory()->create());
    }

    private function fakeApi(array $overrides = []): void
    {
        Http::preventStrayRequests();
        Http::fake($overrides + [
            'kiy.test/admin/kpis*' => Http::response([
                'days' => [
                    ['day' => '2026-11-27', 'dau' => 120, 'newPlayers' => 14, 'sessions' => 300, 'matches' => 210, 'purchases' => 3, 'revenueUsd' => 5.97, 'arpdau' => 0.0498],
                    ['day' => '2026-11-28', 'dau' => 4321, 'newPlayers' => 77, 'sessions' => 9000, 'matches' => 812, 'purchases' => 9, 'revenueUsd' => 123.45, 'arpdau' => 0.0286],
                ],
                'retention' => ['d1' => 0.412, 'd7' => 0.15],
                'online' => 37, 'rooms' => 12, 'players' => 98765, 'openFlags' => 4,
            ]),
            'kiy.test/admin/players/p1' => Http::response($this->profile()),
            'kiy.test/admin/players/p1/*' => Http::response(['balance' => 1500]),
            'kiy.test/admin/players*' => Http::response(['page' => 0, 'players' => [
                ['id' => 'p1', 'handle' => 'a1b2c3d4e5f6', 'name' => 'Aysel', 'rating' => 1450, 'wins' => 20, 'losses' => 9, 'createdAt' => '2026-11-01T10:00:00Z', 'bannedAt' => null, 'chalk' => 900, 'gold' => 35],
                ['id' => 'p2', 'handle' => 'ffeeddccbbaa', 'name' => 'Rauf', 'rating' => 1210, 'wins' => 3, 'losses' => 8, 'createdAt' => '2026-11-02T10:00:00Z', 'bannedAt' => '2026-11-20T10:00:00Z', 'chalk' => 0, 'gold' => 0],
            ]]),
            'kiy.test/admin/flags/*' => Http::response([]),
            'kiy.test/admin/flags*' => Http::response(['flags' => [
                ['id' => 7, 'playerId' => 'p2', 'name' => 'Rauf', 'kind' => 'aim', 'detail' => 'pot rate 0.93, 1.1 s', 'status' => 'open', 'at' => '2026-11-27T09:00:00Z', 'closedAt' => null, 'note' => null],
            ]]),
            'kiy.test/admin/purchases*' => Http::response(['page' => 0, 'purchases' => [
                ['store' => 'apple', 'transactionId' => 'tx-1', 'playerId' => 'p1', 'name' => 'Aysel', 'product' => 'kiy.gold.small', 'gold' => 100, 'status' => 'granted', 'at' => '2026-11-27T12:00:00Z'],
            ]]),
            'kiy.test/admin/events*' => Http::response(['events' => [
                ['day' => '2026-11-27', 'name' => 'session_start', 'count' => 300],
                ['day' => '2026-11-28', 'name' => 'session_start', 'count' => 410],
                ['day' => '2026-11-28', 'name' => 'match_end', 'count' => 55],
            ]]),
            'kiy.test/admin/push' => Http::response(['sent' => 42, 'apple' => true, 'google' => false]),
        ]);
    }

    private function profile(): array
    {
        return [
            'player' => ['id' => 'p1', 'name' => 'Aysel', 'rating' => 1450, 'wins' => 20, 'losses' => 9, 'createdAt' => '2026-11-01T10:00:00Z', 'bannedAt' => null, 'banReason' => null, 'country' => 'AZ', 'city' => 'Bakı', 'handle' => 'a1b2c3d4e5f6'],
            'balances' => [['currency' => 'chalk', 'balance' => 900], ['currency' => 'gold', 'balance' => 35]],
            'items' => [['item_id' => 'cue.oak', 'serial' => 1, 'source' => 'shop', 'acquired_at' => '2026-11-02T10:00:00Z']],
            'equipped' => [['slot' => 'cue', 'item_id' => 'cue.oak']],
            'matches' => [['match_id' => 'm1', 'kind' => 'ranked', 'won' => true, 'shots' => 20, 'pot_shots' => 8, 'pots' => 9, 'decide_ms' => 50000, 'opponent_id' => 'p2', 'at' => '2026-11-27T10:00:00Z']],
            'purchases' => [['store' => 'apple', 'transaction_id' => 'tx-1', 'product_id' => 'kiy.gold.small', 'gold' => 100, 'status' => 'granted', 'created_at' => '2026-11-27T12:00:00Z']],
            'flags' => [],
            'ledger' => [['currency' => 'gold', 'amount' => 100, 'reason' => 'purchase kiy.gold.small', 'created_at' => '2026-11-27T12:00:00Z']],
            'likes' => 3,
        ];
    }

    private function assertSentWithToken(string $method, string $path, ?callable $check = null): void
    {
        Http::assertSent(fn (Request $r) => $r->method() === $method
            && parse_url($r->url(), PHP_URL_PATH) === $path
            && $r->hasHeader('Authorization', 'Bearer '.self::TOKEN)
            && ($check === null || $check($r)));
    }

    public function test_dashboard_renders_kpis(): void
    {
        $this->fakeApi();

        $this->get('/admin')->assertOk()
            ->assertSee('Onlayn')->assertSee('37')
            ->assertSee('98,765')
            ->assertSee('4,321')
            ->assertSee('$123.45')
            ->assertSee('41.2% / 15.0%')
            ->assertSee('Müşahidələr')        // insight cards: DAU vs new players, revenue, matches, game mix
            ->assertSee('Yeni oyunçular')
            ->assertSee('Oyun növləri');

        $this->assertSentWithToken('GET', '/admin/kpis', fn (Request $r) => $r['days'] == 14);
    }

    public function test_players_list_renders_and_search_maps_to_q(): void
    {
        $this->fakeApi();

        $this->get('/admin/players')->assertOk()->assertSee('Aysel')->assertSee('Rauf')->assertSee('Bloklanıb');

        Livewire::test(Players::class)->searchTable('ays')->assertSee('Aysel');
        $this->assertSentWithToken('GET', '/admin/players', fn (Request $r) => $r['q'] === 'ays' && $r['page'] == 0);
    }

    public function test_player_view_renders_profile_and_match_stats(): void
    {
        $this->fakeApi();

        $this->get('/admin/players/p1')->assertOk()
            ->assertSee('Aysel')->assertSee('@a1b2c3d4e5f6')
            ->assertSee('cue.oak')
            ->assertSee('40%')      // 8 potting strokes / 20 strokes
            ->assertSee('2.5')      // 50 000 ms / 20 strokes = 2.5 s
            ->assertSee('kiy.gold.small')
            ->assertSee('purchase kiy.gold.small');
    }

    public function test_grant_posts_to_grant_endpoint_with_bearer_token(): void
    {
        $this->fakeApi();

        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('grant', data: ['currency' => 'gold', 'amount' => 250, 'reason' => 'kompensasiya'])
            ->assertHasNoActionErrors()
            ->assertNotified('Yeni balans: 1,500 qızıl');

        $this->assertSentWithToken('POST', '/admin/players/p1/grant',
            fn (Request $r) => $r['currency'] === 'gold' && $r['amount'] === 250 && $r['reason'] === 'kompensasiya');
    }

    public function test_grant_error_from_server_is_shown_not_thrown(): void
    {
        $this->fakeApi(['kiy.test/admin/players/p1/grant' => Http::response(['error' => 'not_enough'], 400)]);

        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('grant', data: ['currency' => 'chalk', 'amount' => -5000, 'reason' => 'düzəliş'])
            ->assertNotified('Admin API xətası');
    }

    public function test_ban_calls_its_endpoint(): void
    {
        $this->fakeApi();

        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->assertActionHidden('unban')
            ->callAction('ban', data: ['reason' => 'aim bot'])
            ->assertHasNoActionErrors()
            ->assertNotified('Oyunçu bloklandı.');
        $this->assertSentWithToken('POST', '/admin/players/p1/ban', fn (Request $r) => $r['reason'] === 'aim bot');
    }

    public function test_unban_calls_its_endpoint(): void
    {
        $banned = $this->profile();
        $banned['player']['bannedAt'] = '2026-11-28T10:00:00Z';
        $this->fakeApi(['kiy.test/admin/players/p1' => Http::response($banned)]);

        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->assertActionHidden('ban')
            ->callAction('unban')
            ->assertNotified('Blok açıldı.');
        $this->assertSentWithToken('POST', '/admin/players/p1/unban');
    }

    public function test_flags_queue_lists_and_updates_flags(): void
    {
        $this->fakeApi();

        $this->get('/admin/flags')->assertOk()->assertSee('Rauf')->assertSee('pot rate 0.93');
        $this->assertSentWithToken('GET', '/admin/flags', fn (Request $r) => $r['status'] === 'open');

        Livewire::test(Flags::class)
            ->callAction(TestAction::make('confirm')->table('7'), data: ['note' => 'video ilə yoxlandı'])
            ->assertHasNoActionErrors();
        $this->assertSentWithToken('POST', '/admin/flags/7', fn (Request $r) => $r['status'] === 'confirmed' && $r['note'] === 'video ilə yoxlandı');

        Livewire::test(Flags::class)
            ->callAction(TestAction::make('clear')->table('7'), data: ['note' => ''])
            ->assertHasNoActionErrors();
        $this->assertSentWithToken('POST', '/admin/flags/7', fn (Request $r) => $r['status'] === 'cleared');

        Livewire::test(Flags::class)
            ->callAction(TestAction::make('ban')->table('7'), data: ['reason' => 'anti-cheat: aim'])
            ->assertHasNoActionErrors();
        $this->assertSentWithToken('POST', '/admin/players/p2/ban', fn (Request $r) => $r['reason'] === 'anti-cheat: aim');

        Livewire::test(Flags::class)->filterTable('status', 'confirmed');
        $this->assertSentWithToken('GET', '/admin/flags', fn (Request $r) => $r['status'] === 'confirmed');
    }

    public function test_list_pages_of_in_memory_rows_are_paged(): void
    {
        $files = [];
        for ($i = 1; $i <= 30; $i++) {
            $files[] = ['path' => sprintf('DesignArt/card-x%02d.png', $i), 'size' => 1000, 'modified' => '2026-12-01T00:00:00Z'];
        }
        Http::fake(['kiy.test/admin/content' => Http::response(['files' => $files])]);
        $this->fakeApi();

        Livewire::test(Content::class)
            ->assertCountTableRecords(30)
            ->assertSee('card-x01.png')
            ->assertSee('card-x25.png')
            ->assertDontSee('card-x26.png');
    }

    public function test_purchases_and_events_render(): void
    {
        $this->fakeApi();

        $this->get('/admin/purchases')->assertOk()->assertSee('kiy.gold.small')->assertSee('Aysel');
        $this->get('/admin/events')->assertOk()->assertSee('session_start')->assertSee('710')->assertSee('match_end');
        $this->assertSentWithToken('GET', '/admin/events', fn (Request $r) => $r['days'] == 7);
    }

    public function test_push_form_posts_and_shows_result(): void
    {
        $this->fakeApi();

        Livewire::test(Push::class)
            ->fillForm(['title' => 'Novruz həftəsi', 'body' => 'Bayram kiyləri mağazada!', 'playerId' => ''], 'pushForm')
            ->call('send')
            ->assertHasNoFormErrors([], 'pushForm')
            ->assertSee('42 cihaz')
            ->assertSee('Açar yoxdur');

        $this->assertSentWithToken('POST', '/admin/push',
            fn (Request $r) => $r['title'] === 'Novruz həftəsi' && $r['body'] === 'Bayram kiyləri mağazada!' && ! isset($r['playerId']));

        Livewire::test(Push::class)
            ->fillForm(['title' => 'Salam', 'body' => 'Sənə hədiyyə', 'playerId' => 'p1'], 'pushForm')
            ->call('send');
        $this->assertSentWithToken('POST', '/admin/push', fn (Request $r) => ($r['playerId'] ?? null) === 'p1');
    }

    public function test_push_requires_title_and_body(): void
    {
        $this->fakeApi();

        Livewire::test(Push::class)
            ->fillForm(['title' => '', 'body' => ''], 'pushForm')
            ->call('send')
            ->assertHasFormErrors(['title' => 'required', 'body' => 'required'], 'pushForm');
        Http::assertNothingSent();
    }

    public function test_friendly_message_when_api_is_unreachable(): void
    {
        Http::fake(fn () => throw new ConnectionException('Connection refused'));

        $this->get('/admin')->assertOk()->assertSee('Əlçatan deyil')->assertSee('Oyun serveri əlçatan deyil');
        $this->get('/admin/players')->assertOk()->assertSee('Oyun serveri əlçatan deyil');
        $this->get('/admin/players/p1')->assertOk()->assertSee('Profil yüklənmədi');
        $this->get('/admin/flags')->assertOk()->assertSee('Oyun serveri əlçatan deyil');
        $this->get('/admin/purchases')->assertOk()->assertSee('Oyun serveri əlçatan deyil');
        $this->get('/admin/events')->assertOk()->assertSee('Oyun serveri əlçatan deyil');

        Livewire::test(Push::class)
            ->fillForm(['title' => 'a', 'body' => 'b'], 'pushForm')
            ->call('send')
            ->assertNotified('Oyun serveri əlçatan deyil')
            ->assertSee('Göndərilmədi');
    }

    public function test_wrong_token_is_explained(): void
    {
        Http::fake(['kiy.test/*' => Http::response('', 401)]);

        $this->get('/admin')->assertOk()->assertSee('tokeni qəbul edilmədi');
    }

    public function test_guests_are_sent_to_login(): void
    {
        auth()->logout();
        $this->get('/admin/players')->assertRedirect('/admin/login');
    }
}
