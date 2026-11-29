<?php

namespace App\Filament\Pages;

use App\Services\KiyApiException;
use App\Filament\Concerns\CallsKiyApi;
use App\Support\CatalogForms;
use BackedEnum;
use Closure;
use Filament\Actions\Action;
use Filament\Actions\ActionGroup;
use Filament\Forms\Components\TextInput;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use Illuminate\Support\Str;
use UnitEnum;

/**
 * The shop catalog (GET /admin/catalog): items with price, owners and limited stock; price edit (POST /admin/catalog/{id}/price);
 * making and changing items (looks, names in four languages, card text, pictures), hiding and removing them (AdminCatalog.cs);
 * bundles on the Paketlər page. The API has no paging or search for the catalog, so both happen here.
 */
class Catalog extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-sparkles';

    protected static string|UnitEnum|null $navigationGroup = 'İqtisadiyyat';

    protected static ?int $navigationSort = 30;

    protected static ?string $title = 'Kataloq';

    protected static ?string $slug = 'catalog';

    public function getSubheading(): ?string
    {
        return 'Mağaza əşyaları, nadirlik və qiymətlər.';
    }

    protected string $view = 'filament.pages.catalog';

    public const RARITY_COLORS = ['common' => 'gray', 'rare' => 'info', 'epic' => 'primary', 'legendary' => 'warning', 'mythic' => 'danger'];

    /** The item form's per-type fields (from the items already in catalog.json). */
    public function schemaOf(): array
    {
        return $this->tryKiy(fn ($api) => $api->catalogSchema(), [], notify: false) ?? [];
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('create')
                ->label('Yeni əşya')
                ->icon('heroicon-o-plus')
                ->color('primary')
                ->modalWidth('4xl')
                ->modalHeading('Yeni əşya')
                ->modalDescription('catalog.json və economy.json birlikdə yazılır; onlayn telefonlar yeni kataloqu dərhal alır.')
                ->schema(CatalogForms::item(fn () => $this->schemaOf(), creating: true))
                ->modalSubmitActionLabel('Yarat')
                ->action(fn (array $data, Action $action) => $this->saveItem($data, [], $action, created: true)),
            Action::make('bundles')
                ->label('Paketlər')
                ->icon('heroicon-o-gift')
                ->color('gray')
                ->url(fn () => Bundles::getUrl()),
        ];
    }

    /** Writes the item and its price, then its pictures. */
    protected function saveItem(array $data, array $before, Action $action, bool $created = false): void
    {
        $id = (string) $data['id'];
        $item = CatalogForms::itemJson($data, $before);
        $this->runKiy($action, fn ($api) => $api->saveItem($id, $item, CatalogForms::styleJson($data), (int) ($data['chalk'] ?? 0), (int) ($data['gold'] ?? 0)),
            ($created ? 'Əşya yaradıldı: ' : 'Əşya yeniləndi: ').$data['name']);
        try {
            $pics = CatalogForms::uploadPictures($this->kiy(), $id, $data);
            if ($pics) {
                Notification::make()->title(count($pics).' şəkil yükləndi')->body(implode(', ', $pics))->success()->send();
            }
        } catch (KiyApiException $e) {
            static::notifyKiyError($e);
        }
        $this->flushCachedTableRecords();
    }

    public function catalog(): array
    {
        return $this->tryKiy(fn ($api) => $api->catalog(), [], notify: false) ?? [];
    }

    protected function distinct(string $field): array
    {
        $values = array_unique(array_filter(array_column($this->catalog()['items'] ?? [], $field), 'filled'));
        sort($values);

        return array_combine($values, $values);
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?string $search, ?array $filters, ?string $sortColumn, ?string $sortDirection): array {
                $items = $this->tryKiy(fn ($api) => $api->catalog()['items'] ?? [], []);
                foreach (['slot', 'type', 'rarity'] as $f) {
                    $v = $filters[$f]['value'] ?? null;
                    if (filled($v)) {
                        $items = array_filter($items, fn ($it) => ($it[$f] ?? null) === $v);
                    }
                }
                if (filled($search)) {
                    $q = Str::lower(trim($search));
                    $items = array_filter($items, fn ($it) => str_contains(Str::lower(($it['id'] ?? '').' '.($it['name'] ?? '')), $q));
                }
                if (filled($sortColumn)) {
                    usort($items, function ($a, $b) use ($sortColumn) {
                        $va = $sortColumn === 'price' ? max($a['gold'] ?? 0, ($a['chalk'] ?? 0) / 100) : ($a[$sortColumn] ?? null);
                        $vb = $sortColumn === 'price' ? max($b['gold'] ?? 0, ($b['chalk'] ?? 0) / 100) : ($b[$sortColumn] ?? null);

                        return $va <=> $vb;
                    });
                    if ($sortDirection === 'desc') {
                        $items = array_reverse($items);
                    }
                }

                $out = [];
                foreach ($items as $it) {
                    $out[$it['id']] = $it + ['__key' => $it['id']];
                }

                return $out;
            })
            ->searchable()
            ->searchPlaceholder('Əşya adı və ya ID')
            ->paginated([25, 50, 100, 'all'])
            ->defaultPaginationPageOption(50)
            ->filters([
                SelectFilter::make('slot')->label('Yer (slot)')->options(fn () => $this->distinct('slot')),
                SelectFilter::make('type')->label('Növ')->options(fn () => $this->distinct('type')),
                SelectFilter::make('rarity')->label('Nadirlik')->options(fn () => $this->distinct('rarity')),
            ])
            ->columns([
                TextColumn::make('name')->label('Əşya')->weight('bold')->description(fn (array $record) => $record['id'])->sortable(),
                TextColumn::make('slot')->label('Slot')->badge()->color('gray')->sortable(),
                TextColumn::make('type')->label('Növ')->color('gray')->toggleable(isToggledHiddenByDefault: true),
                TextColumn::make('rarity')->label('Nadirlik')->badge()->sortable()
                    ->color(fn (?string $state) => self::RARITY_COLORS[$state] ?? 'gray'),
                TextColumn::make('price')->alignEnd()->label('Qiymət')->sortable()
                    ->state(fn (array $record) => self::priceLabel($record))
                    ->color(fn (array $record) => ($record['gold'] ?? 0) > 0 ? 'primary' : null),
                TextColumn::make('owners')->alignEnd()->label('Sahib')->numeric()->sortable(),
                TextColumn::make('stock')->label('Satılıb / limit')
                    ->state(fn (array $record) => ($record['limited'] ?? 0) > 0 ? ($record['sold'] ?? 0).' / '.$record['limited'] : (($record['sold'] ?? 0) ?: '—'))
                    ->color(fn (array $record) => ($record['limited'] ?? 0) > 0 && ($record['sold'] ?? 0) >= $record['limited'] ? 'danger' : null),
                TextColumn::make('tags')->label('Qeydlər')->badge()->color('gray')
                    ->state(fn (array $record) => array_values(array_filter([
                        ($record['isDefault'] ?? false) ? 'standart' : null,
                        ($record['free'] ?? false) ? 'pulsuz' : null,
                        ($record['earnOnly'] ?? false) ? 'yalnız qazanılır' : null,
                        ($record['bundleOnly'] ?? false) ? 'yalnız paketdə' : null,
                        ($record['numbered'] ?? false) ? 'nömrəli' : null,
                        ($record['hidden'] ?? false) ? 'gizli' : null,
                    ])))
                    ->color(fn (string $state) => $state === 'gizli' ? 'danger' : 'gray'),
            ])
            ->recordActions([
                Action::make('edit')
                    ->label('Redaktə')
                    ->icon('heroicon-o-pencil-square')
                    ->modalWidth('4xl')
                    ->modalHeading(fn (array $record) => 'Redaktə: '.($record['name'] ?? $record['id']))
                    ->modalDescription('Dəyişiklik mağazada və oyunda dərhal görünür; sahiblərin əşyası qalır.')
                    ->fillForm(fn (array $record) => CatalogForms::itemState($this->tryKiy(fn ($api) => $api->catalogItem($record['id']), []) ?? []))
                    ->schema(CatalogForms::item(fn () => $this->schemaOf(), creating: false))
                    ->modalSubmitActionLabel('Saxla')
                    ->action(function (array $record, array $data, Action $action) {
                        $before = $this->tryKiy(fn ($api) => $api->catalogItem($record['id'])['item'] ?? [], []) ?? [];
                        $this->saveItem(['id' => $record['id'], 'type' => $before['type'] ?? $record['type']] + $data, $before, $action);
                    }),
                ActionGroup::make([
                Action::make('price')
                    ->label('Qiymət')
                    ->icon('heroicon-o-currency-dollar')
                    ->color('primary')
                    ->fillForm(fn (array $record) => ['chalk' => $record['chalk'] ?? 0, 'gold' => $record['gold'] ?? 0])
                    ->schema([
                        TextInput::make('chalk')->label('Təbaşir')->required()->integer()->minValue(0)->maxValue(10_000_000),
                        TextInput::make('gold')->label('Qızıl')->required()->integer()->minValue(0)->maxValue(1_000_000)
                            ->rules([fn (Get $get) => function (string $attribute, $value, Closure $fail) use ($get) {
                                if ((int) $value > 0 && (int) $get('chalk') > 0) {
                                    $fail('Qiymət ya təbaşirlə, ya qızılla olur: biri 0 olmalıdır.');
                                }
                            }])
                            ->helperText('Biri 0 olmalıdır. economy.json yazılır və server dərhal yeni qiyməti işlədir.'),
                    ])
                    ->requiresConfirmation()
                    ->modalHeading(fn (array $record) => 'Qiyməti dəyiş: '.($record['name'] ?? $record['id']))
                    ->modalDescription(fn (array $record) => 'İndiki qiymət: '.self::priceLabel($record).'. Dəyişiklik mağazada dərhal görünür.')
                    ->modalSubmitActionLabel('Saxla')
                    ->action(function (array $record, array $data, Action $action) {
                        $this->runKiy($action, fn ($api) => $api->setPrice($record['id'], (int) $data['chalk'], (int) $data['gold']),
                            'Qiymət yeniləndi: '.($record['name'] ?? $record['id']));
                        $this->flushCachedTableRecords();
                    }),
                Action::make('hide')
                    ->label(fn (array $record) => ($record['hidden'] ?? false) ? 'Mağazada göstər' : 'Mağazada gizlət')
                    ->icon(fn (array $record) => ($record['hidden'] ?? false) ? 'heroicon-o-eye' : 'heroicon-o-eye-slash')
                    ->visible(fn (array $record) => ! ($record['isDefault'] ?? false) && ! ($record['free'] ?? false))
                    ->requiresConfirmation()
                    ->modalDescription('Gizli əşya mağazada görünmür və satılmır; sahibləri onu saxlayır və geyinir.')
                    ->action(function (array $record, Action $action) {
                        $hide = ! ($record['hidden'] ?? false);
                        $this->runKiy($action, fn ($api) => $api->hideItem($record['id'], $hide),
                            ($hide ? 'Gizlədildi: ' : 'Mağazaya qaytarıldı: ').($record['name'] ?? $record['id']));
                        $this->flushCachedTableRecords();
                    }),
                Action::make('delete')
                    ->label('Sil')
                    ->icon('heroicon-o-trash')
                    ->color('danger')
                    ->visible(fn (array $record) => ! ($record['isDefault'] ?? false) && ($record['owners'] ?? 0) === 0 && ($record['sold'] ?? 0) === 0)
                    ->requiresConfirmation()
                    ->modalHeading(fn (array $record) => 'Silinsin? '.($record['name'] ?? $record['id']))
                    ->modalDescription('Əşya kataloqdan və qiymət siyahısından çıxır. Yalnız heç kimdə olmayan və heç bir paketə düşməyən əşya silinir; konfiqurasiya tarixçəsindən geri qaytarmaq olar.')
                    ->action(function (array $record, Action $action) {
                        $this->runKiy($action, fn ($api) => $api->deleteItem($record['id']), 'Silindi: '.($record['name'] ?? $record['id']));
                        $this->flushCachedTableRecords();
                    }),
                ])->label('Daha çox')->icon('heroicon-m-ellipsis-vertical'),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Kataloq yüklənmədi' : 'Əşya tapılmadı')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-sparkles');
    }

    public static function priceLabel(array $it): string
    {
        if (($it['gold'] ?? 0) > 0) {
            return number_format($it['gold']).' qızıl';
        }
        if (($it['chalk'] ?? 0) > 0) {
            return number_format($it['chalk']).' təbaşir';
        }

        return 'pulsuz';
    }
}
