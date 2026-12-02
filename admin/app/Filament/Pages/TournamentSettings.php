<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\EditsConfigFile;
use App\Support\ConfigJson;
use App\Support\Fmt;
use App\Support\SettingsForms as F;
use BackedEnum;
use Carbon\CarbonImmutable;
use Filament\Actions\Action;
use Filament\Forms\Components\Repeater;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\ToggleButtons;
use Filament\Pages\Page;
use Filament\Schemas\Components\Grid;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Tabs;
use Filament\Schemas\Components\Tabs\Tab;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Components\View;
use Filament\Schemas\Schema;
use UnitEnum;

/**
 * The tournaments of progression.json ("tournaments") without JSON: the quick cup, the daily cup with its game per
 * weekday, the weekend Grand Prix with its game rotation, and the prizes by place. Every cup is free to enter and
 * pays fixed prizes: there is no entry fee and no stake (docs/adr/0003), and this page has no field that could add one.
 */
class TournamentSettings extends Page
{
    use EditsConfigFile;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-trophy';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 39;

    protected static ?string $title = 'Turnir ayarları';

    protected static ?string $slug = 'liveops/tournaments';

    protected string $view = 'filament.pages.config-settings';

    public const WEEKDAYS = ['Bazar ertəsi', 'Çərşənbə axşamı', 'Çərşənbə', 'Cümə axşamı', 'Cümə', 'Şənbə', 'Bazar'];

    public static function configName(): string
    {
        return 'progression';
    }

