<?php

namespace Tests\Feature;

use App\Filament\Pages\Bundles;
use App\Filament\Pages\Catalog;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Http\UploadedFile;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class CatalogEditorTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_a_new_item_is_sent_with_looks_names_card_text_price_and_picture(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)
            ->callAction('create', data: [
                'id' => 'cue_novruz_2027', 'type' => 'cue', 'slot' => 'cue', 'name' => 'Novruz kiyi', 'nameEn' => 'Novruz Cue',
                'nameRu' => 'Кий Новруз', 'nameTr' => '', 'rarity' => 'legendary', 'acquisition' => 'shop', 'limited' => 0,
                'tags' => ['glow:gold'], 'chalk' => 0, 'gold' => 450,
                'look' => ['forearm' => '#aa3300', 'shaft' => 'carbon'],
                'style' => ['desc' => 'Bayram kiyi', 'specs' => ['Naxış|Səməni']],
                'pic_card' => UploadedFile::fake()->image('card.png', 200, 280),
            ])
            ->assertHasNoActionErrors()
            ->assertNotified('Əşya yaradıldı: Novruz kiyi');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/cue_novruz_2027', fn (Request $r) => $r['gold'] === 450 && $r['chalk'] === 0
            && $r['item']['type'] === 'cue' && $r['item']['nameRu'] === 'Кий Новруз' && ! isset($r['item']['nameTr'])
            && $r['item']['forearm'] === '#aa3300' && $r['item']['shaft'] === 'carbon' && $r['item']['tags'] === ['glow:gold']
            && $r['style']['desc'] === 'Bayram kiyi' && $r['style']['specs'] === ['Naxış|Səməni']);
        $this->assertSentToKiy('PUT', '/admin/content/DesignArt/card-cue_novruz_2027.png');
    }

    public function test_bad_id_and_two_prices_are_refused_in_the_panel(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)
            ->callAction('create', data: ['id' => 'Bad Id', 'type' => 'cue', 'slot' => 'cue', 'name' => 'x', 'rarity' => 'rare', 'chalk' => 5, 'gold' => 5])
            ->assertHasActionErrors(['id', 'gold']);
        $this->assertNotSentToKiy('PUT', '/admin/catalog/items/Bad%20Id');
    }

    public function test_editing_keeps_what_the_form_does_not_show_and_the_old_values_fill_it(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)
            ->mountAction(TestAction::make('edit')->table('cue_oak'))
            ->assertSchemaStateSet(['name' => 'Palıd', 'nameEn' => 'Oak', 'look' => ['forearm' => '#4A2B17', 'shaft' => 'maple'], 'style' => ['desc' => 'Köhnə mətn', 'specs' => []], 'chalk' => 500], 'mountedActionSchema0')
            ->setActionData(['name' => 'Palıd Pro', 'style' => ['desc' => 'Yeni mətn']])
            ->callMountedAction()
            ->assertHasNoActionErrors()
            ->assertNotified('Əşya yeniləndi: Palıd Pro');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/cue_oak', fn (Request $r) => $r['item']['name'] === 'Palıd Pro'
            && $r['item']['forearm'] === '#4A2B17' && $r['item']['isDefault'] === false && $r['chalk'] === 500 && $r['style']['desc'] === 'Yeni mətn');
    }

    public function test_hide_and_delete(): void
    {
        $this->fakeKiy();
        Livewire::test(Catalog::class)
            ->callAction(TestAction::make('hide')->table('table_blue'))
            ->assertNotified('Gizlədildi: Gecə mavisi');
        $this->assertSentToKiy('POST', '/admin/catalog/items/table_blue/hidden', fn (Request $r) => $r['hidden'] === true);
        // owned items cannot be deleted from the panel; the default cannot be hidden
        Livewire::test(Catalog::class)
            ->assertActionHidden(TestAction::make('delete')->table('cue_oak'))
            ->assertActionHidden(TestAction::make('hide')->table('aim_klassik'));
    }

    public function test_bundle_page_makes_and_edits_bundles(): void
    {
        $this->fakeKiy();
        $this->get('/admin/bundles')->assertOk()->assertSee('Xəzər Gecəsi')->assertSee('2,990 qızıl');
        Livewire::test(Bundles::class)
            ->callAction('create', data: [
                'id' => 'bundle_test', 'name' => 'Sınaq', 'rarity' => 'epic', 'items' => ['cue_oak', 'table_blue'],
                'availability' => 'permanent', 'price' => 700, 'list' => 900, 'extraGold' => 50,
            ])
            ->assertHasNoActionErrors()
            ->assertNotified('Paket yaradıldı: Sınaq');
        $this->assertSentToKiy('PUT', '/admin/catalog/bundles/bundle_test', fn (Request $r) => $r['gold'] === 700 && $r['list'] === 900
            && $r['bundle']['items'] === ['cue_oak', 'table_blue'] && $r['bundle']['gold'] === 50 && $r['bundle']['availability'] === 'permanent');

        Livewire::test(Bundles::class)
            ->mountAction(TestAction::make('edit')->table('bundle_xezer'))
            ->setActionData(['price' => 2500])
            ->callMountedAction()
            ->assertHasNoActionErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/bundles/bundle_xezer', fn (Request $r) => $r['gold'] === 2500
            && $r['bundle']['event'] === 'novruz_week' && $r['bundle']['rarity'] === 'mythic');
    }
}
