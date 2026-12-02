<?php

/*
 * Parts ported from Beautiful UI (https://www.beautifului.dev): EntityChip, ValuePill, the RecommendationCard meter.
 * MIT License, Copyright (c) 2026 Shane Levine.
 */

namespace App\Support;

use Illuminate\Contracts\Support\Htmlable;
use Illuminate\Support\HtmlString;

/**
 * Markup helpers for the Beautiful UI look of confirmation modals (resources/views/vendor/filament-actions/action-modal.blade.php):
 * a heading "Verb: Name" gets the name as an entity chip, numbers / files / irreversibility in the description become value pills.
 * Every piece of text is escaped first; the helpers only add their own spans around escaped text.
 */
class Bui
{
    /** Monogram colours, picked by a hash of the name so one name keeps its colour. */
    private const MONO = ['#e08a3c', '#275df5', '#0e9f6e', '#b8325e', '#7c3aed', '#0891b2', '#52525b'];

    public static function entityChip(string $name): string
    {
        $name = trim($name);
        $initial = mb_strtoupper(mb_substr(preg_replace('/^[^\pL\pN]+/u', '', $name) ?: $name, 0, 1));
        $color = self::MONO[abs(crc32($name)) % count(self::MONO)];

        return '<span class="bui-chip"><span class="bui-mono" style="background:'.$color.'" aria-hidden="true">'.e($initial).'</span>'
            .'<span class="bui-chip-name">'.e($name).'</span></span>';
    }

    public static function valuePill(string $text, string $tone = 'neutral'): string
    {
        return '<span class="bui-pill bui-pill-'.$tone.'">'.e($text).'</span>';
    }

    /**
     * "Klubu bağla: Qartallar" → "Klubu bağla" + chip, "Silinsin? Mavi kiy" → "Silinsin?" + chip. Other headings stay as they are.
     */
    public static function heading(mixed $heading): mixed
    {
        if (! is_string($heading) || $heading === '') {
            return $heading;
        }
        if (preg_match('/^(.{2,60}?)(:|\?)\s+(.{1,48})$/u', $heading, $m) && ! preg_match('/[:?]/u', $m[3])) {
            $lead = $m[1].($m[2] === '?' ? '?' : '');

            return new HtmlString('<span class="bui-title-lead">'.e($lead).'</span> '.self::entityChip($m[3]));
        }

        return $heading;
    }

    /**
     * Value pills inside a plain description: amounts and ranges ("100 təbaşir", "0–4000", "$4.99"), config files ("economy.json"),
     * and "geri qaytarılmır" (red). Htmlable descriptions are left alone.
     */
    public static function description(mixed $text): mixed
    {
        if (! is_string($text) || $text === '') {
            return $text;
        }

        $units = 'təbaşir|qızıl|simvol|tədbir|gün|saat|dəqiqə|saniyə|oyunçu|əşya|ədəd|dəfə|USD|AZN';
        $pattern = '/(?<json>\b[\w-]+\.json\b)'
            .'|(?<irrev>[Bb]u geri qaytarılmır|geri qaytarılmır)'
            .'|(?<num>(?<![\pL\pN])\$?\d[\d  ,.]*(?:\s?[–-]\s?\d[\d  ,.]*)?(?:\s(?:'.$units.'))?(?![\pL\pN]))/u';

        $out = '';
        $pos = 0;
        if (! preg_match_all($pattern, $text, $all, PREG_SET_ORDER | PREG_OFFSET_CAPTURE)) {
            return $text;
        }
        foreach ($all as $m) {
            [$match, $at] = $m[0];
            $value = rtrim($match, ' .,');
            $out .= e(substr($text, $pos, $at - $pos));
            if (($m['json'][1] ?? -1) >= 0) {
                $out .= self::valuePill($value, 'accent');
            } elseif (($m['irrev'][1] ?? -1) >= 0) {
                $out .= self::valuePill($value, 'red');
            } else {
                $out .= self::valuePill($value);
            }
            $out .= e(substr($match, strlen($value)));
            $pos = $at + strlen($match);
        }
        $out .= e(substr($text, $pos));

        return new HtmlString($out);
    }

    /** The meter tone and label of a confirmation (RecommendationCard: three bars, coloured up to the signal). */
    public static function confirmTone(mixed $color): string
    {
        return match ($color) {
            'danger' => 'danger',
            'warning' => 'warning',
            'success' => 'success',
            default => 'review',
        };
    }

    public static function meter(string $tone): Htmlable
    {
        [$signal, $label] = match ($tone) {
            'danger' => [3, 'Təhlükəli əməliyyat'],
            'warning' => [2, 'Diqqətlə yoxlayın'],
            'success' => [3, 'Təhlükəsiz'],
            default => [2, 'Təsdiq gözləyir'],
        };
        $bars = '';
        for ($i = 0; $i < 3; $i++) {
            $bars .= '<span class="bui-meter-bar'.($i < $signal ? ' is-on' : '').'"></span>';
        }

        return new HtmlString('<span class="bui-meter" data-tone="'.$tone.'"><span class="bui-meter-bars" aria-hidden="true">'.$bars.'</span>'
            .'<span class="bui-meter-label">'.e($label).'</span></span>');
    }