    public function getSubheading(): ?string
    {
        return 'Sürətli kubok, Günün kuboku və həftəsonu Grand Prix: ölçü, vaxt, oyun növbəsi və yerlərə görə mükafatlar. Bütün kuboklara giriş pulsuzdur.';
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('progression')->label('İrəliləyiş və Pass')->icon('heroicon-o-arrow-trending-up')->color('gray')->url(fn () => ProgressionSettings::getUrl()),
            Action::make('advanced')->label('Qabaqcıl: JSON')->icon('heroicon-o-code-bracket-square')->color('gray')->url(fn () => $this->advancedUrl()),
        ];
    }

    protected function toForm(array $json): array
    {
        $t = ConfigJson::section($json, 'tournaments');
        $q = is_array($t['quickCup'] ?? null) ? $t['quickCup'] : [];
        $d = is_array($t['dailyCup'] ?? null) ? $t['dailyCup'] : [];
        $g = is_array($t['grandPrix'] ?? null) ? $t['grandPrix'] : [];
        $prizes = fn ($c) => array_map(fn ($p) => ConfigJson::row($p, ['place', 'chalk', 'gold', 'item', 'trophy'])
            + ['chalk' => 0, 'gold' => 0, 'item' => null, 'trophy' => false], self::rows($c['prizes'] ?? []));
        // the daily cup's list is read by weekday modulo its length; the form always shows the seven days
        $games = array_values($d['games'] ?? []) ?: ['8ball'];
        $week = [];
        for ($i = 0; $i < 7; $i++) {
            $week[] = $games[$i % count($games)];
        }

        return [
            'quick' => ['size' => (string) ($q['size'] ?? 8), 'fillSeconds' => (int) ($q['fillSeconds'] ?? 25), 'prizes' => $prizes($q)],
            'daily' => ['size' => (string) ($d['size'] ?? 64), 'hour' => (int) ($d['hour'] ?? 20), 'minute' => (int) ($d['minute'] ?? 0), 'games' => $week, 'prizes' => $prizes($d)],
            'gp' => [
                'countBest' => (int) ($g['countBest'] ?? 10), 'win' => (int) ($g['win'] ?? 0), 'loss' => (int) ($g['loss'] ?? 0),
                'perPot' => (int) ($g['perPot'] ?? 0), 'perStreak' => (int) ($g['perStreak'] ?? 0),
                'finalSize' => (string) ($g['finalSize'] ?? 0), 'finalDelayMinutes' => (int) ($g['finalDelayMinutes'] ?? 30),
                'games' => array_values($g['games'] ?? []),
                'prizes' => $prizes($g),
            ],
        ];
    }

    protected function fromForm(array $s, array $json): array
    {
        $t = ConfigJson::section($json, 'tournaments');
        $int = fn ($v) => self::int($v);
        $prizes = fn ($rows) => array_map(fn ($p) => ConfigJson::entry($p, ['place' => $int($p['place'])] + ConfigJson::reward($p, trophy: true)), self::rows($rows));
        $sec = fn ($k) => is_array($t[$k] ?? null) ? $t[$k] : [];
        $games = array_values($s['daily']['games'] ?? []);

        $t['quickCup'] = array_replace($sec('quickCup'), [
            'size' => $int($s['quick']['size']), 'fillSeconds' => $int($s['quick']['fillSeconds']), 'prizes' => $prizes($s['quick']['prizes'] ?? []),
        ]);
        $t['dailyCup'] = array_replace($sec('dailyCup'), [
            'size' => $int($s['daily']['size']),
            // seven equal days are one game every day: written as one entry, as the file reads best
            'games' => count(array_unique($games)) === 1 ? [$games[0]] : $games,
            'hour' => $int($s['daily']['hour']), 'minute' => $int($s['daily']['minute']), 'prizes' => $prizes($s['daily']['prizes'] ?? []),
        ]);
        $t['grandPrix'] = array_replace($sec('grandPrix'), [
            'countBest' => $int($s['gp']['countBest']), 'games' => self::gameList($s['gp']['games'] ?? []),
            'win' => $int($s['gp']['win']), 'loss' => $int($s['gp']['loss']), 'perPot' => $int($s['gp']['perPot']), 'perStreak' => $int($s['gp']['perStreak']),
            'prizes' => $prizes($s['gp']['prizes'] ?? []), 'finalSize' => $int($s['gp']['finalSize']), 'finalDelayMinutes' => $int($s['gp']['finalDelayMinutes']),
        ]);
        $json['tournaments'] = $t;

        return $json;
    }

    protected function problemsOf(array $s): array
    {
        return array_merge(
            F::prizeProblems('Sürətli kubok', self::rows($s['quick']['prizes'] ?? []), (int) $s['quick']['size']),
            F::prizeProblems('Günün kuboku', self::rows($s['daily']['prizes'] ?? []), (int) $s['daily']['size']),
            F::prizeProblems('Grand Prix', self::rows($s['gp']['prizes'] ?? [])),
            self::gameList($s['gp']['games'] ?? []) === [] ? ['Grand Prix: ən azı bir oyun növü seçin.'] : [],
        );
    }

    public function form(Schema $schema): Schema
    {
        $items = $this->itemOptions();
        $games = F::games();

        return $schema->statePath('data')->components([
            Tabs::make('tournaments')->persistTabInQueryString()->tabs([
                F::previews(['quickLadder'], fn () => Tab::make('Sürətli kubok')->icon('heroicon-o-bolt')->schema([
                    Grid::make(['default' => 1, 'lg' => 5])->schema([
                        Grid::make(1)->columnSpan(['lg' => 3])->schema([
                            Section::make('Qayda')->columns(2)
                                ->description('İstənilən vaxt açılan, tək məğlubiyyətlə çıxılan kubok. Boş yerlər gözləmədən sonra məşq rəqibləri ilə dolur.')
                                ->schema([
                                    F::light(ToggleButtons::make('quick.size')->label('Oyunçu sayı')->options(['4' => '4', '8' => '8', '16' => '16'])->inline()->required()->live()),
                                    F::amount('quick.fillSeconds', 'Neçə saniyə gözləsin', null, 600, 5)->suffix('san')->required(),
                                ]),
                            Section::make('Mükafatlar')->description('Hər sətir öz yerindən növbəti sətrin yerinə qədər ödəyir (məs. 3 və 5 yazılıbsa 3–4-cü yerlər eyni alır).')
                                ->schema([F::prizes('quick.prizes', $items, 16)]),
                        ]),
                        View::make('filament.pages.partials.settings.prize-ladder')->key('quickLadder')->columnSpan(['lg' => 2])->viewData(fn (Get $get) => [
                            'title' => 'Sürətli kubok', 'prizes' => self::rows($get('quick.prizes')), 'size' => (int) $get('quick.size'), 'info' => fn ($id) => $this->itemInfo($id),
                        ]),
                    ]),
                ])),
                F::previews(['dailyLadder'], fn () => Tab::make('Günün kuboku')->icon('heroicon-o-calendar')->schema([
                    Grid::make(['default' => 1, 'lg' => 5])->schema([
                        Grid::make(1)->columnSpan(['lg' => 3])->schema([
                            Section::make('Qayda')->columns(['default' => 1, 'md' => 3])
                                ->description('Hər gün eyni saatda (Bakı vaxtı) başlayan pulsuz kubok. Oyunçular başlayana qədər yazılır; başlanğıcda onlayn olanlar oturur, boş yerlər məşq rəqibləridir.')
                                ->schema([
                                    F::light(ToggleButtons::make('daily.size')->label('Oyunçu sayı')->options(['8' => '8', '16' => '16', '32' => '32', '64' => '64'])->inline()->required()->live()->columnSpanFull()),
                                    F::light(Select::make('daily.hour')->label('Saat')->options(array_combine(range(0, 23), array_map(fn ($h) => sprintf('%02d', $h), range(0, 23))))->required()->native(false)->live()),
                                    F::light(Select::make('daily.minute')->label('Dəqiqə')->options([0 => '00', 15 => '15', 30 => '30', 45 => '45'])->required()->native(false)->live()),
                                ]),
                            Section::make('Həftənin oyunları')->description('Hər gün kubok hansı oyunla keçirilir.')->columns(['default' => 2, 'md' => 4])
                                ->schema(array_map(fn ($i) => F::light(Select::make('daily.games.'.$i)->label(self::WEEKDAYS[$i])->options($games)->required()->native(false)->live()), range(0, 6))),
                            Section::make('Mükafatlar')->description('Hər sətir öz yerindən növbəti sətrin yerinə qədər ödəyir (3–4, 5–8, 9–16 …).')
                                ->schema([F::prizes('daily.prizes', $items, 64)]),
                        ]),
                        View::make('filament.pages.partials.settings.prize-ladder')->key('dailyLadder')->columnSpan(['lg' => 2])->viewData(fn (Get $get) => [
                            'title' => 'Günün kuboku · '.sprintf('%02d:%02d', (int) $get('daily.hour'), (int) $get('daily.minute')).' Bakı',
                            'prizes' => self::rows($get('daily.prizes')), 'size' => (int) $get('daily.size'), 'info' => fn ($id) => $this->itemInfo($id),
                            'week' => array_map(fn ($i) => [self::WEEKDAYS[$i], $get('daily.games.'.$i)], range(0, 6)),
                        ]),
                    ]),
                ])),
                F::previews(['gpRotation', 'gpLadder'], fn () => Tab::make('Grand Prix')->icon('heroicon-o-star')->schema([
                    Grid::make(['default' => 1, 'lg' => 5])->schema([
                        Grid::make(1)->columnSpan(['lg' => 3])->schema([
                            Section::make('Seçmə mərhələ')->columns(['default' => 2, 'md' => 3])
                                ->description('Cümə 00:00-dan Bazar 20:00-a qədər (Bakı) həftəsonunun oyununda hər reytinqli, məşq və kubok matçı xal verir; oyunçunun ən yaxşı N matçı sayılır.')
                                ->schema([
                                    F::amount('gp.countBest', 'Ən yaxşı neçə matç sayılır', null, 100, 1)->required(),
                                    F::amount('gp.win', 'Qələbə', null, 10_000)->suffix('xal'),
                                    F::amount('gp.loss', 'Məğlubiyyət', null, 10_000)->suffix('xal'),
                                    F::amount('gp.perPot', 'Hər daş', null, 1000)->suffix('xal'),
                                    F::amount('gp.perStreak', 'Seriyanın hər qələbəsi', null, 1000)->suffix('xal')->helperText('Qələbədə, seriya × bu (ən çox 20).'),
                                ]),
                            Section::make('Final')->columns(2)->description('Seçmənin ən yaxşıları bağlanandan sonra canlı final oynayır; finaldakı yer mükafatı müəyyən edir.')
                                ->schema([
                                    F::light(ToggleButtons::make('gp.finalSize')->label('Finalçı sayı')->options(['0' => 'Final yoxdur', '4' => '4', '8' => '8', '16' => '16', '32' => '32'])->inline()->required()->live()),
                                    F::amount('gp.finalDelayMinutes', 'Seçmədən neçə dəqiqə sonra', null, 600)->suffix('dəq')->required(),
                                ]),
                            Section::make('Oyun növbəsi')->description('Həftəsonları bu siyahını növbə ilə gəzir (ISO həftə nömrəsinə görə). Sağda növbəti həftəsonları görünür.')
                                ->schema([
                                    Repeater::make('gp.games')->hiddenLabel()->simple(F::light(Select::make('game')->options($games)->required()->native(false)->live()))
                                        ->addActionLabel('Oyun əlavə et')->reorderable()->defaultItems(0)->minItems(1)->live(),
                                ]),
                            Section::make('Mükafatlar')->description('Seçmədə (və ya finalda) tutulan yerə görə. Son sətir "bu yerdən aşağı hamı" deməkdir.')
                                ->schema([F::prizes('gp.prizes', $items)]),
                        ]),
                        Grid::make(1)->columnSpan(['lg' => 2])->schema([
                            View::make('filament.pages.partials.settings.gp-rotation')->key('gpRotation')->viewData(fn (Get $get) => [
                                'weekends' => self::nextWeekends(self::gameList($get('gp.games')), 8),
                                'points' => (int) $get('gp.win') + 5 * (int) $get('gp.perPot') + 3 * (int) $get('gp.perStreak'),
                                'countBest' => (int) $get('gp.countBest'),
                            ]),
                            View::make('filament.pages.partials.settings.prize-ladder')->key('gpLadder')->viewData(fn (Get $get) => [
                                'title' => 'Grand Prix', 'prizes' => self::rows($get('gp.prizes')), 'size' => null, 'info' => fn ($id) => $this->itemInfo($id),
                            ]),
                        ]),
                    ]),
                ])),
            ]),
        ]);
    }

    /** The rotation's games: a simple repeater holds ['game' => x] rows while editing and plain values once dehydrated. */
    protected static function gameList(mixed $rows): array
    {
        return array_values(array_filter(array_map(fn ($r) => (string) (is_array($r) ? ($r['game'] ?? '') : $r), self::rows($rows)), 'filled'));
    }

    /**
     * The next Grand Prix weekends and their game, as the server picks it (Progression.GrandPrixGame):
     * games[(ISO week + 53 × ISO year) mod count], the weekend named by its Friday in Baku time.
     *
     * @return list<array{friday: string, game: string}>
     */
    public static function nextWeekends(array $games, int $count, ?CarbonImmutable $now = null): array
    {
        $games = array_values(array_filter($games, 'filled'));
        $local = ($now ?? CarbonImmutable::now())->setTimezone('Asia/Baku');
        $friday = $local->startOfDay()->subDays(($local->dayOfWeek - CarbonImmutable::FRIDAY + 7) % 7);
        $out = [];
        for ($i = 0; $i < $count; $i++) {
            $f = $friday->addWeeks($i);
            $game = $games === [] ? '8ball' : $games[((int) $f->isoWeek + 53 * (int) $f->isoWeekYear) % count($games)];
            $out[] = ['friday' => $f->format('d.m.Y'), 'game' => $game, 'label' => Fmt::game($game)];
        }

        return $out;
    }
}
