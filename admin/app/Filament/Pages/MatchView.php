<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Support\Fmt;
use Filament\Pages\Page;
use Filament\Panel;
use Illuminate\Contracts\Support\Htmlable;

/** One match (GET /admin/matches/{id}): players, per-player stats and the replay viewer (via the panel's replay proxy). */
class MatchView extends Page
{
    use CallsKiyApi;

    protected static ?string $slug = 'matches/{id}';

    protected static bool $shouldRegisterNavigation = false;

    protected string $view = 'filament.pages.match-view';

    public string $matchId = '';

    public ?array $detail = null;

    public static function getRelativeRouteName(Panel $panel): string
    {
        return 'match';
    }

    public function mount(string $id): void
    {
        $this->matchId = $id;
        $this->load();
    }

    public function load(): void
    {
        $this->apiError = null;
        $this->detail = $this->tryKiy(fn ($api) => $api->match($this->matchId));
    }

    public function getTitle(): string|Htmlable
    {
        $m = $this->detail['match'] ?? null;
        if (! $m) {
            return 'Matç';
        }

        return Matches::playerName($m['players'][0] ?? null).' — '.Matches::playerName($m['players'][1] ?? null);
    }

    public function getSubheading(): string|Htmlable|null
    {
        $m = $this->detail['match'] ?? null;

        return $m ? Fmt::game($m['game'] ?? null).' · '.Fmt::kind($m['kind'] ?? '').' · '.Fmt::dt($m['at'] ?? null).' · '.$m['id'] : $this->matchId;
    }

    public function getBreadcrumbs(): array
    {
        return [Matches::getUrl() => 'Matçlar', 'Matç'];
    }

    public function replayUrl(): string
    {
        return route('filament.admin.kiy.replay', ['id' => $this->matchId], absolute: false);
    }

    public function statRows(): array
    {
        return array_map(function (array $s) {
            $shots = (int) ($s['shots'] ?? 0);

            return $s + [
                'potRate' => $shots > 0 ? round(100 * ($s['potShots'] ?? 0) / $shots, 1) : null,
                'avgDecide' => $shots > 0 ? round(($s['decideMs'] ?? 0) / $shots / 1000, 2) : null,
            ];
        }, $this->detail['stats'] ?? []);
    }
}
