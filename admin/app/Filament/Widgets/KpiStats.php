<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use App\Filament\Pages\Flags;
use Filament\Widgets\StatsOverviewWidget;
use Filament\Widgets\StatsOverviewWidget\Stat;

class KpiStats extends StatsOverviewWidget
{
    use CallsKiyApi;

    protected static ?int $sort = 1;

    protected static bool $isLazy = false;

    protected ?string $pollingInterval = '30s';

    protected ?string $heading = 'İndi';

    protected function getStats(): array
    {
        $k = $this->tryKiy(fn ($api) => $api->kpis(14));
        if ($k === null) {
            return [
                Stat::make('Oyun serveri', 'Əlçatan deyil')
                    ->description($this->apiError)
                    ->descriptionIcon('heroicon-m-exclamation-triangle')
                    ->color('danger'),
            ];
        }

        $days = $k['days'] ?? [];
        $today = end($days) ?: [];
        $dau = array_column($days, 'dau');
        $rev = array_column($days, 'revenueUsd');

        return [
            Stat::make('Onlayn', number_format($k['online'] ?? 0))
                ->description(($k['rooms'] ?? 0).' otaq oynayır')
                ->descriptionIcon('heroicon-m-signal')
                ->color('success'),
            Stat::make('Oyunçular', number_format($k['players'] ?? 0))
                ->description('bu gün +'.($today['newPlayers'] ?? 0).' yeni'),
            Stat::make('Açıq şübhələr', number_format($k['openFlags'] ?? 0))
                ->description('anti-cheat növbəsi')
                ->descriptionIcon('heroicon-m-shield-exclamation')
                ->color(($k['openFlags'] ?? 0) > 0 ? 'warning' : 'gray')
                ->url(Flags::getUrl()),
            Stat::make('Aktiv VIP', number_format($k['activeVip'] ?? 0))
                ->description('abunəsi indi işləyən oyunçular')
                ->descriptionIcon('heroicon-m-star')
                ->color('warning'),
            Stat::make('Bu günün DAU', number_format($today['dau'] ?? 0))
                ->description(($today['matches'] ?? 0).' matç, '.($today['sessions'] ?? 0).' sessiya')
                ->chart($dau),
            Stat::make('Bu günün gəliri', '$'.number_format((float) ($today['revenueUsd'] ?? 0), 2))
                ->description(($today['purchases'] ?? 0).' alış · ARPDAU $'.number_format((float) ($today['arpdau'] ?? 0), 3))
                ->chart($rev)
                ->color('primary'),
            Stat::make('Retention D1 / D7', self::pct($k['retention']['d1'] ?? 0).' / '.self::pct($k['retention']['d7'] ?? 0))
                // D1 against the soft-launch target (docs: D1 >= 40%): the bar fills toward the goal, coloured by how close it is
                ->description(\App\Support\Bui::ticks((float) ($k['retention']['d1'] ?? 0), 0.40, 'D1 hədəf 40%', count: 14)),
        ];
    }

    protected static function pct(float|int $v): string
    {
        return number_format($v * 100, 1).'%';
    }
}
