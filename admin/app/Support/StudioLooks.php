<?php

namespace App\Support;

use Filament\Forms\Components\ColorPicker;
use Filament\Forms\Components\FileUpload;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\Toggle;
use Filament\Forms\Components\ToggleButtons;
use Filament\Forms\Components\TextInput;
use Filament\Schemas\Components\Grid;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Components\Utilities\Set;

/**
 * The item studio's look step: plain words and colour pickers per item type, the ready-made colour sets, and the
 * translation between them and catalog.json (an item's look fields, its card style). public/js/kiy/studio.js does the
 * same translation in the browser for the live preview; keep the two in step.
 */
class StudioLooks
{
    public const TYPES = [
        'cue' => 'Kiy', 'table' => 'Stol', 'ball_set' => 'Daş dəsti', 'avatar_frame' => 'Avatar çərçivəsi',
        'nameplate' => 'Ad lövhəsi', 'pocket_effect' => 'Luza effekti', 'break_trail' => 'Qırış izi', 'aim_line_style' => 'Nişan xətti',
        'victory_effect' => 'Qələbə effekti', 'emote' => 'Emosiya', 'avatar_pic' => 'Avatar şəkli', 'room_decor' => 'Otaq dekoru',
    ];

    /** Types whose look is a picture the user uploads (the look step's "ownArt"), not one the studio draws. */
    public const PICTURE_TYPES = ['avatar_pic', 'room_decor'];

    public const TYPE_ICONS = [
        'cue' => 'heroicon-o-pencil', 'table' => 'heroicon-o-rectangle-group', 'ball_set' => 'heroicon-o-circle-stack',
        'avatar_frame' => 'heroicon-o-user-circle', 'nameplate' => 'heroicon-o-identification', 'pocket_effect' => 'heroicon-o-sparkles',
        'break_trail' => 'heroicon-o-bolt', 'aim_line_style' => 'heroicon-o-viewfinder-circle', 'victory_effect' => 'heroicon-o-trophy',
        'emote' => 'heroicon-o-chat-bubble-left-ellipsis', 'avatar_pic' => 'heroicon-o-photo', 'room_decor' => 'heroicon-o-home-modern',
    ];

    public const PREFIX = [
        'cue' => 'cue_', 'table' => 'table_', 'ball_set' => 'balls_', 'avatar_frame' => 'frame_', 'nameplate' => 'name_',
        'pocket_effect' => 'pocket_', 'break_trail' => 'trail_', 'aim_line_style' => 'aim_', 'victory_effect' => 'victory_',
        'emote' => 'emote_', 'avatar_pic' => 'avatar_', 'room_decor' => 'decor_',
    ];

    public const SALES = [
        'shop_gold' => 'Mağazada · qızılla', 'shop_chalk' => 'Mağazada · təbaşirlə',
        'earn' => 'Yalnız qazanılır (turnir, mövsüm)', 'bundle' => 'Yalnız paketin içində',
        'free' => 'Pulsuz · hamıda var',
    ];

    /** The ways of getting an item the studio understands; anything else (an emote pack, the collection aura) it keeps as it is. */
    private const PLAIN_ACQUISITIONS = ['shop', 'earned', 'bundle_only', 'free'];

    /** An item got some other way than the studio's choices: saving it must not turn it into a shop item. */
    public static function isSpecialSale(array $item): bool
    {
        return $item !== [] && (filled($item['pack'] ?? '') || ! in_array($item['acquisition'] ?? 'shop', self::PLAIN_ACQUISITIONS, true));
    }

    /** @return array<string, string> the sale choices for this item ("as it is" only for a special one) */
    public static function saleOptions(array $before): array
    {
        if (! self::isSpecialSale($before)) {
            return self::SALES;
        }
        $how = filled($before['pack'] ?? '') ? 'emosiya paketinin içində' : (string) ($before['acquisition'] ?? '');

        return ['keep' => 'Olduğu kimi saxla ('.$how.')'] + self::SALES;
    }

    public const SALE_ICONS = ['shop_gold' => 'heroicon-o-currency-dollar', 'shop_chalk' => 'heroicon-o-cube', 'earn' => 'heroicon-o-trophy', 'bundle' => 'heroicon-o-gift', 'free' => 'heroicon-o-check-badge'];

