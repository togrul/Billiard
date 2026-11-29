<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Livewire\Attributes\Url;
use UnitEnum;

/**
 * Raw config files (economy, catalog, progression) through GET/PUT /admin/config/{name}.
 * The browser checks JSON syntax before save; the server then loads the file exactly as at start and answers 400 {error} if it would not.
 * Every save keeps the old file in history; restore puts one back.
 */
class ConfigEditor extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-code-bracket-square';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 41;

    protected static ?string $title = 'Konfiqurasiya';

    protected static ?string $slug = 'liveops/config';

    public function getSubheading(): ?string
    {
        return 'Oyun konfiqurasiya fayllarını xam JSON kimi redaktə edin (qabaqcıl). Mükafat, qızıl, Pass və turnirlər üçün formalı səhifələr daha rahatdır.';
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('economySettings')->label('Mükafatlar və qızıl')->icon('heroicon-o-banknotes')->color('gray')->url(fn () => EconomySettings::getUrl()),
            Action::make('progressionSettings')->label('İrəliləyiş və Pass')->icon('heroicon-o-arrow-trending-up')->color('gray')->url(fn () => ProgressionSettings::getUrl()),
            Action::make('tournamentSettings')->label('Turnirlər')->icon('heroicon-o-trophy')->color('gray')->url(fn () => TournamentSettings::getUrl()),
        ];
    }

    protected string $view = 'filament.pages.config-editor';

    public const LABELS = ['economy' => 'İqtisadiyyat (economy.json)', 'catalog' => 'Kataloq (catalog.json)', 'progression' => 'İrəliləyiş (progression.json)'];

    #[Url(as: 'file')]
    public string $file = 'economy';

    /** @var list<array{name: string, modifiedAt: string, size: int}> */
    public array $files = [];

    /** The file text being edited. */
    public string $json = '';

    /** What the server has, to show "unsaved changes". */
    public string $original = '';

    public ?string $modifiedAt = null;

    public array $history = [];

    public bool $loaded = false;

    /** The server's validation answer (400 {error}) from the last save. */
    public ?string $saveError = null;

    public function mount(): void
    {
        $this->files = $this->tryKiy(fn ($api) => $api->configFiles()['files'] ?? [], []);
        $names = array_column($this->files, 'name');
        if ($names !== [] && ! in_array($this->file, $names, true)) {
            $this->file = $names[0];
        }
        if ($this->apiError === null) {
            $this->open($this->file);
        }
    }

    public function reload(): void
    {
        $this->apiError = null;
        $this->mount();
    }

    public function open(string $name): void
    {
        $this->apiError = null;
        $this->saveError = null;
        $this->file = $name;
        $r = $this->tryKiy(fn ($api) => $api->configFile($name));
        $this->loaded = $r !== null;
        $this->json = $this->original = (string) ($r['json'] ?? '');
        $this->modifiedAt = $r['modifiedAt'] ?? null;
        $this->history = $r['history'] ?? [];
    }

    public function label(string $name): string
    {
        return self::LABELS[$name] ?? $name.'.json';
    }

    public function saveAction(): Action
    {
        return Action::make('save')
            ->label('Saxla')
            ->icon('heroicon-o-check')
            ->requiresConfirmation()
            ->modalHeading(fn () => $this->label($this->file).' — saxla')
            ->modalDescription('Server faylı başlanğıcdakı kimi yükləyib yoxlayır. Keçərlidirsə köhnə fayl tarixçəyə düşür və işləyən server dərhal yeni fayla keçir.')
            ->modalSubmitActionLabel('Saxla')
            ->action(function () {
                json_decode($this->json);
                if (json_last_error() !== JSON_ERROR_NONE) {
                    $this->saveError = 'JSON səhvdir: '.json_last_error_msg();
                    Notification::make()->title('JSON səhvdir')->body(json_last_error_msg())->danger()->send();

                    return;
                }
                try {
                    $this->kiy()->saveConfigFile($this->file, $this->json);
                } catch (KiyApiException $e) {
                    $this->saveError = $e->serverError ?? $e->getMessage();
                    static::notifyKiyError($e);

                    return;
                }
                Notification::make()->title($this->label($this->file).' saxlanıldı')->body('Server yeni fayla keçdi.')->success()->send();
                $this->open($this->file);
            });
    }

    public function restoreAction(): Action
    {
        return Action::make('restore')
            ->label('Bərpa et')
            ->icon('heroicon-o-arrow-uturn-left')
            ->color('gray')
            ->size('sm')
            ->link()
            ->requiresConfirmation()
            ->modalHeading(fn (array $arguments) => 'Bərpa et: '.($arguments['stamp'] ?? ''))
            ->modalDescription(fn () => 'İndiki '.$this->label($this->file).' tarixçəyə düşəcək, seçilmiş nüsxə işə düşəcək. Redaktordakı saxlanılmamış dəyişikliklər itəcək.')
            ->modalSubmitActionLabel('Bərpa et')
            ->action(function (array $arguments, Action $action) {
                $stamp = (string) ($arguments['stamp'] ?? '');
                if ($this->runKiy($action, fn ($api) => $api->restoreConfigFile($this->file, $stamp), 'Bərpa edildi: '.$stamp) !== null) {
                    $this->open($this->file);
                }
            });
    }
}
