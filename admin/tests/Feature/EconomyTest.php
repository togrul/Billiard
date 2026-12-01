<?php

namespace Tests\Feature;

use App\Filament\Pages\Catalog;
use App\Filament\Pages\Ledger;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class EconomyTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_catalog_lists_items_bundles_gold_packs_and_events(): void
    {
        $this->fakeKiy();
        $this->get('/admin/catalog')->assertOk()
            ->assertSee('Palıd')->assertSee('500 təbaşir')
            ->assertSee('Əjdaha')->assertSee('900 qızıl')->assertSee('100 / 100')
            ->assertSee('standart')->assertSee('pulsuz')
            ->assertSee('Xəzər Gecəsi')->assertSee('2,990 qızıl')
            ->assertSee('kiy.gold.80')->assertSee('$0.99')
            ->assertSee('novruz_week');
        $this->assertSentToKiy('GET', '/admin/catalog');
        $this->assertCount(1, Http::recorded());   // one catalog call per render, shared by the table and the side tables
    }

    public function test_catalog_filters_and_search_happen_in_the_panel(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)->filterTable('slot', 'table')
            ->assertCanSeeTableRecords(['table_blue'])->assertCanNotSeeTableRecords(['cue_oak', 'cue_dragon']);
        Livewire::test(Catalog::class)->filterTable('rarity', 'legendary')
            ->assertCanSeeTableRecords(['cue_dragon'])->assertCanNotSeeTableRecords(['cue_oak']);
        Livewire::test(Catalog::class)->searchTable('palıd')
            ->assertCanSeeTableRecords(['cue_oak'])->assertCanNotSeeTableRecords(['table_blue']);
        Livewire::test(Catalog::class)->sortTable('owners', 'desc')
            ->assertCanSeeTableRecords(['cue_oak', 'cue_dragon', 'table_blue', 'aim_klassik'], inOrder: true);
    }

    public function test_catalog_is_paged_25_items_at_a_time(): void
    {
        $items = [];
        for ($i = 1; $i <= 30; $i++) {
            $items[] = ['id' => sprintf('cue_n%02d', $i), 'name' => sprintf('Kiy %02d', $i), 'slot' => 'cue', 'type' => 'cue', 'rarity' => 'common',
                'chalk' => 100, 'gold' => 0, 'limited' => 0, 'sold' => 0, 'owners' => 0, 'free' => false, 'isDefault' => false];
        }
        $this->fakeKiy(['kiy.test/admin/catalog' => Http::response(['items' => $items] + $this->catalogFixture())]);

        $first = array_map(fn ($n) => sprintf('cue_n%02d', $n), range(1, 25));
        $rest = ['cue_n26', 'cue_n30'];
        Livewire::test(Catalog::class)
            ->assertCanSeeTableRecords($first)->assertCanNotSeeTableRecords($rest)
            ->call('gotoPage', 2)
            ->assertCanSeeTableRecords($rest)->assertCanNotSeeTableRecords(['cue_n01'])
            ->set('tableRecordsPerPage', 'all')
            ->assertCanSeeTableRecords([...$first, ...$rest]);
        // search still runs over the whole catalog, not just the page
        Livewire::test(Catalog::class)->searchTable('Kiy 30')->assertCanSeeTableRecords(['cue_n30']);
    }

    public function test_price_edit_posts_new_price(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)
            ->callAction(TestAction::make('price')->table('table_blue'), data: ['chalk' => 0, 'gold' => 350])
            ->assertHasNoActionErrors()
            ->assertNotified('Qiymət yeniləndi: Gecə mavisi');
        $this->assertSentToKiy('POST', '/admin/catalog/table_blue/price', fn (Request $r) => $r['chalk'] === 0 && $r['gold'] === 350);
    }

    public function test_price_cannot_be_in_both_currencies(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)
            ->callAction(TestAction::make('price')->table('table_blue'), data: ['chalk' => 100, 'gold' => 350])
            ->assertHasActionErrors(['gold']);
        $this->assertNotSentToKiy('POST', '/admin/catalog/table_blue/price');
    }

    public function test_price_error_from_server_is_shown(): void
    {
        $this->fakeKiy(['kiy.test/admin/catalog/*/price' => Http::response(['error' => 'price must be positive'], 400)]);
        Livewire::test(Catalog::class)
            ->callAction(TestAction::make('price')->table('table_blue'), data: ['chalk' => 0, 'gold' => 1])
            ->assertNotified('Admin API xətası');
    }

    public function test_ledger_lists_and_filters(): void
    {
        $this->fakeKiy();
        $this->get('/admin/ledger')->assertOk()->assertSee('shop cue_oak')->assertSee('-120')->assertSee('+200');

        Livewire::test(Ledger::class)->filterTable('currency', 'gold');
        $this->assertSentToKiy('GET', '/admin/ledger', fn (Request $r) => ($this->query($r)['currency'] ?? null) === 'gold');

        Livewire::test(Ledger::class)->filterTable('playerId', ['playerId' => 'p2']);
        $this->assertSentToKiy('GET', '/admin/ledger', fn (Request $r) => ($this->query($r)['playerId'] ?? null) === 'p2');

        $this->get('/admin/ledger?player=p1')->assertOk();
        $this->assertSentToKiy('GET', '/admin/ledger', fn (Request $r) => ($this->query($r)['playerId'] ?? null) === 'p1');

        Livewire::test(Ledger::class)->call('gotoPage', 2);
        $this->assertSentToKiy('GET', '/admin/ledger', fn (Request $r) => $this->query($r)['page'] === '1');
    }
}
