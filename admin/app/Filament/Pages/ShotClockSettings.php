<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\EditsConfigFile;
use App\Support\ConfigJson;
use App\Support\SettingsForms as F;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Pages\Page;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Schema;
use UnitEnum;

/**
 * shotclock.json without JSON: each kind of match's shot time, time bank, break and ball-in-hand extras and the network
 * delay credit. The ranges are the server's own (ShotClockRule.Check); a running match keeps its clock, the next one
 * reads the new file.
 */
class ShotClockSettings extends Page
{
    use EditsConfigFile;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-clock';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 40;

    protected static ?string $title = 'Zərbə saatı';

    protected static ?string $slug = 'liveops/shotclock';

    protected string $view = 'filament.pages.config-settings';

    /** Match kinds as the file names them, with what plays under each. */
    public const MODES = [
        'ranked' => ['Reytinqli', 'Reytinqli duel və məşq (bot) matçları.'],
        'friend' => ['Dostla oyun', 'Dost kodu ilə, reytinqsiz.'],
        'tournament' => ['Turnir', 'Kuboklar, Günün kuboku və Qran-pri finalı.'],
    ];

    /** Field => [label, min, max, suffix], the server's ranges. */
    public const FIELDS = [
        'shotSeconds' => ['Hər zərbəyə', 5, 120, 'san'],
        'bankSeconds' => ['Vaxt ehtiyatı (matç üçün)', 0, 600, 'san'],
        'breakExtraSeconds' => ['Qırışa əlavə', 0, 60, 'san'],
        'handExtraSeconds' => ['Əldə topa əlavə', 0, 60, 'san'],
        'lagGraceMaxMs' => ['Gecikməyə ən çox', 0, 5000, 'ms'],
    ];

    /** The server's built-in values, used when the file has no block for a kind. */
    public const DEFAULTS = [
        'ranked' => ['shotSeconds' => 15, 'bankSeconds' => 60, 'breakExtraSeconds' => 5, 'handExtraSeconds' => 3, 'lagGraceMaxMs' => 1000],
        'friend' => ['shotSeconds' => 20, 'bankSeconds' => 120, 'breakExtraSeconds' => 5, 'handExtraSeconds' => 3, 'lagGraceMaxMs' => 1000],
        'tournament' => ['shotSeconds' => 12, 'bankSeconds' => 45, 'breakExtraSeconds' => 5, 'handExtraSeconds' => 3, 'lagGraceMaxMs' => 1000],
    ];

    public static function configName(): string
    {
        return 'shotclock';
    }

    public function getSubheading(): ?string
    {
        return 'Hər matç növü üçün zərbə vaxtı və vaxt ehtiyatı. Zərbə vaxtı bitəndə ehtiyat axır, o da bitəndə növbə rəqibə keçir (əldə top). Gedən matçlar köhnə saatla bitir, yeni matçlar yeni ayarla başlayır.';
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('advanced')->label('Qabaqcıl: JSON')->icon('heroicon-o-code-bracket-square')->color('gray')->url(fn () => $this->advancedUrl()),
        ];
    }

    protected function toForm(array $json): array
    {
        $out = [];
        foreach (self::MODES as $mode => $_) {
            $block = ConfigJson::section($json, $mode);
            foreach (self::FIELDS as $k => $_f) {
                $out[$mode][$k] = (int) ($block[$k] ?? self::DEFAULTS[$mode][$k]);
            }
        }

        return $out;
    }

    protected function fromForm(array $s, array $json): array
    {
        foreach (self::MODES as $mode => $_) {
            $values = [];
            foreach (self::FIELDS as $k => $_f) {
                $values[$k] = self::int($s[$mode][$k] ?? self::DEFAULTS[$mode][$k]);
            }
            $json[$mode] = array_replace(ConfigJson::section($json, $mode), $values);
        }

        return $json;
    }

    protected function problemsOf(array $s): array
    {
        $out = [];
        if ((int) ($s['tournament']['shotSeconds'] ?? 0) > (int) ($s['friend']['shotSeconds'] ?? 0)) {
            $out[] = 'Turnir: zərbə vaxtı dostla oyundakından çox olmamalıdır (turnir ən sürətli rejimdir).';
        }

        return $out;
    }

    public function form(Schema $schema): Schema
    {
        $sections = [];
        foreach (self::MODES as $mode => [$name, $desc]) {
            $fields = [];
            foreach (self::FIELDS as $k => [$label, $min, $max, $suffix]) {
                $fields[] = F::amount($mode.'.'.$k, $label, null, $max, $min)->required()->suffix($suffix)
                    ->validationMessages([
                        'min' => $label.' ən azı '.$min.' '.$suffix.' olmalıdır.',
                        'max' => $label.' ən çoxu '.$max.' '.$suffix.' ola bilər.',
                    ]);
            }
            $sections[] = Section::make($name)->description($desc)->columns(['default' => 2, 'lg' => 5])->schema($fields);
        }

        return $schema->statePath('data')->components($sections);
    }
}
