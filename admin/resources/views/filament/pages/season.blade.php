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

    @if ($s !== null)
        <x-filament::section heading="Bitmiş mövsümlər"
            description="{{ 'Ayın 1-də (Bakı vaxtı) bağlanır: ən azı '.($s['seasonEnd']['minMatches'] ?? 5).' reytinqli 8-top matçı oynayanlar liqasına görə mükafat və kubok alır, sonra bütün reytinqlər 1000-ə doğru '.round(100 * ($s['seasonEnd']['softReset'] ?? 0.5)).'% yaxınlaşır.' }}">
            @if (empty($s['closed']))
                <p class="kiy-muted">Hələ bağlanmış mövsüm yoxdur.</p>
            @else
                @php($leagueNames = ['bronze' => 'Bürünc', 'silver' => 'Gümüş', 'gold' => 'Qızıl', 'platinum' => 'Platin', 'diamond' => 'Almaz', 'master' => 'Usta', 'grandmaster' => 'Qrossmeyster'])
                <table class="kiy-table">
                    <thead><tr><th>Mövsüm</th><th>Bağlanıb</th><th class="kiy-num">Mükafat alan</th><th>Liqalar üzrə</th></tr></thead>
                    <tbody>
                        @foreach ($s['closed'] as $row)
                            <tr>
                                <td>#{{ $row['season'] }}</td>
                                <td>{{ \App\Support\Fmt::dt($row['closedAt']) }}</td>
                                <td class="kiy-num">{{ number_format($row['players']) }}</td>
                                <td>
                                    @forelse ($row['leagues'] ?? [] as $league => $n)
                                        <span class="kiy-muted">{{ $leagueNames[$league] ?? $league }}</span> {{ $n }}@if (! $loop->last) · @endif
                                    @empty — @endforelse
                                </td>
                            </tr>
                        @endforeach
                    </tbody>
                </table>
            @endif
        </x-filament::section>
    @endif

    {{ $this->table }}
</x-filament-panels::page>
