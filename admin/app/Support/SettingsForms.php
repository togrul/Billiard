<?php

namespace App\Support;

use Filament\Forms\Components\Field;
use Filament\Forms\Components\Hidden;
use Filament\Forms\Components\Repeater;
use Filament\Forms\Components\Repeater\TableColumn;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\TextInput;
use Filament\Forms\Components\Toggle;
use Illuminate\Support\HtmlString;

/**
 * The building blocks the settings pages share: amounts with the game's currency icons, the catalog item picker, a reward
 * (chalk / gold / item / trophy) and a prize list by place. Nothing here can make a reward random or paid for: a reward
 * is always a fixed amount or a named item (docs/adr/0003).
 */
final class SettingsForms
{
    public const CHALK = '<i class="kiy-chalk" aria-hidden="true"></i>';

    public const GOLD = '<i class="kiy-coin" aria-hidden="true"></i>';

    /** Keys of the preview blocks the fields built inside {@see self::previews()} redraw; null = outside, a full render. */
    private static ?array $previews = null;

    /**
     * Builds part of a long settings form whose live fields only feed the preview blocks next to them (summaries, strips,
     * ladders). After such a field changes, Filament redraws just those blocks instead of the whole form: on İrəliləyiş
     * every amount used to send the whole form back (2.2 MB, ~1 s, a 260 ms freeze). With no keys nothing is redrawn
     * (the typed value is already on screen). The preview blocks need a ->key() matching $keys.
     *
     * Not for fields that change the form's shape or other fields (afterStateUpdated with $set, a repeater's row count,
     * an item label): give those ->partiallyRenderComponentsAfterStateUpdated([]) so they keep the full render.
     * Do not redraw whole tabs or repeaters instead: a partial redraw of rows with searchable selects makes each select
     * ask for its label with a key the server no longer has, and each of those asks returns the whole form (measured).
     *
     * @template T
     *
     * @param  list<string>  $keys
     * @param  \Closure(): T  $build
     * @return T
     */
    public static function previews(array $keys, \Closure $build): mixed
    {
        $outer = self::$previews;
        self::$previews = $keys;
        try {
            return $build();
        } finally {
            self::$previews = $outer;
        }
    }

    /**
     * A live field: inside {@see self::previews()} it redraws only the preview blocks.
     *
     * @template T of Field
     *
     * @param  T  $field
     * @return T
     */
    public static function light(Field $field): Field
    {
        if (self::$previews === null) {
            return $field;
        }

        return self::$previews === []
            ? $field->skipRenderAfterStateUpdated()
            : $field->partiallyRenderComponentsAfterStateUpdated(array_map(fn (string $k) => '/form.'.$k, self::$previews));
    }

    public static function chalk(string $name, ?string $label = 'Təbaşir', int $max = 1_000_000): TextInput
    {
        return self::amount($name, $label, self::CHALK, $max);
    }

    public static function gold(string $name, ?string $label = 'Qızıl', int $max = 100_000): TextInput
    {
        return self::amount($name, $label, self::GOLD, $max);
    }

    public static function amount(string $name, ?string $label, ?string $icon = null, int $max = 1_000_000, int $min = 0): TextInput
    {
        $f = self::light(TextInput::make($name)->label($label)->integer()->minValue($min)->maxValue($max)->default(0)->live(onBlur: true));

        return $icon ? $f->prefix(new HtmlString($icon)) : $f;
    }

    /**
     * A catalog item, chosen by name (grouped by type), never typed as an id.
     *
     * The options are handed over as a closure: Filament then treats them as dynamic and fetches the list
     * (getOptionsForJs) when the dropdown opens instead of inlining every catalog item into each picker's Alpine state.
     * A table of pass levels or rewards has dozens of pickers, and the inlined lists made those pages megabytes big.
     * The selected item's label is still rendered on the server, from the same list.
     */
    public static function item(string $name, array $options, ?string $label = 'Əşya', string $none = 'yoxdur'): Select
    {
        return self::light(Select::make($name)->label($label)->options(fn (): array => $options)->searchable()->placeholder($none)->live());
    }

