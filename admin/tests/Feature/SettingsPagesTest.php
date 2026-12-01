<?php

namespace Tests\Feature;

use App\Filament\Pages\EconomySettings;
use App\Filament\Pages\ProgressionSettings;
use App\Filament\Pages\ShotClockSettings;
use App\Filament\Pages\TournamentSettings;
use App\Support\ConfigJson;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Str;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/**
 * The friendly settings pages over economy.json and progression.json: they load the real files, change only their own
 * fields, keep everything else byte-for-byte in meaning, check before sending and show the server's refusal.
 */
class SettingsPagesTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    private static function real(string $name): string
    {
        return file_get_contents(base_path('../shared/config/'.$name.'.json'));
    }

    /** The real config files behind GET; PUT answers $put (ok by default). */
    private function fakeConfigs(?array $put = null, int $status = 200, array $files = []): void
    {
        $file = fn (string $name) => fn (Request $r) => $r->method() === 'PUT'
            ? Http::response($put ?? ['ok' => true], $status)
            : Http::response(['name' => $name, 'json' => $files[$name] ?? self::real($name), 'modifiedAt' => '2026-11-28T15:14:42Z', 'history' => []]);
        $this->fakeKiy([
            'kiy.test/admin/config/economy' => $file('economy'),
            'kiy.test/admin/config/progression' => $file('progression'),
            'kiy.test/admin/config/shotclock' => $file('shotclock'),
        ]);
    }

    /** The file the panel PUT, decoded. */
    private function sent(string $name): array
    {
        $sent = null;
        Http::assertSent(function (Request $r) use ($name, &$sent) {
            if ($r->method() === 'PUT' && parse_url($r->url(), PHP_URL_PATH) === '/admin/config/'.$name) {
                $sent = $r['json'];

                return true;
            }

            return false;
        });

        return json_decode($sent, true, 512, JSON_THROW_ON_ERROR);
    }

    public function test_the_economy_page_shows_the_file_as_forms_with_previews(): void
    {
        $this->fakeConfigs();
        $this->get('/admin/economy/settings')->assertOk()
            ->assertSee('Reytinqli qələbə')->assertSee('kiy.gold.450')->assertSee('Qrossmeyster')
            ->assertSee('Önizləmə: adi bir gün')->assertSee('qabaqcıl JSON redaktoru');
    }

    public function test_economy_changes_only_its_own_fields_and_keeps_the_rest(): void
    {
        $this->fakeConfigs();
        $page = Livewire::test(EconomySettings::class)
            ->assertSet('loaded', true)
            ->set('data.rewards.rankedWin', 55)
            ->set('data.firstPurchaseMultiplier', 3)
            ->call('confirmSave')->assertHasNoErrors()
            ->assertActionMounted('save');
        $this->assertContains('rewards.rankedWin: 40 → 55', $page->get('changes'));
        $page->callMountedAction()->assertNotified('Saxlanıldı');

        $before = json_decode(self::real('economy'), true);
        $after = $this->sent('economy');
        $this->assertSame(55, $after['rewards']['rankedWin']);
        $this->assertSame(3, $after['firstPurchaseMultiplier']);
        $before['rewards']['rankedWin'] = 55;
        $before['firstPurchaseMultiplier'] = 3;
        $this->assertSame($before, $after);   // prices, bundles, events, comments: untouched
    }

    public function test_economy_checks_packs_and_leagues_before_sending(): void
    {
        $this->fakeConfigs();
        $page = Livewire::test(EconomySettings::class);
        $leagues = $page->get('data.leagues');
        $first = array_key_first($leagues);
        $leagues[$first]['from'] = 50;
        $packs = $page->get('data.packs');
        $keys = array_keys($packs);
        $packs[$keys[1]]['product'] = $packs[$keys[0]]['product'];
        $page->set('data.leagues', $leagues)->set('data.packs', $packs)->call('confirmSave')
            ->assertActionNotMounted('save');
        $this->assertNotSentToKiy('PUT', '/admin/config/economy');
        // the duplicate product is caught by the field rule; the ladder by the page's own check
        $page->assertHasErrors();
        $page->set('data.packs.'.$keys[1].'.product', 'kiy.gold.new')->call('confirmSave')
            ->assertSet('problems', ['Ən aşağı liqa 0 reytinqdən başlamalıdır (birinci sətirdə "Reytinqdən" = 0).'])
            ->assertSee('Saxlamadan əvvəl düzəldin');
        $this->assertNotSentToKiy('PUT', '/admin/config/economy');
    }

    public function test_an_unchanged_form_sends_nothing(): void
    {
        $this->fakeConfigs();
        foreach ([EconomySettings::class, ProgressionSettings::class, TournamentSettings::class, ShotClockSettings::class] as $page) {
            Livewire::test($page)->assertSet('loaded', true)->call('confirmSave')->assertHasNoErrors()
                ->assertSet('problems', [])->assertSet('changes', [])->assertActionNotMounted('save')->assertNotified('Dəyişiklik yoxdur');
        }
        Http::assertNotSent(fn (Request $r) => $r->method() === 'PUT');
    }

    public function test_the_server_refusal_is_shown_word_for_word(): void
    {
        $error = 'progression: pass premium level 5 gives unknown item cue_yoxdur';
        $this->fakeConfigs(['error' => $error], 400);
        Livewire::test(ProgressionSettings::class)
            ->set('data.xp.perPot', 3)
            ->call('confirmSave')->assertActionMounted('save')->callMountedAction()
            ->assertSet('saveError', $error)->assertSee('Server qəbul etmədi')->assertSee($error);
    }

    public function test_the_progression_page_edits_pass_quests_login_and_season_end(): void
    {
        $this->fakeConfigs();
        $this->get('/admin/liveops/progression')->assertOk()
            ->assertSee('Klub Pass')->assertSee('Önizləmə: Pass yolu')->assertSee('Pulsuz yol')->assertSee('Qrossmeyster');

        $page = Livewire::test(ProgressionSettings::class)->assertSet('loaded', true);
        $track = $page->get('data.pass.track');
        $this->assertCount(20, $track);
        $this->assertSame('balls_xezer', array_values($track)[4]['prem_item']);

        // fewer levels: the track follows, rewards past the end go
        $page->set('data.pass.levels', 18)->assertCount('data.pass.track', 18);
        $row = array_key_first($page->get('data.pass.track'));
        $page->set('data.pass.track.'.$row.'.free_item', 'cue_nar')
            ->set('data.pass.premiumGold', 500)
            ->set('data.season.softReset', 0.6)
            ->set('data.login', array_merge(array_values($page->get('data.login')), [['chalk' => 0, 'gold' => 40, '_extra' => null]]));
        $quests = $page->get('data.quests');
        $quests[array_key_first($quests)]['target'] = 4;
        $page->set('data.quests', $quests)
            ->call('confirmSave')->assertHasNoErrors()->assertSet('problems', [])->assertActionMounted('save')
            ->callMountedAction()->assertNotified('Saxlanıldı');

        $after = $this->sent('progression');
        $before = json_decode(self::real('progression'), true);
        $this->assertSame(18, $after['pass']['levels']);
        $this->assertSame(500, $after['pass']['premiumGold']);
        $this->assertSame(['level' => 1, 'chalk' => 150, 'item' => 'cue_nar'], $after['pass']['free'][0]);
        $this->assertSame(18, max(array_column($after['pass']['premium'], 'level')));
        $this->assertSame(['day' => 8, 'gold' => 40], $after['login']['days'][7]);
        $this->assertSame(4, $after['quests']['pool'][0]['target']);
        $this->assertEquals(0.6, $after['seasonEnd']['softReset']);
        // what this page does not own is exactly as it was: tournaments, comments, the offset, the first season
        foreach (['tournaments', 'utcOffsetHours', '_comment'] as $k) {
            $this->assertSame($before[$k], $after[$k], $k);
        }
        $this->assertSame($before['pass']['firstSeason'], $after['pass']['firstSeason']);
        $this->assertSame($before['login']['_comment'], $after['login']['_comment']);
        $this->assertSame($before['dailyShot']['firstDay'], $after['dailyShot']['firstDay']);
        $this->assertEquals($before['road'], $after['road']);
        $this->assertEquals($before['achievements'], $after['achievements']);
        $this->assertEquals($before['seasonEnd']['rewards'], $after['seasonEnd']['rewards']);
    }

    public function test_the_daily_shot_is_edited_per_table_with_difficulty_and_sweep(): void
    {
        $this->fakeConfigs();
        $this->get('/admin/liveops/progression?tab=gunun-zerbesi::data::tab')->assertOk()
            ->assertSee('Hər stolun tapmacası')->assertSee('Önizləmə: bir həll nə verir')->assertSee('Rus bilyardı');

        $page = Livewire::test(ProgressionSettings::class);
        $rows = $page->get('data.dailyShot.games');
        $this->assertSame(['8ball', '9ball', 'pyramid', 'snooker'], array_column(array_values($rows), 'game'));
        $keys = array_keys($rows);
        $page->set('data.dailyShot.games.'.$keys[0].'.chalk', 180)
            ->set('data.dailyShot.games.'.$keys[3].'.attempts', 5)
            ->set('data.dailyShot.diff2', 2.0)
            ->set('data.dailyShot.sweepChalk', 400)
            ->call('confirmSave')->assertSet('problems', [])->assertActionMounted('save')->callMountedAction();

        $before = json_decode(self::real('progression'), true)['dailyShot'];
        $d = $this->sent('progression')['dailyShot'];
        $this->assertSame(['attempts' => 3, 'chalk' => 180], $d['games']['8ball']);
        $this->assertSame(180, $d['chalk']);   // the old single value follows the 8-ball table for older apps
        $this->assertSame(5, $d['games']['snooker']['attempts']);
        $this->assertEquals([1.0, 1.25, 2.0], $d['difficultyMult']);
        $this->assertSame(400, $d['sweepChalk']);
        $this->assertSame($before['firstDay'], $d['firstDay']);
        $this->assertSame($before['_comment'], $d['_comment']);
        $this->assertSame($before['games']['pyramid'], $d['games']['pyramid']);

        // a hard day paying less than an easy one is caught before sending
        Livewire::test(ProgressionSettings::class)->set('data.dailyShot.diff0', 3)->call('confirmSave')
            ->assertActionNotMounted('save')->assertSee('Asan ≤ Orta ≤ Çətin');
    }

    public function test_progression_wants_a_quest_of_every_tier(): void
    {
        $this->fakeConfigs();
        $page = Livewire::test(ProgressionSettings::class);
        $quests = array_filter($page->get('data.quests'), fn ($q) => (string) $q['tier'] !== '2');
        $page->set('data.quests', $quests)->call('confirmSave')->assertActionNotMounted('save')
            ->assertSee('"Çətin" səviyyəsində heç bir tapşırıq yoxdur');
        $this->assertNotSentToKiy('PUT', '/admin/config/progression');
    }

    public function test_tournaments_edit_sizes_weekdays_rotation_and_prizes(): void
    {
        $this->fakeConfigs();
        $this->get('/admin/liveops/tournaments')->assertOk()
            ->assertSee('Günün kuboku')->assertSee('Bazar ertəsi')->assertSee('Önizləmə: növbəti həftəsonları');

        $page = Livewire::test(TournamentSettings::class)->assertSet('loaded', true)
            ->assertSet('data.daily.games', ['8ball', '9ball', '8ball', 'pyramid', '8ball', 'snooker', '9ball']);
        $prizes = $page->get('data.quick.prizes');
        $prizes[(string) Str::uuid()] = ['place' => 9, 'chalk' => 50, 'gold' => 0, 'item' => null, 'trophy' => false, '_extra' => null];
        // a 9th place in an 8-player cup is caught before anything is sent
        $page->set('data.quick.prizes', $prizes)->call('confirmSave')->assertActionNotMounted('save')
            ->assertSee('9-ci yer yoxdur, kubokda cəmi 8 oyunçu var');
        $page->set('data.quick.size', '16')
            ->set('data.daily.games.6', 'snooker')
            ->set('data.daily.hour', 21)
            ->set('data.gp.games', ['a' => ['game' => '9ball'], 'b' => ['game' => '8ball']])
            ->set('data.gp.finalSize', '8')
            ->call('confirmSave')->assertSet('problems', [])->assertActionMounted('save')->callMountedAction();

        $after = $this->sent('progression');
        $before = json_decode(self::real('progression'), true);
        $t = $after['tournaments'];
        $this->assertSame(16, $t['quickCup']['size']);
        $this->assertSame(['place' => 9, 'chalk' => 50], $t['quickCup']['prizes'][4]);
        $this->assertSame(['8ball', '9ball', '8ball', 'pyramid', '8ball', 'snooker', 'snooker'], $t['dailyCup']['games']);
        $this->assertSame(21, $t['dailyCup']['hour']);
        $this->assertSame(['9ball', '8ball'], $t['grandPrix']['games']);
        $this->assertSame(8, $t['grandPrix']['finalSize']);
        $this->assertSame($before['tournaments']['quickCup']['_comment'], $t['quickCup']['_comment']);
        $this->assertEquals($before['tournaments']['grandPrix']['prizes'], $t['grandPrix']['prizes']);   // place 101 "chalk: 0" kept
        $before['tournaments'] = $after['tournaments'];
        $this->assertSame($before, $after);   // nothing outside the tournaments moved
    }

    public function test_a_change_made_elsewhere_to_the_same_fields_stops_the_save(): void
    {
        $changed = str_replace('"rankedWin": 40', '"rankedWin": 41', self::real('economy'));
        $calls = 0;
        $this->fakeKiy(['kiy.test/admin/config/economy' => function (Request $r) use (&$calls, $changed) {
            if ($r->method() === 'PUT') {
                return Http::response(['ok' => true]);
            }

            return Http::response(['name' => 'economy', 'json' => $calls++ === 0 ? self::real('economy') : $changed, 'modifiedAt' => '2026-11-28T15:14:42Z', 'history' => []]);
        }]);
        Livewire::test(EconomySettings::class)->set('data.rewards.tutorial', 250)
            ->call('confirmSave')->callMountedAction()
            ->assertSet('saveError', fn ($e) => str_contains((string) $e, 'başqa yerdə dəyişdirilib'));
        $this->assertNotSentToKiy('PUT', '/admin/config/economy');
    }

    public function test_a_price_saved_from_the_catalog_meanwhile_is_kept(): void
    {
        $repriced = str_replace('"cue_nar": {'."\n".'      "gold": 1200', '"cue_nar": {'."\n".'      "gold": 1300', self::real('economy'));
        $this->assertNotSame(self::real('economy'), $repriced);
        $calls = 0;
        $this->fakeKiy(['kiy.test/admin/config/economy' => function (Request $r) use (&$calls, $repriced) {
            if ($r->method() === 'PUT') {
                return Http::response(['ok' => true]);
            }

            return Http::response(['name' => 'economy', 'json' => $calls++ === 0 ? self::real('economy') : $repriced, 'modifiedAt' => '2026-11-28T15:14:42Z', 'history' => []]);
        }]);
        Livewire::test(EconomySettings::class)->set('data.rewards.tutorial', 250)->call('confirmSave')->callMountedAction()->assertSet('saveError', null);
        $after = $this->sent('economy');
        $this->assertSame(1300, $after['prices']['cue_nar']['gold']);
        $this->assertSame(250, $after['rewards']['tutorial']);
    }

    public function test_item_pickers_offer_catalog_items_by_name_not_the_free_ones(): void
    {
        $this->fakeConfigs();
        $options = Livewire::test(ProgressionSettings::class)->instance()->itemOptions();
        $this->assertSame('Əjdaha · Əfsanəvi', $options['Kiy']['cue_dragon'] ?? null);
        $this->assertArrayNotHasKey('aim_klassik', array_merge(...array_values($options)));
        // ids the real file names that the (fake) catalog lacks stay choosable and are marked
        $this->assertSame('balls_xezer (kataloqda yoxdur)', $options['Kataloqda yoxdur']['balls_xezer']);
    }

    public function test_item_pickers_fetch_their_list_on_open_instead_of_inlining_it(): void
    {
        $this->fakeConfigs();
        $html = $this->get('/admin/liveops/progression')->assertOk()->getContent();
        // no picker carries the catalog in its Alpine state: an item nobody has chosen is nowhere in the page
        $this->assertStringNotContainsString('Gecə mavisi', $html);
        $this->assertStringContainsString('hasDynamicOptions: true', $html);
        // a chosen item still shows its label straight away
        $this->assertStringContainsString("initialOptionLabel: 'balls_xezer (kataloqda yoxdur)'", $html);

        // the list the dropdown fetches is the same grouped list as before
        $options = ['Kiy' => ['cue_dragon' => 'Əjdaha · Əfsanəvi'], 'Stol' => ['table_blue' => 'Gecə mavisi · Nadir']];
        $picker = \App\Support\SettingsForms::item('item', $options);
        $this->assertTrue($picker->hasDynamicOptions());
        $this->assertSame($options, $picker->getOptions());
    }

    public function test_settings_pages_explain_a_server_that_is_down(): void
    {
        $this->fakeKiyDown();
        foreach (['/admin/economy/settings', '/admin/liveops/progression', '/admin/liveops/tournaments'] as $url) {
            $this->get($url)->assertOk()->assertSee('Ayarlar yüklənmədi')->assertSee('əlçatan deyil')->assertSee('Qabaqcıl JSON redaktorunu aç');
        }
    }

    public function test_config_json_keeps_empty_objects_and_two_space_indent(): void
    {
        $text = "{\n  \"events\": {},\n  \"list\": [],\n  \"mult\": 2.0,\n  \"usd\": 0.99,\n  \"name\": \"Bürünc\"\n}\n";
        $this->assertSame($text, ConfigJson::encode(ConfigJson::decode($text)));
        $this->assertSame(['a: 1 → 2', 'b: silinir', 'c: əlavə olunur (3)'], ConfigJson::changes(['a' => 1, 'b' => 1], ['a' => 2, 'c' => 3]));
        $this->assertSame([], ConfigJson::changes(['m' => 2.0], ['m' => 2]));
    }

    public function test_the_shot_clock_page_saves_and_round_trips(): void
    {
        $this->fakeConfigs();
        $this->get('/admin/liveops/shotclock')->assertOk()->assertSee('Zərbə saatı')->assertSee('Vaxt ehtiyatı');
        Livewire::test(ShotClockSettings::class)->assertSet('loaded', true)
            ->assertSet('data.ranked.shotSeconds', 15)->assertSet('data.tournament.bankSeconds', 45)
            ->set('data.ranked.shotSeconds', 18)->set('data.friend.bankSeconds', 90)
            ->call('confirmSave')->assertHasNoErrors()->assertActionMounted('save')
            ->callMountedAction()->assertNotified('Saxlanıldı');

        $before = json_decode(self::real('shotclock'), true);
        $after = $this->sent('shotclock');
        $before['ranked']['shotSeconds'] = 18;
        $before['friend']['bankSeconds'] = 90;
        $this->assertSame($before, $after);
    }

    public function test_the_shot_clock_page_rejects_values_out_of_range(): void
    {
        $this->fakeConfigs();
        Livewire::test(ShotClockSettings::class)
            ->set('data.ranked.shotSeconds', 3)->set('data.friend.bankSeconds', 601)->set('data.tournament.lagGraceMaxMs', -1)
            ->call('confirmSave')
            ->assertHasErrors(['data.ranked.shotSeconds', 'data.friend.bankSeconds', 'data.tournament.lagGraceMaxMs'])
            ->assertActionNotMounted('save');
        Livewire::test(ShotClockSettings::class)->set('data.tournament.shotSeconds', 30)->call('confirmSave')
            ->assertSet('problems', ['Turnir: zərbə vaxtı dostla oyundakından çox olmamalıdır (turnir ən sürətli rejimdir).']);
        $this->assertNotSentToKiy('PUT', '/admin/config/shotclock');
    }

    public function test_ghost_duel_settings_save_and_round_trip(): void
    {
        $this->fakeConfigs();
        Livewire::test(EconomySettings::class)
            ->assertSet('data.ghost.winChalk', 20)->assertSet('data.ghost.maxStrokes.9ball', 20)
            ->set('data.ghost.winChalk', 25)->set('data.ghost.hours', 48)->set('data.ghost.maxStrokes.8ball', 35)
            ->call('confirmSave')->assertHasNoErrors()->assertActionMounted('save')
            ->callMountedAction()->assertNotified('Saxlanıldı');

        $before = json_decode(self::real('economy'), true);
        $after = $this->sent('economy');
        $before['ghostDuel']['winChalk'] = 25;
        $before['ghostDuel']['hours'] = 48;
        $before['ghostDuel']['games']['8ball']['maxStrokes'] = 35;
        $this->assertSame($before, $after);
    }

    public function test_ghost_duel_rejects_bad_values(): void
    {
        $this->fakeConfigs();
        Livewire::test(EconomySettings::class)->set('data.ghost.hours', 0)->set('data.ghost.maxOpen', 99)->call('confirmSave')
            ->assertHasErrors(['data.ghost.hours', 'data.ghost.maxOpen'])->assertActionNotMounted('save');
        Livewire::test(EconomySettings::class)->set('data.ghost.playChalk', 50)->set('data.ghost.rivalMaxWindow', 100)->call('confirmSave')
            ->assertSet('problems', ['Ruh dueli: mükafatlar Qələbə ≥ Heç-heçə ≥ İştirak olmalıdır.', 'Ruh dueli: reytinq pəncərəsinin ən genişi başlanğıcdan kiçik ola bilməz.']);
        $this->assertNotSentToKiy('PUT', '/admin/config/economy');
    }

    public function test_new_players_and_tour_save_and_round_trip(): void
    {
        $this->fakeConfigs();
        $page = Livewire::test(ProgressionSettings::class)
            ->assertSet('data.newPlayers.matches', 3)->assertSet('data.newPlayers.botLevel', '0');
        $tour = $page->get('data.tour');
        $keys = array_keys($tour);
        $this->assertCount(6, $keys);
        $page->set('data.newPlayers.matches', 5)->set('data.newPlayers.botLevel', '1')
            ->set('data.tour.'.$keys[1].'.unlockStars', 7)->set('data.tour.'.$keys[5].'.chalk', 250)
            ->call('confirmSave')->assertHasNoErrors()->assertActionMounted('save')
            ->callMountedAction()->assertNotified('Saxlanıldı');

        $before = json_decode(self::real('progression'), true);
        $after = $this->sent('progression');
        $before['newPlayers']['matches'] = 5;
        $before['newPlayers']['botLevel'] = 1;
        $before['tour']['venues'][1]['unlockStars'] = 7;
        $before['tour']['venues'][5]['chalk'] = 250;
        // these sections exactly (comments, other venues, key order); the rest of the file is covered by the other tests
        $this->assertSame($before['newPlayers'], $after['newPlayers']);
        $this->assertSame($before['tour'], $after['tour']);
    }

    public function test_new_players_and_tour_reject_bad_values(): void
    {
        $this->fakeConfigs();
        $page = Livewire::test(ProgressionSettings::class);
        $keys = array_keys($page->get('data.tour'));
        $page->set('data.newPlayers.matches', 51)->set('data.newPlayers.botLevel', '7')->set('data.tour.'.$keys[2].'.unlockStars', 99)
            ->call('confirmSave')
            ->assertHasErrors(['data.newPlayers.matches', 'data.newPlayers.botLevel', 'data.tour.'.$keys[2].'.unlockStars'])
            ->assertActionNotMounted('save');
        $page = Livewire::test(ProgressionSettings::class);
        $keys = array_keys($page->get('data.tour'));
        $page->set('data.tour.'.$keys[0].'.unlockStars', 2)->set('data.tour.'.$keys[3].'.unlockStars', 5)->call('confirmSave')
            ->assertSet('problems', ['Bakı turu: birinci məkan 0 ulduzla açıq olmalıdır.', 'Bakı turu: məkanlar artan ulduz sayı ilə açılmalıdır (sonrakı məkan əvvəlkindən az ulduz istəyə bilməz).']);
        $this->assertNotSentToKiy('PUT', '/admin/config/progression');
    }
}
