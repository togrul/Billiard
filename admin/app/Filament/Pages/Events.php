<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Pages\Page;
use UnitEnum;

/** Event counts per day and name (GET /admin/events), as a day × event matrix. */
class Events extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-chart-bar';

    protected static string|UnitEnum|null $navigationGroup = 'Sistem';

    protected static ?int $navigationSort = 61;

    protected static ?string $title = 'Hadisələr';

    protected static ?string $navigationLabel = 'Analitika hadisələri';

    protected static ?string $slug = 'events';

    public function getSubheading(): ?string
    {
        return 'Analitika hadisələrinin günlük sayı.';
    }

    protected string $view = 'filament.pages.events';

    public int $days = 7;

    public function updatedDays(): void
    {
        $this->days = max(1, min(90, (int) $this->days));
    }

    /** @return array{days: list<string>, names: list<string>, counts: array<string, array<string, int>>, totals: array<string, int>} */
    public function matrix(): array
    {
        $rows = $this->tryKiy(fn ($api) => $api->events($this->days)['events'] ?? [], []);
        $counts = [];
        $totals = [];
        foreach ($rows as $r) {
            $counts[$r['name']][$r['day']] = (int) $r['count'];
            $totals[$r['name']] = ($totals[$r['name']] ?? 0) + (int) $r['count'];
        }
        arsort($totals);
        $days = array_values(array_unique(array_column($rows, 'day')));
        rsort($days);

        return ['days' => $days, 'names' => array_keys($totals), 'counts' => $counts, 'totals' => $totals];
    }
}
