<?php

namespace App\Support;

use App\Services\KiyApi;
use Closure;
use Filament\Forms\Components\ColorPicker;
use Filament\Forms\Components\FileUpload;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\TagsInput;
use Filament\Forms\Components\Textarea;
use Filament\Forms\Components\TextInput;
use Filament\Forms\Components\Toggle;
use Filament\Schemas\Components\Grid;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Components\Utilities\Set;
use Illuminate\Support\Facades\Storage;

/**
 * The item and bundle forms of the catalog page. An item's look fields differ by type (a cue has zone colours, a table
 * its felt and rail, a ball set its palette): they come from the server's /admin/catalog/schema, which reads them off
 * the items already in catalog.json, so a field the designers add later shows up here with no panel change.
 * Form state: base fields at the top level, looks under "look.*", card texts and CSS-only looks under "style.*".
 */
class CatalogForms
{
    public const TYPES = [
        'cue' => 'Kiy', 'table' => 'Stol', 'ball_set' => 'Daş dəsti', 'pocket_effect' => 'Luza effekti',
        'break_trail' => 'Qırış izi', 'aim_line_style' => 'Nişan xətti', 'victory_effect' => 'Qələbə effekti',
        'avatar_frame' => 'Avatar çərçivəsi', 'avatar_pic' => 'Avatar şəkli', 'nameplate' => 'Ad lövhəsi',
        'emote' => 'Emosiya', 'emote_pack' => 'Emosiya paketi', 'room_decor' => 'Otaq dekoru', 'collection_aura' => 'Kolleksiya aurası',
    ];

    public const RARITIES = ['common' => 'Adi', 'rare' => 'Nadir', 'epic' => 'Epik', 'legendary' => 'Əfsanəvi', 'mythic' => 'Mifik'];

    public const AVAILABILITY = [
        'permanent' => 'Daimi', 'limited' => 'Məhdud tiraj', 'event' => 'Tədbir vaxtı', 'once_per_account' => 'Hesaba bir dəfə (real pul)',
    ];

    protected const LABELS = [
        'forearm' => 'Ön hissə', 'wrap' => 'Sarğı', 'butt' => 'Dib', 'accent' => 'Naxış rəngi', 'shaft' => 'Gövdə (material)',
        'joint' => 'Birləşmə', 'pattern' => 'Naxış', 'glow' => 'Parıltı', 'felt' => 'Çuxa', 'rail' => 'Bort',
        'pocketRing' => 'Luza halqası', 'diamonds' => 'Nişanlar', 'feltPattern' => 'Çuxa naxışı', 'emblem' => 'Mərkəz emblemi',
        'palette' => 'Daş rəngləri (1–7, sonra ağ)', 'eight' => '8 daşı', 'finish' => 'Səth', 'eightNumber' => '8 rəqəmi',
        'body' => 'Daşın gövdəsi', 'primary' => 'Əsas rəng',
        'desc' => 'Kart mətni', 'specs' => 'Xüsusiyyətlər', 'color' => 'Ad rəngi', 'font' => 'Şrift', 'weight' => 'Qalınlıq',
        'italic' => 'Kursiv', 'shadow' => 'Kölgə (CSS)', 'gradient' => 'Qradiyent', 'title' => 'Titul', 'titleColor' => 'Titul rəngi',
        'ring' => 'Halqa (CSS gradient)', 'hole' => 'Şəkil dəliyi (0–1)', 'bubble' => 'Balon rəngi', 'text' => 'Mətn rəngi',
        'iconBg' => 'İkon fonu', 'icon' => 'İkon rəngi',
    ];

    /** Base fields every item has; the panel never sends a look field under these names. */
    protected const BASE = [
        'id', 'type', 'slot', 'name', 'nameEn', 'nameRu', 'nameTr', 'rarity', 'acquisition', 'isDefault', 'free', 'earnOnly',
        'bundleOnly', 'pack', 'limited', 'numbered', 'tags', 'requires', 'hidden',
    ];

