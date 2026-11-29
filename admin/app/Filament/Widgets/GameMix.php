<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use App\Support\Fmt;
use Filament\Widgets\ChartWidget;

/** How many matches each game type had in the last 14 days (GET /admin/kpis → games). */
class GameMix extends ChartWidget
{
    use CallsKiyApi;

    protected static ?int $sort = 6;

    protected static bool $isLazy = false;

    protected ?string $heading = 'Oyun növləri';

    protected ?string $description = 'son 14 gün, növ üzrə matç sayı';

    protected ?string $pollingInterval = null;

    protected ?string $maxHeight = '280px';

    protected function getData(): array
    {
        $rows = $this->tryKiy(fn ($api) => $api->kpis(14)['games'] ?? [], [], notify: false);
        $count = array_fill_keys(array_keys(Fmt::GAMES), 0);
        foreach ($rows as $r) {
            $count[$r['game'] ?? '8ball'] = (int) ($r['matches'] ?? 0);
        }

        return [
            'datasets' => [
                [
                    'label' => 'Matç',
                    'data' => array_values($count),
                    'backgroundColor' => array_map(fn ($g) => Fmt::GAME_CLOTH[$g] ?? '#71717a', array_keys($count)),
                    'borderWidth' => 0,
                ],
            ],
            'labels' => array_map(fn ($g, $n) => Fmt::game($g).' · '.$n, array_keys($count), array_values($count)),
        ];
    }

    protected function getOptions(): array
    {
        return [
            'cutout' => '62%',
            'plugins' => ['legend' => ['position' => 'right']],
            'scales' => ['x' => ['display' => false], 'y' => ['display' => false]],
        ];
    }

    protected function getType(): string
    {
        return 'doughnut';
    }
}
