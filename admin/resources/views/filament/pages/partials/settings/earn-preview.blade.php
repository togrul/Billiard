{{-- EconomySettings: what an ordinary day of play pays, and how far that goes in the chalk shop. --}}
@php
    $r = fn ($k) => max(0, (int) ($rewards[$k] ?? 0));
    $day = 5 * $r('rankedWin') + 5 * $r('rankedLoss') + $r('firstWinOfDay');
    $cheap = $chalkPrices[0] ?? null;
    $mid = $chalkPrices ? $chalkPrices[intdiv(count($chalkPrices), 2)] : null;
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: adi bir gün</div>
    <p class="kiy-preview-text">10 reytinqli matç (5 qələbə, 5 məğlubiyyət) və günün ilk qələbəsi:</p>
    <div class="kiy-preview-big"><i class="kiy-chalk"></i>{{ number_format($day) }} <span>təbaşir</span></div>
    @if ($cheap && $day > 0)
        <ul class="kiy-preview-list">
            <li>Ən ucuz təbaşir əşyası ({{ number_format($cheap) }}): <strong>{{ (int) ceil($cheap / $day) }} gün</strong></li>
            <li>Ortadakı təbaşir əşyası ({{ number_format($mid) }}): <strong>{{ (int) ceil($mid / $day) }} gün</strong></li>
        </ul>
    @elseif ($day === 0)
        <p class="kiy-warn">Matçlar heç nə vermir: oyunçular təbaşir qazana bilməyəcək.</p>
    @endif
    <p class="kiy-preview-text">Seriya çarpanı, tapşırıqlar və giriş bonusu bunun üstünə gəlir.</p>
</div>
