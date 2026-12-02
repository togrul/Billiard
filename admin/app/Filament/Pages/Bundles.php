<?php

namespace App\Filament\Pages;

use App\Support\ArrayPages;
use Illuminate\Pagination\LengthAwarePaginator;
use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use App\Support\CatalogForms;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Actions\ActionGroup;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Table;
use UnitEnum;

/**
 * Themed bundles (catalog.json "bundles" + economy.json "bundlePrices"): make, change, hide, remove (AdminCatalog.cs).
 */
class Bundles extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-gift';

    protected static string|UnitEnum|null $navigationGroup = 'İqtisadiyyat';

    protected static ?int $navigationSort = 31;

    protected static ?string $title = 'Paketlər';

    protected static ?string $slug = 'bundles';

    protected string $view = 'filament.pages.bundles';

    public function getSubheading(): ?string
    {
        return 'Tematik kolleksiyalar: bir neçə əşya bir qiymətə.';
    }

    public function catalog(): array
    {
        return $this->tryKiy(fn ($api) => $api->catalog(), [], notify: false) ?? [];
    }

    /** @return array<string, string> every item, "Name (id)" */
    public function itemOptions(): array
    {
        $out = [];
        foreach ($this->catalog()['items'] ?? [] as $it) {
            if (! ($it['earnOnly'] ?? false) && ! ($it['isDefault'] ?? false)) {
                $out[$it['id']] = ($it['name'] ?? $it['id']).' ('.$it['id'].')';
            }
        }

        return $out;
    }

    /** @return array<string, string> */
    public function eventOptions(): array
    {
        $names = array_keys($this->catalog()['events'] ?? []);

        return $names ? array_combine($names, $names) : [];
    }

    protected function form(bool $creating): array
    {
        return CatalogForms::bundle(fn () => $this->itemOptions(), fn () => $this->eventOptions(), $creating);
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('create')
                ->label('Yeni paket')
                ->icon('heroicon-o-plus')
                ->color('primary')
                ->modalWidth('3xl')
                ->schema($this->form(true))
                ->modalSubmitActionLabel('Yarat')
                ->action(fn (array $data, Action $action) => $this->save($data, [], $action, created: true)),
            Action::make('catalog')->label('Kataloq')->icon('heroicon-o-sparkles')->color('gray')->url(fn () => Catalog::getUrl()),
        ];
    }

    protected function save(array $data, array $before, Action $action, bool $created = false): void
    {
        $id = (string) $data['id'];
        $availability = (string) $data['availability'];
        $bundle = $before;
        foreach (['name', 'rarity'] as $k) {
            $bundle[$k] = (string) $data[$k];
        }
        foreach (['nameEn', 'nameRu', 'nameTr'] as $k) {
            $v = trim((string) ($data[$k] ?? ''));
            if ($v !== '') {
                $bundle[$k] = $v;
            } else {
                unset($bundle[$k]);
            }
        }
        $bundle['items'] = array_values($data['items'] ?? []);
        $bundle['gold'] = (int) ($data['extraGold'] ?? 0);
        $bundle['availability'] = $availability;
        $bundle['event'] = $availability === 'event' ? (string) ($data['event'] ?? '') : '';
        $bundle['limited'] = $availability === 'limited' ? (int) ($data['limited'] ?? 0) : 0;
        $bundle['product'] = $availability === 'once_per_account' ? trim((string) ($data['product'] ?? '')) : '';
        $bundle['follows'] = (string) ($before['follows'] ?? '');
        if ($data['hidden'] ?? false) {
            $bundle['hidden'] = true;
        } else {
            unset($bundle['hidden']);
        }
        $usd = $availability === 'once_per_account' ? (float) ($data['usd'] ?? 0) : 0.0;
        $this->runKiy($action, fn ($api) => $api->saveBundle($id, $bundle, (filled($data['style']['desc'] ?? null) ? ['desc' => trim((string) $data['style']['desc'])] : []), (int) ($data['price'] ?? 0), (int) ($data['list'] ?? 0), $usd),
            ($created ? 'Paket yaradıldı: ' : 'Paket yeniləndi: ').$data['name']);
        try {
            if (CatalogForms::uploadPictures($this->kiy(), $id, array_intersect_key($data, ['pic_card' => 1]))) {
                Notification::make()->title('Kart şəkli yükləndi')->success()->send();
            }
        } catch (KiyApiException $e) {
            static::notifyKiyError($e);
        }
        $this->flushCachedTableRecords();
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (int|string $page, int|string $recordsPerPage): LengthAwarePaginator {
                $out = [];
                foreach ($this->tryKiy(fn ($api) => $api->catalog()['bundles'] ?? [], []) as $b) {
                    $out[$b['id']] = $b + ['__key' => $b['id']];
                }

                return ArrayPages::page($out, $page, $recordsPerPage);
            })
            ->paginated(ArrayPages::OPTIONS)
            ->defaultPaginationPageOption(25)
            ->columns([
                TextColumn::make('name')->label('Paket')->weight('bold')->description(fn (array $record) => $record['id']),
                TextColumn::make('rarity')->label('Nadirlik')->badge()->color(fn (?string $state) => Catalog::RARITY_COLORS[$state] ?? 'gray'),
                TextColumn::make('items')->label('Əşyalar')->state(fn (array $record) => count($record['items'] ?? []).' əşya')
                    ->tooltip(fn (array $record) => implode(', ', $record['items'] ?? [])),
                TextColumn::make('price')->label('Qiymət')->alignEnd()
                    ->state(fn (array $record) => ($record['priceUsd'] ?? 0) > 0 ? '$'.number_format($record['priceUsd'], 2)
                        : (($record['priceGold'] ?? 0) > 0 ? number_format($record['priceGold']).' qızıl' : '—')),
                TextColumn::make('availability')->label('Mövcudluq')->badge()->color('gray')
                    ->state(fn (array $record) => CatalogForms::AVAILABILITY[$record['availability'] ?? ''] ?? ($record['availability'] ?? '—')),
                TextColumn::make('sold')->label('Satılıb')->state(fn (array $record) => ($record['limited'] ?? 0)
                    ? \App\Support\Bui::ticks($record['sold'] ?? 0, $record['limited'], ($record['sold'] ?? 0).' / '.$record['limited'])
                    : ($record['sold'] ?? 0)),
                TextColumn::make('state')->label('Vəziyyət')->badge()
                    ->state(fn (array $record) => ($record['hidden'] ?? false) ? 'gizli' : 'satışda')
                    ->color(fn (string $state) => $state === 'gizli' ? 'danger' : 'success'),
            ])
            ->recordActions([
                Action::make('edit')
                    ->label('Redaktə')
                    ->icon('heroicon-o-pencil-square')
                    ->modalWidth('3xl')
                    ->modalHeading(fn (array $record) => 'Redaktə: '.($record['name'] ?? $record['id']))
                    ->fillForm(function (array $record) {
                        $got = $this->tryKiy(fn ($api) => $api->catalogBundle($record['id']), []) ?? [];
                        $b = $got['bundle'] ?? [];

                        return [
                            'id' => $record['id'], 'name' => $b['name'] ?? '', 'nameEn' => $b['nameEn'] ?? '', 'nameRu' => $b['nameRu'] ?? '',
                            'nameTr' => $b['nameTr'] ?? '', 'rarity' => $b['rarity'] ?? 'epic', 'items' => $b['items'] ?? [],
                            'extraGold' => $b['gold'] ?? 0, 'hidden' => $b['hidden'] ?? false, 'availability' => $b['availability'] ?? 'permanent',
                            'event' => $b['event'] ?? '', 'limited' => $b['limited'] ?? 0, 'product' => $b['product'] ?? '',
                            'price' => $got['gold'] ?? 0, 'list' => $got['list'] ?? 0, 'usd' => $got['usd'] ?? 0,
                            'style' => ['desc' => $got['style']['desc'] ?? ''],
                        ];
                    })
                    ->schema($this->form(false))
                    ->modalSubmitActionLabel('Saxla')
                    ->action(function (array $record, array $data, Action $action) {
                        $before = $this->tryKiy(fn ($api) => $api->catalogBundle($record['id'])['bundle'] ?? [], []) ?? [];
                        $this->save(['id' => $record['id']] + $data, $before, $action);
                    }),
                ActionGroup::make([
                    Action::make('hide')
                        ->label(fn (array $record) => ($record['hidden'] ?? false) ? 'Mağazada göstər' : 'Mağazada gizlət')
                        ->icon(fn (array $record) => ($record['hidden'] ?? false) ? 'heroicon-o-eye' : 'heroicon-o-eye-slash')
                        ->requiresConfirmation()
                        ->action(function (array $record, Action $action) {
                            $hide = ! ($record['hidden'] ?? false);
                            $this->runKiy($action, fn ($api) => $api->hideBundle($record['id'], $hide), ($hide ? 'Gizlədildi: ' : 'Mağazaya qaytarıldı: ').$record['name']);
                            $this->flushCachedTableRecords();
                        }),
                    Action::make('delete')
                        ->label('Sil')
                        ->icon('heroicon-o-trash')
                        ->color('danger')
                        ->visible(fn (array $record) => ($record['sold'] ?? 0) === 0 && blank($record['product'] ?? ''))
                        ->requiresConfirmation()
                        ->modalDescription('Paket kataloqdan çıxır (əşyalar qalır). Konfiqurasiya tarixçəsindən geri qaytarmaq olar.')
                        ->action(function (array $record, Action $action) {
                            $this->runKiy($action, fn ($api) => $api->deleteBundle($record['id']), 'Silindi: '.$record['name']);
                            $this->flushCachedTableRecords();
                        }),
                ])->label('Daha çox')->icon('heroicon-m-ellipsis-vertical'),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Paketlər yüklənmədi' : 'Paket yoxdur')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-gift');
    }
}
