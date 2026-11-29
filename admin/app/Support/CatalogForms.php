<?php

namespace App\Support;

use App\Services\KiyApi;
use Closure;
use Filament\Forms\Components\FileUpload;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\Textarea;
use Filament\Forms\Components\TextInput;
use Filament\Forms\Components\Toggle;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Utilities\Get;
use Illuminate\Support\Facades\Storage;

/**
 * The bundle form of the Paketlər page and the picture upload both pages use. Items are made in the item studio
 * (ItemStudio.php, StudioLooks.php).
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
            // an empty uploader's state is [] and reset([]) is false, which filled() counts as a value
            if (! is_string($stored) || $stored === '') {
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

    /** @return array<string, string> */
    protected static function pairs(array $values): array
    {
        $values = array_values(array_filter($values, 'filled'));

        return $values ? array_combine($values, $values) : [];
    }
}
