<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use Illuminate\Pagination\Paginator;
use UnitEnum;

class Players extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-users';

    protected static string|UnitEnum|null $navigationGroup = 'Oyunçular';

    protected static ?int $navigationSort = 20;

    protected static ?string $title = 'Oyunçular';

    protected static ?string $slug = 'players';

    public function getSubheading(): ?string
    {
        return 'Qeydiyyatdan keçmiş oyunçular, reytinq və balanslar.';
    }

    protected string $view = 'filament.pages.table-page';

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?string $search, ?array $filters, int|string $page): Paginator {
                $page = max(1, (int) $page);
                $sort = ($filters['sort']['value'] ?? null) ?: null;
                $banned = match ((string) ($filters['banned']['value'] ?? '')) {
                    '1' => true,
                    '0' => false,
                    default => null,
                };
                $rows = $this->tryKiy(fn ($api) => $api->players((string) $search, $page - 1, $sort, $banned)['players'] ?? [], []);

                return static::pageOf($rows, $page, 50);
            })
            ->filters([
                SelectFilter::make('sort')->label('Sıralama')
                    ->options(['created' => 'Ən yeni qeydiyyat', 'rating' => 'Ən yüksək reytinq'])
                    ->placeholder('Ən yeni qeydiyyat'),
                SelectFilter::make('banned')->label('Status')
                    ->options(['0' => 'Aktiv', '1' => 'Bloklanıb'])
                    ->placeholder('Hamısı'),
            ])
            ->searchable()
            ->searchPlaceholder('Ad, handle və ya ID')
            ->paginated([50])
            ->defaultPaginationPageOption(50)
            ->columns([
                TextColumn::make('name')->label('Ad')->weight('bold')
                    ->description(fn (array $record) => '@'.$record['handle']),
                TextColumn::make('online')->label('Onlayn')->badge()
                    ->state(fn (array $record) => ($record['online'] ?? false) ? 'Onlayn' : 'Oflayn')
                    ->color(fn (string $state) => $state === 'Onlayn' ? 'success' : 'gray'),
                TextColumn::make('vip')->label('VIP')->badge()
                    ->state(fn (array $record) => filled($record['vipUntil'] ?? null) ? 'VIP' : '—')
                    ->color(fn (string $state) => $state === 'VIP' ? 'warning' : 'gray')
                    ->tooltip(fn (array $record) => filled($record['vipUntil'] ?? null) ? 'Bitir: '.\App\Support\Fmt::dt($record['vipUntil']) : 'VIP abunəsi yoxdur'),
                TextColumn::make('id')->label('ID')->limit(14)->toggleable(isToggledHiddenByDefault: true)->tooltip(fn (array $record) => $record['id'])
                    ->copyable()->color('gray'),
                TextColumn::make('rating')->alignEnd()->label('Reytinq')->numeric(),
                TextColumn::make('record')->label('Q / M')
                    ->state(fn (array $record) => \App\Support\Bui::record($record['wins'] ?? 0, $record['losses'] ?? 0)),
                TextColumn::make('chalk')->alignEnd()->label('Təbaşir')->numeric(),
                TextColumn::make('gold')->alignEnd()->label('Qızıl')->numeric()->color('primary'),
                TextColumn::make('status')->label('Status')->badge()
                    ->state(fn (array $record) => $record['bannedAt'] ? 'Bloklanıb' : 'Aktiv')
                    ->color(fn (string $state) => $state === 'Aktiv' ? 'success' : 'danger'),
                TextColumn::make('createdAt')->label('Qeydiyyat')->dateTime('d.m.Y H:i'),
            ])
            ->recordUrl(fn (array $record) => PlayerView::getUrl(['id' => $record['id']]))
            ->emptyStateHeading(fn () => $this->apiError ? 'Oyun serveri əlçatan deyil' : 'Oyunçu tapılmadı')
            ->emptyStateDescription(fn () => $this->apiError);
    }
}
