<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Table;
use Illuminate\Pagination\Paginator;
use UnitEnum;

/** Current season and pass (GET /admin/season) and every trophy awarded (GET /admin/trophies). */
class Season extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-trophy';

    protected static string|UnitEnum|null $navigationGroup = 'Rəqabət';

    protected static ?int $navigationSort = 52;

    protected static ?string $title = 'Mövsüm və kuboklar';

    protected static ?string $slug = 'season';

    public function getSubheading(): ?string
    {
        return 'Cari mövsüm, keçid və kubok tarixçəsi.';
    }

    protected string $view = 'filament.pages.season';

    public ?string $seasonError = null;

    public function season(): ?array
    {
        try {
            return $this->kiy()->season();
        } catch (KiyApiException $e) {
            $this->seasonError = $e->getMessage();

            return null;
        }
    }

    public function table(Table $table): Table
    {
        return $table
            ->heading('Kuboklar')
            ->records(function (int|string $page): Paginator {
                $page = max(1, (int) $page);
                $rows = $this->tryKiy(fn ($api) => $api->trophies($page - 1)['rows'] ?? [], [], notify: false);

                return static::pageOf($rows, $page, 50, fn (array $r, int $i) => $page.':'.$i);
            })
            ->paginated([50])
            ->defaultPaginationPageOption(50)
            ->columns([
                TextColumn::make('createdAt')->label('Vaxt')->dateTime('d.m.Y H:i'),
                TextColumn::make('name')->label('Oyunçu')->weight('bold')
                    ->url(fn (array $record) => filled($record['playerId'] ?? null) ? PlayerView::getUrl(['id' => $record['playerId']]) : null),
                TextColumn::make('label')->label('Kubok')->placeholder('—'),
                TextColumn::make('kind')->label('Növ')->badge()->color('gray'),
                TextColumn::make('place')->label('Yer')->formatStateUsing(fn ($state) => $state.'-ci')->placeholder('—')
                    ->color(fn ($state) => (int) $state === 1 ? 'primary' : null),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Kuboklar yüklənmədi' : 'Hələ kubok verilməyib')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-trophy');
    }
}
