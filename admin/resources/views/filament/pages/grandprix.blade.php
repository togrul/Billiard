<x-filament-panels::page>
    @php($gp = $this->data())
    @if ($gp === null)
        <x-filament::section><x-kiy.api-error :message="$this->apiError" heading="Grand Prix yüklənmədi" /></x-filament::section>
    @else
        @php($finalists = \App\Filament\Pages\GrandPrix::finalists($gp))
        <div class="kiy-toolbar">
            <div>
                <div class="kiy-label">Həftəsonu</div>
                <x-filament::input.wrapper>
                    <x-filament::input.select wire:model.live="weekend">
                        @foreach (array_unique(array_filter(array_merge([$gp['weekend'] ?? null], $gp['weekends'] ?? []))) as $w)
                            <option value="{{ $w }}" @selected(($gp['weekend'] ?? null) === $w)>{{ $w }}{{ ($gp['current'] ?? null) === $w ? ' (indiki)' : '' }}</option>
                        @endforeach
                    </x-filament::input.select>
                </x-filament::input.wrapper>
            </div>
        </div>

        <div class="kiy-stats">
            @php($closes = filled($gp['closesAt'] ?? null) ? \Carbon\Carbon::parse($gp['closesAt'])->locale('az') : null)
            @php($running = ($gp['current'] ?? null) === ($gp['weekend'] ?? ''))
            <div class="kiy-stat"><div class="kiy-label">Həftəsonu</div><div class="kiy-value">{{ $gp['weekend'] ?? '—' }}</div>
                <div class="kiy-stat-caption">{{ count($gp['top'] ?? []) }} oyunçu sıralamada</div></div>
            <div class="kiy-stat"><div class="kiy-label">Status</div><div class="kiy-value">{{ $running ? 'Gedir' : 'Bitib' }}</div>
                <div class="kiy-stat-caption">{{ $running ? 'bu həftəsonunun turniri' : 'nəticələr yekunlaşıb' }}</div></div>
            <div class="kiy-stat"><div class="kiy-label">Final</div>@if (isset($gp['finalSize'])){{ \App\Support\Bui::statOf(count($finalists), $gp['finalSize'], 'finalçı', max(0, $gp['finalSize'] - count($finalists)).' yer boşdur') }}@else<div class="kiy-value">{{ count($finalists) }}</div>@endif</div>
            <div class="kiy-stat"><div class="kiy-label">Mükafatlar</div><div class="kiy-value">@if ($gp['paid'] ?? false)<span class="kiy-pos">Ödənib</span>@else<span class="kiy-muted">Ödənməyib</span>@endif</div>
                <div class="kiy-stat-caption">{{ ($gp['paid'] ?? false) ? 'yerlər üzrə paylanıb' : 'bağlananda paylanacaq' }}</div></div>
            @if ($closes)
                <div class="kiy-stat"><div class="kiy-label">Bağlanır</div><div class="kiy-value">{{ \App\Support\Fmt::dt($gp['closesAt']) }}</div>
                    <div class="kiy-stat-caption">{{ $closes->diffForHumans() }}</div></div>
            @endif
        </div>

        <div class="kiy-grid kiy-grid-21">
            <x-filament::section heading="Sıralama" :description="count($gp['top'] ?? []).' oyunçu'">
                <div class="kiy-scroll">
                    <table class="kiy-table">
                        <thead><tr><th>#</th><th>Oyunçu</th><th>Xal</th><th>Matç</th></tr></thead>
                        <tbody>
                            @forelse ($gp['top'] ?? [] as $i => $r)
                                <tr>
                                    <td class="{{ $i < 3 ? 'kiy-gold' : 'kiy-muted' }}"><strong>{{ $r['place'] ?? $i + 1 }}</strong></td>
                                    <td><a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $r['playerId']]) }}">{{ $r['name'] ?? $r['playerId'] }}</a></td>
                                    <td><strong>{{ number_format($r['points'] ?? 0) }}</strong></td>
                                    <td>{{ $r['matches'] ?? 0 }}</td>
                                </tr>
                            @empty
                                <tr><td colspan="4" class="kiy-muted">Bu həftəsonu xal yoxdur</td></tr>
                            @endforelse
                        </tbody>
                    </table>
                </div>
            </x-filament::section>
            <x-filament::section heading="Finalçılar">
                @forelse ($finalists as $i => $f)
                    <div class="kiy-seat">
                        <span><span class="kiy-muted">{{ $f['place'] ?? $i + 1 }}.</span> <a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $f['playerId'] ?? '']) }}">{{ $f['name'] ?? $f['playerId'] }}</a></span>
                        <span class="kiy-muted">{{ isset($f['points']) ? number_format($f['points']).' xal' : '' }}</span>
                    </div>
                @empty
                    <p class="kiy-muted">Finalçı yoxdur.</p>
                @endforelse
            </x-filament::section>
        </div>
    @endif
</x-filament-panels::page>
