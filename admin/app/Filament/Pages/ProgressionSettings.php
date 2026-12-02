<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\EditsConfigFile;
use App\Support\ConfigJson;
use App\Support\RendersCompactHtml;
use App\Support\SettingsForms as F;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Forms\Components\Hidden;
use Filament\Forms\Components\Repeater;
use Filament\Forms\Components\Repeater\TableColumn;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\TagsInput;
use Filament\Forms\Components\TextInput;
use Filament\Forms\Components\ToggleButtons;
use Filament\Pages\Page;
use Filament\Schemas\Components\Grid;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Tabs;
use Filament\Schemas\Components\Tabs\Tab;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Components\Utilities\Set;
use Filament\Schemas\Components\View;
use Filament\Schemas\Schema;
use Illuminate\Support\HtmlString;
use Illuminate\Support\Str;
use UnitEnum;

/**
 * progression.json without JSON, except the tournaments (TournamentSettings): XP and win streaks, the daily login
 * bonus, the daily quest pool, the Club Pass, the career road, achievements, the season end and the small extras.
 * Everything pays fixed amounts or named items; premium is bought with gold and opens a known list (docs/adr/0003).
 */
class ProgressionSettings extends Page implements RendersCompactHtml
{
    use EditsConfigFile;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-arrow-trending-up';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 38;

    protected static ?string $title = 'İrəliləyiş və Pass';

    protected static ?string $slug = 'liveops/progression';

    protected string $view = 'filament.pages.config-settings';

    /** The leagues (economy.json), for the season-end rewards. */
    public array $leagues = [];

    public static function configName(): string
    {
        return 'progression';
    }