    /** Everything a template fills in (copied from the chosen item). */
    public const LOOK_KEYS = [
        'look', 'glowOn', 'glow2', 'ring0', 'ring1', 'ring2', 'ring3', 'ringWidth', 'npColor', 'npGradient', 'npFont', 'npWeight', 'npItalic',
        'npGlow', 'npGlowColor', 'npTitle', 'npTitleColor', 'emSymbol', 'emBubble', 'emText', 'emIconBg', 'emIcon',
    ];

    public const PATTERNS = [
        '' => 'Naxışsız', 'points' => 'Klassik uclar', 'ivory_points' => 'Fil sümüyü uclar', 'pinstripe' => 'İncə zolaqlar',
        'amber_resin_flakes' => 'Kəhrəba ləkələri', 'seed_dots' => 'Nar dənələri', 'diagonal_waves' => 'Diaqonal dalğalar',
        'carpet_border_stripes' => 'Xalça haşiyəsi', 'carbon_weave' => 'Karbon toxuma', 'white_marble_gold_veins' => 'Mərmər, qızıl damarlar',
        'neon_lines_cyan_magenta' => 'Neon xətlər', 'engraved_gold' => 'Qızıl həkk',
    ];

    public const SHAFTS = ['maple' => 'Ağcaqayın (açıq)', 'carbon' => 'Karbon (tünd)'];

    public const JOINTS = ['gold' => 'Qızıl', 'silver' => 'Gümüş', 'emerald_ring' => 'Gümüş + zümrüd halqa'];

    public const RAILS = [
        'walnut' => 'Qoz', 'walnut_brass' => 'Qoz, pirinc haşiyə', 'light_oak' => 'Açıq palıd', 'white_oak' => 'Ağ palıd', 'mahogany' => 'Qırmızı ağac',
        'ebony' => 'Abanoz', 'black_lacquer' => 'Qara lak', 'matte_black' => 'Tutqun qara', 'white_marble' => 'Ağ mərmər',
        'black_neon_edge' => 'Qara, neon kənar', 'engraved_gold' => 'Qızıl həkk',
    ];

    public const RINGS = ['brass' => 'Pirinc', 'chrome' => 'Xrom', 'black' => 'Qara', 'rose_gold' => 'Qızılgül', 'neon' => 'Neon'];

    public const SIGHTS = ['pearl' => 'Mirvari', 'gold' => 'Qızıl', 'cyan_magenta' => 'Neon'];

    public const FELT_PATTERNS = ['' => 'Sadə', 'soft_waves' => 'Yumşaq dalğalar', 'carpet_border' => 'Xalça haşiyəsi', 'neon_cushion_glow' => 'Neon kənar'];

    public const EMBLEMS = ['' => 'Yoxdur', 'K_monogram_faint' => 'Solğun K', 'gold_K_emblem' => 'Qızıl K', 'carpet_medallion' => 'Xalça medalyonu'];

    public const FINISHES = [
        'gloss' => 'Parlaq', 'satin' => 'Tutqun (atlaz)', 'marble_veins' => 'Mərmər damarlı', 'glass_core' => 'Şüşə',
        'galaxy' => 'Qalaktika', 'emissive_ring' => 'Tünd, neon xətli', 'black_lacquer_gold' => 'Qara lak, qızıl',
        'seed_texture' => 'Nar toxuması',
    ];

    /** Ready-made colour sets: one tap fills every colour of the step. */
    public const CUE_PRESETS = [
        'qoz' => ['Klassik qoz', ['forearm' => '#4A2B17', 'wrap' => '#1B1B1D', 'butt' => '#3A2416', 'accent' => '#F2E6CF']],
        'abanoz' => ['Gecə abanozu', ['forearm' => '#0E0E10', 'wrap' => '#18181B', 'butt' => '#0E0E10', 'accent' => '#C9CED6']],
        'kehreba' => ['Kəhrəba', ['forearm' => '#7A4A12', 'wrap' => '#2A1A0C', 'butt' => '#5A3410', 'accent' => '#F0B24A']],
        'yaqut' => ['Yaqut', ['forearm' => '#6A0F1E', 'wrap' => '#1A0A0E', 'butt' => '#4A0A14', 'accent' => '#E3BC6A']],
        'deniz' => ['Xəzər', ['forearm' => '#0B2A4A', 'wrap' => '#0A1522', 'butt' => '#0B1E30', 'accent' => '#8DB3FA']],
        'benovse' => ['Bənövşə', ['forearm' => '#3A1E5A', 'wrap' => '#16101E', 'butt' => '#2A1A40', 'accent' => '#D8B8FF']],
    ];

