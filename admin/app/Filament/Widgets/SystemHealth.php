<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use Filament\Widgets\Widget;

/** Game server health (GET /admin/system). Lazy, so the dashboard's first paint needs only /admin/kpis. */
class SystemHealth extends Widget
{
    use CallsKiyApi;

    protected static ?int $sort = 2;

    protected string $view = 'filament.widgets.system-health';

    protected int|string|array $columnSpan = 1;

    public function system(): ?array
    {
        $this->apiError = null;

        return $this->tryKiy(fn ($api) => $api->system(), notify: false);
    }
}
