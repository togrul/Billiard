<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use Filament\Widgets\ChartWidget;

class DauChart extends ChartWidget
{
    use CallsKiyApi;

    protected static ?int $sort = 4;

    protected static bool $isLazy = false;

    protected ?string $heading = 'DAU və yeni oyunçular';

    protected ?string $description = 'son 14 gün';

    protected ?string $pollingInterval = null;

    protected ?string $maxHeight = '280px';

    protected function getData(): array
    {
        $days = $this->tryKiy(fn ($api) => $api->kpis(14)['days'] ?? [], [], notify: false);

        return [
            'datasets' => [
                [
                    'label' => 'DAU',
                    'data' => array_column($days, 'dau'),
                    'borderColor' => '#275df5',
                    'backgroundColor' => 'rgba(39,93,245,0.15)',
                    'fill' => true,
                    'tension' => 0.3,
                ],
                [
                    'label' => 'Yeni oyunçular',
                    'data' => array_column($days, 'newPlayers'),
                    'borderColor' => '#0e9f6e',
                    'backgroundColor' => 'rgba(79,179,160,0.1)',
                    'tension' => 0.3,
                ],
            ],
            'labels' => array_map(fn ($d) => substr($d, 5), array_column($days, 'day')),
        ];
    }

    protected function getType(): string
    {
        return 'line';
    }
}
