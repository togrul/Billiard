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
        @php($puzzles = $this->puzzles())
        @if (count($puzzles))
            <x-filament::section heading="Bugünkü tapmacalar" description="Çətinlik həftə ərzində artır: B.e.–Ç.a. asan, Ç.–C. orta, Ş.–B. çətin. Zərbə sayı: tapmacanın ətrafında oynanan zərbələrdən neçəsi işləyir.">
                <div class="kiy-stats">
                    @foreach ($puzzles as $p)
                        <div class="kiy-stat">
                            <div class="kiy-label"><x-kiy.game :game="$p['game'] ?? '8ball'" /></div>
                            <div class="kiy-value" style="font-size:1rem">{{ \App\Filament\Pages\DailyShot::KINDS[$p['kind'] ?? 'pot'] ?? ($p['kind'] ?? '—') }}</div>
                            <div class="kiy-muted" style="font-size:.8rem">
                                <div style="margin: 4px 0">{{ \App\Support\Bui::of($p['solutions'] ?? 0, $p['grid'] ?? 39, ($p['solutions'] ?? 0).' / '.($p['grid'] ?? 39).' zərbə') }}</div>
                                {{ \App\Filament\Pages\DailyShot::DIFFICULTY[$p['difficulty'] ?? 0] ?? '—' }}
                                · {{ $p['attempts'] ?? 0 }} cəhd · {{ number_format($p['chalk'] ?? 0) }} Təbaşir
                                @if (($p['ms'] ?? -1) >= 0) · {{ number_format($p['ms']) }} ms @endif
                            </div>
                        </div>
                    @endforeach
                </div>
            </x-filament::section>
        @endif

        @livewire(\App\Filament\Widgets\DailyShotChart::class, ['days' => $days], key('dailyshot-'.$days))

        <x-filament::section heading="Gün üzrə">
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead><tr><th>Gün</th><th>Oyunçu</th><th>Cəhd</th><th>Həll edildi</th><th>Həll faizi</th><th>Oyunçuya cəhd</th>@foreach (\App\Filament\Pages\DailyShot::GAMES as $g)<th><x-kiy.game :game="$g" /></th>@endforeach</tr></thead>
                    <tbody>
                        @forelse ($rows as $r)
                            @php($pl = (int) ($r['players'] ?? 0))
                            @php($games = $r['games'] ?? [])
                            {{-- every table a player tried is one chance to solve: the rate is solves over those --}}
                            @php($tables = count($games) ? array_sum(array_map(fn ($x) => (int) ($x['players'] ?? 0), $games)) : $pl)
                            <tr>
                                <td>{{ \App\Support\Fmt::dt($r['day'], 'd.m.Y') }}</td>
                                <td>{{ number_format($pl) }}</td>
                                <td>{{ number_format($r['attempts'] ?? 0) }}</td>
                                <td class="kiy-pos">{{ number_format($r['solved'] ?? 0) }}</td>
                                <td>{{ $tables > 0 ? \App\Support\Bui::ticks(100 * ($r['solved'] ?? 0) / $tables, 100, number_format(100 * ($r['solved'] ?? 0) / $tables, 1).'%') : '—' }}</td>
                                <td>{{ $pl > 0 ? number_format(($r['attempts'] ?? 0) / $pl, 1) : '—' }}</td>
                                @foreach (\App\Filament\Pages\DailyShot::GAMES as $g)
                                    @php($x = $games[$g] ?? null)
                                    <td>{{ $x ? \App\Support\Bui::of($x['solved'] ?? 0, $x['players'] ?? 0) : '—' }}</td>
                                @endforeach
                            </tr>
                        @empty
                            <tr><td colspan="10" class="kiy-muted">Bu dövrdə məlumat yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </div>
        </x-filament::section>
    @endif
</x-filament-panels::page>
