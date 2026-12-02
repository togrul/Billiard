<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\EditsConfigFile;
use App\Support\ConfigJson;
use App\Support\SettingsForms as F;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Forms\Components\Hidden;
use Filament\Forms\Components\Repeater;
use Filament\Forms\Components\Repeater\TableColumn;
use Filament\Forms\Components\TextInput;
use Filament\Pages\Page;
use Filament\Schemas\Components\Grid;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Tabs;
use Filament\Schemas\Components\Tabs\Tab;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Components\View;
use Filament\Schemas\Schema;
use Illuminate\Support\HtmlString;
use UnitEnum;

/**
 * economy.json without JSON: what a match pays, what a new account starts with, the gold packs of the store and the
 * league ladder. Item prices, bundles and event windows live in the same file but have their own pages (Catalog,
 * Bundles, LiveOps events); this page leaves them exactly as they are.
 */
class EconomySettings extends Page
{
    use EditsConfigFile;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-banknotes';

    protected static string|UnitEnum|null $navigationGroup = 'İqtisadiyyat';

    protected static ?int $navigationSort = 33;

    protected static ?string $title = 'Mükafatlar və qızıl';

    protected static ?string $slug = 'economy/settings';

    protected string $view = 'filament.pages.config-settings';

    public static function configName(): string
    {
        return 'economy';
    }

