<?php

namespace Tests\Feature;

use App\Filament\Pages\Bundles;
use App\Filament\Pages\Catalog;
use App\Filament\Pages\ItemStudio;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Facades\Storage;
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

    public function test_the_studio_makes_a_cue_from_plain_choices(): void
    {
        $this->fakeKiy();
        $page = Livewire::test(ItemStudio::class)
            ->set('data.type', 'cue')
            ->set('data.name', 'Novruz kiyi')
            ->set('data.nameRu', 'Кий Новруз')
            ->set('data.rarity', 'legendary')
            ->set('data.desc', 'Bayram kiyi')
            ->set('data.look', ['forearm' => '#6A0F1E', 'wrap' => '#1A0A0E', 'butt' => '#4A0A14', 'accent' => '#E3BC6A', 'shaft' => 'maple', 'joint' => 'silver', 'pattern' => 'points', 'glow' => '#FF0000'])
            ->set('data.glowOn', false)
            ->set('data.sale', 'shop_gold')
            ->set('data.price', 450);
        $page->call('saveItem')->assertHasNoErrors()->assertReturned('cue_novruz_kiyi');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/cue_novruz_kiyi', fn (Request $r) => $r['gold'] === 450 && $r['chalk'] === 0
            && $r['item']['type'] === 'cue' && $r['item']['slot'] === 'cue' && $r['item']['nameRu'] === 'Кий Новруз' && $r['item']['rarity'] === 'legendary'
            && $r['item']['forearm'] === '#6A0F1E' && $r['item']['joint'] === 'silver' && $r['item']['glow'] === '' && $r['item']['acquisition'] === 'shop'
            && $r['style']['desc'] === 'Bayram kiyi' && $r['style']['specs'] === ['Naxış|Klassik uclar', 'Birləşmə|Gümüş']);

        // the pictures the browser drew go to the game server's content folder, only under the item's own names
        $png = 'data:image/png;base64,'.base64_encode("\x89PNG\r\n\x1a\nfake");
        $page->call('putArt', 'cue_novruz_kiyi', 'CueSkins/cue_novruz_kiyi.png', $png)->assertReturned(true);
        $this->assertSentToKiy('PUT', '/admin/content/CueSkins/cue_novruz_kiyi.png');
        $page->call('putArt', 'cue_novruz_kiyi', 'DesignArt/card-cue_oak.png', $png)->assertReturned(false);
        $page->call('putArt', 'cue_novruz_kiyi', '../secrets.png', $png)->assertReturned(false);
        $this->assertNotSentToKiy('PUT', '/admin/content/DesignArt/card-cue_oak.png');

        $page->call('finish', 'cue_novruz_kiyi', 3)->assertNotified('Yaradıldı: Novruz kiyi')->assertRedirect(Catalog::getUrl());
    }

    public function test_the_studio_turns_frames_nameplates_and_ball_sets_into_catalog_styles(): void
    {
        $this->fakeKiy();
        Livewire::test(ItemStudio::class)
            ->set('data.type', 'avatar_frame')->set('data.name', 'Zümrüd halqa')->set('data.rarity', 'epic')
            ->set('data.ring0', '#C2F5DE')->set('data.ring1', '#0F6A46')->set('data.ring2', '#3EC48A')->set('data.ring3', '#063A26')->set('data.ringWidth', 'thick')
            ->set('data.sale', 'earn')
            ->call('saveItem')->assertHasNoErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/items/frame_zumrud_halqa', fn (Request $r) => $r['gold'] === 0 && $r['item']['earnOnly'] === true
            && $r['item']['acquisition'] === 'earned' && $r['style']['ring'] === 'conic-gradient(from 210deg,#C2F5DE,#0F6A46,#3EC48A,#063A26,#C2F5DE)' && $r['style']['hole'] === 0.46);

        Livewire::test(ItemStudio::class)
            ->set('data.type', 'nameplate')->set('data.name', 'Mavi ad')->set('data.rarity', 'rare')
            ->set('data.npColor', '#8DB3FA')->set('data.npFont', 'serif')->set('data.npWeight', '800')->set('data.npItalic', true)
            ->set('data.npGlow', true)->set('data.npGlowColor', '#3EE6FF')->set('data.npTitle', 'Bort ustası')->set('data.npTitleColor', '#E3BC6A')
            ->set('data.sale', 'shop_chalk')->set('data.price', 2500)
            ->call('saveItem')->assertHasNoErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/items/name_mavi_ad', fn (Request $r) => $r['chalk'] === 2500
            && $r['style']['font'] === '"Playfair Display", Georgia, serif' && $r['style']['shadow'] === 'rgb(62, 230, 255) 0px 0px 12px'
            && $r['style']['italic'] === true && $r['style']['title'] === 'Bort ustası' && $r['style']['color'] === '#8DB3FA');

        Livewire::test(ItemStudio::class)
            ->set('data.type', 'ball_set')->set('data.name', 'Neon dəst')->set('data.rarity', 'epic')
            ->set('data.look', ['palette' => ['#FFE84A', '#3EE6FF', '#FF4A7A', '#B26BFF', '#FF9A3E', '#4AFF9A', '#FF5FE0', '#F2F6FF'], 'eight' => '#0B0B12', 'finish' => 'galaxy'])
            ->set('data.sale', 'bundle')
            ->call('saveItem')->assertHasNoErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/items/balls_neon_dest', fn (Request $r) => count($r['item']['palette']) === 8
            && $r['item']['bundleOnly'] === true && $r['item']['finish'] === 'galaxy' && $r['style']['specs'] === ['Səth|Qalaktika']);
    }

    public function test_an_uploaded_avatar_or_decor_picture_reaches_the_game_server(): void
    {
        $this->fakeKiy();
        Storage::fake('local');
        $page = Livewire::test(ItemStudio::class)
            ->set('data.type', 'avatar_pic')->set('data.name', 'Mənim avatarım')->set('data.rarity', 'rare')
            ->set('data.ownArt', UploadedFile::fake()->image('avatar.png', 256, 256))
            ->set('data.ownCard', [])   // the browser's empty uploader: no picture, not a "false" path
            ->set('data.sale', 'shop_gold')->set('data.price', 100);
        $page->call('saveItem')->assertHasNoErrors()->assertReturned('avatar_menim_avatarim');
        $page->call('finish', 'avatar_menim_avatarim', 0)->assertRedirect(Catalog::getUrl());
        $this->assertSentToKiy('PUT', '/admin/content/DesignArt/avatar_menim_avatarim.png');
        $this->assertNotSentToKiy('PUT', '/admin/content/DesignArt/card-avatar_menim_avatarim.jpg');
        $this->assertSame([], Storage::disk('local')->allFiles('kiy-content-upload'));
    }

    public function test_the_studio_needs_a_type_a_name_and_a_price(): void
    {
        $this->fakeKiy();
        Livewire::test(ItemStudio::class)
            ->set('data.type', 'cue')->set('data.name', '')->set('data.sale', 'shop_gold')->set('data.price', null)
            ->call('saveItem')->assertHasErrors(['data.name', 'data.price']);
        $this->assertNotSentToKiy('PUT', '/admin/catalog/items/cue_yeni');
    }

    public function test_editing_in_the_studio_starts_from_the_item_and_keeps_its_id(): void
    {
        $this->fakeKiy();
        Livewire::withQueryParams(['item' => 'cue_oak'])->test(ItemStudio::class)
            ->assertSet('data.name', 'Palıd')->assertSet('data.nameEn', 'Oak')->assertSet('data.look.forearm', '#4A2B17')
            ->assertSet('data.sale', 'shop_chalk')->assertSet('data.price', 500)->assertSet('data.desc', 'Köhnə mətn')
            ->set('data.name', 'Palıd Pro')
            ->call('saveItem')->assertReturned('cue_oak');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/cue_oak', fn (Request $r) => $r['item']['name'] === 'Palıd Pro'
            && $r['item']['forearm'] === '#4A2B17' && $r['chalk'] === 500 && $r['item']['isDefault'] === false);
    }

    public function test_free_default_and_emote_pack_items_open_and_save_without_changing_how_they_are_got(): void
    {
        $item = fn (array $it, int $chalk = 0, int $gold = 0) => fn (Request $r) => $r->method() === 'GET'
            ? Http::response(['item' => $it, 'style' => ['id' => $it['id']], 'chalk' => $chalk, 'gold' => $gold])
            : Http::response(['ok' => true]);
        $this->fakeKiy([
            'kiy.test/admin/catalog/items/cue_klassik' => $item(['id' => 'cue_klassik', 'type' => 'cue', 'slot' => 'cue', 'name' => 'Klassik', 'rarity' => 'common',
                'acquisition' => 'free', 'free' => true, 'isDefault' => true]),
            'kiy.test/admin/catalog/items/emote_salam' => $item(['id' => 'emote_salam', 'type' => 'emote', 'slot' => 'emote', 'name' => 'Salam', 'rarity' => 'rare',
                'acquisition' => 'pack:emote_pack_1', 'pack' => 'emote_pack_1', 'free' => false], 0, 90),
        ]);

        // a default item opens as "free" (it used to fail with "the selected ... is invalid") and cannot be put on sale
        Livewire::withQueryParams(['item' => 'cue_klassik'])->test(ItemStudio::class)
            ->assertSet('data.sale', 'free')
            ->set('data.sale', 'shop_gold')->set('data.price', 300)
            ->call('saveItem')->assertHasErrors(['data.sale']);
        Livewire::withQueryParams(['item' => 'cue_klassik'])->test(ItemStudio::class)
            ->set('data.name', 'Klassik kiy')
            ->call('saveItem')->assertHasNoErrors()->assertReturned('cue_klassik');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/cue_klassik', fn (Request $r) => $r['item']['free'] === true
            && $r['item']['isDefault'] === true && $r['item']['acquisition'] === 'free' && $r['gold'] === 0 && $r['chalk'] === 0);

        // an emote from a pack keeps its pack and its price
        Livewire::withQueryParams(['item' => 'emote_salam'])->test(ItemStudio::class)
            ->assertSet('data.sale', 'keep')
            ->call('saveItem')->assertHasNoErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/items/emote_salam', fn (Request $r) => $r['item']['acquisition'] === 'pack:emote_pack_1'
            && $r['item']['pack'] === 'emote_pack_1' && $r['item']['free'] === false && $r['gold'] === 90);
    }

    public function test_a_table_glow_of_two_colours_opens_and_saves_unchanged(): void
    {
        $terras = ['id' => 'table_yg27_terras', 'type' => 'table', 'slot' => 'table', 'name' => 'Terras', 'nameEn' => 'Terrace', 'rarity' => 'legendary',
            'acquisition' => 'bundle_only', 'isDefault' => false, 'free' => false, 'earnOnly' => false, 'bundleOnly' => true, 'pack' => '',
            'limited' => 0, 'numbered' => false, 'tags' => ['liveops:yay_gecesi'], 'requires' => [], 'felt' => '#1A1838', 'rail' => 'black_neon_edge',
            'pocketRing' => 'neon', 'diamonds' => 'cyan_magenta', 'feltPattern' => 'neon_cushion_glow', 'emblem' => '', 'glow' => '#3EE6FF,#FF4FD8'];
        $this->fakeKiy(['kiy.test/admin/catalog/items/table_yg27_terras' => fn (Request $r) => $r->method() === 'GET'
            ? Http::response(['item' => $terras, 'style' => ['id' => 'table_yg27_terras'], 'chalk' => 0, 'gold' => 0])
            : Http::response(['ok' => true])]);

        // both colours fill their own field, and saving writes them back as they were
        Livewire::withQueryParams(['item' => 'table_yg27_terras'])->test(ItemStudio::class)
            ->assertSet('data.glowOn', true)->assertSet('data.look.glow', '#3EE6FF')->assertSet('data.glow2', '#FF4FD8')
            ->call('saveItem')->assertHasNoErrors()->assertReturned('table_yg27_terras');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/table_yg27_terras', fn (Request $r) => $r['item']['glow'] === '#3EE6FF,#FF4FD8'
            && $r['item']['bundleOnly'] === true && $r['item']['felt'] === '#1A1838' && ! array_key_exists('glow2', $r['item']));

        // without the second colour the glow is one colour again
        Livewire::withQueryParams(['item' => 'table_yg27_terras'])->test(ItemStudio::class)
            ->set('data.glow2', null)
            ->call('saveItem')->assertHasNoErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/items/table_yg27_terras', fn (Request $r) => $r['item']['glow'] === '#3EE6FF');

        // a wrong second colour is refused in Azerbaijani
        Livewire::withQueryParams(['item' => 'table_yg27_terras'])->test(ItemStudio::class)
            ->set('data.glow2', 'çəhrayı')
            ->call('saveItem')->assertHasErrors(['data.glow2' => '«İkinci parıltı rəngi» sahəsində düzgün HEX rəng kodu olmalıdır (məs. #3EE6FF).']);
    }

    public function test_a_new_table_with_one_or_two_glow_colours(): void
    {
        $this->fakeKiy();
        $table = fn (string $name, ?string $second) => Livewire::test(ItemStudio::class)
            ->set('data.type', 'table')->set('data.name', $name)->set('data.rarity', 'epic')
            ->set('data.look', ['felt' => '#14102E', 'rail' => 'black_neon_edge', 'pocketRing' => 'neon', 'diamonds' => 'cyan_magenta', 'feltPattern' => '', 'emblem' => '', 'glow' => '#3EE6FF'])
            ->set('data.glowOn', true)->set('data.glow2', $second)
            ->set('data.sale', 'shop_gold')->set('data.price', 900)
            ->call('saveItem')->assertHasNoErrors();
        $table('Tək neon', null);
        $this->assertSentToKiy('PUT', '/admin/catalog/items/table_tek_neon', fn (Request $r) => $r['item']['glow'] === '#3EE6FF');
        $table('Cüt neon', '#FF4FD8');
        $this->assertSentToKiy('PUT', '/admin/catalog/items/table_cut_neon', fn (Request $r) => $r['item']['glow'] === '#3EE6FF,#FF4FD8');

        // a cue's glow stays one colour: the game reads it as one
        Livewire::test(ItemStudio::class)
            ->set('data.type', 'cue')->set('data.name', 'Neon kiy')->set('data.rarity', 'epic')
            ->set('data.look', ['forearm' => '#1A1440', 'wrap' => '#0B0B12', 'butt' => '#1A1440', 'accent' => '#3EE6FF', 'shaft' => 'carbon', 'joint' => 'silver', 'pattern' => '', 'glow' => '#3EE6FF'])
            ->set('data.glowOn', true)->set('data.glow2', '#FF4FD8')
            ->set('data.sale', 'shop_gold')->set('data.price', 900)
            ->call('saveItem')->assertHasNoErrors();
        $this->assertSentToKiy('PUT', '/admin/catalog/items/cue_neon_kiy', fn (Request $r) => $r['item']['glow'] === '#3EE6FF');
    }

    public function test_the_catalog_opens_the_studio_and_shows_pictures(): void
    {
        $this->fakeKiy();
        $this->get('/admin/catalog')->assertOk()->assertSee('/admin/catalog/studio', false)->assertSee('/admin/kiy-art/card-cue_oak', false);
        $this->get('/admin/catalog/studio')->assertOk()->assertSee('Mağazada belə görünəcək')->assertSee('kiy-art.js', false);
    }

    public function test_item_pictures_come_from_the_server_or_the_game_and_need_a_sign_in(): void
    {
        $dir = sys_get_temp_dir().'/kiy-art-test-'.uniqid();
        mkdir($dir);
        file_put_contents($dir.'/card-cue_oak.png', "\x89PNGbuilt-in");
        config(['services.kiy.art_dir' => $dir]);
        $this->fakeKiy(['kiy.test/content/DesignArt/card-cue_new.png' => Http::response("\x89PNGserver", 200), 'kiy.test/content/*' => Http::response('', 404)]);
        $this->get('/admin/kiy-art/card-cue_new')->assertOk()->assertHeader('Content-Type', 'image/png');
        $this->assertSame("\x89PNGbuilt-in", $this->get('/admin/kiy-art/card-cue_oak')->streamedContent());
        $this->get('/admin/kiy-art/card-nothing_here')->assertNotFound();
        $this->get('/admin/kiy-art/..%2F.env')->assertNotFound();
        auth()->logout();
        $this->get('/admin/kiy-art/card-cue_oak')->assertForbidden();
        @unlink($dir.'/card-cue_oak.png');
        @rmdir($dir);
    }

    public function test_catalog_thumbnails_are_small_webp_and_a_missing_picture_is_asked_for_once(): void
    {
        $dir = sys_get_temp_dir().'/kiy-art-test-'.uniqid();
        mkdir($dir);
        $img = imagecreatetruecolor(920, 440);
        imagefill($img, 0, 0, imagecolorallocate($img, 200, 30, 60));
        ob_start();
        imagepng($img);
        $png = (string) ob_get_clean();
        file_put_contents($dir.'/card-cue_oak.png', $png);
        config(['services.kiy.art_dir' => $dir]);
        $this->fakeKiy(['kiy.test/content/*' => Http::response('', 404)]);

        $this->get('/admin/catalog')->assertOk()->assertSee('/admin/kiy-art/card-cue_oak?w=184', false);
        $r = $this->get('/admin/kiy-art/card-cue_oak?w=184')->assertOk()->assertHeader('Content-Type', 'image/webp');
        $size = getimagesizefromstring($r->getContent());
        $this->assertSame([184, 88], [$size[0], $size[1]]);
        $this->assertLessThan(strlen($png), strlen($r->getContent()));
        // any other width is the full picture
        $this->assertSame($png, $this->get('/admin/kiy-art/card-cue_oak?w=999')->streamedContent());

        // the server has no uploaded picture: asked once (png, jpg), then the "none" answer is cached
        $this->get('/admin/kiy-art/card-cue_oak?w=184')->assertOk();
        $this->assertCount(2, Http::recorded(fn (Request $r) => str_contains($r->url(), '/content/')));

        @unlink($dir.'/card-cue_oak.png');
        @rmdir($dir);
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

    public function test_the_studio_draws_an_emote_icon_round_with_transparent_corners(): void
    {
        $node = trim((string) shell_exec('command -v node'));
        if ($node === '') {
            $this->markTestSkipped('node is not installed');
        }
        // kiy-art.js runs in node with a recording canvas; the icon the game gets (DesignArt/<id>.png) is 60x60
        $out = shell_exec(escapeshellarg($node).' '.escapeshellarg(__DIR__.'/js/emote-icon.cjs').' '.escapeshellarg(dirname(__DIR__, 2).'/public/js/kiy/kiy-art.js'));
        $icon = json_decode((string) $out, true);
        $this->assertIsArray($icon, (string) $out);
        $this->assertSame([60, 60], [$icon['w'], $icon['h']]);
        $ops = array_column($icon['ops'], 0);
        // nothing fills the square: the balloon colour is a full disc (r 30), so the corners stay transparent
        $this->assertNotContains('fillRect', $ops);
        $this->assertSame(['beginPath', 'arc', 'fillStyle', 'fill'], array_slice($ops, 0, 4));
        $this->assertSame([30, 30, 30], array_slice($icon['ops'][1], 1, 3));
        $this->assertSame('rgb(42,30,60)', $icon['ops'][2][1]);
    }
}
