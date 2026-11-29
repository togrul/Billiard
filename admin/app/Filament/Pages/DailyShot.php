<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Pages\Page;
use UnitEnum;

/** Daily shot puzzle stats (GET /admin/dailyshot?days=). */
class DailyShot extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-viewfinder-circle';

    protected static string|UnitEnum|null $navigationGroup = 'Rəqabət';

    protected static ?int $navigationSort = 53;

    protected static ?string $title = 'Günün zərbəsi';

    protected static ?string $slug = 'dailyshot';

    public function getSubheading(): ?string
    {
        return 'Günün zərbəsi: hər stolun gündəlik tapmacası və nəticələri.';
    }

    protected string $view = 'filament.pages.dailyshot';

    public int $days = 14;

    public function updatedDays(): void
    {
        $this->data = null;
        $this->days = max(1, min(90, (int) $this->days));
    }

    /** The tables in the order the game shows them. */
    public const GAMES = ['8ball', '9ball', 'pyramid', 'snooker'];

    /** What each kind of puzzle asks, in the panel's words. */
    public const KINDS = [
        'pot' => 'Daşı luzaya sal',
        'combination' => 'Kombinasiya: ən kiçikdən 9-a',
        'carom' => 'Karambol: ən kiçikdən sürüşüb 9-a',
        'called_pocket' => 'Sifarişli luza',
        'svoyak' => 'Svoyak: vurulan daş özü düşür',
        'red' => 'Qırmızını sal',
        'colour' => 'Növbəti rəngini sal',
        'escape' => 'Snukerdən çıx',
    ];

    public const DIFFICULTY = [1 => 'Asan', 2 => 'Orta', 3 => 'Çətin'];

    private ?array $data = null;

    /** One call per render: the days and today's puzzles. */
    public function data(): array
    {
        if ($this->data === null) {
            $this->apiError = null;
            $this->data = $this->tryKiy(fn ($api) => $api->dailyShot($this->days), []);
        }

        return $this->data;
    }

    public function rows(): array
    {
        $rows = $this->data()['days'] ?? [];
        usort($rows, fn ($a, $b) => strcmp((string) $b['day'], (string) $a['day']));

        return $rows;
    }

    /** Today's puzzle on each table (kind, how many of the searched shots work, difficulty, tries, chalk, time to make). */
    public function puzzles(): array
    {
        return $this->data()['puzzles'] ?? [];
    }
}
