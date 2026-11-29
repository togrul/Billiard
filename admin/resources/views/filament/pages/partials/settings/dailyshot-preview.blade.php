{{-- ProgressionSettings: what a daily-shot solve pays, per table and difficulty, as DailyShots computes it
     (chalk × streak multiplier × difficulty multiplier, rounded), and what a perfect day adds up to. --}}
@php
    $games = array_values($d['games'] ?? []);
    $step = (float) ($d['streakStep'] ?? 0);
    $max = max(1.0, (float) ($d['maxMult'] ?? 1));
    $diff = [(float) ($d['diff0'] ?? 1), (float) ($d['diff1'] ?? 1), (float) ($d['diff2'] ?? 1)];
    $sweep = (int) ($d['sweepChalk'] ?? 0);
    $pay = fn ($chalk, $streak, $k) => (int) round((int) $chalk * min($max, 1 + $step * $streak) * $diff[$k]);
    $bestDay = array_sum(array_map(fn ($g) => $pay($g['chalk'] ?? 0, 0, 2), $games)) + $sweep;
    $maxStreak = $step > 0 ? (int) ceil(($max - 1) / $step) : 0;
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: bir həll nə verir</div>
    <table class="kiy-preview-table">
        <thead><tr><th>Stol</th><th>Cəhd</th>@foreach (['Asan', 'Orta', 'Çətin'] as $h)<th>{{ $h }}</th>@endforeach</tr></thead>
        <tbody>
            @foreach ($games as $g)
                <tr>
                    <td><span class="kiy-dot" style="background: {{ \App\Support\Fmt::GAME_CLOTH[$g['game'] ?? ''] ?? '#a1a1aa' }}"></span>{{ \App\Support\Fmt::game($g['game'] ?? '') }}</td>
                    <td>{{ (int) ($g['attempts'] ?? 0) }}</td>
                    @foreach ([0, 1, 2] as $k)
                        <td><span class="kiy-rw-chip"><i class="kiy-chalk"></i>{{ number_format($pay($g['chalk'] ?? 0, 0, $k)) }}</span></td>
                    @endforeach
                </tr>
            @endforeach
        </tbody>
    </table>
    <p class="kiy-preview-text">Seriya ilə (8-top, asan gün):</p>
    <div class="kiy-days">
        @foreach ([0, 2, 5, $maxStreak] as $s)
            <div class="kiy-day"><span class="kiy-day-n">{{ $s }} gün</span><span class="kiy-rw-chip"><i class="kiy-chalk"></i>{{ number_format($pay($games[0]['chalk'] ?? 0, $s, 0)) }}</span></div>
        @endforeach
    </div>
    <p class="kiy-preview-text">Çarpan {{ $maxStreak }} gündən sonra {{ rtrim(rtrim(number_format($max, 2), '0'), '.') }}× tavanda qalır.
        Çətin gündə dörd stolun hamısı{{ $sweep > 0 ? ' və bonus' : '' }}, seriyasız: <strong><i class="kiy-chalk"></i> {{ number_format($bestDay) }}</strong>.</p>
</div>
