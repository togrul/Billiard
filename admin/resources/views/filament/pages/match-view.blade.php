<x-filament-panels::page>
    @assets
        @include('filament.partials.scripts', ['scripts' => ['table']])
    @endassets
    @php
        $m = $detail['match'] ?? null;
        $fmt = fn ($at) => \App\Support\Fmt::dt($at);
    @endphp

    @if (! $m)
        <x-filament::section>
            <x-kiy.api-error :heading="$apiError && $apiStatus !== 404 ? 'Matç yüklənmədi' : 'Matç tapılmadı'" :message="$apiError ?? $matchId" retry="load" />
        </x-filament::section>
    @else
        <div class="kiy-grid kiy-grid-3m">
            @foreach ([0, 1] as $seat)
                @php($p = $m['players'][$seat] ?? null)
                <x-filament::section :heading="($seat + 1).'-ci oyunçu'">
                    <div class="kiy-player-card">
                        <div class="kiy-big">{{ \App\Filament\Pages\Matches::playerName($p) }}</div>
                        @if ($p && isset($p['id']))
                            <a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $p['id']]) }}">Profil</a>
                        @else
                            <span class="kiy-muted">bot / qonaq</span>
                        @endif
                    </div>
                </x-filament::section>
            @endforeach
            <x-filament::section heading="Nəticə">
                <dl class="kiy-dl">
                    <dt>Qalib</dt><dd><strong class="kiy-gold">{{ \App\Filament\Pages\Matches::winnerName($m) ?? '—' }}</strong></dd>
                    <dt>Səbəb</dt><dd>{{ $m['reason'] ?? '—' }}</dd>
                    <dt>Zərbə</dt><dd>{{ $m['shots'] ?? 0 }}</dd>
                    <dt>Oyun</dt><dd><x-kiy.game :game="$m['game'] ?? null" /></dd>
                    <dt>Növ</dt><dd>{{ \App\Support\Fmt::kind($m['kind'] ?? '') }}</dd>
                    <dt>Vaxt</dt><dd>{{ $fmt($m['at'] ?? null) }}</dd>
                </dl>
            </x-filament::section>
        </div>

        <x-filament::section heading="Replay" description="Server matçı öz fizikası ilə yenidən hesablayır: oynanılanla eynidir. Zərbədən əvvəlki kadrda nişan xətti və kiy göstərilir.">
            <x-kiy.replay :url="$this->replayUrl()" />
        </x-filament::section>

        <x-filament::section heading="Oyunçu statistikası" description="Vurma faizi = top salan zərbələr / bütün zərbələr; qərar vaxtı = bir zərbəyə orta saniyə">
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead><tr><th>Oyunçu</th><th>Nəticə</th><th>Zərbə</th><th>Salan zərbə</th><th>Top</th><th>Vurma faizi</th><th>Orta qərar, san</th></tr></thead>
                    <tbody>
                        @forelse ($this->statRows() as $s)
                            <tr>
                                <td>
                                    @if (filled($s['playerId'] ?? null))
                                        <a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $s['playerId']]) }}">{{ $s['name'] ?? $s['playerId'] }}</a>
                                    @else {{ $s['name'] ?? 'Bot' }} @endif
                                </td>
                                <td>@if ($s['won'] ?? false) <x-filament::badge color="success">Qələbə</x-filament::badge> @else <x-filament::badge color="gray">Məğlubiyyət</x-filament::badge> @endif</td>
                                <td>{{ $s['shots'] ?? 0 }}</td>
                                <td>{{ $s['potShots'] ?? 0 }}</td>
                                <td>{{ $s['pots'] ?? 0 }}</td>
                                <td>{{ \App\Support\Bui::ticks($s['potRate'], 100, $s['potRate'] === null ? null : $s['potRate'].'%') }}</td>
                                <td>{{ $s['avgDecide'] ?? '—' }}</td>
                            </tr>
                        @empty
                            <tr><td colspan="7" class="kiy-muted">Statistika yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </div>
        </x-filament::section>

        @if (filled($detail['replayText'] ?? null))
            <x-filament::section heading="Replay mətni" description="serverin saxladığı xam qeyd" collapsible collapsed>
                <pre class="kiy-pre">{{ $detail['replayText'] }}</pre>
            </x-filament::section>
        @endif
    @endif
</x-filament-panels::page>
