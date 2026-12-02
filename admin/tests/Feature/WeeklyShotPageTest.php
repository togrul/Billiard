<?php

namespace Tests\Feature;

use App\Filament\Pages\WeeklyShot;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/** "Həftənin zərbəsi" contest page: results and solve rate, previewing and setting a week's puzzle. */
class WeeklyShotPageTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_results_solve_rate_and_weeks(): void
    {
        $this->fakeKiy();
        $this->get('/admin/weeklyshot')->assertOk()
            ->assertSee('Həftənin zərbəsi')->assertSee('Aysel')->assertSee('frame_tacli')
            ->assertSee('15.0%')->assertSee('5.1')                 // 12 of 80 solved; 410 tries / 80 players
            ->assertSee('Kombinasiya: ən kiçikdən 9-a')->assertSee('7 / 39 zərbə işləyir')
            ->assertSee('2026-11-16')->assertSee('25.0%')          // the week before: 16 of 64
            ->assertSee('Tapmacanın düzülüşü', false);
        $this->assertSentToKiy('GET', '/admin/weeklyshot', fn (Request $r) => $this->query($r) === []);

        Livewire::test(WeeklyShot::class)->set('week', '2026-11-16');
        $this->assertSentToKiy('GET', '/admin/weeklyshot', fn (Request $r) => ($this->query($r)['week'] ?? null) === '2026-11-16');
    }

    public function test_preview_then_set_next_weeks_puzzle_with_the_previewed_seed(): void
    {
        $this->fakeKiy();
        Livewire::test(WeeklyShot::class)
            ->assertActionDisabled('save')
            ->set('pickGame', 'snooker')
            ->set('pickMode', 'day')
            ->set('pickDay', '2026-11-28')
            ->call('previewPick')
            ->assertSee('Snukerdən çıx')
            ->assertActionEnabled('save')
            ->callAction('save');
        $this->assertSentToKiy('POST', '/admin/weeklyshot/preview', fn (Request $r) => $r->data() === ['game' => 'snooker', 'day' => '2026-11-28']);
        $this->assertSentToKiy('PUT', '/admin/weeklyshot', fn (Request $r) => $r->data() === ['game' => 'snooker', 'seed' => 150004, 'week' => '2026-11-30']);
    }
}
