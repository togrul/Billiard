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

/** The server's audit log of every admin write (GET /admin/audit); "user" is what the panel sent as X-Admin-User. */
class Audit extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-clipboard-document-list';

    protected static string|UnitEnum|null $navigationGroup = 'Sistem';

    protected static ?int $navigationSort = 60;

    protected static ?string $title = 'Audit jurnalı';

    protected static ?string $slug = 'audit';

    public function getSubheading(): ?string
    {
        return 'Admin panelində edilən dəyişikliklərin jurnalı.';
    }

    protected string $view = 'filament.pages.table-page';

    public function table(Table $table): Table
    {
        return $table
            ->records(function (int|string $page): Paginator {
                $page = max(1, (int) $page);
                $rows = $this->tryKiy(fn ($api) => $api->audit($page - 1)['rows'] ?? [], []);

                return static::pageOf($rows, $page, 50);
            })
            ->paginated([50])
            ->defaultPaginationPageOption(50)
            ->columns(static::columns())
            ->emptyStateHeading(fn () => $this->apiError ? 'Audit jurnalı yüklənmədi' : 'Jurnal boşdur')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-clipboard-document-list');
    }

    public static function columns(): array
    {
        return [
            TextColumn::make('at')->label('Vaxt')->dateTime('d.m.Y H:i:s'),
            TextColumn::make('user')->label('Admin')->placeholder('—')->weight('bold'),
            TextColumn::make('action')->label('Əməliyyat')->badge()
                ->color(fn (?string $state) => match (true) {
                    str_starts_with((string) $state, 'DELETE') || str_contains((string) $state, 'ban') => 'danger',
                    str_starts_with((string) $state, 'PUT') => 'warning',
                    default => 'gray',
                }),
            TextColumn::make('target')->label('Hədəf')->placeholder('—')->limit(40)->tooltip(fn (array $record) => $record['target'] ?? null),
            TextColumn::make('detail')->label('Təfsilat')->placeholder('—')->wrap()->limit(160)->color('gray'),
        ];
    }
}
