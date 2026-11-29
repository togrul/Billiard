<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Support\Fmt;
use BackedEnum;
use Filament\Forms\Components\TextInput;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\Filter;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use Illuminate\Pagination\Paginator;
use Livewire\Attributes\Url;
use UnitEnum;

/** Every currency movement (GET /admin/ledger), newest first, 100 per page. */
class Ledger extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-book-open';

    protected static string|UnitEnum|null $navigationGroup = 'İqtisadiyyat';

    protected static ?int $navigationSort = 31;

    protected static ?string $title = 'Ledger';

    protected static ?string $slug = 'ledger';

    public function getSubheading(): ?string
    {
        return 'Bütün valyuta hərəkətləri, ən yenidən köhnəyə.';
    }

    protected string $view = 'filament.pages.table-page';

    /** ?player=<id> pre-fills the player filter (link from a player's profile). */
    #[Url(as: 'player')]
    public ?string $player = null;

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?array $filters, int|string $page): Paginator {
                $page = max(1, (int) $page);
                $player = $filters['playerId']['playerId'] ?? null;
                $currency = $filters['currency']['value'] ?? null;
                $rows = $this->tryKiy(fn ($api) => $api->ledger($player, $currency, $page - 1)['rows'] ?? [], []);

                return static::pageOf($rows, $page, 100, fn (array $r, int $i) => $page.':'.$i.':'.($r['createdAt'] ?? ''));
            })
            ->paginated([100])
            ->defaultPaginationPageOption(100)
            ->filters([
                Filter::make('playerId')
                    ->schema([TextInput::make('playerId')->label('Oyunçu ID')->default(fn () => $this->player)])
                    ->indicateUsing(fn (array $data) => filled($data['playerId'] ?? null) ? 'Oyunçu: '.$data['playerId'] : null),
                SelectFilter::make('currency')->label('Valyuta')->options(['chalk' => 'Təbaşir', 'gold' => 'Qızıl']),
            ])
            ->columns([
                TextColumn::make('createdAt')->label('Vaxt')->dateTime('d.m.Y H:i:s'),
                TextColumn::make('name')->label('Oyunçu')->weight('bold')->placeholder('—')
                    ->url(fn (array $record) => filled($record['playerId'] ?? null) ? PlayerView::getUrl(['id' => $record['playerId']]) : null),
                TextColumn::make('currency')->label('Valyuta')->formatStateUsing(fn ($state) => Fmt::currency($state))->badge()
                    ->color(fn ($state) => $state === 'gold' ? 'warning' : 'info'),
                TextColumn::make('amount')->alignEnd()->label('Miqdar')
                    ->formatStateUsing(fn ($state) => ($state > 0 ? '+' : '').number_format((int) $state))
                    ->color(fn ($state) => $state < 0 ? 'danger' : 'success')->weight('bold'),
                TextColumn::make('reason')->label('Səbəb')->wrap(),
                TextColumn::make('playerId')->label('Oyunçu ID')->limit(14)->color('gray')->copyable()->toggleable(isToggledHiddenByDefault: true),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Ledger yüklənmədi' : 'Əməliyyat yoxdur')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-book-open');
    }
}
