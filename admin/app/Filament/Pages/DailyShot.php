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
        return 'Günün zərbəsi üzrə nəticələr.';
    }

    protected string $view = 'filament.pages.dailyshot';

    public int $days = 14;

    public function updatedDays(): void
    {
        $this->days = max(1, min(90, (int) $this->days));
    }

    public function rows(): array
    {
        $this->apiError = null;
        $rows = $this->tryKiy(fn ($api) => $api->dailyShot($this->days)['days'] ?? [], []);
        usort($rows, fn ($a, $b) => strcmp((string) $b['day'], (string) $a['day']));

        return $rows;
    }
}