    public const FELT_PRESETS = [
        '#0B5C41' => 'Zümrüd', '#1E4E8C' => 'Turnir mavisi', '#6A1A26' => 'Bordo', '#2A2D33' => 'Qrafit', '#4B2A6E' => 'Bənövşəyi', '#8A6A3A' => 'Qum',
    ];

    public const BALL_PRESETS = [
        'klassik' => ['Klassik', ['#E8B522', '#1F4FB4', '#C8202C', '#5A2A8A', '#E06A1C', '#1F7A3A', '#7A1E1E', '#F4F0E4'], '#121212'],
        'pastel' => ['Pastel', ['#F4D98A', '#9DB8F0', '#F0A3A8', '#C3A8E8', '#F5C29A', '#A8DCC0', '#D8A0A0', '#FFFDF6'], '#3A3A46'],
        'neon' => ['Neon', ['#FFE84A', '#3EE6FF', '#FF4A7A', '#B26BFF', '#FF9A3E', '#4AFF9A', '#FF5FE0', '#F2F6FF'], '#0B0B12'],
        'deniz' => ['Dəniz', ['#E3C77A', '#1E5A9A', '#2A8AA8', '#3A4A9A', '#D9965A', '#1F7A6A', '#2A3A6A', '#F2F4F6'], '#0B1E30'],
        'saray' => ['Qızıl saray', ['#E3BC6A', '#C9A35A', '#B08A40', '#D8B878', '#9A7A3A', '#E8CC8A', '#7A5A2A', '#FFF6E0'], '#141416'],
        'mono' => ['Ağ-qara', ['#E8E8E8', '#C0C0C4', '#909096', '#606066', '#404046', '#2A2A30', '#18181C', '#FFFFFF'], '#050506'],
    ];

    public const FRAME_PRESETS = [
        'qizil' => ['Qızıl', ['#FCE9B6', '#94672A', '#E3BC6A', '#5E401A']],
        'gumus' => ['Gümüş', ['#F4F6F9', '#69717C', '#D3D8DF', '#3E444C']],
        'burunc' => ['Bürünc', ['#F0C49A', '#7A4A2A', '#C98A5A', '#4A2A16']],
        'yaqut' => ['Yaqut', ['#FFC2C8', '#8A0F22', '#E0485A', '#4A0610']],
        'zumrud' => ['Zümrüd', ['#C2F5DE', '#0F6A46', '#3EC48A', '#063A26']],
        'neon' => ['Neon', ['#E8FCFF', '#3EE6FF', '#FF8FE6', '#2A1A5A']],
    ];

    public const HOLES = ['thin' => 0.62, 'medium' => 0.548, 'thick' => 0.46];

    public const EMOJIS = ['🎱', '🔥', '👏', '👍', '🎯', '🏆', '😮', '🤔', '😂', '💥', '⚡', '❤️', '👋', '🙏', '😎', '🤝'];

    public const EFFECT_COLOURS = ['#FCE9B6' => 'Qızıl', '#FFC24A' => 'Alov', '#A0C8FF' => 'Buz', '#3EE6FF' => 'Neon', '#F0776D' => 'Yaqut', '#56D3A4' => 'Zümrüd', '#C3A8E8' => 'Bənövşə', '#FFFFFF' => 'Ağ'];

    /**
     * Every key the look step can show, empty: Livewire only keeps what the form state already has, and the look
     * step's fields appear after the page opened (when a type is picked).
     */
    public static function blank(): array
    {
        $keys = array_merge(self::LOOK_KEYS, ['cuePreset', 'feltPreset', 'ballPreset', 'framePreset', 'fxPreset', 'ownArt', 'ownCard', 'slot', 'specs']);
        $blank = array_fill_keys($keys, null);
        $blank['look'] = ['palette' => array_fill(0, 8, null)];

        return $blank;
    }

    public static function prefix(string $type): string
    {
        return self::PREFIX[$type] ?? 'item_';
    }