    /**
     * Item options for the pickers: every catalog item a player can be given (not the free / default ones everyone has),
     * by type. Ids the file already names but the catalog lacks stay choosable and say so, so loading never loses them;
     * the server then refuses to save them.
     *
     * @param  list<array>  $items  /admin/catalog "items"
     * @param  list<string>  $inUse
     * @return array<string, array<string, string>>
     */
    public static function itemOptions(array $items, array $inUse = []): array
    {
        $out = [];
        $known = [];
        foreach ($items as $it) {
            $known[$it['id']] = true;
            if (! empty($it['free']) || ! empty($it['isDefault'])) {
                continue;
            }
            $group = StudioLooks::TYPES[$it['type'] ?? ''] ?? ($it['type'] ?? 'Digər');
            $rarity = CatalogForms::RARITIES[$it['rarity'] ?? ''] ?? null;
            $out[$group][$it['id']] = ($it['name'] ?? $it['id']).($rarity ? ' · '.$rarity : '');
        }
        foreach (array_unique(array_filter($inUse)) as $id) {
            if (! isset($known[$id])) {
                $out['Kataloqda yoxdur'][$id] = $id.' (kataloqda yoxdur)';
            }
        }
        ksort($out);

        return $out;
    }

    /** The fields of one reward, for a Repeater row or a Grid. */
    public static function rewardFields(array $itemOptions, bool $trophy = false, int $goldMax = 100_000): array
    {
        $fields = [
            // in a table the column header carries the currency icon, so the cells stay wide enough for the number
            self::amount('chalk', null, null, 1_000_000),
            self::amount('gold', null, null, $goldMax),
            self::item('item', $itemOptions, null),
        ];
        if ($trophy) {
            $fields[] = self::light(Toggle::make('trophy')->label('Kubok')->hiddenLabel()->inline(false)->live());
        }
        $fields[] = Hidden::make('_extra');

        return $fields;
    }

    /** @return list<TableColumn> */
    public static function rewardColumns(bool $trophy = false): array
    {
        $cols = [
            TableColumn::make(new HtmlString(self::CHALK.' Təbaşir'))->width('9rem'),
            TableColumn::make(new HtmlString(self::GOLD.' Qızıl'))->width('8rem'),
            TableColumn::make('Əşya'),
        ];
        if ($trophy) {
            $cols[] = TableColumn::make('Kubok')->width('5rem');
        }

        return $cols;
    }

    /**
     * Prizes by place: each row pays from its place down to the next row's place (1, 2, 3–4, 5–8 ...).
     */
    public static function prizes(string $name, array $itemOptions, ?int $maxPlace = null): Repeater
    {
        return Repeater::make($name)->hiddenLabel()
            ->table(array_merge([TableColumn::make('Yerdən')->markAsRequired()->width('6.5rem')], self::rewardColumns(trophy: true)))
            ->schema(array_merge([
                self::light(TextInput::make('place')->integer()->required()->minValue(1)->maxValue($maxPlace ?? 100_000)->live(onBlur: true)),
            ], self::rewardFields($itemOptions, trophy: true)))
            ->addActionLabel('Yer əlavə et')->reorderable(false)->defaultItems(0)->live();
    }

    /** Reward rows of a prize list: problems (places must grow, start at 1, fit the cup). */
    public static function prizeProblems(string $cup, array $rows, ?int $size = null): array
    {
        $out = [];
        $places = array_map(fn ($r) => (int) ($r['place'] ?? 0), array_values($rows));
        if ($places === []) {
            return [$cup.': ən azı bir mükafat yeri olmalıdır.'];
        }
        if ($places[0] !== 1) {
            $out[] = $cup.': mükafat siyahısı 1-ci yerdən başlamalıdır.';
        }
        for ($i = 1; $i < count($places); $i++) {
            if ($places[$i] <= $places[$i - 1]) {
                $out[] = $cup.': yerlər artan sırada olmalıdır ('.$places[$i - 1].'-dən sonra '.$places[$i].' gəlir).';
                break;
            }
        }
        if ($size !== null && max($places) > $size) {
            $out[] = $cup.': '.max($places).'-ci yer yoxdur, kubokda cəmi '.$size.' oyunçu var.';
        }

        return $out;
    }

    /** "3–4", "5–8", "101+" for each prize row (the last row runs to $size, or open-ended). */
    public static function placeRanges(array $rows, ?int $size = null): array
    {
        $rows = array_values($rows);
        $out = [];
        foreach ($rows as $i => $r) {
            $from = (int) ($r['place'] ?? 0);
            $to = isset($rows[$i + 1]) ? (int) ($rows[$i + 1]['place'] ?? 0) - 1 : $size;
            $out[] = $to === null ? $from.'+' : ($to <= $from ? (string) $from : $from.'–'.$to);
        }

        return $out;
    }

    /** Game names as the server knows them. */
    public static function games(): array
    {
        return Fmt::GAMES;
    }
}
