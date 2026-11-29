<?php

namespace App\Support;

use ArrayObject;

/**
 * The settings pages edit a config file as PHP arrays and must give the server back the same file with only their
 * fields changed. Plain json_decode(..., true) loses the difference between {} and [] (an empty "events" would come
 * back as a list and the server would refuse it), so empty objects are kept as ArrayObject, which encodes as {}.
 * Output is indented with two spaces like the files in shared/config, so a save shows as a small diff in git.
 */
final class ConfigJson
{
    /** @throws \JsonException */
    public static function decode(string $json): array
    {
        $v = self::arrays(json_decode($json, false, 512, JSON_THROW_ON_ERROR));

        return is_array($v) ? $v : [];
    }

    public static function encode(array $data): string
    {
        $text = json_encode($data, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRESERVE_ZERO_FRACTION | JSON_THROW_ON_ERROR);

        // PHP indents with four spaces; strings never hold a raw newline, so every line start is indentation
        return preg_replace_callback('/^( +)/m', fn ($m) => str_repeat(' ', intdiv(strlen($m[1]), 2)), $text)."\n";
    }

    /** An object section the form rebuilt: {} when it ended up empty. */
    public static function obj(array $a): array|ArrayObject
    {
        return $a === [] ? new ArrayObject : $a;
    }

    /** Section of the file as an array (an empty {} or a missing key reads as []). */
    public static function section(array $json, string $key): array
    {
        $v = $json[$key] ?? [];

        return $v instanceof ArrayObject ? $v->getArrayCopy() : (is_array($v) ? $v : []);
    }

    /**
     * One list entry for a Repeater row: the fields the form shows, and every other key kept as text in "_extra",
     * so a field only the game knows (a "_comment", a key added later) survives the row being moved or edited.
     */
    public static function row(array $entry, array $known): array
    {
        $extra = array_diff_key($entry, array_flip($known));

        return array_intersect_key($entry, array_flip($known)) + ['_extra' => $extra === [] ? null : self::encodeFlat($extra)];
    }

    /** The row back as a file entry: the form's values first (in $order), then the kept keys. */
    public static function entry(array $row, array $values): array
    {
        $extra = filled($row['_extra'] ?? null) ? self::decode((string) $row['_extra']) : [];

        return $values + $extra;
    }

    /**
     * A reward as the file writes it: only what it pays (chalk, gold, item, trophy), zeroes left out like the files do.
     * An entry that pays nothing still says "chalk": 0 so it reads as "nothing" (a Grand Prix place 101 does that).
     */
    public static function reward(array $row, bool $trophy = false): array
    {
        $out = [];
        foreach (['chalk', 'gold'] as $c) {
            if ((int) ($row[$c] ?? 0) > 0) {
                $out[$c] = (int) $row[$c];
            }
        }
        if (filled($row['item'] ?? null)) {
            $out['item'] = (string) $row['item'];
        }
        if ($trophy && ! empty($row['trophy'])) {
            $out['trophy'] = true;
        }

        return $out === [] ? ['chalk' => 0] : $out;
    }

    /**
     * What changes between two versions of a file, as "path: old → new" lines for the confirmation dialog.
     *
     * @return list<string>
     */
    public static function changes(mixed $old, mixed $new, string $path = ''): array
    {
        $old = $old instanceof ArrayObject ? $old->getArrayCopy() : $old;
        $new = $new instanceof ArrayObject ? $new->getArrayCopy() : $new;
        if (is_array($old) && is_array($new)) {
            $out = [];
            foreach (array_keys($old + $new) as $k) {
                $p = $path === '' ? (string) $k : (is_int($k) ? $path.'['.($k + 1).']' : $path.'.'.$k);
                if (! array_key_exists($k, $new)) {
                    $out[] = $p.': silinir';
                } elseif (! array_key_exists($k, $old)) {
                    $out[] = $p.': əlavə olunur ('.self::short($new[$k]).')';
                } else {
                    array_push($out, ...self::changes($old[$k], $new[$k], $p));
                }
            }

            return $out;
        }
        // 2 and 2.0 are the same number in JSON
        if ((is_int($old) || is_float($old)) && (is_int($new) || is_float($new)) && (float) $old === (float) $new) {
            return [];
        }

        return $old === $new ? [] : [$path.': '.self::short($old).' → '.self::short($new)];
    }

    private static function short(mixed $v): string
    {
        $s = is_string($v) ? $v : json_encode($v instanceof ArrayObject ? new \stdClass : $v, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRESERVE_ZERO_FRACTION);

        return mb_strlen($s) > 60 ? mb_substr($s, 0, 57).'…' : $s;
    }

    private static function encodeFlat(array $a): string
    {
        return json_encode($a, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRESERVE_ZERO_FRACTION);
    }

    private static function arrays(mixed $v): mixed
    {
        if ($v instanceof \stdClass) {
            $a = get_object_vars($v);

            return $a === [] ? new ArrayObject : array_map(self::arrays(...), $a);
        }

        return is_array($v) ? array_map(self::arrays(...), $v) : $v;
    }
}
