<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Support\Fmt;
use BackedEnum;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use Illuminate\Pagination\Paginator;
use UnitEnum;

/** Played matches (GET /admin/matches), each opening its detail page with the replay viewer. */
class Matches extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-play-circle';

    protected static string|UnitEnum|null $navigationGroup = 'Oyun';

    protected static ?int $navigationSort = 10;

    protected static ?string $title = 'Matçlar';

    protected static ?string $slug = 'matches';

    public function getSubheading(): ?string
    {
        return 'Oynanmış matçlar və onların replay-i.';
    }

    protected string $view = 'filament.pages.table-page';

    /** "winner" may be a seat index (0/1) or a player id; returns the winner's name. */
    public static function winnerName(array $match): ?string
    {
        $w = $match['winner'] ?? null;
        $players = $match['players'] ?? [];
        if ($w === null || $w === -1 || $w === '') {
            return null;
        }
        if (is_int($w) || ctype_digit((string) $w)) {
            $p = $players[(int) $w] ?? null;

            return $p['name'] ?? 'Bot';
        }
        foreach ($players as $p) {
            if (($p['id'] ?? null) === $w) {
                return $p['name'];
            }
        }

        return (string) $w;
    }

    public static function playerName(?array $p): string
    {
        return $p['name'] ?? 'Bot';
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?string $search, ?array $filters, int|string $page): Paginator {
                $page = max(1, (int) $page);
                $kind = $filters['kind']['value'] ?? null;
                $game = $filters['game']['value'] ?? null;
                $rows = $this->tryKiy(fn ($api) => $api->matches((string) $search, $kind, $page - 1, $game)['matches'] ?? [], []);

                return static::pageOf($rows, $page, 50);
            })
            ->searchable()
            ->searchPlaceholder('Matç ID, oyunçu ID, handle və ya ad')
            ->paginated([50])
            ->defaultPaginationPageOption(50)
            ->filters([
                SelectFilter::make('game')->label('Oyun')->options(Fmt::GAMES),
                SelectFilter::make('kind')->label('Növ')->options(Fmt::MATCH_KINDS),
            ])
            ->columns([
                TextColumn::make('at')->label('Vaxt')->dateTime('d.m.Y H:i'),
                TextColumn::make('game')->label('Oyun')->badge()
                    ->state(fn (array $record) => $record['game'] ?? '8ball')
                    ->color(fn ($state) => Fmt::gameColor($state))
                    ->formatStateUsing(fn ($state) => Fmt::game($state)),
                TextColumn::make('kind')->label('Növ')->badge()->color('gray')->formatStateUsing(fn ($state) => Fmt::kind($state)),
                TextColumn::make('p0')->label('Oyunçu 1')->weight('bold')
                    ->state(fn (array $record) => static::playerName($record['players'][0] ?? null))
                    ->url(fn (array $record) => isset($record['players'][0]['id']) ? PlayerView::getUrl(['id' => $record['players'][0]['id']]) : null),
                TextColumn::make('p1')->label('Oyunçu 2')->weight('bold')
                    ->state(fn (array $record) => static::playerName($record['players'][1] ?? null))
                    ->url(fn (array $record) => isset($record['players'][1]['id']) ? PlayerView::getUrl(['id' => $record['players'][1]['id']]) : null),
                TextColumn::make('winner')->label('Qalib')->color('primary')
                    ->state(fn (array $record) => static::winnerName($record))->placeholder('—'),
                TextColumn::make('reason')->label('Səbəb')->color('gray')->placeholder('—'),
                TextColumn::make('shots')->label('Zərbə')->numeric(),
                TextColumn::make('id')->label('ID')->limit(12)->tooltip(fn (array $record) => $record['id'])->copyable()->color('gray')->toggleable(),
            ])
            ->recordUrl(fn (array $record) => MatchView::getUrl(['id' => $record['id']]))
            ->emptyStateHeading(fn () => $this->apiError ? 'Matçlar yüklənmədi' : 'Matç tapılmadı')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-play-circle');
    }
}
