<?php

namespace App\Filament\Pages;

use App\Support\ArrayPages;
use Illuminate\Pagination\LengthAwarePaginator;
use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use UnitEnum;

/**
 * Strokes players shared (GET /admin/shares): the most watched of the last 7 days is shown on the phones' weekly
 * contest page ("Həftənin zərbəsi" → "Ən çox baxılan zərbə"), unless one is pinned here (POST /admin/shares/{id}/feature).
 */
class Shares extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-share';

    protected static string|UnitEnum|null $navigationGroup = 'Rəqabət';

    protected static ?int $navigationSort = 35;

    protected static ?string $title = 'Paylaşılan zərbələr';

    protected static ?string $navigationLabel = 'Paylaşılan zərbələr';

    protected static ?string $slug = 'shares';

    protected string $view = 'filament.pages.table-page';

    public function getSubheading(): ?string
    {
        return 'Oyunçuların paylaşdığı ən yaxşı zərbələr. Son 7 gündə ən çox baxılanı oyunda "Həftənin zərbəsi" yarışının səhifəsində "Ən çox baxılan zərbə" kimi göstərilir; seçdiyiniz (sancılmış) zərbə ondan öndə gəlir.';
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?array $filters, int|string $page, int|string $recordsPerPage): LengthAwarePaginator {
                $days = (int) (($filters['days']['value'] ?? null) ?: 7);
                $rows = $this->tryKiy(fn ($api) => $api->shares($days)['shares'] ?? [], []);

                return ArrayPages::page(array_map(fn (array $r) => $r + ['__key' => $r['id']], $rows), $page, $recordsPerPage);
            })
            ->paginated(ArrayPages::OPTIONS)
            ->defaultPaginationPageOption(25)
            ->filters([
                SelectFilter::make('days')->label('Dövr')->options(['7' => 'Son 7 gün', '30' => 'Son 30 gün', '90' => 'Son 90 gün'])->default('7')->selectablePlaceholder(false),
            ])
            ->columns([
                TextColumn::make('featured')->label('')->formatStateUsing(fn ($state) => $state ? '★' : '')->color('warning')->width('2rem'),
                TextColumn::make('name')->label('Oyunçu')->weight('bold')->color('primary')
                    ->url(fn (array $record) => PlayerView::getUrl(['id' => $record['playerId']])),
                TextColumn::make('game')->label('Oyun')->badge()
                    ->formatStateUsing(fn (string $state) => \App\Support\Fmt::game($state))
                    ->color(fn (string $state) => \App\Support\Fmt::gameColor($state)),
                TextColumn::make('potted')->label('Bir zərbədə top')->alignEnd(),
                TextColumn::make('views')->label('Baxış')->alignEnd()->weight('bold'),
                TextColumn::make('matchId')->label('Matç')
                    ->formatStateUsing(fn (string $state) => '▶ '.substr($state, 0, 6))
                    ->url(fn (array $record) => MatchView::getUrl(['id' => $record['matchId']])),
                TextColumn::make('createdAt')->label('Paylaşılıb')->dateTime('d.m.Y H:i'),
            ])
            ->recordActions([
                Action::make('feature')
                    ->label(fn (array $record) => $record['featured'] ? 'Götür' : 'Öndə göstər')
                    ->icon(fn (array $record) => $record['featured'] ? 'heroicon-o-x-mark' : 'heroicon-o-star')
                    ->color(fn (array $record) => $record['featured'] ? 'gray' : 'warning')
                    ->requiresConfirmation()
                    ->modalHeading(fn (array $record) => $record['featured'] ? 'Sancağı götür?' : $record['name'].' — öndə göstər')
                    ->modalDescription(fn (array $record) => $record['featured'] ? 'Yenidən ən çox baxılan zərbə göstəriləcək.' : 'Bütün telefonlarda Turnirlər ekranında bu zərbə göstəriləcək (əvvəlki seçim götürülür).')
                    ->action(function (array $record, Action $action) {
                        try {
                            $this->kiy()->featureShare($record['id'], ! $record['featured']);
                        } catch (KiyApiException $e) {
                            static::notifyKiyError($e);
                            $action->halt();
                        }
                        Notification::make()->title($record['featured'] ? 'Sancaq götürüldü' : 'Zərbə öndə göstərilir')->success()->send();
                    }),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Oyun serveri əlçatan deyil' : 'Hələ paylaşılan zərbə yoxdur')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-share');
    }
}
