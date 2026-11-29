<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use Filament\Widgets\ChartWidget;

/** Daily shot puzzle per day (GET /admin/dailyshot): players, attempts, solved. */
class DailyShotChart extends ChartWidget
{
    use CallsKiyApi;

    protected static bool $isLazy = false;

    protected static bool $isDiscovered = false;

    protected ?string $heading = 'Günün zərbəsi';

    protected ?string $pollingInterval = null;

    protected ?string $maxHeight = '300px';

    protected int|string|array $columnSpan = 'full';

    public int $days = 14;

    public function getDescription(): ?string
    {
        return 'son '.$this->days.' gün';
    }

    protected function getData(): array
    {
        $rows = $this->tryKiy(fn ($api) => $api->dailyShot($this->days)['days'] ?? [], [], notify: false);

        return [
            'datasets' => [
                ['label' => 'Oyunçu', 'data' => array_column($rows, 'players'), 'backgroundColor' => 'rgba(39,93,245,0.18)', 'borderRadius' => 4, 'order' => 2],
                ['label' => 'Cəhd', 'data' => array_column($rows, 'attempts'), 'backgroundColor' => 'rgba(113,123,158,0.35)', 'borderRadius' => 4, 'order' => 3],
                ['label' => 'Həll edildi', 'data' => array_column($rows, 'solved'), 'type' => 'line', 'borderColor' => '#275df5', 'backgroundColor' => '#275df5', 'tension' => 0.3, 'order' => 1],
            ],
            'labels' => array_map(fn ($d) => substr((string) $d, 5), array_column($rows, 'day')),
        ];
    }

    protected function getType(): string
    {
        return 'bar';
    }
}
