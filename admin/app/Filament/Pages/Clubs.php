<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Table;
use Illuminate\Pagination\Paginator;
use UnitEnum;

/** Clubs (GET /admin/clubs). */
class Clubs extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-user-group';

    protected static string|UnitEnum|null $navigationGroup = 'Oyunçular';

    protected static ?int $navigationSort = 22;

    protected static ?string $title = 'Klublar';

    protected static ?string $slug = 'clubs';

    public function getSubheading(): ?string
    {
        return 'Klublar və üzv sayı.';
    }

    protected string $view = 'filament.pages.table-page';

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?string $search, int|string $page): Paginator {
                $page = max(1, (int) $page);
                $rows = $this->tryKiy(fn ($api) => $api->clubs((string) $search, $page - 1)['clubs'] ?? [], []);

                return static::pageOf($rows, $page, 50);
            })
            ->searchable()
            ->searchPlaceholder('Klub adı və ya kodu')
            ->paginated([50])
            ->defaultPaginationPageOption(50)
            ->columns([
                TextColumn::make('name')->label('Klub')->weight('bold')->description(fn (array $record) => $record['code'] ?? ''),
                TextColumn::make('owner')->label('Sahib')
                    ->state(fn (array $record) => $record['owner']['name'] ?? null)->placeholder('—')
                    ->url(fn (array $record) => isset($record['owner']['id']) ? PlayerView::getUrl(['id' => $record['owner']['id']]) : null)
                    ->color('primary'),
                TextColumn::make('members')->label('Üzv')->numeric(),
                TextColumn::make('createdAt')->label('Yaradılıb')->dateTime('d.m.Y H:i'),
                TextColumn::make('id')->label('ID')->color('gray')->toggleable(),
            ])
            ->recordUrl(fn (array $record) => ClubView::getUrl(['id' => $record['id']]))
            ->emptyStateHeading(fn () => $this->apiError ? 'Klublar yüklənmədi' : 'Klub tapılmadı')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-user-group');
    }
}
