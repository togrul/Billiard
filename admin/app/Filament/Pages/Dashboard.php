<?php

namespace App\Filament\Pages;

use App\Filament\Widgets\DauChart;
use App\Filament\Widgets\GameMix;
use App\Filament\Widgets\KpiStats;
use App\Filament\Widgets\LiveCounts;
use App\Filament\Widgets\RecentAudit;
use App\Filament\Widgets\RevenueChart;
use App\Filament\Widgets\SystemHealth;
use Filament\Pages\Dashboard as BaseDashboard;

class Dashboard extends BaseDashboard
{
    protected static ?string $title = 'İcmal';

    protected static ?string $navigationLabel = 'İcmal';

    public function getWidgets(): array
    {
        // KPIs render with the page (one /admin/kpis call shared by three widgets); health, live and audit load lazily after it
        return [KpiStats::class, SystemHealth::class, LiveCounts::class, DauChart::class, RevenueChart::class, GameMix::class, RecentAudit::class];
    }

    public function getColumns(): int|array
    {
        return 2;
    }
}