    /** "Novruz kiyi" → "novruz_kiyi" (Azerbaijani letters to plain latin). */
    public static function slug(string $name): string
    {
        $s = mb_strtolower(trim($name));
        $s = strtr($s, ['ə' => 'e', 'ş' => 's', 'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ü' => 'u', 'i̇' => 'i']);
        $s = preg_replace('/[^a-z0-9]+/', '_', \Illuminate\Support\Str::ascii($s));

        return trim((string) $s, '_') ?: 'yeni';
    }

    // ---------------------------------------------------------------- the look step

    public static function fields(?string $type): array
    {
        return match ($type) {
            'cue' => self::cue(),
            'table' => self::table(),
            'ball_set' => self::balls(),
            'avatar_frame' => self::frame(),
            'nameplate' => self::nameplate(),
            'pocket_effect', 'break_trail', 'aim_line_style', 'victory_effect' => self::effect(),
            'emote' => self::emote(),
            'avatar_pic', 'room_decor' => self::picture($type),
            default => [\Filament\Schemas\Components\Text::make('Əvvəl birinci addımda növü seçin.')],
        };
    }

    protected static function colour(string $name, string $label): ColorPicker
    {
        return ColorPicker::make($name)->label($label)->hex()->live(debounce: 250)->regex(self::HEX)
            ->validationMessages(['regex' => '«'.$label.'» sahəsində düzgün HEX rəng kodu olmalıdır (məs. #3EE6FF).']);
    }

    private const HEX = '/^#[0-9A-Fa-f]{6}$/';

    /**
     * A table's glow may be two colours, "#3EE6FF,#FF4FD8" (the design's "emissive:" tag: the neon tables' cyan and
     * magenta). The form keeps the first in look.glow and the second in glow2.
     *
     * @return array{0: string, 1: ?string}
     */
    public static function splitGlow(?string $glow): array
    {
        $parts = array_values(array_filter(array_map('trim', explode(',', (string) $glow)), fn ($c) => $c !== ''));

        return [$parts[0] ?? '', $parts[1] ?? null];
    }

    /** The form's two glow colours → catalog.json's glow ("#A" or "#A,#B"). */
    public static function joinGlow(?string $first, ?string $second): string
    {
        $first = trim((string) $first);
        $second = trim((string) $second);

        return $first !== '' && $second !== '' ? $first.','.$second : $first;
    }

    protected static function preset(string $name, string $label, array $options, \Closure $apply): ToggleButtons
    {
        return ToggleButtons::make($name)->label($label)->inline()->options($options)->live()->dehydrated(false)
            ->afterStateUpdated(fn (?string $state, Set $set) => $state ? $apply($state, $set) : null);
    }

    protected static function cue(): array
    {
        return [
            self::preset('cuePreset', 'Hazır rəng dəsti', array_map(fn ($p) => $p[0], self::CUE_PRESETS), function ($k, Set $set) {
                foreach (self::CUE_PRESETS[$k][1] as $f => $c) {
                    $set("look.$f", $c);
                }
            }),
            Section::make('Rənglər')->description('Kiyin hissələri: ucdan (sol) dibə (sağ).')->columns(2)->schema([
                self::colour('look.forearm', 'Ön hissə'),
                self::colour('look.accent', 'Naxış rəngi'),
                self::colour('look.wrap', 'Tutacaq (sarğı)'),
                self::colour('look.butt', 'Dib'),
            ]),
            Section::make('Material və naxış')->columns(2)->schema([
                ToggleButtons::make('look.shaft')->label('Gövdə')->inline()->options(self::SHAFTS)->default('maple')->live(),
                ToggleButtons::make('look.joint')->label('Birləşmə')->inline()->options(self::JOINTS)->default('gold')->live(),
                Select::make('look.pattern')->label('Naxış')->options(self::PATTERNS)->live()->native(false)->columnSpanFull(),
                Toggle::make('glowOn')->label('Parıltı')->live(),
                self::colour('look.glow', 'Parıltının rəngi')->visible(fn (Get $get) => (bool) $get('glowOn')),
            ]),
        ];
    }

