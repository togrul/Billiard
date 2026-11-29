<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Pages\Page;
use Livewire\Attributes\Url;
use UnitEnum;

/**
 * "Həftənin zərbəsi" contest (GET/PUT /admin/weeklyshot, POST /admin/weeklyshot/preview): the week's puzzle, who solved
 * it in how many tries, the solve rate, the weeks before; and picking the puzzle of this (until tried) or next week.
 * A puzzle is the daily-shot generator's: any table's daily puzzle of a given day, or a new hard one. The kinds,
 * difficulty words and tables are the daily-shot page's (DailyShot::KINDS, DIFFICULTY, GAMES).
 */
class WeeklyShot extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-trophy';

    protected static string|UnitEnum|null $navigationGroup = 'Rəqabət';

    protected static ?int $navigationSort = 54;

    protected static ?string $title = 'Həftənin zərbəsi';

    protected static ?string $slug = 'weeklyshot';

    protected string $view = 'filament.pages.weeklyshot';

    public function getSubheading(): ?string
    {
        return 'Həftəlik çətin tapmaca yarışı (B.e. 00:00 – B. 23:59 Bakı vaxtı): cəhd limitsizdir, sıra ilk həllə qədər cəhd sayı, sonra həll vaxtı ilədir. Həftə bağlananda mükafatlar bir dəfə verilir.';
    }

    /** The week shown (its Monday); empty = this week. */
    #[Url(as: 'week')]
    public ?string $week = null;

    /** The pick form: which week, which table, and how the puzzle is made. */
    public string $pickWeek = 'next';

    public string $pickGame = '9ball';

    public string $pickMode = 'random';   // random | day | seed

    public ?string $pickDay = null;

    public ?int $pickSeed = null;

    /** The last preview (with the seed it used, so saving keeps exactly that puzzle). */
    public ?array $preview = null;

    private ?array $data = null;

    public const MODES = ['random' => 'Yeni çətin tapmaca', 'day' => 'Günün zərbəsindən (tarix)', 'seed' => 'Toxum nömrəsi'];

    public const SOURCES = ['auto' => 'Avtomatik', 'admin' => 'Admin (toxum)', 'admin_new' => 'Admin (yeni)', 'admin_daily' => 'Admin (günün zərbəsi)'];

    public function mount(): void
    {
        $this->pickDay = now('Asia/Baku')->toDateString();
    }

    public function updatedWeek(): void
    {
        $this->data = null;
    }

    public function updated(string $name): void
    {
        if (str_starts_with($name, 'pick')) {
            $this->preview = null;   // a changed pick needs a new preview before it can be saved
        }
    }

    public function data(): array
    {
        if ($this->data === null) {
            $this->apiError = null;
            $this->data = $this->tryKiy(fn ($api) => $api->weeklyShot($this->week ?: null), []);
        }

        return $this->data;
    }

    /** What the form asks the server for. */
    protected function pick(): array
    {
        $pick = ['game' => $this->pickGame];
        if ($this->preview !== null) {
            return $pick + ['seed' => (int) $this->preview['seed']];
        }

        return match ($this->pickMode) {
            'day' => $pick + ['day' => (string) $this->pickDay],
            'seed' => $pick + ['seed' => (int) $this->pickSeed],
            default => $pick + ['random' => true],
        };
    }

    public function previewPick(): void
    {
        $this->preview = null;
        $this->preview = $this->tryKiy(fn ($api) => $api->previewWeeklyShot($this->pick()));
    }

    /** The Monday the form's week means. */
    public function pickMonday(): ?string
    {
        $d = $this->data();

        return $this->pickWeek === 'current' ? ($d['current'] ?? null) : ($d['next'] ?? null);
    }

    public function saveAction(): Action
    {
        return Action::make('save')
            ->label('Bu tapmacanı təyin et')
            ->icon('heroicon-o-check')
            ->disabled(fn () => $this->preview === null)
            ->requiresConfirmation()
            ->modalHeading(fn () => 'Həftənin zərbəsi: '.($this->pickMonday() ?? ''))
            ->modalDescription('Bu həftənin tapmacası yalnız heç kim cəhd etməyibsə dəyişir. Oyunçular yeni tapmacanı növbəti açılışda görür.')
            ->modalSubmitActionLabel('Təyin et')
            ->action(function (Action $action) {
                $pick = $this->pick() + ['week' => (string) $this->pickMonday()];
                if ($this->runKiy($action, fn ($api) => $api->setWeeklyShot($pick), 'Həftənin tapmacası təyin olundu.') !== null) {
                    $this->preview = null;
                    $this->data = null;
                }
            });
    }

    public function rows(): array
    {
        return $this->data()['top'] ?? [];
    }

    public function weeks(): array
    {
        return $this->data()['weeks'] ?? [];
    }
}
