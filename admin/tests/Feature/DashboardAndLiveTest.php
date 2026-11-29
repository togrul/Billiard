<?php

namespace Tests\Feature;

use App\Filament\Pages\Live;
use App\Filament\Widgets\LiveCounts;
use App\Filament\Widgets\RecentAudit;
use App\Filament\Widgets\SystemHealth;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Factory;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class DashboardAndLiveTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_dashboard_first_paint_needs_only_kpis_and_lists_lazy_widgets(): void
    {
        $this->fakeKiy();
        $this->get('/admin')->assertOk()->assertSee('İcmal')->assertSee('4,321')->assertSee('Aktiv VIP')->assertSee('321')->assertSeeLivewire(SystemHealth::class);

        $this->assertSentToKiy('GET', '/admin/kpis');
        $this->assertNotSentToKiy('GET', '/admin/system');
    }

    public function test_system_health_widget(): void
    {
        $this->fakeKiy();
        Livewire::test(SystemHealth::class)
            ->assertSee('1.4.2')->assertSee('sxem 10')
            ->assertSee('1 gün 2 saat 3 dəq')          // 93 784 s
            ->assertSee('8.9 MB')               // 9 378 839 bytes
            ->assertSee('açar yoxdur')          // google push off
            ->assertSee('/srv/kiy/config');
        $this->assertSentToKiy('GET', '/admin/system');
    }

    public function test_live_counts_and_recent_audit_widgets(): void
    {
        $this->fakeKiy();
        Livewire::test(LiveCounts::class)->assertSee('37')->assertSee('Aysel — Bot Nərgiz')->assertSeeHtml('wire:poll.5s');
        Livewire::test(RecentAudit::class)->assertSee('boss@kiy.test')->assertSee('POST /admin/players/p1/grant');
        $this->assertSentToKiy('GET', '/admin/live');
        $this->assertSentToKiy('GET', '/admin/audit', fn ($r) => $this->query($r)['page'] === '0');
    }

    public function test_dashboard_widgets_when_the_server_is_down_or_rejects_the_token(): void
    {
        $this->fakeKiyDown();
        Livewire::test(SystemHealth::class)->assertOk()->assertSee('Oyun serveri əlçatan deyil');
        Livewire::test(LiveCounts::class)->assertOk()->assertSee('Oyun serveri əlçatan deyil');
        Livewire::test(RecentAudit::class)->assertOk()->assertSee('Oyun serveri əlçatan deyil');

        Http::swap(new Factory);
        Http::fake(['kiy.test/*' => Http::response('', 401)]);
        $this->app->forgetScopedInstances();
        Livewire::test(SystemHealth::class)->assertSee('tokeni qəbul edilmədi');
    }

    public function test_live_page_shows_rooms_and_cups_and_polls(): void
    {
        $this->fakeKiy();
        $this->get('/admin/live')->assertOk()
            ->assertSeeHtml('wire:poll.3s')
            ->assertSee('Aysel')->assertSee('Bot Nərgiz')->assertSee('14 zərbə')
            ->assertSee('/admin/live/room-1')
            ->assertSee('Günün kuboku')->assertSee('Raund 2 / 3')->assertSee('5-ci yer');
    }

    public function test_live_page_errors_inline_without_a_notification_every_poll(): void
    {
        $this->fakeKiyDown();
        Livewire::test(Live::class)->assertOk()->assertSee('Canlı məlumat yüklənmədi')->assertNotNotified();
    }

    public function test_live_room_page_draws_through_the_proxy(): void
    {
        $this->fakeKiy();
        $this->get('/admin/live/room-1')->assertOk()
            ->assertSee('Otaq room-1')
            ->assertSeeHtml('kiyLive')
            ->assertSeeHtml('\\/admin\\/kiy\\/live\\/room-1');
        Http::assertNothingSent();   // the page itself does not call the API; the browser polls the proxy
    }
}