    protected static function table(): array
    {
        return [
            self::preset('feltPreset', 'Çuxa rəngi (hazır)', self::FELT_PRESETS, fn ($c, Set $set) => $set('look.felt', $c)),
            Section::make('Stol')->columns(2)->schema([
                self::colour('look.felt', 'Çuxa (mahud)'),
                Select::make('look.rail')->label('Bort')->options(self::RAILS)->live()->native(false),
                ToggleButtons::make('look.pocketRing')->label('Luza halqası')->inline()->options(self::RINGS)->live()->columnSpanFull(),
                ToggleButtons::make('look.diamonds')->label('Nişanlar (bortda)')->inline()->options(self::SIGHTS)->live(),
                Select::make('look.feltPattern')->label('Çuxada naxış')->options(self::FELT_PATTERNS)->live()->native(false),
                Select::make('look.emblem')->label('Mərkəzdə emblem')->options(self::EMBLEMS)->live()->native(false),
                Toggle::make('glowOn')->label('Stolun ətrafında parıltı')->live()->columnSpanFull(),
                self::colour('look.glow', 'Parıltının rəngi')->visible(fn (Get $get) => (bool) $get('glowOn')),
                self::colour('glow2', 'İkinci parıltı rəngi')->nullable()->visible(fn (Get $get) => (bool) $get('glowOn'))
                    ->helperText('İstəyə görə: neon stollar kimi iki rəngli parıltı (məs. mavi + çəhrayı). Boş qalsa, parıltı tək rəngdir.'),
            ]),
        ];
    }

    protected static function balls(): array
    {
        $names = ['1 (sarı)', '2 (mavi)', '3 (qırmızı)', '4 (bənövşəyi)', '5 (narıncı)', '6 (yaşıl)', '7 (tünd qırmızı)', 'Ağ daş'];
        $pickers = [];
        foreach ($names as $i => $n) {
            $pickers[] = self::colour("look.palette.$i", $n);
        }

        return [
            self::preset('ballPreset', 'Hazır rəng dəsti', array_map(fn ($p) => $p[0], self::BALL_PRESETS), function ($k, Set $set) {
                foreach (self::BALL_PRESETS[$k][1] as $i => $c) {
                    $set("look.palette.$i", $c);
                }
                $set('look.eight', self::BALL_PRESETS[$k][2]);
            }),
            Section::make('Daşların rəngi')->description('9–15 zolaqlı daşlar 1–7-nin rəngini götürür.')->columns(['default' => 2, 'md' => 4])->schema($pickers),
            Section::make('8 və səth')->columns(2)->schema([
                self::colour('look.eight', '8 daşı'),
                Select::make('look.finish')->label('Səth')->options(self::FINISHES)->live()->native(false)->default('gloss'),
            ]),
        ];
    }

    protected static function frame(): array
    {
        return [
            self::preset('framePreset', 'Hazır çərçivə', array_map(fn ($p) => $p[0], self::FRAME_PRESETS), function ($k, Set $set) {
                foreach (self::FRAME_PRESETS[$k][1] as $i => $c) {
                    $set("ring$i", $c);
                }
            }),
            Section::make('Halqa')->description('Metal kimi parlaması üçün açıq və tünd tonlar növbələşir.')->columns(['default' => 2, 'md' => 4])->schema([
                self::colour('ring0', 'Açıq ton'),
                self::colour('ring1', 'Tünd ton'),
                self::colour('ring2', 'Orta ton'),
                self::colour('ring3', 'Ən tünd'),
            ]),
            ToggleButtons::make('ringWidth')->label('Qalınlıq')->inline()->options(['thin' => 'İncə', 'medium' => 'Orta', 'thick' => 'Qalın'])->default('medium')->live(),
        ];
    }

    protected static function nameplate(): array
    {
        return [
            Section::make('Ad')->columns(2)->schema([
                Toggle::make('npGradient')->label('Qızılı qradiyent')->live(),
                self::colour('npColor', 'Adın rəngi')->visible(fn (Get $get) => ! $get('npGradient')),
                ToggleButtons::make('npFont')->label('Şrift')->inline()->options(['sans' => 'Sadə', 'serif' => 'Zərif (serif)'])->default('sans')->live(),
                ToggleButtons::make('npWeight')->label('Qalınlıq')->inline()->options(['600' => 'Normal', '700' => 'Qalın', '800' => 'Çox qalın'])->default('700')->live(),
                Toggle::make('npItalic')->label('Kursiv')->live(),
                Toggle::make('npGlow')->label('Parıltı')->live(),
                self::colour('npGlowColor', 'Parıltının rəngi')->visible(fn (Get $get) => (bool) $get('npGlow')),
            ]),
            Section::make('Titul')->description('Adın altında kiçik hərflərlə yazılır, məs. "Bort ustası".')->columns(2)->schema([
                TextInput::make('npTitle')->label('Titul')->maxLength(30)->live(onBlur: true),
                self::colour('npTitleColor', 'Titulun rəngi'),
            ]),
        ];
    }