    public function getSubheading(): ?string
    {
        return 'Matç mükafatları, başlanğıc balans, mağazadakı qızıl paketləri və liqalar. Saxlayanda server yoxlayır və dərhal tətbiq edir.';
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('advanced')->label('Qabaqcıl: JSON')->icon('heroicon-o-code-bracket-square')->color('gray')->url(fn () => $this->advancedUrl()),
        ];
    }

    public const REWARDS = [
        'rankedWin' => ['Reytinqli qələbə', 'Reytinqli duel qazananda'],
        'rankedLoss' => ['Reytinqli məğlubiyyət', 'Uduzana təsəlli'],
        'practiceWin' => ['Məşq qələbəsi', 'Botla və ya məşq rejimində'],
        'practiceLoss' => ['Məşq məğlubiyyəti', null],
        'friendGame' => ['Dostla oyun', 'Adətən 0: dostla oyunda təbaşir "əkilməsin" deyə'],
        'firstWinOfDay' => ['Günün ilk qələbəsi', 'Gündə bir dəfə, qələbə mükafatının üstünə'],
        'tutorial' => ['Təlimi bitirmək', 'Hər hesaba bir dəfə'],
    ];

    protected function toForm(array $json): array
    {
        $rewards = ConfigJson::section($json, 'rewards');
        $start = ConfigJson::section($json, 'startingBalance');

        return [
            'start' => ['chalk' => (int) ($start['chalk'] ?? 0), 'gold' => (int) ($start['gold'] ?? 0)],
            'rewards' => array_map(fn ($k) => (int) ($rewards[$k] ?? 0), array_combine(array_keys(self::REWARDS), array_keys(self::REWARDS))),
            'packs' => array_map(fn ($p) => ConfigJson::row($p, ['product', 'gold', 'priceUsd']), self::rows($json['goldPacks'] ?? [])),
            'firstPurchaseMultiplier' => (int) ($json['firstPurchaseMultiplier'] ?? 1),
            'leagues' => array_map(fn ($l) => ConfigJson::row($l, ['id', 'name', 'roman', 'from']), self::rows($json['leagues'] ?? [])),
            'ghost' => self::ghostForm(ConfigJson::section($json, 'ghostDuel')),
        ];
    }

    protected function fromForm(array $s, array $json): array
    {
        $json['startingBalance'] = array_replace(ConfigJson::section($json, 'startingBalance'), ['chalk' => self::int($s['start']['chalk'] ?? 0), 'gold' => self::int($s['start']['gold'] ?? 0)]);
        $json['rewards'] = array_replace(ConfigJson::section($json, 'rewards'), array_map(fn ($v) => self::int($v), $s['rewards'] ?? []));
        $json['goldPacks'] = array_map(fn ($p) => ConfigJson::entry($p, [
            'product' => trim((string) $p['product']), 'gold' => self::int($p['gold']), 'priceUsd' => round((float) $p['priceUsd'], 2),
        ]), self::rows($s['packs'] ?? []));
        $json['firstPurchaseMultiplier'] = self::int($s['firstPurchaseMultiplier'] ?? 1);
        $json['leagues'] = array_map(fn ($l) => ConfigJson::entry($l, [
            'id' => trim((string) $l['id']), 'name' => trim((string) $l['name']), 'roman' => trim((string) ($l['roman'] ?? '')), 'from' => self::int($l['from']),
        ]), self::rows($s['leagues'] ?? []));
        $json['ghostDuel'] = self::ghostFile($s['ghost'] ?? [], ConfigJson::section($json, 'ghostDuel'));

        return $json;
    }

    protected function problemsOf(array $s): array
    {
        $out = [];
        $packs = self::rows($s['packs'] ?? []);
        if ($packs === []) {
            $out[] = 'Mağazada ən azı bir qızıl paketi olmalıdır.';
        }
        $products = array_map(fn ($p) => trim((string) $p['product']), $packs);
        if (count($products) !== count(array_unique($products))) {
            $out[] = 'İki qızıl paketinin mağaza məhsulu (product) eynidir.';
        }
        $leagues = self::rows($s['leagues'] ?? []);
        $from = array_map(fn ($l) => (int) $l['from'], $leagues);
        if ($from === [] || $from[0] !== 0) {
            $out[] = 'Ən aşağı liqa 0 reytinqdən başlamalıdır (birinci sətirdə "Reytinqdən" = 0).';
        }
        for ($i = 1; $i < count($from); $i++) {
            if ($from[$i] <= $from[$i - 1]) {
                $out[] = 'Liqalar aşağıdan yuxarı, artan reytinqlə sıralanmalıdır: "'.$leagues[$i]['name'].'" '.$from[$i].'-dən başlayır, əvvəlki isə '.$from[$i - 1].'-dən.';
                break;
            }
        }
        $ids = array_map(fn ($l) => trim((string) $l['id']), $leagues);
        if (count($ids) !== count(array_unique($ids))) {
            $out[] = 'İki liqanın kodu (id) eynidir.';
        }
        $g = $s['ghost'] ?? [];
        if ((int) ($g['winChalk'] ?? 0) < (int) ($g['drawChalk'] ?? 0) || (int) ($g['drawChalk'] ?? 0) < (int) ($g['playChalk'] ?? 0)) {
            $out[] = 'Ruh dueli: mükafatlar Qələbə ≥ Heç-heçə ≥ İştirak olmalıdır.';
        }
        if ((int) ($g['rivalMaxWindow'] ?? 0) < (int) ($g['rivalWindow'] ?? 0)) {
            $out[] = 'Ruh dueli: reytinq pəncərəsinin ən genişi başlanğıcdan kiçik ola bilməz.';
        }

        return $out;
    }

    public function form(Schema $schema): Schema
    {
        return $schema->statePath('data')->components([
            Tabs::make('economy')->persistTabInQueryString()->tabs([
                F::previews(['earnPreview'], fn () => Tab::make('Matç mükafatları')->icon('heroicon-o-trophy')->schema([
                    Grid::make(['default' => 1, 'lg' => 3])->schema([
                        Section::make('Hər matçdan təbaşir')
                            ->description('Təbaşir oyunla qazanılır; qızıl yalnız alınır və ya hədiyyə olunur. Seriya çarpanı və tapşırıqlar bunun üstünə gəlir.')
                            ->columnSpan(['lg' => 2])->columns(2)
                            ->schema(collect(self::REWARDS)->map(fn ($l, $k) => F::chalk('rewards.'.$k, $l[0])->helperText($l[1]))->values()->all()),
                        Grid::make(1)->columnSpan(1)->schema([
                            Section::make('Yeni hesab')->description('Oyunçu ilk girəndə balansında olan')->schema([
                                F::chalk('start.chalk', 'Başlanğıc təbaşir'),
                                F::gold('start.gold', 'Başlanğıc qızıl', 10_000),
                            ]),
                            View::make('filament.pages.partials.settings.earn-preview')->key('earnPreview')->viewData(fn (Get $get) => [
                                'rewards' => $get('rewards') ?? [], 'chalkPrices' => $this->chalkPrices(),
                            ]),
                        ]),
                    ]),
                ])),
                F::previews(['packsPreview'], fn () => Tab::make('Qızıl paketləri')->icon('heroicon-o-shopping-bag')->schema([
                    Section::make('Mağazadakı paketlər')
                        ->description('Hər paket App Store və Google Play-dəki bir məhsuldur: "Məhsul kodu" orada yaradılan kodla eyni olmalıdır, yoxsa alış tanınmır. Qiymət orada təyin olunur; burada yazılan dollar yalnız göstərmək və hesabat üçündür.')
                        ->schema([
                            Repeater::make('packs')->hiddenLabel()
                                ->table([
                                    TableColumn::make('Məhsul kodu')->markAsRequired(),
                                    TableColumn::make(new HtmlString(F::GOLD.' Qızıl'))->markAsRequired(),
                                    TableColumn::make('Qiymət, $')->markAsRequired(),
                                ])
                                ->schema([
                                    TextInput::make('product')->required()->maxLength(100)->distinct()->regex('/^[a-z0-9][a-z0-9._]{2,99}$/')
                                        ->validationMessages(['regex' => 'Kiçik latın hərfi, rəqəm, nöqtə və _ (məs. kiy.gold.450).', 'distinct' => 'Bu kod təkrarlanır.'])
                                        ->placeholder('kiy.gold.450'),
                                    F::gold('gold', null, 1_000_000)->required()->minValue(1),
                                    F::light(TextInput::make('priceUsd')->numeric()->required()->minValue(0.01)->maxValue(999.99)->step(0.01)->prefix('$')->live(onBlur: true)),
                                    Hidden::make('_extra'),
                                ])
                                ->addActionLabel('Paket əlavə et')->reorderable()->defaultItems(0)->live(),
                        ]),
                    Grid::make(['default' => 1, 'lg' => 3])->schema([
                        Section::make('İlk alış bonusu')->columnSpan(1)->schema([
                            F::light(TextInput::make('firstPurchaseMultiplier')->label('İlk paketin qızılı neçə qat?')->integer()->required()->minValue(1)->maxValue(5)
                                ->suffix('×')->live(onBlur: true))
                                ->helperText('Hesabın aldığı ilk qızıl paketi bu qədər qat qızıl verir (1 = bonus yoxdur). Təsadüf yoxdur: hər kəs eyni bonusu alır.'),
                        ]),
                        View::make('filament.pages.partials.settings.packs-preview')->key('packsPreview')->columnSpan(['lg' => 2])->viewData(fn (Get $get) => [
                            'packs' => self::rows($get('packs')), 'mult' => max(1, (int) $get('firstPurchaseMultiplier')),
                        ]),
                    ]),
                ])),
                F::previews(['leagueLadder'], fn () => Tab::make('Liqalar')->icon('heroicon-o-chart-bar')->schema([
                    Grid::make(['default' => 1, 'lg' => 5])->schema([
                        Section::make('Reytinq pillələri')->columnSpan(['lg' => 3])
                            ->description('Aşağıdan yuxarı: hər liqa öz reytinqindən başlayır və növbətiyə qədər davam edir. Ən aşağısı 0-dan. Kodu dəyişsəniz mövsüm sonu mükafatlarında da dəyişin (İrəliləyiş → Mövsüm sonu).')
                            ->schema([
                                Repeater::make('leagues')->hiddenLabel()
                                    ->table([
                                        TableColumn::make('Adı')->markAsRequired(),
                                        TableColumn::make('Nişan'),
                                        TableColumn::make('Reytinqdən')->markAsRequired(),
                                        TableColumn::make('Kod')->markAsRequired(),
                                    ])
                                    ->schema([
                                        F::light(TextInput::make('name')->required()->maxLength(30)->live(onBlur: true)),
                                        F::light(TextInput::make('roman')->maxLength(4)->placeholder('IV')->live(onBlur: true)),
                                        F::amount('from', null, null, 10_000)->required(),
                                        TextInput::make('id')->required()->maxLength(30)->distinct()->regex('/^[a-z0-9_]{2,30}$/')
                                            ->validationMessages(['regex' => 'Kiçik latın hərfi, rəqəm, _.', 'distinct' => 'Bu kod təkrarlanır.']),
                                        Hidden::make('_extra'),
                                    ])
                                    ->addActionLabel('Liqa əlavə et')->reorderable()->defaultItems(0)->live(),
                            ]),
                        View::make('filament.pages.partials.settings.league-ladder')->key('leagueLadder')->columnSpan(['lg' => 2])->viewData(fn (Get $get) => [
                            'leagues' => self::rows($get('leagues')), 'rewards' => [],
                        ]),
                    ]),
                ])),
                F::previews([], fn () => $this->ghostTab()),
            ]),
        ]);
    }

    /** Server defaults (GhostDuelRules) for a file without "ghostDuel". */
    public const GHOST = [
        'hours' => 24, 'maxOpen' => 5, 'foulPenalty' => 2, 'thinkCapSeconds' => 60, 'winChalk' => 20, 'drawChalk' => 10, 'playChalk' => 5,
        'rewardsPerDay' => 6, 'rivalWindow' => 150, 'rivalMaxWindow' => 400, 'rivalDays' => 30,
    ];

    /** The solo games and their stroke limit. */
    public const GHOST_GAMES = ['8ball' => 30, '9ball' => 20];

    protected static function ghostForm(array $g): array
    {
        $games = ConfigJson::section($g, 'games');
        $out = [];
        foreach (self::GHOST as $k => $d) {
            $out[$k] = (int) ($g[$k] ?? $d);
        }
        foreach (self::GHOST_GAMES as $game => $d) {
            $out['maxStrokes'][$game] = (int) ((is_array($games[$game] ?? null) ? $games[$game] : [])['maxStrokes'] ?? $d);
        }

        return $out;
    }

    /** The form onto "ghostDuel": the comment, other games and unknown keys stay. */
    protected static function ghostFile(array $f, array $file): array
    {
        $games = ConfigJson::section($file, 'games');
        foreach (self::GHOST_GAMES as $game => $d) {
            $games[$game] = array_replace(is_array($games[$game] ?? null) ? $games[$game] : [], ['maxStrokes' => self::int($f['maxStrokes'][$game] ?? $d)]);
        }
        $values = ['games' => $games];
        foreach (self::GHOST as $k => $d) {
            $values[$k] = self::int($f[$k] ?? $d);
        }

        return array_replace($file, $values);
    }

    protected function ghostTab(): Tab
    {
        $n = fn (string $name, string $label, int $min, int $max, ?string $suffix = null) => F::amount('ghost.'.$name, $label, null, $max, $min)->required()
            ->suffix($suffix)->validationMessages(['min' => $label.': ən azı '.$min.'.', 'max' => $label.': ən çoxu '.$max.'.']);
        $c = fn (string $name, string $label) => F::chalk('ghost.'.$name, $label, 10_000)->required()
            ->validationMessages(['min' => $label.': mənfi ola bilməz.', 'max' => $label.': ən çoxu 10 000 Təbaşir.']);

        return Tab::make('Ruh dueli')->icon('heroicon-o-user-group')->schema([
            Section::make('Mükafat')->columns(['default' => 2, 'lg' => 4])
                ->description('Asinxron duel: hər iki oyunçu eyni düzülüşü tək təmizləyir. Mükafat yalnız kiçik Təbaşirdir (reytinq, mərc yoxdur); uduzan və hovuzdakı qaçış iştirak payını alır.')
                ->schema([
                    $c('winChalk', 'Qalibə'), $c('drawChalk', 'Heç-heçədə'), $c('playChalk', 'İştirak'),
                    $n('rewardsPerDay', 'Gündə ən çox ödəniş', 0, 100),
                ]),
            Section::make('Qaydalar')->columns(['default' => 2, 'lg' => 4])
                ->description('Xal: çox top > az zərbə (hər faul əlavə zərbə sayılır) > az vaxt. Çağıran əvvəl oynayır, rəqibin sonra bu qədər vaxtı var.')
                ->schema([
                    $n('hours', 'Cavab vaxtı', 1, 168, 'saat'),
                    $n('maxOpen', 'Eyni anda açıq duel', 1, 50),
                    $n('foulPenalty', 'Faul neçə zərbə sayılır', 0, 10),
                    $n('thinkCapSeconds', 'Zərbə başına ən çox vaxt', 10, 600, 'san'),
                    $n('maxStrokes.8ball', '8-top: ən çox zərbə', 5, 200),
                    $n('maxStrokes.9ball', '9-top: ən çox zərbə', 5, 200),
                ]),
            Section::make('Təsadüfi rəqib')->columns(['default' => 2, 'lg' => 3])
                ->description('Son günlərdə oxşar reytinqli oyunçunun saxlanmış qaçışı; tapılmasa pəncərə genişlənir.')
                ->schema([
                    $n('rivalWindow', 'Reytinq fərqi (başlanğıc)', 0, 2000),
                    $n('rivalMaxWindow', 'Reytinq fərqi (ən geniş)', 0, 3000),
                    $n('rivalDays', 'Son neçə gün', 1, 365, 'gün'),
                ]),
        ]);
    }

    /** Chalk prices in the shop, for "how many days to buy" in the earnings preview. */
    public function chalkPrices(): array
    {
        $p = [];
        foreach ($this->catalogItems() as $it) {
            if (($it['chalk'] ?? 0) > 0 && empty($it['hidden'])) {
                $p[] = (int) $it['chalk'];
            }
        }
        sort($p);

        return $p;
    }
}
