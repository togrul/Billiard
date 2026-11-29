<?php

namespace Tests\Feature;

use App\Filament\Pages\ConfigEditor;
use App\Filament\Pages\LiveOpsEvents;
use Filament\Actions\Testing\TestAction;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

class LiveOpsTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->signIn();
    }

    public function test_event_windows_load_and_save_as_iso_utc(): void
    {
        $this->fakeKiy();
        $this->get('/admin/liveops/events')->assertOk()->assertSee('novruz_week')->assertSee('Gələcək');

        Livewire::test(LiveOpsEvents::class)
            ->assertSet('eventsData.events', fn ($rows) => array_values($rows)[0]['name'] === 'novruz_week' && array_values($rows)[0]['from'] === '2027-03-17 00:00:00')
            ->set('eventsData.events', [
                ['name' => 'novruz_week', 'from' => '2027-03-17 00:00:00', 'to' => '2027-03-25 12:00:00', 'countries' => 'az'],
                ['name' => 'new_year', 'from' => '2026-12-31 00:00:00', 'to' => '2027-01-02 00:00:00', 'countries' => ''],
            ])
            ->call('confirmSave')
            ->assertActionMounted('save')
            ->callMountedAction()
            ->assertNotified('Tədbir pəncərələri saxlanıldı');

        $this->assertSentToKiy('PUT', '/admin/liveops/events', fn (Request $r) => $r['events'] === [
            'novruz_week' => ['from' => '2027-03-17T00:00:00Z', 'to' => '2027-03-25T12:00:00Z', 'countries' => ['AZ']],
            'new_year' => ['from' => '2026-12-31T00:00:00Z', 'to' => '2027-01-02T00:00:00Z', 'countries' => []],
        ]);
    }

    public function test_event_window_validation(): void
    {
        $this->fakeKiy();
        Livewire::test(LiveOpsEvents::class)
            ->set('eventsData.events', [
                ['name' => 'Bad Name', 'from' => '2027-01-02 00:00:00', 'to' => '2027-01-01 00:00:00'],
                ['name' => 'dup', 'from' => '2027-01-01 00:00:00', 'to' => '2027-01-02 00:00:00'],
                ['name' => 'dup', 'from' => '2027-01-01 00:00:00', 'to' => '2027-01-02 00:00:00'],
                ['name' => 'land', 'from' => '2027-01-01 00:00:00', 'to' => '2027-01-02 00:00:00', 'countries' => 'Azerbaijan'],
            ])
            ->call('confirmSave')
            ->assertHasErrors()
            ->assertActionNotMounted('save');
        $this->assertNotSentToKiy('PUT', '/admin/liveops/events');
    }

    public function test_server_refusal_shows_the_reason(): void
    {
        $this->fakeKiy(['kiy.test/admin/liveops/events' => fn (Request $r) => $r->method() === 'PUT'
            ? Http::response(['error' => 'bundle bundle_xezer needs event novruz_week'], 400)
            : Http::response($this->liveopsFixture())]);
        Livewire::test(LiveOpsEvents::class)
            ->set('eventsData.events', [])
            ->call('confirmSave')
            ->callMountedAction()
            ->assertNotified('Admin API xətası')
            ->assertSee('bundle bundle_xezer needs event novruz_week');
    }

    public function test_config_editor_loads_files_and_history(): void
    {
        $this->fakeKiy();
        $this->get('/admin/liveops/config')->assertOk()
            ->assertSee('İqtisadiyyat (economy.json)')->assertSee('Kataloq (catalog.json)')
            ->assertSee('20261128T140000Z')
            ->assertSee('kiy-json', false);
        Livewire::test(ConfigEditor::class)->assertSet('json', "{\n  \"startChalk\": 400\n}\n")
            ->call('open', 'catalog')->assertSet('file', 'catalog')->assertSet('json', "{\n  \"items\": []\n}\n");
        $this->assertSentToKiy('GET', '/admin/config/catalog');
    }

    public function test_config_save_puts_the_text(): void
    {
        $this->fakeKiy(['kiy.test/admin/config/economy' => fn (Request $r) => $r->method() === 'PUT' ? Http::response(['ok' => true]) : Http::response($this->configFileFixture())]);
        Livewire::test(ConfigEditor::class)
            ->set('json', "{\n  \"startChalk\": 500\n}\n")
            ->callAction('save')
            ->assertNotified('İqtisadiyyat (economy.json) saxlanıldı');
        $this->assertSentToKiy('PUT', '/admin/config/economy', fn (Request $r) => $r['json'] === "{\n  \"startChalk\": 500\n}\n");
    }

    public function test_invalid_json_never_reaches_the_server(): void
    {
        $this->fakeKiy();
        Livewire::test(ConfigEditor::class)
            ->set('json', '{"startChalk": 500,}')
            ->callAction('save')
            ->assertNotified('JSON səhvdir')
            ->assertSee('JSON səhvdir');
        $this->assertNotSentToKiy('PUT', '/admin/config/economy');
    }

    public function test_server_validation_error_is_shown_verbatim(): void
    {
        $this->fakeKiy(['kiy.test/admin/config/economy' => fn (Request $r) => $r->method() === 'PUT'
            ? Http::response(['error' => 'economy: goldPacks[0].gold must be > 0'], 400)
            : Http::response($this->configFileFixture())]);
        Livewire::test(ConfigEditor::class)
            ->set('json', '{"goldPacks": [{"gold": 0}]}')
            ->callAction('save')
            ->assertNotified('Admin API xətası')
            ->assertSee('Server qəbul etmədi')
            ->assertSee('economy: goldPacks[0].gold must be &gt; 0', false)
            ->assertSet('json', '{"goldPacks": [{"gold": 0}]}');   // the edit is kept
    }

    public function test_restore_from_history(): void
    {
        $this->fakeKiy();
        Livewire::test(ConfigEditor::class)
            ->callAction(TestAction::make('restore')->arguments(['stamp' => '20261128T140000Z']))
            ->assertNotified('Bərpa edildi: 20261128T140000Z');
        $this->assertSentToKiy('POST', '/admin/config/economy/restore', fn (Request $r) => $r['stamp'] === '20261128T140000Z');
        $this->assertTrue(Livewire::test(ConfigEditor::class)->instance()->getAction('restore')->isConfirmationRequired());
    }

    public function test_liveops_pages_when_the_server_is_down(): void
    {
        $this->fakeKiyDown();
        $this->get('/admin/liveops/events')->assertOk()->assertSee('Tədbir pəncərələri yüklənmədi');
        $this->get('/admin/liveops/config')->assertOk()->assertSee('Konfiqurasiya yüklənmədi');
    }
}