    /** @param  Closure(): array  $schema  the server's catalog schema (memoised by the page) */
    public static function item(Closure $schema, bool $creating): array
    {
        $types = function () use ($schema) {
            $out = [];
            foreach (array_keys($schema()['types'] ?? []) as $t) {
                $out[$t] = self::TYPES[$t] ?? $t;
            }

            return $out;
        };

        return [
            Section::make('Əsas')->columns(2)->schema([
                TextInput::make('id')->label('ID')->required()->disabled(! $creating)->dehydrated()
                    ->regex('/^[a-z0-9_]{3,60}$/')->helperText('Kiçik latın hərfi, rəqəm, _ (məs. cue_novruz_2027). Sonra dəyişmir: şəkillər bu adla axtarılır.'),
                Select::make('type')->label('Növ')->required()->options($types)->live()->disabled(! $creating)->dehydrated()
                    ->afterStateUpdated(function (?string $state, Set $set) use ($schema) {
                        $set('slot', $schema()['types'][$state]['slot'] ?? '');
                    }),
                TextInput::make('name')->label('Ad (AZ)')->required()->maxLength(60),
                TextInput::make('nameEn')->label('Ad (EN)')->maxLength(60),
                TextInput::make('nameRu')->label('Ad (RU)')->maxLength(60),
                TextInput::make('nameTr')->label('Ad (TR)')->maxLength(60),
                Select::make('rarity')->label('Nadirlik')->required()->options(self::RARITIES)->default('rare'),
                Select::make('slot')->label('Yer (slot)')->required()
                    ->options(fn (Get $get) => self::pairs($schema()['types'][$get('type')]['slots'] ?? []))
                    ->helperText('Növə görə özü seçilir; otaq dekorunda divar / işıq / döşəmə / rəf seçin.'),
                TextInput::make('acquisition')->label('Necə əldə olunur')->default('shop')
                    ->datalist(['shop', 'free', 'earned', 'bundle_only', 'collection_complete']),
                TextInput::make('limited')->label('Tiraj (0 = limitsiz)')->integer()->minValue(0)->maxValue(1_000_000)->default(0),
                Toggle::make('numbered')->label('Nömrəli (hər nüsxənin öz nömrəsi)'),
                Toggle::make('earnOnly')->label('Yalnız qazanılır (satılmır)'),
                Toggle::make('bundleOnly')->label('Yalnız paketdə'),
                Toggle::make('hidden')->label('Mağazada gizli')->helperText('Sahibləri saxlayır və geyinir, yenisi satılmır.'),
                Select::make('pack')->label('Emosiya paketi')->options(fn () => self::pairs($schema()['packs'] ?? []))
                    ->visible(fn (Get $get) => $get('type') === 'emote'),
                TagsInput::make('requires')->label('Kolleksiya üçün lazım olan əşyalar (ID)')
                    ->visible(fn (Get $get) => $get('type') === 'collection_aura'),
                TagsInput::make('tags')->label('Teqlər')->columnSpanFull()
                    ->helperText('Məs. animated, glow:gold, emissive, not_for_sale. Oyunun tanıdığı teqlər görünüşə təsir edir.'),
            ]),
            Section::make('Qiymət')->columns(2)->schema([
                TextInput::make('chalk')->label('Təbaşir')->integer()->minValue(0)->maxValue(10_000_000)->default(0),
                TextInput::make('gold')->label('Qızıl')->integer()->minValue(0)->maxValue(1_000_000)->default(0)
                    ->rules([fn (Get $get) => function (string $attribute, $value, Closure $fail) use ($get) {
                        if ((int) $value > 0 && (int) $get('chalk') > 0) {
                            $fail('Qiymət ya təbaşirlə, ya qızılla olur: biri 0 olmalıdır.');
                        }
                    }])
                    ->helperText('İkisi də 0: satılmır (pulsuz, qazanılan və ya paket əşyası).'),
            ]),
            Section::make('Görünüş')->description('Oyundakı 3D görünüş: rənglər və materiallar. Yeni sözlər üçün təklif olunanlardan birini seçin, oyun tanımadığını standartla çəkir.')
                ->columns(2)->visible(fn (Get $get) => ($schema()['types'][$get('type')]['fields'] ?? []) !== [])
                ->schema(fn (Get $get) => self::lookFields($schema()['types'][$get('type')]['fields'] ?? [])),
            Section::make('Kart mətni və stil')->columns(2)
                ->schema(fn (Get $get) => self::styleFields($schema()['types'][$get('type')]['style'] ?? [])),
            Section::make('Şəkillər')->description('İstəyə bağlı. Yüklənən şəkil serverin məzmun qovluğuna düşür və telefon onu növbəti açılışda tətbiq yeniləmədən alır.')
                ->columns(2)->collapsed(! $creating)->schema(fn (Get $get) => self::pictureFields($get('type'))),
        ];
    }

