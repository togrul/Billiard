<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use Filament\Widgets\ChartWidget;

class RevenueChart extends ChartWidget
{
    use CallsKiyApi;

    protected static ?int $sort = 5;

    protected static bool $isLazy = false;

    protected ?string $heading = 'Gəlir (USD)';

    protected ?string $description = 'son 14 gün, gün üzrə';

    protected ?string $pollingInterval = null;

    protected ?string $maxHeight = '280px';

    protected function getData(): array
    {
        $days = $this->tryKiy(fn ($api) => $api->kpis(14)['days'] ?? [], [], notify: false);

        return [
            'datasets' => [
                [
                    'label' => 'Gəlir, $',
                    'data' => array_column($days, 'revenueUsd'),
                    'backgroundColor' => '#275df5',
                    'borderRadius' => 4,
                ],
            ],
            'labels' => array_map(fn ($d) => substr($d, 5), array_column($days, 'day')),
        ];
    }

    protected function getType(): string
    {
        return 'bar';
    }
}
