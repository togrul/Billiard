<x-filament-panels::page>
    <div wire:poll.3s class="kiy-stack">
        @php($live = $this->snapshot())

        @if ($live === null)
            <x-filament::section>
                <x-kiy.api-error :message="$this->apiError" heading="Canlı məlumat yüklənmədi">
                    <p class="kiy-muted">Səhifə hər 3 saniyədən bir yenidən yoxlayır.</p>
                </x-kiy.api-error>
            </x-filament::section>
        @else
            <div class="kiy-stats">
                <div class="kiy-stat"><div class="kiy-label">Onlayn</div><div class="kiy-value"><span class="kiy-dot kiy-dot-on"></span>{{ number_format($live['online'] ?? 0) }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Növbədə</div><div class="kiy-value">{{ number_format($live['queue'] ?? 0) }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Otaqlar</div><div class="kiy-value">{{ count($live['rooms'] ?? []) }}</div></div>
                <div class="kiy-stat"><div class="kiy-label">Kuboklar</div><div class="kiy-value">{{ count($live['cups'] ?? []) }}</div></div>
            </div>

            <x-filament::section heading="Otaqlar" description="hər 3 saniyədə yenilənir; otağa basın: canlı masa">
                @if (empty($live['rooms']))
                    <div class="kiy-empty"><p>İndi oynanılan matç yoxdur.</p></div>
                @else
                    <div class="kiy-cards">
                        @foreach ($live['rooms'] as $room)
                            <a class="kiy-card" href="{{ \App\Filament\Pages\LiveRoom::getUrl(['id' => $room['id']]) }}" wire:key="room-{{ $room['id'] }}">
                                <div class="kiy-card-head">
                                    <span class="kiy-row-gap"><x-kiy.game :game="$room['game'] ?? null" /> <x-filament::badge color="gray">{{ \App\Support\Fmt::kind($room['kind'] ?? '') }}</x-filament::badge></span>
                                    <span class="kiy-muted">{{ $room['shots'] ?? 0 }} zərbə · {{ $room['spectators'] ?? 0 }} izləyici</span>
                                </div>
                                @foreach ($room['seats'] ?? [] as $i => $seat)
                                    <div class="kiy-seat {{ ($room['turn'] ?? -1) === $i ? 'is-turn' : '' }}">
                                        <span>
                                            <span class="kiy-dot {{ ($seat['connected'] ?? false) ? 'kiy-dot-on' : 'kiy-dot-off' }}" title="{{ ($seat['connected'] ?? false) ? 'qoşulub' : 'bağlantı yoxdur' }}"></span>
                                            {{ $seat['name'] ?? '—' }} @if ($seat['bot'] ?? false)<span class="kiy-tag">bot</span>@endif
                                        </span>
                                        <span class="kiy-muted">{{ $seat['rating'] ?? '' }}</span>
                                    </div>
                                @endforeach
                                <div class="kiy-muted">
                                    @if (filled($room['round'] ?? null)) Raund {{ $room['round'] }} · @endif
                                    başlayıb {{ \App\Support\Fmt::dt($room['startedAt'] ?? null, 'H:i:s') }}
                                </div>
                            </a>
                        @endforeach
                    </div>
                @endif
            </x-filament::section>

            <x-filament::section heading="Kuboklar">
                @forelse ($live['cups'] ?? [] as $cup)
                    <div class="kiy-stack" style="margin-bottom: 1.25rem" wire:key="cup-{{ $cup['id'] }}">
                        <div class="kiy-card-head">
                            <div>
                                <strong>{{ \App\Filament\Pages\Live::CUP_KINDS[$cup['kind'] ?? ''] ?? ($cup['kind'] ?? '') }}</strong>
                                <span class="kiy-muted">· {{ $cup['size'] ?? count($cup['entries'] ?? []) }} oyunçu · {{ $cup['id'] }}</span>
                            </div>
                            @if ($cup['started'] ?? false)
                                {{-- one tick a round --}}
                                {{ \App\Support\Bui::ticks($cup['round'] ?? 0, $cup['rounds'] ?? 0, 'Raund '.($cup['round'] ?? 0).' / '.($cup['rounds'] ?? '?'), count: max(1, min(12, (int) ($cup['rounds'] ?? 1)))) }}
                            @else
                                <x-filament::badge color="warning">Yığılır</x-filament::badge>
                            @endif
                        </div>
                        <div class="kiy-bracket">
                            @foreach (\App\Filament\Pages\Live::cupEntries($cup) as $e)
                                <div class="kiy-entry {{ ($e['out'] ?? false) ? 'is-out' : '' }} {{ ($e['place'] ?? null) === 1 ? 'is-win' : '' }}">
                                    <span>
                                        @if (filled($e['playerId'] ?? null) && ! ($e['bot'] ?? false))
                                            <a href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $e['playerId']]) }}">{{ $e['name'] ?? $e['playerId'] }}</a>
                                        @else {{ $e['name'] ?? 'Bot' }} @endif
                                        @if ($e['bot'] ?? false)<span class="kiy-tag">bot</span>@endif
                                    </span>
                                    <span class="kiy-muted">{{ filled($e['place'] ?? null) ? $e['place'].'-ci yer' : (($e['out'] ?? false) ? 'çıxıb' : 'oyunda') }}</span>
                                </div>
                            @endforeach
                        </div>
                    </div>
                @empty
                    <div class="kiy-empty"><p>Aktiv kubok yoxdur.</p></div>
                @endforelse
            </x-filament::section>
        @endif
    </div>
</x-filament-panels::page>
