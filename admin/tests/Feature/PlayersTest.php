<?php

namespace Tests\Feature;

use App\Filament\Pages\Flags;
use App\Filament\Pages\Players;
use App\Filament\Pages\PlayerView;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Factory;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class PlayersTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_list_shows_online_badge_and_maps_sort_and_banned_filters(): void
    {
        $this->fakeKiy();
        $this->get('/admin/players')->assertOk()->assertSee('Onlayn')->assertSee('Oflayn')->assertSee('VIP');
        $this->assertSentToKiy('GET', '/admin/players', fn (Request $r) => ! isset($this->query($r)['sort']) && ! isset($this->query($r)['banned']));

        Livewire::test(Players::class)->filterTable('sort', 'rating');
        $this->assertSentToKiy('GET', '/admin/players', fn (Request $r) => ($this->query($r)['sort'] ?? null) === 'rating');

        Livewire::test(Players::class)->filterTable('banned', '1');
        $this->assertSentToKiy('GET', '/admin/players', fn (Request $r) => ($this->query($r)['banned'] ?? null) === '1');

        Livewire::test(Players::class)->filterTable('banned', '0');
        $this->assertSentToKiy('GET', '/admin/players', fn (Request $r) => ($this->query($r)['banned'] ?? null) === '0');
    }

    public function test_profile_shows_every_section(): void
    {
        $this->fakeKiy();
        $this->get('/admin/players/p1')->assertOk()
            ->assertSee('Profil')->assertSee('İnventar (2)')->assertSee('Matçlar (1)')
            ->assertSee('Onlayn')
            ->assertSee('12,345')                // progress xp
            ->assertSee('1,502')                 // max rating
            ->assertSee('Kiy Ustaları')->assertSee('/admin/clubs/1')->assertSee('sahib')
            ->assertSee('Premium')
            ->assertSee('Günün kuboku')
            ->assertSee('#17')                   // limited serial
            ->assertSee('taxılıb')
            ->assertSee('Rauf')                  // opponent name
            ->assertSee('/admin/matches/m1')     // replay link
            ->assertSee('/admin/ledger?player=p1')
            ->assertSee('VIP · ')->assertSee('App Store')->assertSee('ləğv edilib, müddət sonunadək');
    }

    public function test_give_item_offers_unowned_catalog_items_and_posts(): void
    {
        $this->fakeKiy();
        $page = Livewire::test(PlayerView::class, ['id' => 'p1']);
        $options = $page->instance()->catalogOptions();
        $this->assertArrayHasKey('table_blue', $options);
        $this->assertArrayNotHasKey('cue_oak', $options);      // already owned
        $this->assertStringContainsString('100/100', $options['cue_dragon'] ?? '100/100');

        $page->callAction('giveItem', data: ['itemId' => 'table_blue', 'reason' => 'turnir mükafatı'])
            ->assertHasNoActionErrors()
            ->assertNotified('Əşya verildi: table_blue');
        $this->assertSentToKiy('POST', '/admin/players/p1/items', fn (Request $r) => $r['itemId'] === 'table_blue' && $r['reason'] === 'turnir mükafatı');
    }

    public function test_give_item_requires_item_and_reason(): void
    {
        $this->fakeKiy();
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('giveItem', data: ['itemId' => null, 'reason' => ''])
            ->assertHasActionErrors(['itemId' => 'required', 'reason' => 'required']);
        $this->assertNotSentToKiy('POST', '/admin/players/p1/items');
    }

    public function test_give_item_server_refusal_is_explained(): void
    {
        $this->fakeKiy(['kiy.test/admin/players/p1/items' => Http::response(['error' => 'limited_sold_out'], 400)]);
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('giveItem', data: ['itemId' => 'table_blue', 'reason' => 'x'])
            ->assertNotified('Admin API xətası');
    }

    public function test_remove_item(): void
    {
        $this->fakeKiy();
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction(TestAction::make('removeItem')->arguments(['item' => 'cue_dragon']))
            ->assertNotified('Əşya silindi: cue_dragon');
        $this->assertSentToKiy('DELETE', '/admin/players/p1/items/cue_dragon');
    }

    public function test_remove_default_item_is_refused_with_a_message(): void
    {
        $this->fakeKiy(['kiy.test/admin/players/p1/items/*' => Http::response(['error' => 'default_item'], 400)]);
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction(TestAction::make('removeItem')->arguments(['item' => 'cue_oak']))
            ->assertNotified('Admin API xətası');
    }

    public function test_rename_validates_and_posts(): void
    {
        $this->fakeKiy();
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('rename', data: ['name' => 'A'])
            ->assertHasActionErrors(['name' => 'min']);
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->mountAction('rename')
            ->assertActionDataSet(['name' => 'Aysel']);    // pre-filled with the current name
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('rename', data: ['name' => 'Aysel B'])
            ->assertHasNoActionErrors()
            ->assertNotified('Ad dəyişdirildi: Aysel B');
        $this->assertSentToKiy('POST', '/admin/players/p1/rename', fn (Request $r) => $r['name'] === 'Aysel B');
    }

    public function test_set_rating_validates_range_and_posts(): void
    {
        $this->fakeKiy();
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('setRating', data: ['rating' => 5000, 'reason' => 'x'])
            ->assertHasActionErrors(['rating' => 'max']);
        Livewire::test(PlayerView::class, ['id' => 'p1'])
            ->callAction('setRating', data: ['rating' => 1600, 'reason' => 'kompensasiya'])
            ->assertHasNoActionErrors()
            ->assertNotified('Yeni reytinq: 1600');
        $this->assertSentToKiy('POST', '/admin/players/p1/rating', fn (Request $r) => $r['rating'] === 1600 && $r['reason'] === 'kompensasiya');
    }

    public function test_kick_reports_whether_the_player_was_online(): void
    {
        $this->fakeKiy();
        Livewire::test(PlayerView::class, ['id' => 'p1'])->callAction('kick')->assertNotified('Oyunçu oyundan çıxarıldı.');
        $this->assertSentToKiy('POST', '/admin/players/p1/kick');

        Http::swap(new Factory);
        $this->fakeKiy(['kiy.test/admin/players/p1/kick' => Http::response(['ok' => true, 'wasOnline' => false])]);
        Livewire::test(PlayerView::class, ['id' => 'p1'])->callAction('kick')->assertNotified('Oyunçu onlayn deyildi.');
    }

    public function test_actions_require_confirmation(): void
    {
        $this->fakeKiy();
        $page = Livewire::test(PlayerView::class, ['id' => 'p1']);
        foreach (['grant', 'giveItem', 'rename', 'setRating', 'kick', 'ban'] as $name) {
            $this->assertTrue($page->instance()->getAction($name)->isConfirmationRequired(), $name);
        }
        $this->assertTrue($page->instance()->getAction('removeItem')->isConfirmationRequired());
    }

    public function test_unknown_player_shows_not_found(): void
    {
        $this->fakeKiy(['kiy.test/admin/players/zzz' => Http::response('', 404)]);
        $this->get('/admin/players/zzz')->assertOk()->assertSee('Oyunçu tapılmadı');
    }

    public function test_flag_rows_link_their_matches_to_replays(): void
    {
        $this->fakeKiy();
        $this->get('/admin/flags')->assertOk()
            ->assertSee('Son matçlar (replay)')
            ->assertSee('/admin/matches/m1')
            ->assertSee('/admin/matches/MATCH000002');
        Livewire::test(Flags::class)->assertOk();
    }
}
