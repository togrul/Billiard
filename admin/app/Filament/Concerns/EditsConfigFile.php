<?php

namespace App\Filament\Concerns;

use App\Filament\Pages\ConfigEditor;
use App\Services\KiyApiException;
use App\Support\ConfigJson;
use App\Support\SettingsForms;
use Filament\Actions\Action;
use Filament\Notifications\Notification;
use Illuminate\Support\HtmlString;

/**
 * A settings page over one config file (GET/PUT /admin/config/{name}): the page turns the file into form state and back;
 * everything it does not show is kept as it was. Saving: the form's own rules, then the page's cross-field checks (in
 * Azerbaijani, before anything is sent), then a confirmation that lists what changes, then the whole file goes back to
 * the server, which checks it once more and answers 400 {error} (shown on the page) when it would not run.
 * The form is applied to the file as it is on the server at that moment, so a price changed meanwhile in the catalog is
 * kept; only a change to one of this page's own fields since the page opened stops the save.
 */
trait EditsConfigFile
{
    use CallsKiyApi;

    public ?array $data = [];

    public bool $loaded = false;

    /** The file text the form was filled from. */
    public string $sourceJson = '';

    public ?string $modifiedAt = null;

    /** The server's answer to the last refused save. */
    public ?string $saveError = null;

    /** @var list<string> what the page's own checks found */
    public array $problems = [];

    /** The file text waiting for the confirmation. */
    public ?string $pending = null;

    /** @var list<string> */
    public array $changes = [];

    /** economy | progression */
    abstract public static function configName(): string;

    /** The file → the form state. Must cope with a file missing whole sections. */
    abstract protected function toForm(array $json): array;

    /** The form state applied to the file; keys the page does not own stay as they are. */
    abstract protected function fromForm(array $state, array $json): array;

    /**
     * Checks across fields that the form's rules cannot see (lists in order, a place past the cup size, ...).
     *
     * @return list<string>
     */
    protected function problemsOf(array $state): array
    {
        return [];
    }

    /** Anything else the page needs before filling the form (the catalog for the item pickers is loaded lazily). */
    protected function beforeFill(array $json): void {}

    public function mount(): void
    {
        $this->load();
    }

    public function load(): void
    {
        $this->apiError = null;
        $this->saveError = null;
        $this->problems = [];
        $r = $this->tryKiy(fn ($api) => $api->configFile(static::configName()));
        if ($r === null) {
            $this->loaded = false;

            return;
        }
        try {
            $json = ConfigJson::decode((string) ($r['json'] ?? ''));
        } catch (\JsonException $e) {
            $this->loaded = false;
            $this->apiError = static::configName().'.json JSON kimi oxunmadı ('.$e->getMessage().'). Qabaqcıl redaktorda düzəldin.';

            return;
        }
        $this->sourceJson = (string) $r['json'];
        $this->modifiedAt = $r['modifiedAt'] ?? null;
        $this->loaded = true;
        $this->itemsInUse = self::itemsIn($json);
        $this->beforeFill($json);
        $this->form->fill($this->toForm($json));
    }

    public function advancedUrl(): string
    {
        return ConfigEditor::getUrl(['file' => static::configName()]);
    }

    /** "Yoxla və saxla": validates, checks, shows what changes and asks. */
    public function confirmSave(): void
    {
        $this->saveError = null;
        $state = $this->form->getState();
        $this->problems = $this->problemsOf($state);
        if ($this->problems !== []) {
            Notification::make()->danger()->title('Saxlanmadı: '.count($this->problems).' problem')->body($this->problems[0])->send();

            return;
        }
        $before = ConfigJson::decode($this->sourceJson);
        $after = $this->fromForm($state, $before);
        $this->changes = ConfigJson::changes($before, $after);
        if ($this->changes === []) {
            Notification::make()->info()->title('Dəyişiklik yoxdur')->body('Serverdəki fayl artıq belədir.')->send();

            return;
        }
        $this->pending = ConfigJson::encode($after);
        $this->mountAction('save');
    }

