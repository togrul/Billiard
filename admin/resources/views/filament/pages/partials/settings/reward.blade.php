{{-- One reward as chips: chalk, gold, an item (by name, rarity colour), a trophy. $info: id => [name, rarity]. --}}
@php
    $chalk = (int) ($r['chalk'] ?? 0);
    $gold = (int) ($r['gold'] ?? 0);
    $item = $r['item'] ?? null;
@endphp
<span class="kiy-rw">
    @if ($chalk > 0)<span class="kiy-rw-chip"><i class="kiy-chalk"></i>{{ number_format($chalk) }}</span>@endif
    @if ($gold > 0)<span class="kiy-rw-chip is-gold"><i class="kiy-coin"></i>{{ number_format($gold) }}</span>@endif
    @if (filled($item))
        @php($it = isset($info) && $info ? $info($item) : ['name' => $item, 'rarity' => 'common'])
        <span class="kiy-rw-chip is-item is-{{ $it['rarity'] }}" title="{{ $item }}">{{ $it['name'] }}</span>
    @endif
    @if (! empty($r['trophy']))<span class="kiy-rw-chip is-trophy" title="Kubok"><x-filament::icon icon="heroicon-m-trophy" class="kiy-rw-icon" /></span>@endif
    @if ($chalk <= 0 && $gold <= 0 && blank($item) && empty($r['trophy']))<span class="kiy-muted">—</span>@endif
</span>
