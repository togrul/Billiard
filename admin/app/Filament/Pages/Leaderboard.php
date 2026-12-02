<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Forms\Components\TextInput;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\Filter;
use Filament\Tables\Table;
use Illuminate\Pagination\Paginator;
use UnitEnum;

/** Rating leaderboard (GET /admin/leaderboard), 100 per page, optional country. */
class Leaderboard extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-chart-bar-square';

    protected static string|UnitEnum|null $navigationGroup = 'Rəqabət';

    protected static ?int $navigationSort = 50;

    protected static ?string $title = 'Reytinq cədvəli';

    protected static ?string $slug = 'leaderboard';

    public function getSubheading(): ?string
    {
        return 'Reytinq üzrə ən yaxşı oyunçular.';
    }

    protected string $view = 'filament.pages.table-page';

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?array $filters, int|string $page): Paginator {
                $page = max(1, (int) $page);
                $country = $filters['country']['country'] ?? null;
                $rows = $this->tryKiy(fn ($api) => $api->leaderboard($country, $page - 1)['rows'] ?? [], []);

                return static::pageOf($rows, $page, 100);
            })
            ->paginated([100])
            ->defaultPaginationPageOption(100)
            ->filters([
                Filter::make('country')
                    ->schema([TextInput::make('country')->label('Ölkə kodu')->placeholder('AZ')->maxLength(2)])
                    ->indicateUsing(fn (array $data) => filled($data['country'] ?? null) ? 'Ölkə: '.strtoupper($data['country']) : null),
            ])
            ->columns([
                TextColumn::make('rank')->label('#')->weight('bold')
                    ->color(fn ($state) => $state <= 3 ? 'primary' : 'gray'),
                TextColumn::make('name')->label('Oyunçu')->weight('bold'),
                TextColumn::make('rating')->alignEnd()->label('Reytinq')->numeric()->color('primary'),
                TextColumn::make('record')->label('Q / M')->state(fn (array $record) => \App\Support\Bui::record($record['wins'] ?? 0, $record['losses'] ?? 0)),
                TextColumn::make('place')->label('Yer')
                    ->state(fn (array $record) => trim(($record['city'] ?? '').', '.($record['country'] ?? ''), ', ') ?: null)->placeholder('—'),
            ])
            ->recordUrl(fn (array $record) => PlayerView::getUrl(['id' => $record['id']]))
            ->emptyStateHeading(fn () => $this->apiError ? 'Reytinq cədvəli yüklənmədi' : 'Cədvəl boşdur')
            ->emptyStateDescription(fn () => $this->apiError);
    }
}
