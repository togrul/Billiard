<?php

namespace App\Filament\Pages;

use App\Support\ArrayPages;
use Illuminate\Pagination\LengthAwarePaginator;
use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Forms\Components\Textarea;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use Illuminate\Support\HtmlString;
use UnitEnum;

/** The anti-cheat review queue (GET /admin/flags, POST /admin/flags/{id}). */
class Flags extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-shield-exclamation';

    protected static string|UnitEnum|null $navigationGroup = 'Oyunçular';

    protected static ?int $navigationSort = 21;

    protected static ?string $title = 'Anti-cheat növbəsi';

    protected static ?string $navigationLabel = 'Anti-cheat';

    protected static ?string $slug = 'flags';

    public function getSubheading(): ?string
    {
        return 'Şübhəli oyunçuların yoxlama növbəsi.';
    }

    protected string $view = 'filament.pages.table-page';

    public const STATUSES = ['open' => 'Açıq', 'cleared' => 'Təmizlənib', 'confirmed' => 'Təsdiqlənib'];

    public static function statusLabel(string $status): string
    {
        return self::STATUSES[$status] ?? $status;
    }

    public static function getNavigationBadge(): ?string
    {
        return null;   // a badge would cost an API call on every page load
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?array $filters, int|string $page, int|string $recordsPerPage): LengthAwarePaginator {
                $status = ($filters['status']['value'] ?? null) ?: 'open';
                $rows = $this->tryKiy(fn ($api) => $api->flags($status)['flags'] ?? [], []);

                return ArrayPages::page(array_map(fn (array $r) => $r + ['__key' => (string) $r['id']], $rows), $page, $recordsPerPage);
            })
            ->paginated(ArrayPages::OPTIONS)
            ->defaultPaginationPageOption(25)
            ->filters([
                SelectFilter::make('status')->label('Status')->options(self::STATUSES)->default('open')->selectablePlaceholder(false),
            ])
            ->columns([
                TextColumn::make('at')->label('Vaxt')->dateTime('d.m.Y H:i'),
                TextColumn::make('name')->label('Oyunçu')->weight('bold')->color('primary')
                    ->url(fn (array $record) => PlayerView::getUrl(['id' => $record['playerId']])),
                TextColumn::make('kind')->label('Növ')->badge()->color('warning'),
                TextColumn::make('detail')->label('Təfsilat')->wrap(),
                TextColumn::make('status')->label('Status')->badge()
                    ->formatStateUsing(fn (string $state) => self::statusLabel($state))
                    ->color(fn (string $state) => ['open' => 'warning', 'confirmed' => 'danger'][$state] ?? 'gray'),
                TextColumn::make('matchIds')->label('Son matçlar (replay)')
                    ->state(fn (array $record) => static::matchLinks($record['matchIds'] ?? []))
                    ->html()->placeholder('—'),
                TextColumn::make('note')->label('Qeyd')->wrap()->placeholder('—'),
                TextColumn::make('closedAt')->label('Bağlanıb')->dateTime('d.m.Y H:i')->placeholder('—'),
            ])
            ->recordActions([
                $this->flagAction('clear', 'cleared', 'Təmizlə', 'success', 'heroicon-o-check'),
                $this->flagAction('confirm', 'confirmed', 'Təsdiqlə', 'danger', 'heroicon-o-exclamation-triangle'),
                Action::make('ban')
                    ->label('Blokla')
                    ->icon('heroicon-o-no-symbol')
                    ->color('danger')
                    ->schema([Textarea::make('reason')->label('Səbəb')->required()->maxLength(200)])
                    ->fillForm(fn (array $record) => ['reason' => 'anti-cheat: '.$record['kind']])
                    ->requiresConfirmation()
                    ->modalHeading(fn (array $record) => $record['name'].' — blokla')
                    ->modalDescription('Oyunçu dərhal oyundan çıxarılacaq. Şübhəni ayrıca "Təsdiqlə" ilə bağlayın.')
                    ->modalSubmitActionLabel('Blokla')
                    ->action(function (array $record, array $data, Action $action) {
                        try {
                            $this->kiy()->ban($record['playerId'], trim($data['reason']));
                        } catch (KiyApiException $e) {
                            static::notifyKiyError($e);
                            $action->halt();
                        }
                        Notification::make()->title($record['name'].' bloklandı')->success()->send();
                    }),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Oyun serveri əlçatan deyil' : 'Növbə boşdur')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-shield-check');
    }

    /** The suspect's last matches (newest first) as links to the replay viewer. */
    public static function matchLinks(array $ids): ?HtmlString
    {
        if ($ids === []) {
            return null;
        }
        $links = array_map(fn ($id, $i) => '<a class="kiy-link" href="'.e(MatchView::getUrl(['id' => (string) $id])).'" title="'.e($id).'">'.($i === 0 ? '▶ ' : '').e(substr((string) $id, 0, 6)).'</a>',
            $ids, array_keys($ids));

        return new HtmlString('<span class="kiy-chips" style="gap:.6rem">'.implode('', $links).'</span>');
    }

    protected function flagAction(string $name, string $status, string $label, string $color, string $icon): Action
    {
        return Action::make($name)
            ->label($label)
            ->icon($icon)
            ->color($color)
            ->visible(fn (array $record) => $record['status'] === 'open')
            ->schema([Textarea::make('note')->label('Qeyd')->maxLength(500)])
            ->requiresConfirmation()
            ->modalHeading(fn (array $record) => $label.': '.$record['name'].' ('.$record['kind'].')')
            ->modalDescription($status === 'cleared' ? 'Şübhə əsassız sayılacaq və növbədən çıxacaq.' : 'Şübhə təsdiqlənəcək (oyunçunu bloklamaq ayrıca addımdır).')
            ->modalSubmitActionLabel($label)
            ->action(function (array $record, array $data, Action $action) use ($status, $label) {
                try {
                    $this->kiy()->updateFlag($record['id'], $status, trim($data['note'] ?? ''));
                } catch (KiyApiException $e) {
                    static::notifyKiyError($e);
                    $action->halt();
                }
                Notification::make()->title($label.': '.$record['name'])->success()->send();
                $this->flushCachedTableRecords();
            });
    }
}
