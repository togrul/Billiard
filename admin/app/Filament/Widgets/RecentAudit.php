<?php

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use App\Filament\Pages\Audit;
use Filament\Widgets\Widget;

/** The latest admin writes (first page of GET /admin/audit). */
class RecentAudit extends Widget
{
    use CallsKiyApi;

    protected static ?int $sort = 7;

    protected string $view = 'filament.widgets.recent-audit';

    protected int|string|array $columnSpan = 'full';

    public function rows(): ?array
    {
        $this->apiError = null;
        $rows = $this->tryKiy(fn ($api) => $api->audit(0)['rows'] ?? [], notify: false);

        return $rows === null ? null : array_slice($rows, 0, 8);
    }

    public function auditUrl(): string
    {
        return Audit::getUrl();
    }
}