    protected static function effect(): array
    {
        return [
            self::preset('fxPreset', 'Hazır rəng', self::EFFECT_COLOURS, fn ($c, Set $set) => $set('look.primary', $c)),
            self::colour('look.primary', 'Rəng'),
        ];
    }

    protected static function emote(): array
    {
        return [
            ToggleButtons::make('emSymbol')->label('Simvol')->inline()->options(array_combine(self::EMOJIS, self::EMOJIS))->default('🎱')->live(),
            Section::make('Rənglər')->columns(2)->schema([
                self::colour('emBubble', 'Balon'),
                self::colour('emText', 'Mətn'),
                self::colour('emIconBg', 'Simvolun fonu'),
            ]),
        ];
    }

    protected static function picture(string $type): array
    {
        return [
            FileUpload::make('ownArt')->label($type === 'avatar_pic' ? 'Avatar şəkli (kvadrat, ən azı 256 px)' : 'Dekorun şəkli')
                ->disk('local')->directory('kiy-content-upload')->image()->imageEditor()
                ->acceptedFileTypes(['image/png', 'image/jpeg'])->maxSize(4096)->required(fn ($livewire) => ($livewire->item ?? null) === null),
            Select::make('slot')->label('Otağın hansı hissəsi?')->visible($type === 'room_decor')
                ->options(['room_wall' => 'Divar', 'room_light' => 'İşıq', 'room_floor' => 'Döşəmə', 'room_shelf' => 'Rəf']),
        ];
    }

    // ---------------------------------------------------------------- catalog.json ⇄ form

    /** The server's item (GET /admin/catalog/items/{id}) → the studio's form state. */
    public static function state(array $got): array
    {
        $item = $got['item'] ?? [];
        $style = $got['style'] ?? [];
        $base = ['id', 'type', 'slot', 'name', 'nameEn', 'nameRu', 'nameTr', 'rarity', 'acquisition', 'isDefault', 'free', 'earnOnly', 'bundleOnly', 'pack', 'limited', 'numbered', 'tags', 'requires', 'hidden'];
        $look = array_diff_key($item, array_flip($base));
        if (isset($look['palette']) && is_array($look['palette'])) {
            $look['palette'] = array_values($look['palette']) + array_fill(0, 8, '#FFFFFF');
        }
        $gold = (int) ($got['gold'] ?? 0);
        $chalk = (int) ($got['chalk'] ?? 0);
        $sale = match (true) {
            self::isSpecialSale($item) => 'keep',
            (bool) ($item['free'] ?? false) => 'free',
            (bool) ($item['earnOnly'] ?? false) => 'earn',
            (bool) ($item['bundleOnly'] ?? false) => 'bundle',
            $chalk > 0 => 'shop_chalk',
            default => 'shop_gold',
        };
        $rings = KiyColours::hexes($style['ring'] ?? '');
        $hole = (float) ($style['hole'] ?? 0.548);
        $glowCol = KiyColours::first($style['shadow'] ?? '');
        [$glow, $glow2] = self::splitGlow($look['glow'] ?? '');
        if (array_key_exists('glow', $look)) {
            $look['glow'] = $glow;
        }

        return [
            'id' => $item['id'] ?? null, 'type' => $item['type'] ?? null, 'slot' => $item['slot'] ?? null, 'name' => $item['name'] ?? '',
            'nameEn' => $item['nameEn'] ?? '', 'nameRu' => $item['nameRu'] ?? '', 'nameTr' => $item['nameTr'] ?? '',
            'rarity' => $item['rarity'] ?? 'rare', 'desc' => $style['desc'] ?? '', 'specs' => $style['specs'] ?? [],
            'sale' => $sale, 'price' => $gold ?: ($chalk ?: null),
            'limitedOn' => ($item['limited'] ?? 0) > 0, 'limited' => ($item['limited'] ?? 0) ?: null, 'hidden' => (bool) ($item['hidden'] ?? false),
            'tags' => $item['tags'] ?? [],
            'look' => $look, 'glowOn' => filled($look['glow'] ?? ''), 'glow2' => $glow2,
            'ring0' => $rings[0] ?? '#FCE9B6', 'ring1' => $rings[1] ?? '#94672A', 'ring2' => $rings[2] ?? '#E3BC6A', 'ring3' => $rings[3] ?? '#5E401A',
            'ringWidth' => $hole >= 0.6 ? 'thin' : ($hole <= 0.5 ? 'thick' : 'medium'),
            'npGradient' => (bool) ($style['gradient'] ?? false), 'npColor' => KiyColours::hex($style['color'] ?? '', '#F5EDDE'),
            'npFont' => str_contains(strtolower($style['font'] ?? ''), 'playfair') ? 'serif' : 'sans', 'npWeight' => in_array($style['weight'] ?? '700', ['600', '700', '800'], true) ? ($style['weight'] ?? '700') : '700',
            'npItalic' => (bool) ($style['italic'] ?? false), 'npGlow' => $glowCol !== null, 'npGlowColor' => $glowCol ?? '#3EE6FF',
            'npTitle' => $style['title'] ?? '', 'npTitleColor' => KiyColours::hex($style['titleColor'] ?? '', '#9F988B'),
            'emSymbol' => $style['symbol'] ?? '🎱', 'emBubble' => KiyColours::hex($style['bubble'] ?? '', '#1C1C22'),
            'emText' => KiyColours::hex($style['text'] ?? '', '#F5EDDE'), 'emIconBg' => KiyColours::hex($style['iconBg'] ?? '', '#E3BC6A'),
            'emIcon' => $style['icon'] ?? null,
        ];
    }