    public function getSubheading(): ?string
    {
        return 'Təcrübə, seriya, giriş bonusu, gündəlik tapşırıqlar, Klub Pass, karyera yolu, nailiyyətlər və mövsüm sonu. Turnirlər ayrıca səhifədədir.';
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('tournaments')->label('Turnirlər')->icon('heroicon-o-trophy')->color('gray')->url(fn () => TournamentSettings::getUrl()),
            Action::make('advanced')->label('Qabaqcıl: JSON')->icon('heroicon-o-code-bracket-square')->color('gray')->url(fn () => $this->advancedUrl()),
        ];
    }

    public const XP = [
        'rankedWin' => 'Reytinqli qələbə', 'rankedLoss' => 'Reytinqli məğlubiyyət', 'practiceWin' => 'Məşq qələbəsi', 'practiceLoss' => 'Məşq məğlubiyyəti',
        'cupWin' => 'Kubokda qələbə', 'cupLoss' => 'Kubokda məğlubiyyət', 'friendGame' => 'Dostla oyun', 'perPot' => 'Hər salınan daş',
    ];

    /** Quest kinds the server counts (Progression.QuestProgress). */
    public const QUEST_KINDS = [
        'play' => 'Matç oyna', 'win' => 'Matç qazan', 'ranked_win' => 'Reytinqli duel qazan', 'pots' => 'Daş sal (cəmi)',
        'break_pot' => 'Qırışda daş sal', 'two_in_one' => 'Bir zərbədə 2 daş', 'run' => 'Bir növbədə N daş', 'clean_win' => 'Faulsuz qələbə',
        'streak' => 'Dalbadal qələbə',
    ];

    public const TIERS = ['0' => 'Asan', '1' => 'Orta', '2' => 'Çətin'];

    /** Achievement counters the server keeps (Progress.StatValue). */
    public const STATS = [
        'wins' => 'Qələbələr', 'matches' => 'Matçlar', 'pots' => 'Salınan daşlar', 'bestStreak' => 'Ən uzun seriya',
        'bestRun' => 'Bir növbədə ən çox daş', 'bestStroke' => 'Bir zərbədə ən çox daş', 'cleanWins' => 'Faulsuz qələbələr',
        'maxRating' => 'Ən yüksək reytinq', 'level' => 'Karyera səviyyəsi', 'cupWins' => 'Kubok qələbələri', 'items' => 'Əşya sayı',
    ];

    protected function beforeFill(array $json): void
    {
        // season-end rewards are by league: the ladder itself lives in economy.json
        $econ = $this->tryKiy(fn ($api) => $api->configFile('economy'), null, notify: false);
        try {
            $this->leagues = self::rows(ConfigJson::decode((string) ($econ['json'] ?? '{}'))['leagues'] ?? []);
        } catch (\JsonException) {
            $this->leagues = [];
        }
        $this->apiError = null;
    }

    // ---------------------------------------------------------------- file <-> form

    protected function toForm(array $json): array
    {
        $xp = ConfigJson::section($json, 'xp');
        $pass = ConfigJson::section($json, 'pass');
        $road = ConfigJson::section($json, 'road');
        $season = ConfigJson::section($json, 'seasonEnd');
        $shot = ConfigJson::section($json, 'dailyShot');
        $mastery = ConfigJson::section($json, 'cueMastery');
        $levels = max(1, (int) ($pass['levels'] ?? 20));

        $free = collect($pass['free'] ?? [])->keyBy('level');
        $prem = collect($pass['premium'] ?? [])->keyBy('level');
        $track = [];
        for ($l = 1; $l <= $levels; $l++) {
            $track[] = self::passRow($l, $free[$l] ?? [], $prem[$l] ?? []);
        }

        $rewards = ConfigJson::section($season, 'rewards');
        $leagueIds = array_values(array_unique(array_merge(array_column($this->leagues, 'id'), array_keys($rewards))));

        return [
            'xp' => array_map(fn ($k) => (int) ($xp[$k] ?? 0), array_combine(array_keys(self::XP), array_keys(self::XP))),
            'streak' => array_map(fn ($t) => ConfigJson::row($t, ['at', 'mult', 'gold', 'name']), self::rows(ConfigJson::section($json, 'streak')['tiers'] ?? [])),
            'login' => array_map(fn ($d) => ConfigJson::row($d, ['chalk', 'gold']) + ['chalk' => 0, 'gold' => 0], self::rows(ConfigJson::section($json, 'login')['days'] ?? [])),
            'quests' => array_map(fn ($q) => ['tier' => (string) ($q['tier'] ?? 0)] + ConfigJson::row($q, ['kind', 'target', 'text', 'chalk', 'xp']),
                self::rows(ConfigJson::section($json, 'quests')['pool'] ?? [])),
            'pass' => [
                'names' => array_values($pass['names'] ?? []),
                'levels' => $levels, 'xpPerLevel' => (int) ($pass['xpPerLevel'] ?? 600),
                'premiumGold' => (int) ($pass['premiumGold'] ?? 0), 'premiumPlusGold' => (int) ($pass['premiumPlusGold'] ?? 0),
                'plusLevels' => (int) ($pass['plusLevels'] ?? 0), 'track' => $track,
            ],
            'road' => [
                'maxLevel' => (int) ($road['maxLevel'] ?? 60), 'base' => (int) ($road['base'] ?? 200), 'step' => (int) ($road['step'] ?? 0),
                'chalkBase' => (int) ($road['chalkBase'] ?? 0), 'chalkPerLevel' => (int) ($road['chalkPerLevel'] ?? 0),
                'stages' => array_map(fn ($s) => ConfigJson::row($s, ['from', 'id', 'name']), self::rows($road['stages'] ?? [])),
                'milestones' => array_map(fn ($m) => ConfigJson::row($m, ['level', 'chalk', 'gold', 'item']) + ['chalk' => 0, 'gold' => 0, 'item' => null],
                    self::rows($road['milestones'] ?? [])),
            ],
            'achievements' => array_map(fn ($a) => ConfigJson::row($a, ['id', 'stat', 'name', 'text']) + [
                'tiers' => array_map(fn ($t) => ConfigJson::row($t, ['at', 'chalk', 'gold']) + ['chalk' => 0, 'gold' => 0], self::rows($a['tiers'] ?? [])),
            ], self::rows($json['achievements'] ?? [])),
            'season' => [
                'minMatches' => (int) ($season['minMatches'] ?? 5), 'softReset' => (float) ($season['softReset'] ?? 0.5),
                'rewards' => array_map(fn ($id) => ['league' => $id] + ConfigJson::row(is_array($rewards[$id] ?? null) ? $rewards[$id] : [], ['chalk', 'gold', 'item'])
                    + ['chalk' => 0, 'gold' => 0, 'item' => null], $leagueIds),
            ],
            'dailyShot' => self::dailyShotForm($shot),
            'mastery' => array_map(fn ($w, $c) => ['wins' => (int) $w, 'chalk' => (int) $c], $mastery['levels'] ?? [], array_pad($mastery['chalk'] ?? [], count($mastery['levels'] ?? []), 0)),
            'clubs' => ['maxMembers' => (int) (ConfigJson::section($json, 'clubs')['maxMembers'] ?? 30)],
            'newPlayers' => [
                'matches' => (int) (ConfigJson::section($json, 'newPlayers')['matches'] ?? 3),
                'botLevel' => (string) (ConfigJson::section($json, 'newPlayers')['botLevel'] ?? 0),
            ],
            'tour' => array_map(fn ($v) => ConfigJson::row($v, ['id', 'unlockStars', 'chalk', 'threeStarChalk', 'item']) + ['chalk' => 0, 'threeStarChalk' => 0, 'item' => null, 'unlockStars' => 0],
                self::rows(ConfigJson::section($json, 'tour')['venues'] ?? [])),
        ];
    }

    /** The tables that have a daily puzzle (DailyShots: one per game), in the order the phone shows them. */
    public const SHOT_GAMES = ['8ball', '9ball', 'pyramid', 'snooker'];

    public const DIFFICULTIES = ['Asan (B.e.–Ç.a.)', 'Orta (Ç.–C.)', 'Çətin (Ş.–B.)'];

    /** progression.json "dailyShot" → form: one row per table, the three difficulty multipliers as fields. */
    protected static function dailyShotForm(array $shot): array
    {
        $games = is_array($shot['games'] ?? null) ? $shot['games'] : [];
        $rows = [];
        // the four tables first, then any other key the file has (kept, the server checks it)
        foreach (array_unique(array_merge(self::SHOT_GAMES, array_keys($games))) as $g) {
            $cfg = is_array($games[$g] ?? null) ? $games[$g] : [];
            // a table missing from the file plays with the server's fallback: 3 tries, the old single chalk value
            $rows[] = ['game' => $g] + ConfigJson::row($cfg, ['attempts', 'chalk']) + ['attempts' => 3, 'chalk' => (int) ($shot['chalk'] ?? 150)];
        }
        $diff = array_values($shot['difficultyMult'] ?? [1.0, 1.0, 1.0]);

        return [
            'games' => $rows,
            'streakStep' => (float) ($shot['streakStep'] ?? 0.1), 'maxMult' => (float) ($shot['maxMult'] ?? 2.0),
            'diff0' => (float) ($diff[0] ?? 1.0), 'diff1' => (float) ($diff[1] ?? 1.0), 'diff2' => (float) ($diff[2] ?? 1.0),
            'sweepChalk' => (int) ($shot['sweepChalk'] ?? 0),
        ];
    }

    /** The form back onto the file's "dailyShot" (firstDay, comments and unknown keys stay). */
    protected static function dailyShotFile(array $d, array $file): array
    {
        $games = [];
        foreach (self::rows($d['games'] ?? []) as $row) {
            $games[(string) $row['game']] = ConfigJson::entry($row, ['attempts' => self::int($row['attempts']), 'chalk' => self::int($row['chalk'])]);
        }

        return array_replace($file, [
            // "chalk" is what app versions from before per-table puzzles show: the 8-ball table's value
            'chalk' => $games['8ball']['chalk'] ?? self::int($file['chalk'] ?? 150),
            'streakStep' => round((float) $d['streakStep'], 2), 'maxMult' => round((float) $d['maxMult'], 2),
            'games' => ConfigJson::obj($games),
            'difficultyMult' => [round((float) $d['diff0'], 2), round((float) $d['diff1'], 2), round((float) $d['diff2'], 2)],
            'sweepChalk' => self::int($d['sweepChalk'] ?? 0),
        ]);
    }

    protected static function passRow(int $level, array $free, array $prem): array
    {
        return [
            'level' => $level,
            'free_chalk' => (int) ($free['chalk'] ?? 0), 'free_gold' => (int) ($free['gold'] ?? 0), 'free_item' => $free['item'] ?? null,
            'prem_chalk' => (int) ($prem['chalk'] ?? 0), 'prem_gold' => (int) ($prem['gold'] ?? 0), 'prem_item' => $prem['item'] ?? null,
        ];
    }

    protected function fromForm(array $s, array $json): array
    {
        $int = fn ($v) => self::int($v);
        $json['xp'] = array_replace(ConfigJson::section($json, 'xp'), array_map($int, $s['xp'] ?? []));

        $json['login'] = array_replace(ConfigJson::section($json, 'login'), ['days' => array_map(
            fn ($d, $i) => ConfigJson::entry($d, ['day' => $i + 1] + ConfigJson::reward($d)), self::rows($s['login'] ?? []), array_keys(self::rows($s['login'] ?? []))),
        ]);

        $json['streak'] = array_replace(ConfigJson::section($json, 'streak'), ['tiers' => array_map(fn ($t) => ConfigJson::entry($t, [
            'at' => $int($t['at']), 'mult' => round((float) $t['mult'], 2), 'gold' => $int($t['gold'] ?? 0), 'name' => trim((string) ($t['name'] ?? '')),
        ]), self::rows($s['streak'] ?? []))]);

        $json['quests'] = array_replace(ConfigJson::section($json, 'quests'), ['pool' => array_map(fn ($q) => ConfigJson::entry($q, [
            'kind' => (string) $q['kind'], 'tier' => $int($q['tier']), 'target' => $int($q['target']), 'chalk' => $int($q['chalk'] ?? 0),
            'xp' => $int($q['xp'] ?? 0), 'text' => trim((string) $q['text']),
        ]), self::rows($s['quests'] ?? []))]);

        $p = $s['pass'] ?? [];
        // a level with nothing on one side simply has no entry there (Progression.PassReward finds none)
        $tracks = ['free' => [], 'premium' => []];
        foreach (self::rows($p['track'] ?? []) as $i => $row) {
            foreach (['free' => 'free', 'prem' => 'premium'] as $pre => $track) {
                $rw = ConfigJson::reward(['chalk' => $row[$pre.'_chalk'] ?? 0, 'gold' => $row[$pre.'_gold'] ?? 0, 'item' => $row[$pre.'_item'] ?? null]);
                if ($rw !== ['chalk' => 0]) {
                    $tracks[$track][] = ['level' => $i + 1] + $rw;
                }
            }
        }
        $json['pass'] = array_replace(ConfigJson::section($json, 'pass'), [
            'names' => array_values(array_filter(array_map('trim', $p['names'] ?? []), 'filled')),
            'levels' => count(self::rows($p['track'] ?? [])), 'xpPerLevel' => $int($p['xpPerLevel']),
            'premiumGold' => $int($p['premiumGold']), 'premiumPlusGold' => $int($p['premiumPlusGold']), 'plusLevels' => $int($p['plusLevels']),
            'free' => $tracks['free'], 'premium' => $tracks['premium'],
        ]);

        $r = $s['road'] ?? [];
        $json['road'] = array_replace(ConfigJson::section($json, 'road'), [
            'maxLevel' => $int($r['maxLevel']), 'base' => $int($r['base']), 'step' => $int($r['step']),
            'chalkBase' => $int($r['chalkBase']), 'chalkPerLevel' => $int($r['chalkPerLevel']),
            'stages' => array_map(fn ($st) => ConfigJson::entry($st, ['from' => $int($st['from']), 'id' => trim((string) $st['id']), 'name' => trim((string) $st['name'])]), self::rows($r['stages'] ?? [])),
            'milestones' => array_map(fn ($m) => ConfigJson::entry($m, ['level' => $int($m['level'])] + ConfigJson::reward($m)), self::rows($r['milestones'] ?? [])),
        ]);

        $json['achievements'] = array_map(fn ($a) => ConfigJson::entry($a, [
            'id' => trim((string) $a['id']), 'stat' => (string) $a['stat'], 'name' => trim((string) $a['name']), 'text' => trim((string) $a['text']),
            'tiers' => array_map(fn ($t) => ConfigJson::entry($t, ['at' => $int($t['at'])] + ConfigJson::reward($t)), self::rows($a['tiers'] ?? [])),
        ]), self::rows($s['achievements'] ?? []));

        $se = $s['season'] ?? [];
        $rewards = [];
        foreach (self::rows($se['rewards'] ?? []) as $row) {
            $rw = ConfigJson::reward($row);
            if ($rw !== ['chalk' => 0]) {
                $rewards[$row['league']] = ConfigJson::entry($row, $rw);
            }
        }
        $json['seasonEnd'] = array_replace(ConfigJson::section($json, 'seasonEnd'), [
            'minMatches' => $int($se['minMatches']), 'softReset' => round((float) $se['softReset'], 2), 'rewards' => ConfigJson::obj($rewards),
        ]);

        $json['dailyShot'] = self::dailyShotFile($s['dailyShot'] ?? [], ConfigJson::section($json, 'dailyShot'));
        $m = self::rows($s['mastery'] ?? []);
        $json['cueMastery'] = array_replace(ConfigJson::section($json, 'cueMastery'), [
            'levels' => array_map(fn ($x) => $int($x['wins']), $m), 'chalk' => array_map(fn ($x) => $int($x['chalk']), $m),
        ]);
        $json['clubs'] = array_replace(ConfigJson::section($json, 'clubs'), ['maxMembers' => $int($s['clubs']['maxMembers'] ?? 30)]);
        $json['newPlayers'] = array_replace(ConfigJson::section($json, 'newPlayers'), [
            'matches' => $int($s['newPlayers']['matches'] ?? 3), 'botLevel' => $int($s['newPlayers']['botLevel'] ?? 0),
        ]);
        if (isset($json['tour']) || self::rows($s['tour'] ?? []) !== []) {
            $json['tour'] = array_replace(ConfigJson::section($json, 'tour'), ['venues' => array_map(fn ($v) => ConfigJson::entry($v, array_filter([
                'id' => (string) $v['id'], 'unlockStars' => $int($v['unlockStars']), 'chalk' => $int($v['chalk'] ?? 0),
                'threeStarChalk' => $int($v['threeStarChalk'] ?? 0), 'item' => filled($v['item'] ?? null) ? (string) $v['item'] : null,
            ], fn ($x) => $x !== null)), self::rows($s['tour'] ?? []))]);
        }

        return $json;
    }

    protected function problemsOf(array $s): array
    {
        $out = [];
        $tiers = array_map(fn ($q) => (string) $q['tier'], self::rows($s['quests'] ?? []));
        foreach (self::TIERS as $t => $name) {
            if (! in_array((string) $t, $tiers, true)) {
                $out[] = 'Tapşırıqlar: "'.$name.'" səviyyəsində heç bir tapşırıq yoxdur (oyunçu gündə hər səviyyədən birini alır).';
            }
        }
        $at = array_map(fn ($t) => (int) $t['at'], self::rows($s['streak'] ?? []));
        if (count($at) !== count(array_unique($at))) {
            $out[] = 'Seriya: iki pillə eyni qələbə sayından başlayır.';
        }
        $p = $s['pass'] ?? [];
        if ((int) $p['plusLevels'] > count(self::rows($p['track'] ?? []))) {
            $out[] = 'Klub Pass: Premium+ ilə keçilən səviyyələr Pass-ın səviyyə sayından çox ola bilməz.';
        }
        if ((int) $p['premiumPlusGold'] < (int) $p['premiumGold']) {
            $out[] = 'Klub Pass: Premium+ qiyməti Premium-dan az ola bilməz.';
        }
        if (array_filter($p['names'] ?? [], 'filled') === []) {
            $out[] = 'Klub Pass: ən azı bir mövsüm adı lazımdır.';
        }
        $r = $s['road'] ?? [];
        $from = array_map(fn ($st) => (int) $st['from'], self::rows($r['stages'] ?? []));
        if ($from === [] || $from[0] !== 1) {
            $out[] = 'Karyera yolu: birinci mərhələ 1-ci səviyyədən başlamalıdır.';
        } elseif ($from !== array_values(array_unique($from)) || $from !== collect($from)->sort()->values()->all()) {
            $out[] = 'Karyera yolu: mərhələlər artan səviyyə ilə sıralanmalıdır.';
        }
        $ml = array_map(fn ($m) => (int) $m['level'], self::rows($r['milestones'] ?? []));
        if (count($ml) !== count(array_unique($ml))) {
            $out[] = 'Karyera yolu: iki xüsusi mükafat eyni səviyyədədir.';
        }
        if ($ml && max($ml) > (int) $r['maxLevel']) {
            $out[] = 'Karyera yolu: '.max($ml).'-ci səviyyə yoxdur (son səviyyə '.(int) $r['maxLevel'].').';
        }
        foreach (self::rows($s['achievements'] ?? []) as $a) {
            $ats = array_map(fn ($t) => (int) $t['at'], self::rows($a['tiers'] ?? []));
            if ($ats !== collect($ats)->unique()->sort()->values()->all()) {
                $out[] = 'Nailiyyət "'.$a['name'].'": pillələr artan sırada olmalıdır.';
            }
        }
        $ids = array_map(fn ($a) => trim((string) $a['id']), self::rows($s['achievements'] ?? []));
        if (count($ids) !== count(array_unique($ids))) {
            $out[] = 'Nailiyyətlər: iki nailiyyətin kodu eynidir.';
        }
        $d = $s['dailyShot'] ?? [];
        if ((float) $d['diff0'] > (float) $d['diff1'] || (float) $d['diff1'] > (float) $d['diff2']) {
            $out[] = 'Günün zərbəsi: çətin gün asandan az verməməlidir (Asan ≤ Orta ≤ Çətin).';
        }
        $stars = array_map(fn ($v) => (int) $v['unlockStars'], self::rows($s['tour'] ?? []));
        if ($stars !== [] && $stars[0] !== 0) {
            $out[] = 'Bakı turu: birinci məkan 0 ulduzla açıq olmalıdır.';
        }
        if ($stars !== collect($stars)->sort()->values()->all()) {
            $out[] = 'Bakı turu: məkanlar artan ulduz sayı ilə açılmalıdır (sonrakı məkan əvvəlkindən az ulduz istəyə bilməz).';
        }
        $wins = array_map(fn ($m) => (int) $m['wins'], self::rows($s['mastery'] ?? []));
        if ($wins !== collect($wins)->unique()->sort()->values()->all()) {
            $out[] = 'Kiy ustalığı: hər səviyyə əvvəlkindən çox qələbə istəməlidir.';
        }

        return $out;
    }

    // ---------------------------------------------------------------- form

    public function form(Schema $schema): Schema
    {
        $items = $this->itemOptions();

        return $schema->statePath('data')->components([
            Tabs::make('progression')->persistTabInQueryString()->tabs([
                $this->xpTab(),
                $this->loginTab(),
                $this->questsTab(),
                $this->passTab($items),
                $this->roadTab($items),
                $this->achievementsTab(),
                $this->seasonTab($items),
                $this->dailyShotTab(),
                $this->tourTab($items),
                $this->extrasTab(),
            ]),
        ]);
    }

    protected function xpTab(): Tab
    {
        return F::previews(['streakPreview', 'roadPreview'], fn () => Tab::make('Təcrübə və seriya')->icon('heroicon-o-bolt')->schema([
            Section::make('Matçdan təcrübə (XP)')->description('XP karyera yolunu və Klub Pass-ı irəlilədir. "Hər salınan daş" matçın XP-sinə əlavə olunur.')
                ->columns(['default' => 2, 'lg' => 4])
                ->schema(collect(self::XP)->map(fn ($l, $k) => F::amount('xp.'.$k, $l, null, 10_000)->suffix('XP'))->values()->all()),
            Grid::make(['default' => 1, 'lg' => 5])->schema([
                Section::make('Qələbə seriyası')->columnSpan(['lg' => 3])
                    ->description('Dalbadal qələbələr (dostla oyun saymır, məğlubiyyət sıfırlayır). Pillədən sonra hər qələbənin təbaşiri və XP-si çarpılır; pilləyə çatanda bir dəfə qızıl verilir.')
                    ->schema([
                        Repeater::make('streak')->hiddenLabel()
                            ->table([TableColumn::make('Qələbədən')->markAsRequired(), TableColumn::make('Çarpan')->markAsRequired(),
                                TableColumn::make(new HtmlString(F::GOLD.' Bir dəfə qızıl')), TableColumn::make('Adı')])
                            ->schema([
                                F::amount('at', null, null, 100, 1)->required(),
                                F::light(TextInput::make('mult')->numeric()->required()->minValue(1)->maxValue(10)->step(0.05)->suffix('×')->live(onBlur: true)),
                                F::gold('gold', null, 10_000),
                                F::light(TextInput::make('name')->maxLength(30)->live(onBlur: true)),
                                Hidden::make('_extra'),
                            ])
                            ->addActionLabel('Pillə əlavə et')->reorderable(false)->defaultItems(0)->live(),
                    ]),
                View::make('filament.pages.partials.settings.streak-preview')->key('streakPreview')->columnSpan(['lg' => 2])
                    ->viewData(fn (Get $get) => ['tiers' => self::rows($get('streak')), 'win' => (int) $get('xp.rankedWin')]),
            ]),
        ]));
    }

    protected function loginTab(): Tab
    {
        return F::previews(['loginStrip'], fn () => Tab::make('Gündəlik giriş')->icon('heroicon-o-calendar-days')->schema([
            Grid::make(['default' => 1, 'lg' => 5])->schema([
                Section::make('Hər gün girişə hədiyyə')->columnSpan(['lg' => 2])
                    ->description('Bakı vaxtı ilə günün ilk girişində verilir. Ardıcıl günlər həftə boyu irəliləyir, sonuncudan sonra yenidən 1-ci gün. Bir gün buraxsa 1-ci gündən başlayır.')
                    ->schema([
                        Repeater::make('login')->hiddenLabel()
                            ->table([TableColumn::make(new HtmlString(F::CHALK.' Təbaşir')), TableColumn::make(new HtmlString(F::GOLD.' Qızıl'))])
                            ->schema([F::chalk('chalk', null, 100_000), F::gold('gold', null, 10_000), Hidden::make('_extra')])
                            ->minItems(1)->maxItems(31)->addActionLabel('Gün əlavə et')->reorderable()->defaultItems(0)->live(),
                    ]),
                View::make('filament.pages.partials.settings.login-strip')->key('loginStrip')->columnSpan(['lg' => 3])
                    ->viewData(fn (Get $get) => ['days' => self::rows($get('login'))]),
            ]),
        ]));
    }

    protected function questsTab(): Tab
    {
        return F::previews(['questsPreview'], fn () => Tab::make('Tapşırıqlar')->icon('heroicon-o-clipboard-document-check')->schema([
            Section::make('Gündəlik tapşırıq hovuzu')
                ->description('Hər oyunçu gündə üç tapşırıq alır: asan, orta və çətin səviyyədən biri (oyunçuya və günə görə sabit seçilir). Bakı vaxtı ilə gecə yarısı yenilənir; bitən tapşırığın mükafatını oyunçu özü götürür. Mətndə {0} hədəf rəqəmi ilə əvəz olunur.')
                ->schema([
                    Repeater::make('quests')->hiddenLabel()
                        ->schema([
                            Grid::make(['default' => 1, 'md' => 6])->schema([
                                ToggleButtons::make('tier')->label('Səviyyə')->options(self::TIERS)->inline()->required()->live()
                                    ->colors(['0' => 'success', '1' => 'warning', '2' => 'danger'])->columnSpan(['md' => 2]),
                                Select::make('kind')->label('Nə etməli?')->options(self::QUEST_KINDS)->required()->live()->native(false)->columnSpan(['md' => 2])
                                    ->afterStateUpdated(function (?string $state, Set $set, Get $get) {
                                        if (blank($get('text')) && $state) {
                                            $set('text', self::defaultQuestText($state));
                                        }
                                    }),
                                F::amount('target', 'Hədəf', null, 1000, 1)->required()->columnSpan(['md' => 2]),
                                TextInput::make('text')->label('Oyunçunun gördüyü mətn')->required()->maxLength(60)->live(onBlur: true)->columnSpan(['md' => 2])
                                    ->placeholder('{0} matç qazan'),
                                F::chalk('chalk', 'Təbaşir', 100_000)->columnSpan(['md' => 2]),
                                F::amount('xp', 'XP', null, 100_000)->suffix('XP')->columnSpan(['md' => 2]),
                                Hidden::make('_extra'),
                            ]),
                        ])
                        ->itemLabel(fn (array $state) => (self::TIERS[(string) ($state['tier'] ?? '')] ?? '').' · '.str_replace('{0}', (string) ($state['target'] ?? ''), (string) ($state['text'] ?? '')))
                        ->collapsible()->addActionLabel('Tapşırıq əlavə et')->reorderable(false)->defaultItems(0)->live(),
                ]),
            View::make('filament.pages.partials.settings.quests-preview')->key('questsPreview')->viewData(fn (Get $get) => ['quests' => self::rows($get('quests'))]),
        ]));
    }

    protected static function defaultQuestText(string $kind): string
    {
        return ['play' => '{0} matç oyna', 'win' => '{0} matç qazan', 'ranked_win' => 'Reytinqli duel qazan', 'pots' => '{0} daş sal',
            'break_pot' => 'Qırışda daş sal', 'two_in_one' => 'Bir zərbədə 2 daş sal', 'run' => 'Bir növbədə {0} daş sal',
            'clean_win' => 'Faulsuz qələbə qazan', 'streak' => '{0} qələbə dalbadal'][$kind] ?? '';
    }

    protected function passTab(array $items): Tab
    {
        return F::previews(['passSummary', 'passTrack'], fn () => Tab::make('Klub Pass')->icon('heroicon-o-ticket')->schema([
            Grid::make(['default' => 1, 'lg' => 3])->schema([
                Section::make('Mövsüm')->columnSpan(['lg' => 2])->columns(['default' => 2, 'md' => 3])
                    ->description('Hər təqvim ayı bir mövsümdür. Pass XP = matç XP + tapşırıq XP. Hər səviyyənin pulsuz və premium mükafatı var; premium qızılla açılır, içində təsadüf yoxdur.')
                    ->schema([
                        F::amount('pass.levels', 'Səviyyə sayı', null, 100, 1)->required()
                            ->partiallyRenderComponentsAfterStateUpdated([]) // changes the rows: full render
                            ->afterStateUpdated(fn ($state, Set $set, Get $get) => $set('pass.track', self::resizeTrack(self::rows($get('pass.track')), (int) $state))),
                        F::amount('pass.xpPerLevel', 'Hər səviyyəyə XP', null, 100_000, 1)->required()->suffix('XP'),
                        F::amount('pass.plusLevels', 'Premium+ neçə səviyyə keçirir', null, 100)->required(),
                        F::gold('pass.premiumGold', 'Premium qiyməti', 100_000)->required()->minValue(1),
                        F::gold('pass.premiumPlusGold', 'Premium+ qiyməti', 100_000)->required()->minValue(1),
                        F::light(TagsInput::make('pass.names')->label('Mövsüm adları (növbə ilə)')->reorderable()->columnSpanFull()->live())
                            ->helperText('Mövsümlər bu adları növbə ilə alır; siyahı bitəndə əvvəldən başlayır.'),
                    ]),
                View::make('filament.pages.partials.settings.pass-summary')->key('passSummary')->viewData(fn (Get $get) => [
                    'p' => $get('pass') ?? [], 'track' => self::rows($get('pass.track')), 'info' => fn ($id) => $this->itemInfo($id),
                ]),
            ]),
            View::make('filament.pages.partials.settings.pass-track')->key('passTrack')->viewData(fn (Get $get) => [
                'track' => self::rows($get('pass.track')), 'info' => fn ($id) => $this->itemInfo($id),
            ]),
            Section::make('Səviyyələrin mükafatları')->collapsible()
                ->description('Səviyyə sayını yuxarıda dəyişin; sətirlər özü artıb-azalır. Boş qalan mükafat heç nə vermir.')
                ->schema([
                    Repeater::make('pass.track')->hiddenLabel()
                        ->table([
                            TableColumn::make('Səv.')->width('3.5rem'),
                            TableColumn::make(new HtmlString('Pulsuz '.F::CHALK))->width('7.5rem'), TableColumn::make(new HtmlString('Pulsuz '.F::GOLD))->width('6.5rem'), TableColumn::make('Pulsuz əşya'),
                            TableColumn::make(new HtmlString('Premium '.F::CHALK))->width('7.5rem'), TableColumn::make(new HtmlString('Premium '.F::GOLD))->width('6.5rem'), TableColumn::make('Premium əşya'),
                        ])
                        ->schema([
                            TextInput::make('level')->disabled()->dehydrated(),
                            F::amount('free_chalk', null, null, 100_000), F::amount('free_gold', null, null, 10_000), F::item('free_item', $items, null),
                            F::amount('prem_chalk', null, null, 100_000), F::amount('prem_gold', null, null, 10_000), F::item('prem_item', $items, null),
                        ])
                        ->addable(false)->deletable(false)->reorderable(false)->live(),
                ]),
        ]));
    }

    /** The pass rows for a new level count: kept from the top, empty ones added at the end. */
    public static function resizeTrack(array $rows, int $levels): array
    {
        $levels = max(1, min(100, $levels));
        $rows = array_slice(array_values($rows), 0, $levels);
        $out = [];
        foreach ($rows as $i => $r) {
            $out[(string) Str::uuid()] = ['level' => $i + 1] + $r;
        }
        for ($l = count($rows) + 1; $l <= $levels; $l++) {
            $out[(string) Str::uuid()] = self::passRow($l, [], []);
        }

        return $out;
    }

    protected function roadTab(array $items): Tab
    {
        return F::previews(['roadPreview'], fn () => Tab::make('Karyera yolu')->icon('heroicon-o-map')->schema([
            Grid::make(['default' => 1, 'lg' => 3])->schema([
                Section::make('Səviyyələr')->columnSpan(['lg' => 2])->columns(['default' => 2, 'md' => 3])
                    ->description('Yol heç vaxt sıfırlanmır. n → n+1 keçid "başlanğıc + addım × (n−1)" XP istəyir. Xüsusi mükafatı olmayan hər səviyyə "təbaşir bazası + səviyyə × artım" verir.')
                    ->schema([
                        F::amount('road.maxLevel', 'Son səviyyə', null, 500, 2)->required(),
                        F::amount('road.base', 'İlk keçid', null, 100_000, 1)->required()->suffix('XP'),
                        F::amount('road.step', 'Hər səviyyə artım', null, 100_000)->required()->suffix('XP'),
                        F::chalk('road.chalkBase', 'Təbaşir bazası', 100_000)->required(),
                        F::chalk('road.chalkPerLevel', 'Səviyyə başına təbaşir', 10_000)->required(),
                    ]),
                View::make('filament.pages.partials.settings.road-preview')->key('roadPreview')->viewData(fn (Get $get) => ['r' => $get('road') ?? [], 'perMatch' => (int) $get('xp.rankedWin')]),
            ]),
            Grid::make(['default' => 1, 'lg' => 2])->schema([
                Section::make('Mərhələlər')->description('Yolun adı bu səviyyədən etibarən (məs. 20-dən "Peşəkar"). Birincisi 1-dən.')->schema([
                    Repeater::make('road.stages')->hiddenLabel()
                        ->table([TableColumn::make('Səviyyədən')->markAsRequired(), TableColumn::make('Adı')->markAsRequired(), TableColumn::make('Kod')->markAsRequired()])
                        ->schema([
                            F::amount('from', null, null, 500, 1)->required(),
                            F::light(TextInput::make('name')->required()->maxLength(30)->live(onBlur: true)),
                            TextInput::make('id')->required()->maxLength(30)->regex('/^[a-z0-9_]{2,30}$/')->validationMessages(['regex' => 'Kiçik latın hərfi, rəqəm, _.']),
                            Hidden::make('_extra'),
                        ])->addActionLabel('Mərhələ əlavə et')->reorderable()->defaultItems(0)->live(),
                ]),
                Section::make('Xüsusi mükafatlar')->description('Bu səviyyələr adi təbaşir əvəzinə bunu verir. Sahib olduğu əşya təkrar gəlsə təbaşirə çevrilir.')->schema([
                    Repeater::make('road.milestones')->hiddenLabel()
                        ->table(array_merge([TableColumn::make('Səviyyə')->markAsRequired()], F::rewardColumns()))
                        ->schema(array_merge([F::amount('level', null, null, 500, 1)->required()], F::rewardFields($items)))
                        ->addActionLabel('Mükafat əlavə et')->reorderable(false)->defaultItems(0)->live(),
                ]),
            ]),
        ]));
    }

    protected function achievementsTab(): Tab
    {
        return F::previews([], fn () => Tab::make('Nailiyyətlər')->icon('heroicon-o-star')->schema([
            Section::make('Nailiyyətlər')
                ->description('Hər nailiyyət bir sayğaca baxır (qələbələr, salınan daşlar …) və pillələrdə bir dəfə mükafat verir. Mətndə {0} pillənin rəqəmidir.')
                ->schema([
                    Repeater::make('achievements')->hiddenLabel()
                        ->schema([
                            Grid::make(['default' => 1, 'md' => 4])->schema([
                                TextInput::make('name')->label('Adı')->required()->maxLength(30)->live(onBlur: true),
                                TextInput::make('text')->label('Mətn')->required()->maxLength(60)->placeholder('{0} matç qazan'),
                                Select::make('stat')->label('Nəyi sayır')->options(self::STATS)->required()->native(false),
                                TextInput::make('id')->label('Kod')->required()->maxLength(30)->regex('/^[a-z0-9_]{2,30}$/')
                                    ->helperText('Oyunçuların irəliləyişi bu kodla saxlanır: dəyişməyin.'),
                            ]),
                            Repeater::make('tiers')->label('Pillələr')
                                ->table(array_merge([TableColumn::make('Neçədə')->markAsRequired()], array_slice(F::rewardColumns(), 0, 2)))
                                ->schema([F::amount('at', null, null, 10_000_000, 1)->required(), F::chalk('chalk', null, 100_000), F::gold('gold', null, 10_000), Hidden::make('_extra')])
                                ->addActionLabel('Pillə əlavə et')->reorderable(false)->defaultItems(1)->minItems(1),
                            Hidden::make('_extra'),
                        ])
                        ->itemLabel(fn (array $state) => ($state['name'] ?? '').' · '.(self::STATS[$state['stat'] ?? ''] ?? ''))
                        ->collapsible()->collapsed()->addActionLabel('Nailiyyət əlavə et')->reorderable()->defaultItems(0),
                ]),
        ]));
    }

    protected function seasonTab(array $items): Tab
    {
        return F::previews(['leagueLadder'], fn () => Tab::make('Mövsüm sonu')->icon('heroicon-o-flag')->schema([
            Grid::make(['default' => 1, 'lg' => 5])->schema([
                Grid::make(1)->columnSpan(['lg' => 3])->schema([
                    Section::make('Qayda')->columns(2)
                        ->description('Ayın sonunda (Bakı vaxtı) mövsümdə ən azı bu qədər reytinqli 8-top matçı oynayan, 8-top reytinqinin liqasına görə mükafat və kubok alır. Sonra bütün reytinqlər 1000-ə doğru yaxınlaşır.')
                        ->schema([
                            F::amount('season.minMatches', 'Ən az matç', null, 1000)->required(),
                            F::light(TextInput::make('season.softReset')->label('Reytinq nə qədər saxlanır')->numeric()->required()->minValue(0)->maxValue(1)->step(0.05)->live(onBlur: true))
                                ->helperText('0.5: 1600 olan növbəti mövsümə 1300 ilə başlayır. 1: dəyişmir, 0: hamı 1000.'),
                        ]),
                    Section::make('Liqaya görə mükafat')->description('Liqaların özü İqtisadiyyat → Mükafatlar və qızıl → Liqalar bölməsindədir.')->schema([
                        Repeater::make('season.rewards')->hiddenLabel()
                            ->table(array_merge([TableColumn::make('Liqa')], F::rewardColumns()))
                            ->schema(array_merge([
                                Select::make('league')->options(fn () => collect($this->leagues)->mapWithKeys(fn ($l) => [$l['id'] => $l['name'] ?? $l['id']])->all())
                                    ->disabled()->dehydrated(),
                            ], F::rewardFields($items)))
                            ->addable(false)->deletable(false)->reorderable(false)->live(),
                    ]),
                ]),
                View::make('filament.pages.partials.settings.league-ladder')->key('leagueLadder')->columnSpan(['lg' => 2])->viewData(fn (Get $get) => [
                    'leagues' => $this->leagues,
                    'rewards' => collect(self::rows($get('season.rewards')))->keyBy('league')->all(),
                    'softReset' => (float) $get('season.softReset'),
                    'info' => fn ($id) => $this->itemInfo($id),
                ]),
            ]),
        ]));
    }

    protected function dailyShotTab(): Tab
    {
        $mult = fn (string $name, string $label) => F::light(TextInput::make($name)->label($label)->numeric()->required()->minValue(0.1)->maxValue(10)->step(0.05)->suffix('×')->live(onBlur: true));

        return F::previews(['dailyShotPreview'], fn () => Tab::make('Günün zərbəsi')->icon('heroicon-o-puzzle-piece')->schema([
            Grid::make(['default' => 1, 'lg' => 5])->schema([
                Grid::make(1)->columnSpan(['lg' => 3])->schema([
                    Section::make('Hər stolun tapmacası')
                        ->description('Hər gün hər stol üçün bir tapmaca, hamı üçün eyni. Həll edən stolun təbaşirini alır (seriya və çətinlik çarpanı ilə). Cəhdlər bitəndə həmin gün o stolda bir daha olmur.')
                        ->schema([
                            Repeater::make('dailyShot.games')->hiddenLabel()
                                ->table([
                                    TableColumn::make('Stol'),
                                    TableColumn::make('Gündə cəhd')->markAsRequired()->width('9rem'),
                                    TableColumn::make(new HtmlString(F::CHALK.' Həll edənə'))->markAsRequired()->width('11rem'),
                                ])
                                ->schema([
                                    Select::make('game')->options(F::games())->disabled()->dehydrated()->native(false),
                                    F::amount('attempts', null, null, 10, 1)->required(),
                                    F::amount('chalk', null, null, 100_000)->required(),
                                    Hidden::make('_extra'),
                                ])
                                ->addable(false)->deletable(false)->reorderable(false)->live(),
                        ]),
                    Grid::make(['default' => 1, 'md' => 2])->schema([
                        Section::make('Seriya')->description('Ən azı bir tapmacanı həll etdiyin ardıcıl günlər: çarpan 1 + addım × seriya, ən çox tavan.')->columns(2)->schema([
                            F::light(TextInput::make('dailyShot.streakStep')->label('Hər gün artım')->numeric()->required()->minValue(0)->maxValue(1)->step(0.05)->live(onBlur: true)),
                            F::light(TextInput::make('dailyShot.maxMult')->label('Tavan')->numeric()->required()->minValue(1)->maxValue(10)->step(0.1)->suffix('×')->live(onBlur: true)),
                        ]),
                        Section::make('Çətinlik')->description('Tapmacalar həftə ərzində çətinləşir; çətin günlər daha çox verir.')->columns(3)->schema([
                            $mult('dailyShot.diff0', 'Asan'), $mult('dailyShot.diff1', 'Orta'), $mult('dailyShot.diff2', 'Çətin'),
                        ]),
                    ]),
                    Section::make('Dörd stolun hamısı')->schema([
                        F::chalk('dailyShot.sweepChalk', 'Bir gündə dördünü də həll edənə bir dəfə', 100_000)->required()
                            ->helperText('0 = bonus yoxdur. Stolların öz təbaşirinin üstünə gəlir.'),
                    ]),
                ]),
                View::make('filament.pages.partials.settings.dailyshot-preview')->key('dailyShotPreview')->columnSpan(['lg' => 2])
                    ->viewData(fn (Get $get) => ['d' => $get('dailyShot') ?? []]),
            ]),
        ]));
    }

    public const BOT_LEVELS = ['0' => 'Ən zəif', '1' => 'Orta', '2' => 'Güclü'];

    /** Venue names (the venues themselves and their masters live in Kiy.Core TourCatalog). */
    public const VENUES = ['baku' => 'Bakı · İçərişəhər', 'gence' => 'Gəncə', 'seki' => 'Şəki', 'lenkeran' => 'Lənkəran', 'naxcivan' => 'Naxçıvan', 'istanbul' => 'İstanbul finalı'];

    /** 19 masters × 3 stars. */
    public const TOUR_MAX_STARS = 57;

    protected function tourTab(array $items): Tab
    {
        return F::previews([], fn () => Tab::make('Bakı turu')->icon('heroicon-o-map-pin')->schema([
            Section::make('Məkanlar')
                ->description('Botlara qarşı internetsiz karyera. Məkan bütün turda yığılan ulduz bu həddə çatanda açılır. Ustanı ilk dəfə udana Təbaşir, ilk dəfə 3 ulduzla udana əlavə Təbaşir; məkanın bütün ustalarını udana əşya bir dəfə. Məkanlar, ustalar və onların gücü (par gedişləri, müdafiə) oyunun kodundadır (TourCatalog), burada dəyişmir.')
                ->schema([
                    Repeater::make('tour')->hiddenLabel()
                        ->table([
                            TableColumn::make('Məkan'), TableColumn::make('Açılır (ulduz)')->markAsRequired()->width('9rem'),
                            TableColumn::make(new HtmlString(F::CHALK.' Ustaya qələbə'))->width('10rem'),
                            TableColumn::make(new HtmlString(F::CHALK.' 3 ulduz'))->width('9rem'), TableColumn::make('Məkan əşyası'),
                        ])
                        ->schema([
                            Select::make('id')->options(fn () => self::VENUES + collect(self::rows($this->data['tour'] ?? []))->pluck('id', 'id')->all())->disabled()->dehydrated()->native(false),
                            F::amount('unlockStars', null, null, self::TOUR_MAX_STARS)->required()
                                ->validationMessages(['max' => 'Turda cəmi '.self::TOUR_MAX_STARS.' ulduz var.', 'min' => 'Mənfi ola bilməz.']),
                            F::amount('chalk', null, null, 100_000), F::amount('threeStarChalk', null, null, 100_000),
                            F::item('item', $items, null),
                            Hidden::make('_extra'),
                        ])
                        ->addable(false)->deletable(false)->reorderable(false)->live(),
                ]),
        ]));
    }

    protected function extrasTab(): Tab
    {
        return F::previews([], fn () => Tab::make('Digər')->icon('heroicon-o-adjustments-horizontal')->schema([
            Grid::make(['default' => 1, 'lg' => 3])->schema([
                Section::make('Kiy ustalığı')->description('Taxılı kiylə qələbələr (dostla oyun saymır) kiyin ustalığını artırır; hər səviyyə bir dəfə təbaşir verir və kiyin üstündə qızıl halqa kimi görünür.')->schema([
                    Repeater::make('mastery')->hiddenLabel()
                        ->table([TableColumn::make('Qələbə')->markAsRequired(), TableColumn::make(new HtmlString(F::CHALK.' Təbaşir'))])
                        ->schema([F::amount('wins', null, null, 100_000, 1)->required(), F::chalk('chalk', null, 100_000)])
                        ->addActionLabel('Səviyyə əlavə et')->reorderable(false)->defaultItems(0),
                ]),
                Section::make('Klublar')->schema([
                    F::amount('clubs.maxMembers', 'Klubda ən çox üzv', null, 500, 2)->required(),
                ]),
                Section::make('Yeni oyunçular')
                    ->description('İlk matçlarında reytinqli növbə oyunçunu yalnız digər yeni oyunçularla cütləşdirir; heç kim gözləmirsə adi gözləmədən sonra zəif məşq botu gəlir (reytinq dəyişmir).')
                    ->schema([
                        F::amount('newPlayers.matches', 'Neçə matça qədər "yeni"', null, 50)->required()
                            ->validationMessages(['min' => 'Mənfi ola bilməz.', 'max' => 'Ən çoxu 50 matç.'])->helperText('0 = ayrıca növbə yoxdur.'),
                        ToggleButtons::make('newPlayers.botLevel')->label('Botun səviyyəsi')->options(self::BOT_LEVELS)->inline()->required()
                            ->in(array_keys(self::BOT_LEVELS))->validationMessages(['in' => 'Botun səviyyəsi 0, 1 və ya 2 olmalıdır.']),
                    ]),
            ]),
        ]));
    }
}
