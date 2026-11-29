<?php

namespace App\Support;

/** CSS colour strings of the catalog (rgb(…), rgba(…), #RRGGBB, gradients) ⇄ the panel's #RRGGBB colour pickers. */
class KiyColours
{
    /** Every colour in a CSS value, in order, as #RRGGBB. */
    public static function hexes(string $css): array
    {
        preg_match_all('/#([0-9a-f]{6})\b|rgba?\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)/i', $css, $m, PREG_SET_ORDER);

        return array_map(fn ($x) => filled($x[1] ?? '') ? '#'.strtoupper($x[1]) : sprintf('#%02X%02X%02X', $x[2], $x[3], $x[4]), $m);
    }

    public static function first(string $css): ?string
    {
        return self::hexes($css)[0] ?? null;
    }

    public static function hex(string $css, string $fallback): string
    {
        return self::first($css) ?? $fallback;
    }

    /** #RRGGBB → "rgba(r, g, b, a)" (a soft wash of the colour, as the designers' emote icon backgrounds). */
    public static function rgba(string $hex, float $a): string
    {
        return str_replace(['rgb(', ')'], ['rgba(', ', '.rtrim(rtrim(number_format($a, 2, '.', ''), '0'), '.').')'], self::rgb($hex));
    }

    public static function rgb(string $hex): string
    {
        $h = ltrim($hex, '#');
        if (! preg_match('/^[0-9a-f]{6}$/i', $h)) {
            return 'rgb(62, 230, 255)';
        }

        return sprintf('rgb(%d, %d, %d)', hexdec(substr($h, 0, 2)), hexdec(substr($h, 2, 2)), hexdec(substr($h, 4, 2)));
    }
}
