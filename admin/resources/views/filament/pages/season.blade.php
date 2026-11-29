<x-filament-panels::page>
    @php($s = $this->season())
    <x-filament::section heading="Mövsüm və keçid">
        @if ($s === null)
            <x-kiy.api-error :message="$this->seasonError" heading="Mövsüm yüklənmədi" />
        @else
            @php($pp = max(1, (int) ($s['passPlayers'] ?? 0)))
            <div class="kiy-stats">
                <div class="kiy-stat"><div class="kiy-label">Mövsüm</div><div class="kiy-value">#{{ $s['season'] ?? '—' }} · {{ $s['name'] ?? '' }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Qalıb</div><div class="kiy-value">{{ \App\Support\Fmt::duration($s['secondsLeft'] ?? 0) }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Səviyyə</div><div class="kiy-value">{{ $s['levels'] ?? '—' }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Keçiddə oyunçu</div><div class="kiy-value">{{ number_format($s['passPlayers'] ?? 0) }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Premium</div><div class="kiy-value kiy-gold">{{ number_format($s['premium'] ?? 0) }} <span class="kiy-muted">({{ number_format(100 * ($s['premium'] ?? 0) / $pp, 1) }}%)</span></div></div>
                <div class="kiy-stat"><div class="kiy-label">Premium+</div><div class="kiy-value kiy-gold">{{ number_format($s['premiumPlus'] ?? 0) }} <span class="kiy-muted">({{ number_format(100 * ($s['premiumPlus'] ?? 0) / $pp, 1) }}%)</span></div></div>
            </div>
        @endif
    </x-filament::section>

    {{ $this->table }}
</x-filament-panels::page>
