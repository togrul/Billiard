<?php

namespace Tests\Feature;

use App\Filament\Pages\ClubView;
use App\Filament\Pages\PlayerView;
use App\Filament\Widgets\InsightCards;
use App\Support\Bui;
use Filament\Notifications\Livewire\Notifications;
use Filament\Notifications\Notification;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Livewire\Livewire;
use Livewire\Mechanisms\ExtendBlade\ExtendBlade;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/** The Beautiful UI port: confirmation cards, the Sonner notification bridge, the insight cards and the panel assets. */
class BeautifulUiTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_panel_loads_the_bui_styles_and_scripts(): void
    {
        $this->fakeKiy();
        $this->get('/admin')->assertOk()
            ->assertSee('css/kiy-bui.css?v=', false)
            ->assertSee('js/kiy/bui.js?v=', false)
            ->assertSee('fi-body-has-sidebar-collapsible-on-desktop', false);
    }

    public function test_danger_confirmation_renders_as_a_card_and_still_submits(): void
    {
        $this->fakeKiy();
        $page = Livewire::test(ClubView::class, ['id' => '1'])->mountAction('close');
        $modal = $this->modalHtml($page);
        $this->assertStringContainsString('data-bui-confirm="danger"', $modal);
        $this->assertStringContainsString('role="alertdialog"', $modal);
        $this->assertStringContainsString('<span class="bui-chip-name">Kiy Ustaları</span>', $modal);
        $this->assertStringContainsString('<span class="bui-pill bui-pill-red">Bu geri qaytarılmır</span>', $modal);
        $this->assertStringContainsString('Təhlükəli əməliyyat', $modal);
        $this->assertStringContainsString('wire:submit.prevent="callMountedAction"', $modal);
        $this->assertStringNotContainsString('fi-modal-icon-bg', $modal);
        $page->callMountedAction()->assertNotified('Klub bağlandı.');
        $this->assertSentToKiy('DELETE', '/admin/clubs/1');
    }

    public function test_confirmation_with_a_form_keeps_its_fields_and_submits_them(): void
    {
        $this->fakeKiy();
        $page = Livewire::test(PlayerView::class, ['id' => 'p1'])->mountAction('setRating');
        $modal = $this->modalHtml($page);
        $this->assertStringContainsString('data-bui-confirm="review"', $modal);
        $this->assertStringContainsString('<span class="bui-pill bui-pill-neutral">0–4000</span>', $modal);
        $this->assertStringContainsString('Təsdiq gözləyir', $modal);
        $this->assertStringContainsString('Reytinq', $modal);
        $page->setActionData(['rating' => 1600, 'reason' => 'düzəliş'])
            ->callMountedAction()
            ->assertHasNoActionErrors();
        $this->assertSentToKiy('POST', '/admin/players/p1/rating', fn (Request $r) => (int) $r['rating'] === 1600);
    }

    /** Livewire's test HTML leaves out the action modals; render the mounted action's modal the way the page does. */
    private function modalHtml($page): string
    {
        $blade = app(ExtendBlade::class);
        $blade->startLivewireRendering($page->instance());
        try {
            return $page->instance()->getMountedAction()->toModalHtmlable()->toHtml();
        } finally {
            $blade->endLivewireRendering();
        }
    }

    public function test_bui_markup_helpers_escape_text(): void
    {
        $heading = (string) Bui::heading('Klubu bağla: <b>Qartallar</b>');
        $this->assertStringContainsString('<span class="bui-title-lead">Klubu bağla</span>', $heading);
        $this->assertStringContainsString('&lt;b&gt;Qartallar&lt;/b&gt;', $heading);
        $this->assertSame('Oyunçunu blokla', Bui::heading('Oyunçunu blokla'));

        $desc = (string) Bui::description('Ad 2–16 simvol olmalıdır <i>; economy.json dəyişir.');
        $this->assertStringContainsString('<span class="bui-pill bui-pill-neutral">2–16 simvol</span>', $desc);
        $this->assertStringContainsString('<span class="bui-pill bui-pill-accent">economy.json</span>', $desc);
        $this->assertStringContainsString('&lt;i&gt;', $desc);
        $this->assertSame('Heç bir rəqəm yoxdur.', Bui::description('Heç bir rəqəm yoxdur.'));
    }

    public function test_notifications_render_as_hidden_sonner_data_nodes(): void
    {
        $sent = Notification::make()->title('Saxlanıldı')->body('Server <b>yeni</b> fayla keçdi.<script>alert(1)</script>')->success()->toArray();

        Livewire::test(Notifications::class)
            ->dispatch('notificationSent', notification: $sent)
            ->assertSeeHtml('data-kiy-toast=')
            ->assertSeeHtml('kiy-no-bridge')
            ->assertDontSeeHtml('fi-no-notification-title')
            ->assertDontSeeHtml('<script>alert(1)</script>')
            ->assertSee('Saxlanıldı');
    }

    public function test_insight_cards_page_the_kpis(): void
    {
        $this->fakeKiy();
        Livewire::test(InsightCards::class)
            ->assertSee('Müşahidələr')
            ->assertSeeHtml('buiInsights')
            ->assertSee('DAU')->assertSee('Yeni oyunçular')
            ->assertSee('4 321')
            ->assertSee('Gəlir')->assertSee('$123.45 gəlir')
            ->assertSee('Oyun növləri');
        $this->assertSentToKiy('GET', '/admin/kpis');
    }

    public function test_insight_cards_when_the_server_is_down(): void
    {
        $this->fakeKiyDown();
        Livewire::test(InsightCards::class)->assertOk()->assertSee('Oyun serveri əlçatan deyil');
    }
}
