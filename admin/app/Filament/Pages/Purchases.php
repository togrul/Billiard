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

class Purchases extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-shopping-cart';

    protected static string|UnitEnum|null $navigationGroup = 'İqtisadiyyat';

    protected static ?int $navigationSort = 32;

    protected static ?string $title = 'Alışlar';

    protected static ?string $slug = 'purchases';

    public function getSubheading(): ?string
    {
        return 'Real pulla edilən alışlar.';
    }

    protected string $view = 'filament.pages.table-page';

    public function table(Table $table): Table
    {
        return $table
            ->records(function (int|string $page): Paginator {
                $page = max(1, (int) $page);
                $rows = $this->tryKiy(fn ($api) => $api->purchases($page - 1)['purchases'] ?? [], []);

                return static::pageOf($rows, $page, 50, fn (array $r) => $r['store'].':'.$r['transactionId']);
            })
            ->paginated([50])
            ->defaultPaginationPageOption(50)
            ->columns([
                TextColumn::make('at')->label('Vaxt')->dateTime('d.m.Y H:i'),
                TextColumn::make('name')->label('Oyunçu')->weight('bold')->placeholder('—')
                    ->url(fn (array $record) => $record['playerId'] ? PlayerView::getUrl(['id' => $record['playerId']]) : null),
                TextColumn::make('product')->label('Məhsul'),
                TextColumn::make('gold')->alignEnd()->label('Qızıl')->numeric()->color('primary'),
                TextColumn::make('store')->label('Mağaza')->badge()->color('gray'),
                TextColumn::make('status')->label('Status')->badge()
                    ->color(fn (string $state) => $state === 'granted' ? 'success' : 'warning'),
                TextColumn::make('transactionId')->label('Tranzaksiya')->limit(18)->copyable()->color('gray')->toggleable(),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Oyun serveri əlçatan deyil' : 'Alış yoxdur')
            ->emptyStateDescription(fn () => $this->apiError);
    }
}
