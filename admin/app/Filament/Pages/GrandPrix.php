<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Pages\Page;
use Livewire\Attributes\Url;
use UnitEnum;

/** Grand Prix weekends (GET /admin/grandprix?weekend=): standings, finalists, whether prizes were paid. */
class GrandPrix extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-flag';

    protected static string|UnitEnum|null $navigationGroup = 'Rəqabət';

    protected static ?int $navigationSort = 51;

    protected static ?string $title = 'Grand Prix';

    protected static ?string $slug = 'grandprix';

    public function getSubheading(): ?string
    {
        return 'Həftəsonu turnirinin sıralaması.';
    }

    protected string $view = 'filament.pages.grandprix';

    #[Url(as: 'weekend')]
    public ?string $weekend = null;

    public function data(): ?array
    {
        $this->apiError = null;

        return $this->tryKiy(fn ($api) => $api->grandPrix($this->weekend ?: null));
    }

    /** finalists may be a list of rows or of ids; returns rows with at least a name. */
    public static function finalists(array $gp): array
    {
        $f = $gp['finalists'] ?? [];
        if (! is_array($f)) {
            return [];
        }

        return array_map(fn ($x) => is_array($x) ? $x : ['playerId' => (string) $x, 'name' => (string) $x], $f);
    }
}
