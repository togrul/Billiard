{{-- ProgressionSettings: what a whole Pass season adds up to, free and premium, against the premium price. --}}
@php
    $sum = fn ($pre, $k) => array_sum(array_map(fn ($r) => (int) ($r[$pre.'_'.$k] ?? 0), $track));
    $items = fn ($pre) => count(array_filter($track, fn ($r) => filled($r[$pre.'_item'] ?? null)));
    $levels = count($track);
    $xp = $levels * max(1, (int) ($p['xpPerLevel'] ?? 1));
    $days = (int) ceil($xp / 600);
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: bir mövsüm</div>
    <dl class="kiy-dl kiy-preview-dl">
        <dt>Tam yol</dt><dd>{{ $levels }} səviyyə · {{ number_format($xp) }} XP</dd>
        <dt>Pulsuz yol</dt><dd>@include('filament.pages.partials.settings.reward', ['r' => ['chalk' => $sum('free', 'chalk'), 'gold' => $sum('free', 'gold')]]) @if ($items('free')) + {{ $items('free') }} əşya @endif</dd>
        <dt>Premium yol</dt><dd>@include('filament.pages.partials.settings.reward', ['r' => ['chalk' => $sum('prem', 'chalk'), 'gold' => $sum('prem', 'gold')]]) @if ($items('prem')) + {{ $items('prem') }} əşya @endif</dd>
        <dt>Premium</dt><dd><i class="kiy-coin"></i> {{ number_format((int) ($p['premiumGold'] ?? 0)) }}</dd>
        <dt>Premium+</dt><dd><i class="kiy-coin"></i> {{ number_format((int) ($p['premiumPlusGold'] ?? 0)) }} · {{ (int) ($p['plusLevels'] ?? 0) }} səviyyə hədiyyə</dd>
    </dl>
    @if ($sum('prem', 'gold') > (int) ($p['premiumGold'] ?? 0) && (int) ($p['premiumGold'] ?? 0) > 0)
        <p class="kiy-warn">Premium yolun qızılı ({{ $sum('prem', 'gold') }}) Premium-un qiymətindən çoxdur: Pass özünü ödəyir və artıq qızıl verir.</p>
    @endif
    <p class="kiy-preview-text">Gündə ~600 XP (təxminən 10 matç və tapşırıqlar) ilə tam yol ≈ {{ $days }} gün.</p>
</div>