    /** The form → the item as catalog.json keeps it (what the studio does not show is kept from $before). */
    public static function itemJson(array $data, array $before, string $defaultSlot): array
    {
        $item = $before;
        unset($item['id']);
        $type = (string) ($data['type'] ?? ($before['type'] ?? ''));
        $item['type'] = $type;
        $item['slot'] = (string) (($data['slot'] ?? null) ?: ($before['slot'] ?? $defaultSlot));
        $item['name'] = trim((string) $data['name']);
        foreach (['nameEn', 'nameRu', 'nameTr'] as $k) {
            $v = trim((string) ($data[$k] ?? ''));
            if ($v !== '') {
                $item[$k] = $v;
            } else {
                unset($item[$k]);
            }
        }
        $item['rarity'] = (string) $data['rarity'];
        $sale = (string) ($data['sale'] ?? 'shop_gold');
        $item['isDefault'] = (bool) ($before['isDefault'] ?? false);
        if ($sale === 'keep' && self::isSpecialSale($before)) {
            // an emote-pack emote or the collection aura: its way of being got stays exactly as it was
            foreach (['acquisition' => 'shop', 'free' => false, 'earnOnly' => false, 'bundleOnly' => false] as $k => $default) {
                $item[$k] = $before[$k] ?? $default;
            }
        } else {
            // a default item is what every player starts with: it can only stay free
            $free = $sale === 'free' || $item['isDefault'];
            $wasFree = (bool) ($before['free'] ?? false);
            $item['acquisition'] = $free ? ($wasFree ? ($before['acquisition'] ?? 'free') : 'free')
                : match ($sale) { 'earn' => 'earned', 'bundle' => 'bundle_only', default => 'shop' };
            $item['free'] = $free;
            $item['earnOnly'] = ! $free && $sale === 'earn';
            $item['bundleOnly'] = ! $free && $sale === 'bundle';
        }
        $item['pack'] = (string) ($before['pack'] ?? '');
        $limited = ($data['limitedOn'] ?? false) ? (int) ($data['limited'] ?? 0) : 0;
        $item['limited'] = $limited;
        $item['numbered'] = $limited > 0;
        if ($data['hidden'] ?? false) {
            $item['hidden'] = true;
        } else {
            unset($item['hidden']);
        }
        $item['tags'] = array_values($data['tags'] ?? ($before['tags'] ?? []));
        $item['requires'] = array_values($before['requires'] ?? []);
        foreach ($data['look'] ?? [] as $k => $v) {
            if (in_array($k, ['id', 'type', 'slot', 'name', 'rarity', 'tags', 'requires'], true)) {
                continue;
            }
            $item[$k] = is_array($v) ? array_values(array_map(fn ($c) => (string) $c, $v)) : (string) ($v ?? '');
        }
        if (in_array($type, ['cue', 'table'], true)) {
            // only a table's glow may be two colours: the game reads a cue's glow as one colour
            $second = $type === 'table' ? ($data['glow2'] ?? null) : null;
            $item['glow'] = ($data['glowOn'] ?? false) ? self::joinGlow($data['look']['glow'] ?? '', $second) : '';
        }

        return $item;
    }

