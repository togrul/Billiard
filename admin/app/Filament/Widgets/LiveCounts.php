<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use App\Filament\Pages\Live;
use Filament\Widgets\Widget;

/** Live counts (GET /admin/live), refreshed every 5 s. */
class LiveCounts extends Widget
{
    use CallsKiyApi;

    protected static ?int $sort = 3;

    protected string $view = 'filament.widgets.live-counts';

    protected int|string|array $columnSpan = 1;

    public function live(): ?array
    {
        $this->apiError = null;

        return $this->tryKiy(fn ($api) => $api->live(), notify: false);
    }

    public function liveUrl(): string
    {
        return Live::getUrl();
    }
}