    public static function bundle(Closure $itemOptions, Closure $events, bool $creating): array
    {
        return [
            Section::make('Əsas')->columns(2)->schema([
                TextInput::make('id')->label('ID')->required()->disabled(! $creating)->dehydrated()->regex('/^[a-z0-9_]{3,60}$/')
                    ->helperText('Məs. bundle_novruz_2027'),
                Select::make('rarity')->label('Nadirlik')->required()->options(self::RARITIES)->default('epic'),
                TextInput::make('name')->label('Ad (AZ)')->required()->maxLength(60),
                TextInput::make('nameEn')->label('Ad (EN)')->maxLength(60),
                TextInput::make('nameRu')->label('Ad (RU)')->maxLength(60),
                TextInput::make('nameTr')->label('Ad (TR)')->maxLength(60),
                Select::make('items')->label('Əşyalar')->multiple()->searchable()->required()->minItems(2)->options($itemOptions)->columnSpanFull(),
                TextInput::make('extraGold')->label('Paketlə gələn qızıl')->integer()->minValue(0)->maxValue(100_000)->default(0),
                Toggle::make('hidden')->label('Mağazada gizli'),
            ]),
            Section::make('Satış')->columns(2)->schema([
                Select::make('availability')->label('Mövcudluq')->required()->options(self::AVAILABILITY)->default('permanent')->live(),
                Select::make('event')->label('Tədbir')->options($events)->required(fn (Get $get) => $get('availability') === 'event')
                    ->visible(fn (Get $get) => $get('availability') === 'event'),
                TextInput::make('limited')->label('Tiraj')->integer()->minValue(0)->default(0)
                    ->visible(fn (Get $get) => $get('availability') === 'limited'),
                TextInput::make('product')->label('Mağaza məhsulu (SKU)')->visible(fn (Get $get) => $get('availability') === 'once_per_account')
                    ->required(fn (Get $get) => $get('availability') === 'once_per_account'),
                TextInput::make('usd')->label('Qiymət (USD)')->numeric()->minValue(0)->maxValue(1000)->default(0)
                    ->visible(fn (Get $get) => $get('availability') === 'once_per_account'),
                TextInput::make('price')->label('Qiymət (qızıl)')->integer()->minValue(0)->maxValue(1_000_000)->default(0)
                    ->hidden(fn (Get $get) => $get('availability') === 'once_per_account'),
                TextInput::make('list')->label('Ayrı-ayrı alınsa (üstündən xətt çəkilən qiymət)')->integer()->minValue(0)->default(0)
                    ->hidden(fn (Get $get) => $get('availability') === 'once_per_account'),
            ]),
            Section::make('Kart mətni')->schema([
                Textarea::make('style.desc')->label('Kart mətni')->rows(2)->maxLength(200),
            ]),
            Section::make('Şəkil')->collapsed(! $creating)->schema([
                self::upload('pic_card', 'Kart şəkli (DesignArt/card-<id>)'),
            ]),
        ];
    }

    /** @param  array<string, array{kind: string, values: list<string>}>  $fields */
    protected static function lookFields(array $fields): array
    {
        $out = [];
        foreach ($fields as $key => $f) {
            $label = self::LABELS[$key] ?? $key;
            $values = $f['values'] ?? [];
            $out[] = match ($f['kind'] ?? 'word') {
                'color' => ColorPicker::make("look.$key")->label($label)->hex()
                    ->regex('/^(#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?)?$/'),
                'list' => TagsInput::make("look.$key")->label($label)->suggestions($values)
                    ->helperText('Rəngləri #RRGGBB kimi yazın, Enter ilə ayırın.')->columnSpanFull(),
                default => TextInput::make("look.$key")->label($label)->datalist($values)
                    ->helperText($values ? 'Tanınanlar: '.implode(', ', array_slice($values, 0, 8)).(count($values) > 8 ? '…' : '') : null),
            };
        }

        return $out;
    }

    /** Card text and specs for every type; the CSS-only fields the type's items use (nameplate font, frame ring…). */
    protected static function styleFields(array $style): array
    {
        $out = [
            Textarea::make('style.desc')->label(self::LABELS['desc'])->rows(2)->maxLength(200)->columnSpanFull(),
            TagsInput::make('style.specs')->label(self::LABELS['specs'])->columnSpanFull()
                ->helperText('Hər biri "Başlıq|Mətn", məs. Naxış|Qoz, fil sümüyü uclar'),
        ];
        foreach ($style as $key => $kind) {
            if (in_array($key, ['desc', 'specs'], true)) {
                continue;
            }
            $label = self::LABELS[$key] ?? $key;
            $out[] = match ($kind) {
                'bool' => Toggle::make("style.$key")->label($label),
                'number' => TextInput::make("style.$key")->label($label)->numeric(),
                'list' => TagsInput::make("style.$key")->label($label),
                default => TextInput::make("style.$key")->label($label)->maxLength(300)
                    ->helperText(in_array($key, ['color', 'titleColor', 'bubble', 'text', 'iconBg', 'icon'], true) ? 'CSS rəngi: rgb(…), #RRGGBB' : null),
            };
        }

        return $out;
    }

