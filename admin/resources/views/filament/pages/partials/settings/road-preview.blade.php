{{-- ProgressionSettings: the career road's arithmetic (Progression.XpToNext, LevelReward). --}}
@php
    $max = max(2, (int) ($r['maxLevel'] ?? 60));
    $base = (int) ($r['base'] ?? 0);
    $step = (int) ($r['step'] ?? 0);
    $toReach = fn ($n) => ($n - 1) * $base + $step * intdiv(($n - 1) * ($n - 2), 2);
    $special = collect($r['milestones'] ?? [])->keyBy(fn ($m) => (int) ($m['level'] ?? 0));
    $chalk = 0;
    for ($l = 2; $l <= $max; $l++) {
        $chalk += isset($special[$l]) ? (int) ($special[$l]['chalk'] ?? 0) : (int) ($r['chalkBase'] ?? 0) + (int) ($r['chalkPerLevel'] ?? 0) * $l;
    }
    $marks = array_values(array_unique(array_filter([10, 20, intdiv($max, 2), $max], fn ($n) => $n >= 2 && $n <= $max)));
    sort($marks);
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: yol</div>
    <table class="kiy-preview-table">
        <thead><tr><th>Səviyyə</th><th>Cəmi XP</th><th>≈ qələbə</th></tr></thead>
        <tbody>
            @foreach ($marks as $n)
                <tr><td>{{ $n }}</td><td>{{ number_format($toReach($n)) }}</td><td>{{ $perMatch > 0 ? number_format((int) ceil($toReach($n) / $perMatch)) : '—' }}</td></tr>
            @endforeach
        </tbody>
    </table>
    <p class="kiy-preview-text">Bütün yol boyu adi səviyyələrdən <strong><i class="kiy-chalk"></i> {{ number_format($chalk) }}</strong> (xüsusi mükafatlar ayrıca). "≈ qələbə": yalnız reytinqli qələbə XP-si ilə.</p>
</div>