    /** The form → the item's card style ("styles" in catalog.json). */
    public static function styleJson(string $type, array $data): array
    {
        $style = [];
        if (filled($data['desc'] ?? null)) {
            $style['desc'] = trim((string) $data['desc']);
        }
        $look = $data['look'] ?? [];
        $specs = match ($type) {
            'cue' => ['Naxış|'.(self::PATTERNS[$look['pattern'] ?? ''] ?? 'Naxışsız'), 'Birləşmə|'.(self::JOINTS[$look['joint'] ?? 'gold'] ?? 'Qızıl')],
            'table' => ['Bort|'.(self::RAILS[$look['rail'] ?? 'walnut'] ?? 'Qoz'), 'Luza|'.(self::RINGS[$look['pocketRing'] ?? 'brass'] ?? 'Pirinc')],
            'ball_set' => ['Səth|'.(self::FINISHES[$look['finish'] ?? 'gloss'] ?? 'Parlaq')],
            default => array_values($data['specs'] ?? []),
        };
        if ($specs) {
            $style['specs'] = $specs;
        }
        if ($type === 'avatar_frame') {
            $rings = [$data['ring0'] ?? '#FCE9B6', $data['ring1'] ?? '#94672A', $data['ring2'] ?? '#E3BC6A', $data['ring3'] ?? '#5E401A'];
            $style['ring'] = 'conic-gradient(from 210deg,'.implode(',', $rings).','.$rings[0].')';
            $style['hole'] = self::HOLES[$data['ringWidth'] ?? 'medium'] ?? 0.548;
        }
        if ($type === 'nameplate') {
            $gradient = (bool) ($data['npGradient'] ?? false);
            $style += [
                'color' => $gradient ? 'rgba(0, 0, 0, 0)' : (string) ($data['npColor'] ?? '#F5EDDE'),
                'font' => ($data['npFont'] ?? 'sans') === 'serif' ? '"Playfair Display", Georgia, serif' : 'Inter',
                'weight' => (string) ($data['npWeight'] ?? '700'),
                'italic' => (bool) ($data['npItalic'] ?? false),
                'shadow' => ($data['npGlow'] ?? false) ? KiyColours::rgb((string) ($data['npGlowColor'] ?? '#3EE6FF')).' 0px 0px 12px' : 'none',
                'gradient' => $gradient,
                'title' => trim((string) ($data['npTitle'] ?? '')),
                'titleColor' => (string) ($data['npTitleColor'] ?? '#9F988B'),
            ];
        }
        if ($type === 'emote') {
            $style += [
                'symbol' => (string) ($data['emSymbol'] ?? '🎱'),
                'bubble' => (string) ($data['emBubble'] ?? '#1C1C22'),
                'text' => (string) ($data['emText'] ?? '#F5EDDE'),
                'iconBg' => KiyColours::rgba((string) ($data['emIconBg'] ?? '#E3BC6A'), 0.18),
                'icon' => (string) (($data['emIcon'] ?? null) ?: '#F0CE83'),
            ];
        }

        return $style;
    }

    /** @return array{0: int, 1: int} chalk, gold */
    public static function price(array $data): array
    {
        $p = (int) ($data['price'] ?? 0);

        return match ($data['sale'] ?? '') {
            'shop_chalk' => [$p, 0],
            'shop_gold' => [0, $p],
            default => [0, 0],
        };
    }
}
