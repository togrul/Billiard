<x-filament-widgets::widget>
    <div wire:poll.5s>
        <x-filament::section heading="Canlı" icon="heroicon-o-signal">
            <x-slot name="afterHeader"><a class="kiy-link" href="{{ $this->liveUrl() }}">Bax →</a></x-slot>
            @php($l = $this->live())
            @if ($l === null)
                <x-kiy.api-error :message="$this->apiError" />
            @else
                <div class="kiy-stats">
                    <div class="kiy-stat"><div class="kiy-label">Onlayn</div><div class="kiy-value"><span class="kiy-dot kiy-dot-on"></span>{{ number_format($l['online'] ?? 0) }}</div></div>
                    <div class="kiy-stat"><div class="kiy-label">Növbədə</div><div class="kiy-value">{{ number_format($l['queue'] ?? 0) }}</div></div>
                    <div class="kiy-stat"><div class="kiy-label">Otaq</div><div class="kiy-value">{{ count($l['rooms'] ?? []) }}</div></div>
                    <div class="kiy-stat"><div class="kiy-label">Kubok</div><div class="kiy-value">{{ count($l['cups'] ?? []) }}</div></div>
                </div>
                @if (! empty($l['rooms']))
                    <div class="kiy-stack" style="margin-top: 1rem; gap: .25rem">
                        @foreach (array_slice($l['rooms'], 0, 5) as $room)
                            <a class="kiy-seat" href="{{ \App\Filament\Pages\LiveRoom::getUrl(['id' => $room['id']]) }}">
                                <span>{{ implode(' — ', array_map(fn ($s) => $s['name'] ?? 'Bot', $room['seats'] ?? [])) }}</span>
                                <span class="kiy-muted"><x-kiy.game :game="$room['game'] ?? null" /> · {{ \App\Support\Fmt::kind($room['kind'] ?? '') }} · {{ $room['shots'] ?? 0 }} zərbə</span>
                            </a>
                        @endforeach
                    </div>
                @endif
            @endif
        </x-filament::section>
    </div>
</x-filament-widgets::widget>
