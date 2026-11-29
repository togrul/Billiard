<x-filament-panels::page>
    @php($rows = $this->rows())
    <div class="kiy-toolbar">
        <x-filament::input.wrapper>
            <x-filament::input.select wire:model.live="days">
                <option value="7">Son 7 gün</option>
                <option value="14">Son 14 gün</option>
                <option value="30">Son 30 gün</option>
                <option value="90">Son 90 gün</option>
            </x-filament::input.select>
        </x-filament::input.wrapper>
    </div>

    @if ($this->apiError)
        <x-filament::section><x-kiy.api-error :message="$this->apiError" heading="Günün zərbəsi yüklənmədi" /></x-filament::section>
    @else
        @livewire(\App\Filament\Widgets\DailyShotChart::class, ['days' => $days], key('dailyshot-'.$days))

        <x-filament::section heading="Gün üzrə">
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead><tr><th>Gün</th><th>Oyunçu</th><th>Cəhd</th><th>Həll edildi</th><th>Həll faizi</th><th>Oyunçuya cəhd</th></tr></thead>
                    <tbody>
                        @forelse ($rows as $r)
                            @php($pl = (int) ($r['players'] ?? 0))
                            <tr>
                                <td>{{ \App\Support\Fmt::dt($r['day'], 'd.m.Y') }}</td>
                                <td>{{ number_format($pl) }}</td>
                                <td>{{ number_format($r['attempts'] ?? 0) }}</td>
                                <td class="kiy-pos">{{ number_format($r['solved'] ?? 0) }}</td>
                                <td>{{ $pl > 0 ? number_format(100 * ($r['solved'] ?? 0) / $pl, 1).'%' : '—' }}</td>
                                <td>{{ $pl > 0 ? number_format(($r['attempts'] ?? 0) / $pl, 1) : '—' }}</td>
                            </tr>
                        @empty
                            <tr><td colspan="6" class="kiy-muted">Bu dövrdə məlumat yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </div>
        </x-filament::section>
    @endif
</x-filament-panels::page>
