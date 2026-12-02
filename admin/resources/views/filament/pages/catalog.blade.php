<x-filament-panels::page>
    {{ $this->table }}

    @php($cat = $this->catalog())
    @if (! empty($cat))
        <x-filament::section heading="Paketlər" :description="count($cat['bundles'] ?? []).' paket; yaratmaq və dəyişmək: Paketlər səhifəsi'" collapsible>
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead><tr><th>Paket</th><th>Əşyalar</th><th>Qiymət</th><th>Siyahı qiyməti</th><th>USD</th><th>Mövcudluq</th><th>Tədbir</th><th>Məhsul</th><th>Satılıb</th></tr></thead>
                    <tbody>
                        @forelse ($cat['bundles'] ?? [] as $b)
                            <tr>
                                <td><strong>{{ $b['name'] ?? $b['id'] }}</strong><div class="kiy-muted">{{ $b['id'] }}</div></td>
                                <td style="white-space: normal; min-width: 14rem">{{ implode(', ', $b['items'] ?? []) }}</td>
                                <td class="kiy-gold">{{ ($b['priceGold'] ?? 0) ? number_format($b['priceGold']).' qızıl' : '—' }}</td>
                                <td class="kiy-muted">{{ ($b['listGold'] ?? 0) ? number_format($b['listGold']) : '—' }}</td>
                                <td>{{ ($b['priceUsd'] ?? 0) ? '$'.number_format($b['priceUsd'], 2) : '—' }}</td>
                                <td><x-filament::badge color="gray">{{ $b['availability'] ?? '—' }}</x-filament::badge></td>
                                <td>{{ ($b['event'] ?? '') ?: '—' }}</td>
                                <td class="kiy-muted">{{ ($b['product'] ?? '') ?: '—' }}</td>
                                <td>{{ ($b['limited'] ?? 0) ? \App\Support\Bui::ticks($b['sold'] ?? 0, $b['limited'], ($b['sold'] ?? 0).' / '.$b['limited']) : ($b['sold'] ?? '—') }}</td>
                            </tr>
                        @empty
                            <tr><td colspan="9" class="kiy-muted">Paket yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </div>
        </x-filament::section>

        <div class="kiy-grid kiy-grid-2">
            <x-filament::section heading="Qızıl paketləri">
                <table class="kiy-table">
                    <thead><tr><th>Məhsul</th><th>Qızıl</th><th>Qiymət</th></tr></thead>
                    <tbody>
                        @forelse ($cat['goldPacks'] ?? [] as $g)
                            <tr><td class="kiy-mono">{{ $g['product'] }}</td><td class="kiy-gold">{{ number_format($g['gold'] ?? 0) }}</td><td>${{ number_format($g['priceUsd'] ?? 0, 2) }}</td></tr>
                        @empty
                            <tr><td colspan="3" class="kiy-muted">Qızıl paketi yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </x-filament::section>
            <x-filament::section heading="Tədbir pəncərələri">
                <x-slot name="afterHeader"><a class="kiy-link" href="{{ \App\Filament\Pages\LiveOpsEvents::getUrl() }}">Redaktə et →</a></x-slot>
                <table class="kiy-table">
                    <thead><tr><th>Tədbir</th><th>Başlayır</th><th>Bitir</th></tr></thead>
                    <tbody>
                        @forelse ($cat['events'] ?? [] as $name => $w)
                            <tr><td><strong>{{ $name }}</strong></td><td>{{ \App\Support\Fmt::dt($w['from'] ?? null) }}</td><td>{{ \App\Support\Fmt::dt($w['to'] ?? null) }}</td></tr>
                        @empty
                            <tr><td colspan="3" class="kiy-muted">Tədbir yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </x-filament::section>
        </div>
    @endif
</x-filament-panels::page>
