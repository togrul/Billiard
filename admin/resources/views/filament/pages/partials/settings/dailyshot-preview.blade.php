{{-- ProgressionSettings: what the daily shot pays on each day of a streak. --}}
@php
    $chalk = (int) ($d['chalk'] ?? 0);
    $step = (float) ($d['streakStep'] ?? 0);
    $max = max(1.0, (float) ($d['maxMult'] ?? 1));
@endphp
<div class="kiy-days is-compact">
    @foreach ([0, 1, 2, 4, 7, 10] as $s)
        @php($m = min($max, 1 + $step * $s))
        <div class="kiy-day"><span class="kiy-day-n">{{ $s }} gün seriya</span><span class="kiy-rw-chip"><i class="kiy-chalk"></i>{{ number_format((int) round($chalk * $m)) }}</span></div>
    @endforeach
</div>
