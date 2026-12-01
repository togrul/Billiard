<?php

/*
 * Layout and behaviour ported from Beautiful UI's InsightCards (https://www.beautifului.dev).
 * MIT License, Copyright (c) 2026 Shane Levine.
 */

namespace App\Filament\Widgets;

use App\Filament\Concerns\CallsKiyApi;
use App\Filament\Pages\Matches;
use App\Filament\Pages\Players;
use App\Filament\Pages\Purchases;
use App\Support\Fmt;
use Filament\Widgets\Widget;

/**
 * "Insights N ‹ ›": paged cards with a line chart you can scrub (hover / drag shows the day's values), built from the same
 * GET /admin/kpis?days=14 the KPI cards use. Replaces the old DAU, revenue and game-mix chart widgets.
 * Pages: DAU vs new players, revenue (or purchases), matches vs sessions, game mix (segmented bar, no time series).
 * Drawing and scrubbing: public/js/kiy/bui.js (Alpine component buiInsights); styles: public/css/kiy-bui.css.
 */
class InsightCards extends Widget
{
    use CallsKiyApi;

    protected static ?int $sort = 4;

    protected static bool $isLazy = false;

    protected string $view = 'filament.widgets.insight-cards';

    protected int|string|array $columnSpan = 1;

    /** Series colours, as in the original (Liveline line colours). */
    public const BLUE = '#3d9aff';

    public const ORANGE = '#f68f3c';

    public const RED = '#ee5c61';

    public const GREEN = '#2fa86b';

    /** @return array{pages: list<array<string, mixed>>}|null */
    public function insights(): ?array
    {
        $this->apiError = null;
        $k = $this->tryKiy(fn ($api) => $api->kpis(14), notify: false);
        if ($k === null) {
            return null;
        }
        $days = array_values($k['days'] ?? []);
        $labels = array_map(fn ($d) => self::dayLabel((string) ($d['day'] ?? '')), $days);
        $col = fn (string $key) => array_map(fn ($d) => (float) ($d[$key] ?? 0), $days);

        return ['pages' => array_values(array_filter([
            $this->comparePage('players', $labels, $col('dau'), $col('newPlayers'), 'DAU', 'Yeni oyunçular', Players::getUrl(), 'Oyunçulara bax'),
            $this->revenuePage($labels, $col('revenueUsd'), $col('purchases')),
            $this->comparePage('matches', $labels, $col('matches'), $col('sessions'), 'Matçlar', 'Sessiyalar', Matches::getUrl(), 'Son matçlara bax'),
            $this->mixPage($k['games'] ?? []),
        ]))];
    }

    private function comparePage(string $key, array $labels, array $a, array $b, string $nameA, string $nameB, string $url, string $pill): array
    {
        $series = [
            ['name' => $nameA, 'values' => $a, 'color' => self::BLUE],
            ['name' => $nameB, 'values' => $b, 'color' => self::ORANGE],
        ];
        foreach ($series as &$s) {
            $last = (float) (end($s['values']) ?: 0);
            $avg = count($s['values']) ? array_sum($s['values']) / count($s['values']) : 0;
            $s['last'] = self::int($last);
            $s['delta'] = self::delta($last, $avg);
            $s['up'] = $last >= $avg;
        }
        unset($s);

        $avgA = count($a) ? array_sum($a) / count($a) : 0;
        $lastA = (float) (end($a) ?: 0);
        $prose = $key === 'players'
            ? 'Bu gün <span class="bui-entity"><i style="background:'.self::BLUE.'"></i>DAU</span> <strong>'.e(self::int($lastA)).'</strong>: 14 günün ortasından '.self::deltaHtml($lastA, $avgA).'. '
                .'Son 14 gündə <strong>'.e(self::int(array_sum($b))).'</strong> yeni oyunçu qoşulub.'
            : 'Bu gün <span class="bui-entity"><i style="background:'.self::BLUE.'"></i>matç</span> sayı <strong>'.e(self::int($lastA)).'</strong>, ortadan '.self::deltaHtml($lastA, $avgA).'; '
                .'bir sessiyaya <strong>'.e(number_format(array_sum($b) > 0 ? array_sum($a) / array_sum($b) : 0, 2)).'</strong> matç düşür.';

        return [
            'key' => $key, 'kind' => 'compare', 'title' => 'Son 14 gün', 'format' => 'int',
            'labels' => $labels, 'series' => $series, 'prose' => $prose, 'pill' => $pill, 'url' => $url,
        ];
    }

