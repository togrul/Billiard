<?php

namespace App\Support;

use Illuminate\Support\Carbon;

/** Display helpers shared by the pages (times are ISO-8601 UTC from the server). */
class Fmt
{
    public static function dt(mixed $at, string $format = 'd.m.Y H:i'): string
    {
        if (blank($at)) {
            return '—';
        }

        try {
            return Carbon::parse($at)->setTimezone(config('app.timezone'))->format($format);
        } catch (\Throwable) {
            return (string) $at;
        }
    }

    public static function bytes(int|float|null $b): string
    {
        $b = (float) ($b ?? 0);
        foreach (['B', 'KB', 'MB', 'GB', 'TB'] as $unit) {
            if ($b < 1024 || $unit === 'TB') {
                return ($unit === 'B' ? number_format($b) : number_format($b, 1)).' '.$unit;
            }
            $b /= 1024;
        }

        return '';
    }

    /** 93784 → "1 gün 2 saat 3 dəq" */
    public static function duration(int|float|null $seconds): string
    {
        $s = max(0, (int) ($seconds ?? 0));
        $d = intdiv($s, 86400);
        $h = intdiv($s % 86400, 3600);
        $m = intdiv($s % 3600, 60);
        if ($d > 0) {
            return "{$d} gün {$h} saat {$m} dəq";
        }
        if ($h > 0) {
            return "{$h} saat {$m} dəq";
        }

        return $m > 0 ? "{$m} dəq ".($s % 60).' san' : ($s % 60).' san';
    }

    public static function currency(?string $c): string
    {
        return ['chalk' => 'Təbaşir', 'gold' => 'Qızıl'][$c] ?? (string) $c;
    }

    public const MATCH_KINDS = [
        'ranked' => 'Reytinqli',
        'friend' => 'Dostla',
        'cup' => 'Kubok',
        'practice' => 'Məşq',
        'bot' => 'Bot',
        'daily' => 'Günün kuboku',
        'gp_final' => 'Grand Prix finalı',
        'quick' => 'Sürətli kubok',
    ];

    public static function kind(?string $k): string
    {
        return self::MATCH_KINDS[$k] ?? (string) $k;
    }

    /** Game types as the server names them (Games.Name); matches before game types existed are 8-ball. */
    public const GAMES = [
        '8ball' => '8-top',
        '9ball' => '9-top',
        'pyramid' => 'Rus bilyardı',
        'snooker' => 'Snuker',
    ];

    /** Each game's cloth colour, for the dot in front of its name. */
    public const GAME_CLOTH = [
        '8ball' => '#0d6f80',
        '9ball' => '#2a5fb8',
        'pyramid' => '#1b8a5a',
        'snooker' => '#1f7a2e',
    ];

    public static function game(?string $g): string
    {
        return self::GAMES[$g ?: '8ball'] ?? (string) $g;
    }

    /** Filament badge colour per game. */
    public static function gameColor(?string $g): string
    {
        return ['8ball' => 'info', '9ball' => 'warning', 'pyramid' => 'gray', 'snooker' => 'success'][$g ?: '8ball'] ?? 'gray';
    }
}