    protected static function pictureFields(?string $type): array
    {
        $out = [
            self::upload('pic_card', 'Kart şəkli (mağaza kartı)'),
            self::upload('pic_art', 'Əşyanın şəkli (siyahı, profil)'),
        ];
        if ($type === 'cue') {
            $out[] = self::upload('pic_skin', '3D kiy dərisi (CueSkins, uzununa)');
        }
        if ($type === 'table') {
            $out[] = self::upload('pic_felt', 'Çuxa teksturası (Felts)');
        }

        return $out;
    }

    protected static function upload(string $name, string $label): FileUpload
    {
        return FileUpload::make($name)->label($label)->disk('local')->directory('kiy-content-upload')
            ->acceptedFileTypes(['image/png', 'image/jpeg'])->maxSize(4096);
    }

    /** Where each picture field goes on the server (the Resources path the game looks it up by). */
    public const PICTURES = ['pic_card' => 'DesignArt/card-%s', 'pic_art' => 'DesignArt/%s', 'pic_skin' => 'CueSkins/%s', 'pic_felt' => 'Felts/%s'];

    /** Sends the uploaded pictures to the server and removes the temporary files. Returns the paths written. */
    public static function uploadPictures(KiyApi $api, string $id, array $data): array
    {
        $done = [];
        foreach (self::PICTURES as $field => $pattern) {
            $stored = $data[$field] ?? null;
            $stored = is_array($stored) ? reset($stored) : $stored;
            if (! filled($stored)) {
                continue;
            }
            try {
                $bytes = Storage::disk('local')->get($stored);
                $ext = str_starts_with((string) $bytes, "\x89PNG") ? 'png' : 'jpg';
                $path = sprintf($pattern, $id).'.'.$ext;
                $api->putContent($path, (string) $bytes);
                $done[] = $path;
            } finally {
                Storage::disk('local')->delete($stored);
            }
        }

        return $done;
    }

    /** The server's item → the form's state. */
    public static function itemState(array $got): array
    {
        $item = $got['item'] ?? [];
        $state = array_intersect_key($item, array_flip(self::BASE));
        $state['look'] = array_diff_key($item, array_flip(self::BASE));
        $state['style'] = array_diff_key($got['style'] ?? [], ['id' => 1]);
        $state['chalk'] = $got['chalk'] ?? 0;
        $state['gold'] = $got['gold'] ?? 0;

        return $state;
    }

    /**
     * The form's state → the item JSON. Starts from what the file had, so fields the panel does not show (isDefault, free,
     * looks of a type the schema no longer lists) are kept.
     */
    public static function itemJson(array $data, array $before = []): array
    {
        $item = $before;
        foreach (['type', 'slot', 'name', 'rarity', 'acquisition'] as $k) {
            $item[$k] = (string) ($data[$k] ?? ($before[$k] ?? ''));
        }
        foreach (['nameEn', 'nameRu', 'nameTr'] as $k) {
            $v = trim((string) ($data[$k] ?? ''));
            if ($v !== '') {
                $item[$k] = $v;
            } else {
                unset($item[$k]);
            }
        }
        $item['pack'] = (string) ($data['pack'] ?? ($before['pack'] ?? ''));
        $item['limited'] = (int) ($data['limited'] ?? 0);
        foreach (['numbered', 'earnOnly', 'bundleOnly'] as $k) {
            $item[$k] = (bool) ($data[$k] ?? false);
        }
        $item['isDefault'] = (bool) ($before['isDefault'] ?? false);
        $item['free'] = (bool) ($before['free'] ?? false);
        if ($data['hidden'] ?? false) {
            $item['hidden'] = true;
        } else {
            unset($item['hidden']);
        }
        $item['tags'] = array_values($data['tags'] ?? ($before['tags'] ?? []));
        $item['requires'] = array_values($data['requires'] ?? ($before['requires'] ?? []));
        foreach ($data['look'] ?? [] as $k => $v) {
            if (in_array($k, self::BASE, true)) {
                continue;
            }
            $item[$k] = is_array($v) ? array_values($v) : (string) ($v ?? '');
        }

        return $item;
    }

    /** The form's style fields → the style JSON (empty values dropped; [] removes the style). */
    public static function styleJson(array $data): array
    {
        $style = [];
        foreach ($data['style'] ?? [] as $k => $v) {
            if ($v === null || $v === '' || $v === []) {
                continue;
            }
            $style[$k] = match (true) {
                is_array($v) => array_values($v),
                is_bool($v) => $v,
                $k === 'hole' => (float) $v,
                default => (string) $v,
            };
        }

        return $style;
    }

    /** @return array<string, string> */
    protected static function pairs(array $values): array
    {
        $values = array_values(array_filter($values, 'filled'));

        return $values ? array_combine($values, $values) : [];
    }
}
