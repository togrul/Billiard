<x-filament-panels::page>
    @if (! $loaded)
        <x-filament::section>
            <x-kiy.api-error :message="$apiError" heading="Tədbir pəncərələri yüklənmədi" retry="load" />
        </x-filament::section>
    @else
        <div class="kiy-grid kiy-grid-21">
            <x-filament::section heading="Pəncərələr" description="Bütün vaxtlar UTC. Saxlayanda server economy.json-un “events” hissəsini yazır və dərhal yenidən yükləyir.">
                <form wire:submit="confirmSave" class="kiy-stack">
                    {{ $this->eventsForm }}
                    @if ($saveError)
                        <div class="kiy-err"><strong>Server saxlamadı:</strong> {{ $saveError }}</div>
                    @endif
                    <div class="kiy-toolbar">
                        <x-filament::button type="submit" icon="heroicon-o-check">Saxla</x-filament::button>
                        <x-filament::button type="button" color="gray" wire:click="load" icon="heroicon-o-arrow-path">Serverdən yenidən oxu</x-filament::button>
                    </div>
                </form>
            </x-filament::section>

            <x-filament::section heading="Vəziyyət">
                <x-slot name="description">Server vaxtı: {{ \App\Support\Fmt::dt($now, 'd.m.Y H:i') }} UTC</x-slot>
                <div class="kiy-stack">
                    @forelse ($eventsData['events'] ?? [] as $row)
                        @php([$label, $color] = $this->statusOf($row['from'] ?? null, $row['to'] ?? null))
                        <div class="kiy-seat">
                            <span><strong>{{ ($row['title'] ?? null) ?: ($row['name'] ?: '—') }}</strong> <span class="kiy-muted">{{ filled($row['countries'] ?? null) ? $row['countries'] : 'Hamı' }}{{ ($row['tone'] ?? null) === 'quiet' ? ' · sakit' : '' }}</span><br><span class="kiy-muted">{{ \App\Support\Fmt::dt($row['from'] ?? null) }} → {{ \App\Support\Fmt::dt($row['to'] ?? null) }}</span></span>
                            <x-filament::badge :color="$color">{{ $label }}</x-filament::badge>
                        </div>
                    @empty
                        <p class="kiy-muted">Tədbir yoxdur.</p>
                    @endforelse
                    <p class="kiy-muted">Tədbirin adı, tapşırıqları və kuboku economy.json-dadır; burada yalnız vaxt və ölkələr dəyişir, qalanı saxlanır. Təqvim: docs/LIVEOPS_CALENDAR.md.</p>
                    <p class="kiy-muted">Paketin “event” sahəsində adı çəkilən tədbiri silmək olmaz: server 400 qaytarır və səbəb burada görünür.</p>
                </div>
            </x-filament::section>
        </div>
    @endif
</x-filament-panels::page>
