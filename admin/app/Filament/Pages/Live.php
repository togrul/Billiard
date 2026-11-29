<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Pages\Page;
use UnitEnum;

/** What is being played right now (GET /admin/live): rooms and cups, refreshed every ~3 s by wire:poll. */
class Live extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-signal';

    protected static string|UnitEnum|null $navigationGroup = 'Oyun';

    protected static ?int $navigationSort = 11;

    protected static ?string $title = 'Canlı';

    protected static ?string $slug = 'live';

    public function getSubheading(): ?string
    {
        return 'İndi oynanılan matçlar və kuboklar.';
    }

    protected string $view = 'filament.pages.live';

    public const CUP_KINDS = ['quick' => 'Sürətli kubok', 'daily' => 'Günün kuboku', 'gp_final' => 'Grand Prix finalı'];

    /** Read on every render (the page polls), errors stay inline only: no notification every 3 s. */
    public function snapshot(): ?array
    {
        $this->apiError = null;

        return $this->tryKiy(fn ($api) => $api->live(), notify: false);
    }

    public static function cupEntries(array $cup): array
    {
        $entries = $cup['entries'] ?? [];
        usort($entries, function ($a, $b) {
            // still in first, then by final place (1 = winner)
            $ao = (bool) ($a['out'] ?? false);
            $bo = (bool) ($b['out'] ?? false);
            if ($ao !== $bo) {
                return $ao <=> $bo;
            }

            return ($a['place'] ?? 999) <=> ($b['place'] ?? 999);
        });

        return $entries;
    }
}
