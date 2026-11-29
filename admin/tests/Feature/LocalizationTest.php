<?php

namespace Tests\Feature;

use App\Filament\Pages\ItemStudio;
use App\Services\KiyApi;
use App\Services\KiyApiException;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Facades\Http;
use Livewire\Livewire;
use Tests\Concerns\FakesKiyApi;
use Tests\TestCase;

/**
 * The panel speaks Azerbaijani everywhere: Laravel's validation messages (lang/az), Filament's own texts (its az files
 * plus the lines they lack, in lang/vendor) and the Admin API's refusals.
 */
class LocalizationTest extends TestCase
{
    use FakesKiyApi;
    use RefreshDatabase;

    public function test_the_app_runs_in_azerbaijani_with_english_as_the_fallback(): void
    {
        $this->assertSame('az', app()->getLocale());
        $this->assertSame('en', config('app.fallback_locale'));
        $this->assertSame('«:Attribute» üçün seçilən dəyər yanlışdır.', __('validation.in'));
        $this->assertSame('E-poçt və ya şifrə yanlışdır.', __('auth.failed'));
    }

    public function test_an_invalid_sale_choice_in_the_item_studio_is_explained_in_azerbaijani(): void
    {
        $this->signIn();
        $this->fakeKiy();
        Livewire::test(ItemStudio::class)
            ->set('data.type', 'cue')->set('data.name', 'Novruz kiyi')
            ->set('data.sale', 'auction')
            ->call('saveItem')
            ->assertHasErrors(['data.sale' => '«Oyunçu bunu necə əldə edir?» üçün seçilən dəyər yanlışdır.']);
        $this->assertNotSentToKiy('PUT', '/admin/catalog/items/cue_novruz_kiyi');
    }

    public function test_required_and_range_messages_name_the_field_in_azerbaijani(): void
    {
        $this->signIn();
        $this->fakeKiy();
        Livewire::test(ItemStudio::class)
            ->set('data.type', 'cue')->set('data.name', '')->set('data.sale', 'shop_gold')->set('data.price', 0)
            ->call('saveItem')
            ->assertHasErrors([
                'data.name' => '«Adı» sahəsi doldurulmalıdır.',
                'data.price' => '«Qiymət (qızıl)» sahəsinin dəyəri ən azı 1 olmalıdır.',
            ]);
    }

    public function test_filament_texts_load_in_azerbaijani_including_the_lines_its_az_files_lack(): void
    {
        // from Filament's own az files
        $this->assertNotSame('Sign in', __('filament-panels::auth/pages/login.form.actions.authenticate.label'));
        // added in lang/vendor, merged over Filament's az files
        $this->assertSame('Variant yoxdur.', __('filament-forms::components.select.no_options_message'));
        $this->assertSame('Tamamlanıb', __('filament-schemas::components.wizard.header.step.statuses.completed'));
        $this->assertSame('Yüklənir...', __('filament-tables::table.loading'));
        $this->assertSame('Yüklənir...', __('filament::loading.label'));

        $this->get('/admin/login')->assertOk()->assertDontSee('Sign in');
    }

    public function test_admin_api_refusals_read_in_azerbaijani(): void
    {
        $this->signIn();
        Http::fake([
            'kiy.test/admin/push' => Http::response(['error' => 'title ≤ 80, body ≤ 300'], 400),
            'kiy.test/admin/liveops/events' => Http::response(['error' => 'bad window: novruz_week'], 400),
        ]);
        $api = app(KiyApi::class);

        try {
            $api->push(str_repeat('x', 90), 'b');
            $this->fail('expected a refusal');
        } catch (KiyApiException $e) {
            $this->assertSame('Başlıq ən çoxu 80, mətn ən çoxu 300 simvol ola bilər.', $e->getMessage());
            $this->assertSame('title ≤ 80, body ≤ 300', $e->serverError);
        }

        try {
            $api->saveLiveopsEvents(['novruz_week' => ['from' => '2027-03-24T00:00:00Z', 'to' => '2027-03-17T00:00:00Z']]);
            $this->fail('expected a refusal');
        } catch (KiyApiException $e) {
            $this->assertStringStartsWith('Tədbirin vaxtı yanlışdır', $e->getMessage());
            $this->assertStringEndsWith(': novruz_week', $e->getMessage());
            // the inline error box shows the known refusal in Azerbaijani too ...
            $this->assertSame($e->getMessage(), $e->detail());
        }

        // ... and a config check's own text (which the panel cannot know) as the server wrote it
        $raw = new KiyApiException('Yanlış sorğu: events.novruz: bundle_x needs a window', 400, serverError: 'events.novruz: bundle_x needs a window');
        $this->assertSame('events.novruz: bundle_x needs a window', $raw->detail());
    }
}