    /** The tone of a tick bar by how full it is: >= 80% green, >= 60% yellow, below red (the user's reference). */
    public static function tickTone(float $fraction): string
    {
        return $fraction >= 0.8 ? 'good' : ($fraction >= 0.6 ? 'ok' : 'low');
    }

    /**
     * A tick bar ("xətt-xətt"): filled ticks for the share reached, small dots for the rest, coloured by the share.
     * $max is the target (100 for a plain percent; a goal such as 0.40 for retention); $tone 'auto' colours by the
     * share, or pass 'good' / 'ok' / 'low' / 'neutral' to fix it. $text is shown after the bar ('91%', '12 / 100').
     * $size 'sm' = a compact row bar (12 ticks), 'lg' = a full-width bar ($count ticks spread over the width).
     */
    public static function ticks(float|int|null $value, float|int $max = 100, ?string $text = null, string $tone = 'auto', string $size = 'sm', ?int $count = null): Htmlable
    {
        if ($value === null || ($max <= 0 && $text === null)) {
            return new HtmlString('<span class="bui-ticks-empty">—</span>');
        }
        // nothing to measure yet (0 / 0): an empty track with its text, so the column keeps one shape
        $fraction = $max > 0 ? max(0.0, min(1.0, $value / $max)) : 0.0;
        $count ??= $size === 'lg' ? 48 : 12;
        $on = (int) round($fraction * $count);
        if ($fraction > 0 && $on === 0) {
            $on = 1; // something reached always shows one tick
        }
        $tone = $tone === 'auto' ? self::tickTone($fraction) : $tone;
        $ticks = '';
        for ($i = 0; $i < $count; $i++) {
            $ticks .= $i < $on ? '<i class="is-on" style="--i:'.$i.'"></i>' : '<i></i>';
        }
        $label = $text ?? (round($fraction * 100).'%');

        $max = max($max, 0);

        return new HtmlString('<span class="bui-ticks bui-ticks-'.e($size).'" data-tone="'.e($tone).'" role="meter" aria-valuemin="0" aria-valuemax="'.e((string) $max)
            .'" aria-valuenow="'.e((string) $value).'" aria-label="'.e($label).'"><span class="bui-ticks-track" aria-hidden="true">'.$ticks.'</span>'
            .'<span class="bui-ticks-text">'.e($label).'</span></span>');
    }

    /** "x of y" as a tick bar with the "x / y" text kept as people read it (e.g. wins of all games, seats taken). */
    public static function of(float|int|null $part, float|int|null $whole, ?string $text = null, int $count = 12): Htmlable
    {
        $part = (float) ($part ?? 0);
        $whole = (float) ($whole ?? 0);

        return self::ticks($part, $whole, $text ?? (self::num($part).' / '.self::num($whole)), count: $count);
    }

    /**
     * A stat card's "x / y": the value large on top ("7 / 12 used"), a full-width tick bar under it, an optional caption
     * below ("5 free on the Team plan"). For cards (.kiy-stat); a row bar would not fit a narrow card.
     */
    public static function statOf(float|int|null $part, float|int|null $whole, ?string $unit = null, ?string $caption = null, string $tone = 'auto', ?string $value = null, ?string $of = null): Htmlable
    {
        $part = (float) ($part ?? 0);
        $whole = (float) ($whole ?? 0);
        $value ??= self::num($part);
        $of ??= self::num($whole);
        $bar = self::ticks($part, $whole, $value.' / '.$of.($unit ? ' '.$unit : ''), $tone, 'lg', 36);

        return new HtmlString('<div class="bui-stat-of">'
            .'<div class="bui-stat-of-value">'.e($value).' <span class="bui-stat-of-sep">/</span> '.e($of).($unit ? ' '.e($unit) : '').'</div>'
            .str_replace('bui-ticks bui-ticks-lg', 'bui-ticks bui-ticks-lg bui-ticks-bare', $bar->toHtml())
            .($caption ? '<div class="bui-stat-of-caption">'.e($caption).'</div>' : '')
            .'</div>');
    }

    /** Wins out of games, written "wins / losses" as the tables have always shown it. */
    public static function record(int|float|null $wins, int|float|null $losses, int $count = 12): Htmlable
    {
        $w = (int) ($wins ?? 0);
        $l = (int) ($losses ?? 0);

        return self::ticks($w, $w + $l, number_format($w).' / '.number_format($l), count: $count);
    }

    private static function num(float $n): string
    {
        return number_format($n, fmod($n, 1.0) === 0.0 ? 0 : 1);
    }
}
