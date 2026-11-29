<?php

namespace Tests\Feature;

use App\Filament\Pages\Matches;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Factory;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class MatchesTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_match_list_renders_and_links_to_the_replay(): void
    {
        $this->fakeKiy();
        $this->get('/admin/matches')->assertOk()
            ->assertSee('Aysel')->assertSee('Rauf')->assertSee('Reytinqli')->assertSee('eight')
            ->assertSee('/admin/matches/m1');
        $this->assertSentToKiy('GET', '/admin/matches', fn ($r) => $this->query($r)['page'] === '0' && ! isset($this->query($r)['kind']));
    }

    public function test_search_kind_filter_and_pagination_map_to_the_query(): void
    {
        $this->fakeKiy();
        Livewire::test(Matches::class)->searchTable('Aysel');
        $this->assertSentToKiy('GET', '/admin/matches', fn ($r) => $this->query($r)['q'] === 'Aysel');

        Livewire::test(Matches::class)->filterTable('kind', 'cup');
        $this->assertSentToKiy('GET', '/admin/matches', fn ($r) => ($this->query($r)['kind'] ?? null) === 'cup');

        Livewire::test(Matches::class)->call('gotoPage', 3);
        $this->assertSentToKiy('GET', '/admin/matches', fn ($r) => $this->query($r)['page'] === '2');
    }

    public function test_match_view_shows_players_stats_and_the_replay_viewer(): void
    {
        $this->fakeKiy();
        $this->get('/admin/matches/m1')->assertOk()
            ->assertSee('Aysel — Rauf')
            ->assertSee('40%')               // 8 / 20
            ->assertSee('2.5')               // 50 000 ms / 20
            ->assertSee('18.2%')             // 2 / 11
            ->assertSee('kiy-replay 1')
            ->assertSeeHtml('kiyReplay')
            ->assertSeeHtml('\\/admin\\/kiy\\/matches\\/m1\\/replay');
        $this->assertSentToKiy('GET', '/admin/matches/m1');
        $this->assertNotSentToKiy('GET', '/admin/matches/m1/replay');   // the browser asks the proxy
    }

    public function test_unknown_match_and_server_down(): void
    {
        $this->fakeKiy();
        $this->get('/admin/matches/nope')->assertOk()->assertSee('Matç tapılmadı');

        Http::swap(new Factory);
        $this->fakeKiyDown();
        $this->get('/admin/matches')->assertOk()->assertSee('Matçlar yüklənmədi');
        $this->get('/admin/matches/m1')->assertOk()->assertSee('Matç yüklənmədi');
    }
}