    public function saveAction(): Action
    {
        return Action::make('save')
            ->requiresConfirmation()
            ->modalIcon('heroicon-o-cloud-arrow-up')
            ->modalHeading(fn () => count($this->changes).' dəyişiklik oyuna göndərilsin?')
            ->modalDescription(fn () => new HtmlString(view('filament.pages.partials.settings.changes', ['changes' => $this->changes])->render()))
            ->modalSubmitActionLabel('Saxla və tətbiq et')
            ->action(fn () => $this->save());
    }

    protected function save(): void
    {
        $state = $this->form->getState();
        try {
            // apply onto the file as it is now: a price saved from the catalog meanwhile is kept
            $now = $this->kiy()->configFileNow(static::configName());
            $fresh = ConfigJson::decode((string) ($now['json'] ?? ''));
            $original = ConfigJson::decode($this->sourceJson);
            if (json_encode($this->toForm($fresh)) !== json_encode($this->toForm($original))) {
                $this->saveError = 'Bu səhifədəki ayarlar siz açandan sonra başqa yerdə dəyişdirilib. Səhifəni yeniləyin (dəyişiklikləriniz itəcək) və yenidən edin.';
                Notification::make()->danger()->title('Saxlanmadı: fayl dəyişib')->body($this->saveError)->send();

                return;
            }
            $this->kiy()->saveConfigFile(static::configName(), ConfigJson::encode($this->fromForm($state, $fresh)));
        } catch (KiyApiException $e) {
            $this->saveError = $e->serverError ?? $e->getMessage();
            static::notifyKiyError($e);

            return;
        } catch (\JsonException $e) {
            $this->saveError = 'Serverdəki fayl JSON kimi oxunmadı: '.$e->getMessage();

            return;
        }
        $this->pending = null;
        Notification::make()->success()->title('Saxlanıldı')
            ->body('Server yeni ayarlara keçdi; köhnə fayl tarixçədədir (qabaqcıl redaktordan bərpa etmək olar). Onlayn telefonlar yeniliyi dərhal alır.')
            ->send();
        $this->load();
    }

    // ---------------------------------------------------------------- catalog items for the pickers and previews

    /** @var list<string> item ids the file names, so a picker can show one the catalog no longer has */
    public array $itemsInUse = [];

    /** @return list<array> /admin/catalog items (quietly empty when the catalog cannot be read: the pickers then only offer what is in use) */
    public function catalogItems(): array
    {
        return once(fn () => $this->tryKiy(fn ($api) => $api->catalog()['items'] ?? [], [], notify: false) ?? []);
    }

    public function itemOptions(): array
    {
        return once(fn () => SettingsForms::itemOptions($this->catalogItems(), $this->itemsInUse));
    }

    /** @return array{name: string, rarity: string} */
    public function itemInfo(?string $id): array
    {
        $map = once(fn () => collect($this->catalogItems())->keyBy('id')->all());

        return ['name' => $map[$id]['name'] ?? (string) $id, 'rarity' => $map[$id]['rarity'] ?? 'common'];
    }

    /** Every "item" value in the file. */
    protected static function itemsIn(mixed $v): array
    {
        $out = [];
        if (is_array($v)) {
            foreach ($v as $k => $x) {
                if ($k === 'item' && is_string($x)) {
                    $out[] = $x;
                } else {
                    array_push($out, ...self::itemsIn($x));
                }
            }
        }

        return array_values(array_unique($out));
    }

    // ---------------------------------------------------------------- small helpers for the pages

    protected static function int(mixed $v): int
    {
        return (int) round((float) ($v ?? 0));
    }

    /** @return list<array> */
    protected static function rows(mixed $v): array
    {
        return array_values(is_array($v) ? $v : []);
    }
}