    private function revenuePage(array $labels, array $revenue, array $purchases): array
    {
        $total = array_sum($revenue);
        $avg = count($revenue) ? $total / count($revenue) : 0;
        $maxAt = $revenue ? array_keys($revenue, max($revenue))[0] : null;
        $max = $maxAt === null ? 0 : $revenue[$maxAt];
        $spike = $avg > 0 && $max > 2 * $avg;
        $half = intdiv(count($revenue), 2);
        $recent = array_sum(array_slice($revenue, $half));
        $before = array_sum(array_slice($revenue, 0, $half));

        $prose = $spike
            ? 'Gəlir <strong>'.e($labels[$maxAt] ?? '').'</strong> günü qeyri-adi yüksək idi: <span class="bui-delta-green">$'.e(number_format($max, 2)).'</span>, orta gündən <span class="bui-delta-green">+$'.e(number_format($max - $avg, 2)).'</span> çox.'
            : 'Son 14 gündə gəlir <strong>$'.e(number_format($total, 2)).'</strong>, gündə orta hesabla <strong>$'.e(number_format($avg, 2)).'</strong>; qeyri-adi sıçrayış yoxdur.';

        return [
            'key' => 'revenue', 'kind' => 'anomaly', 'title' => 'Gəlir',
            'labels' => $labels,
            'metrics' => [
                ['key' => 'usd', 'label' => 'Gəlir', 'format' => 'usd', 'values' => $revenue, 'threshold' => '$'.number_format($avg, 2).' orta'],
                ['key' => 'count', 'label' => 'Alış', 'format' => 'int', 'values' => $purchases,
                    'threshold' => number_format(count($purchases) ? array_sum($purchases) / count($purchases) : 0, 1).' alış orta'],
            ],
            'color' => $spike ? self::RED : self::BLUE,
            'up' => $recent >= $before,
            'big' => '$'.number_format($total, 2).' gəlir',
            'sub' => ($recent >= $before ? '+' : '−').'$'.number_format(abs($recent - $before), 2),
            'subUp' => $recent >= $before,
            'subNote' => 'son 7 gün, əvvəlki 7 günə görə',
            'prose' => $prose, 'pill' => 'Alışlara bax', 'url' => Purchases::getUrl(),
        ];
    }

    private function mixPage(array $rows): ?array
    {
        $count = array_fill_keys(array_keys(Fmt::GAMES), 0);
        foreach ($rows as $r) {
            $count[$r['game'] ?? '8ball'] = (int) ($r['matches'] ?? 0);
        }
        $total = array_sum($count);
        arsort($count);
        $segments = [];
        foreach ($count as $game => $n) {
            $segments[] = [
                'key' => $game, 'label' => Fmt::game($game), 'matches' => $n, 'amount' => self::int($n).' matç',
                'pct' => $total > 0 ? round($n / $total * 100, 1) : round(100 / max(count($count), 1), 1),
                'color' => Fmt::GAME_CLOTH[$game] ?? '#71717a',
            ];
        }
        $top = $segments[0] ?? null;
        $prose = $top === null || $total === 0
            ? 'Son 14 gündə bitmiş matç yoxdur.'
            : 'Matçların <strong>'.e(number_format($top['pct'], 1)).'%</strong>-i <span class="bui-entity"><i style="background:'.e($top['color']).'"></i>'.e($top['label']).'</span> oyunudur.';

        return [
            'key' => 'mix', 'kind' => 'allocation', 'title' => 'Oyun növləri', 'segments' => $segments, 'total' => self::int($total),
            'prose' => $prose, 'pill' => 'Matçlara bax', 'url' => Matches::getUrl(),
        ];
    }

    private static function dayLabel(string $day): string
    {
        return preg_match('/^\d{4}-(\d{2})-(\d{2})/', $day, $m) ? $m[2].'.'.$m[1] : $day;
    }

    private static function int(float $v): string
    {
        return number_format($v, 0, '.', ' ');
    }

    private static function delta(float $now, float $avg): string
    {
        if ($avg <= 0) {
            return $now > 0 ? 'yeni' : '0%';
        }
        $p = ($now - $avg) / $avg * 100;

        return ($p >= 0 ? '+' : '−').number_format(abs($p), 1).'%';
    }

    private static function deltaHtml(float $now, float $avg): string
    {
        return '<span class="'.($now >= $avg ? 'bui-delta-green' : 'bui-delta-red').'">'.e(self::delta($now, $avg)).'</span>';
    }
}
