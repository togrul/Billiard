<?php

namespace Tests\Feature;

use App\Filament\Pages\Audit;
use App\Filament\Pages\Clubs;
use App\Filament\Pages\ClubView;
use App\Filament\Pages\DailyShot;
use App\Filament\Pages\GrandPrix;
use App\Filament\Pages\Leaderboard;
use App\Filament\Pages\Push;
use App\Filament\Pages\Season;
use App\Filament\Widgets\DailyShotChart;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class CompetitionClubsPushAuditTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_leaderboard_with_country_filter(): void
    {
        $this->fakeKiy();
        $this->get('/admin/leaderboard')->assertOk()->assertSee('Aysel')->assertSee('Bakı, AZ')->assertSee('20 / 9');
        Livewire::test(Leaderboard::class)->filterTable('country', ['country' => 'AZ']);
        $this->assertSentToKiy('GET', '/admin/leaderboard', fn (Request $r) => ($this->query($r)['country'] ?? null) === 'AZ');
    }

    public function test_grand_prix_weekend_selector(): void
    {
        $this->fakeKiy();
        $this->get('/admin/grandprix')->assertOk()
            ->assertSee('2026-11-27 (indiki)')->assertSee('2026-11-20')
            ->assertSee('480')->assertSee('Ödənməyib')->assertSee('2 / 16');
        $this->assertSentToKiy('GET', '/admin/grandprix', fn (Request $r) => $this->query($r) === []);

        Livewire::test(GrandPrix::class)->set('weekend', '2026-11-20');
        $this->assertSentToKiy('GET', '/admin/grandprix', fn (Request $r) => ($this->query($r)['weekend'] ?? null) === '2026-11-20');
    }

    public function test_season_and_trophies(): void
    {
        $this->fakeKiy();
        $this->get('/admin/season')->assertOk()
            ->assertSee('Xəzər gecəsi')->assertSee('2 gün 0 saat 11 dəq')->assertSee('25.0%')
            ->assertSee('Günün kuboku')->assertSee('1-ci');
        Livewire::test(Season::class)->call('gotoPage', 2);
        $this->assertSentToKiy('GET', '/admin/trophies', fn (Request $r) => $this->query($r)['page'] === '1');
    }

    public function test_daily_shot_chart_and_table(): void
    {
        $this->fakeKiy();
        $this->get('/admin/dailyshot')->assertOk()->assertSee('40.0%')->assertSee('2.4')->assertSeeLivewire(DailyShotChart::class)
            ->assertSee('Bugünkü tapmacalar')->assertSee('Svoyak: vurulan daş özü düşür')->assertSee('Snukerdən çıx')
            ->assertSee('7 / 39 zərbə')->assertSee('12 / 30');
        Livewire::test(DailyShot::class)->set('days', 30);
        $this->assertSentToKiy('GET', '/admin/dailyshot', fn (Request $r) => $this->query($r)['days'] === '30');
        Livewire::test(DailyShotChart::class, ['days' => 7])->assertOk();
        $this->assertSentToKiy('GET', '/admin/dailyshot', fn (Request $r) => $this->query($r)['days'] === '7');
    }

    public function test_clubs_list_search_and_detail(): void
    {
        $this->fakeKiy();
        $this->get('/admin/clubs')->assertOk()->assertSee('Kiy Ustaları')->assertSee('PQXQUN')->assertSee('/admin/clubs/1');
        Livewire::test(Clubs::class)->searchTable('kiy');
        $this->assertSentToKiy('GET', '/admin/clubs', fn (Request $r) => $this->query($r)['q'] === 'kiy');

        $this->get('/admin/clubs/1')->assertOk()->assertSee('Rauf')->assertSee('sahib');
        $this->get('/admin/clubs/99')->assertOk()->assertSee('Klub tapılmadı');
    }

    public function test_remove_member_and_close_club(): void
    {
        $this->fakeKiy();
        Livewire::test(ClubView::class, ['id' => '1'])
            ->callAction(TestAction::make('removeMember')->arguments(['player' => 'p2', 'name' => 'Rauf']))
            ->assertNotified('Üzv klubdan çıxarıldı.');
        $this->assertSentToKiy('DELETE', '/admin/clubs/1/members/p2');

        Livewire::test(ClubView::class, ['id' => '1'])
            ->callAction('close')
            ->assertNotified('Klub bağlandı.')
            ->assertRedirect(Clubs::getUrl());
        $this->assertSentToKiy('DELETE', '/admin/clubs/1');

        $page = Livewire::test(ClubView::class, ['id' => '1'])->instance();
        $this->assertTrue($page->getAction('close')->isConfirmationRequired());
        $this->assertTrue($page->getAction('removeMember')->isConfirmationRequired());
    }

    public function test_close_club_failure_stays_on_the_page(): void
    {
        $this->fakeKiy(['kiy.test/admin/clubs/1' => fn (Request $r) => $r->method() === 'DELETE' ? Http::response('', 500) : Http::response($this->clubFixture())]);
        Livewire::test(ClubView::class, ['id' => '1'])->callAction('close')->assertNotified('Admin API xətası')->assertNoRedirect();
    }

    public function test_push_preview_counts_the_segment(): void
    {
        $this->fakeKiy();
        Livewire::test(Push::class)
            ->fillForm(['title' => 'T', 'body' => 'B', 'playerId' => '', 'country' => 'az', 'minRating' => '1000', 'maxRating' => '', 'inactiveDays' => '7'], 'pushForm')
            ->call('previewAudience')
            ->assertSee('120 oyunçu')->assertSee('80 nəfərin cihazı var')->assertSee('95 cihaz')
            ->assertSee('ölkə AZ');
        $this->assertSentToKiy('POST', '/admin/push/preview', fn (Request $r) => $r->data() === ['segment' => ['country' => 'AZ', 'minRating' => 1000, 'inactiveDays' => 7]]);
    }

    public function test_push_send_confirms_with_the_count_then_sends_the_segment(): void
    {
        $this->fakeKiy();
        Livewire::test(Push::class)
            ->fillForm(['title' => 'Qayıt!', 'body' => 'Səni gözləyirik', 'playerId' => '', 'country' => '', 'minRating' => '', 'maxRating' => '', 'inactiveDays' => '14'], 'pushForm')
            ->call('confirmSend')
            ->assertActionMounted('sendPush')
            ->callMountedAction()
            ->assertNotified('Göndərildi: 95 cihaz')
            ->assertSee('14+ gün gəlməyənlər');
        $this->assertSentToKiy('POST', '/admin/push/preview');
        $this->assertSentToKiy('POST', '/admin/push', fn (Request $r) => $r->data() === ['title' => 'Qayıt!', 'body' => 'Səni gözləyirik', 'segment' => ['inactiveDays' => 14]]);
    }

    public function test_push_to_one_player_ignores_the_segment_and_validates_rating_range(): void
    {
        $this->fakeKiy();
        Livewire::test(Push::class)
            ->fillForm(['title' => 'T', 'body' => 'B', 'playerId' => 'p1'], 'pushForm')
            ->call('send');
        $this->assertSentToKiy('POST', '/admin/push', fn (Request $r) => $r->data() === ['title' => 'T', 'body' => 'B', 'playerId' => 'p1']);

        Livewire::test(Push::class)
            ->fillForm(['title' => 'T', 'body' => 'B', 'playerId' => '', 'minRating' => '1500', 'maxRating' => '1000'], 'pushForm')
            ->call('confirmSend')
            ->assertHasFormErrors(['maxRating'], 'pushForm');
    }

    public function test_audit_log_pages(): void
    {
        $this->fakeKiy();
        $this->get('/admin/audit')->assertOk()->assertSee('boss@kiy.test')->assertSee('POST /admin/players/p1/grant');
        Livewire::test(Audit::class)->call('gotoPage', 3);
        $this->assertSentToKiy('GET', '/admin/audit', fn (Request $r) => $this->query($r)['page'] === '2');
    }
}
