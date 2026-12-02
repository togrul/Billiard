<x-filament-panels::page>
    @php($d = $this->data())
    @php($Daily = \App\Filament\Pages\DailyShot::class)
    @if ($this->apiError || $d === [])
        <x-filament::section><x-kiy.api-error :message="$this->apiError" heading="Həftənin zərbəsi yüklənmədi" /></x-filament::section>
    @else
        @php($p = $d['puzzle'] ?? [])
        @php($current = ($d['current'] ?? null) === ($d['week'] ?? ''))
        <div class="kiy-toolbar">
            <div>
                <div class="kiy-label">Həftə (bazar ertəsi)</div>
                <x-filament::input.wrapper>
                    <x-filament::input.select wire:model.live="week">
                        <option value="">{{ $d['current'] ?? '' }} (indiki)</option>
                        @foreach ($this->weeks() as $w)
                            @if (($w['week'] ?? null) !== ($d['current'] ?? null))
                                <option value="{{ $w['week'] }}">{{ $w['week'] }}</option>
                            @endif
                        @endforeach
                    </x-filament::input.select>
                </x-filament::input.wrapper>
            </div>
        </div>

        <div class="kiy-stats">
            <div class="kiy-stat"><div class="kiy-label">Stol</div><div class="kiy-value"><x-kiy.game :game="$p['game'] ?? '8ball'" /></div></div>
            <div class="kiy-stat"><div class="kiy-label">Cəhd edən</div><div class="kiy-value">{{ number_format($d['players'] ?? 0) }}</div></div>
            <div class="kiy-stat"><div class="kiy-label">Həll edən</div><div class="kiy-value kiy-pos">{{ number_format($d['solvers'] ?? 0) }}</div></div>
            <div class="kiy-stat"><div class="kiy-label">Həll faizi</div>@if (($d['players'] ?? 0) > 0){{ \App\Support\Bui::statOf($d['solvers'] ?? 0, $d['players'], 'həll etdi', 'Həll faizi '.number_format(100 * ($d['solveRate'] ?? 0), 1).'%') }}@else<div class="kiy-value">—</div>@endif</div>
            <div class="kiy-stat"><div class="kiy-label">Oyunçuya cəhd</div><div class="kiy-value">{{ ($d['players'] ?? 0) > 0 ? number_format(($d['attempts'] ?? 0) / $d['players'], 1) : '—' }}</div></div>
            <div class="kiy-stat"><div class="kiy-label">Mükafatlar</div><div class="kiy-value">@if ($d['paid'] ?? null)<span class="kiy-pos">verilib</span>@else<span class="kiy-muted">{{ $current ? 'həftə gedir' : 'verilməyib' }}</span>@endif</div></div>
        </div>

        <div class="kiy-grid kiy-grid-21">
            <x-filament::section heading="Sıralama" description="İlk həllə qədər ən az cəhd, sonra ən tez həll.">
                <div class="kiy-scroll">
                    <table class="kiy-table">
                        <thead><tr><th>#</th><th>Oyunçu</th><th>Cəhd</th><th>Həll vaxtı</th><th>Mükafat</th></tr></thead>
                        <tbody>
                            @forelse ($this->rows() as $r)
                                <tr>
                                    <td class="{{ ($r['rank'] ?? 99) <= 3 ? 'kiy-gold' : 'kiy-muted' }}"><strong>{{ $r['rank'] ?? '' }}</strong></td>
                                    <td><a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $r['playerId'] ?? '']) }}">{{ $r['name'] ?? $r['playerId'] ?? '' }}</a></td>
                                    <td><strong>{{ $r['attempts'] ?? 0 }}</strong></td>
                                    <td>{{ \App\Support\Fmt::dt($r['solvedAt'] ?? null, 'd.m H:i:s') }}</td>
                                    <td>{{ ($r['trophy'] ?? false) ? 'Kubok' : '' }}{{ filled($r['item'] ?? null) ? ' + '.$r['item'] : '' }}</td>
                                </tr>
                            @empty
                                <tr><td colspan="5" class="kiy-muted">Hələ heç kim həll etməyib</td></tr>
                            @endforelse
                        </tbody>
                    </table>
                </div>
            </x-filament::section>
            <x-filament::section heading="Tapmaca">
                <div style="display:flex; gap:1rem; align-items:flex-start; flex-wrap:wrap">
                    <x-kiy.puzzle :p="$p" :width="150" />
                    <div class="kiy-muted" style="font-size:.85rem; line-height:1.6">
                        <div><strong>{{ $Daily::KINDS[$p['kind'] ?? 'pot'] ?? ($p['kind'] ?? '—') }}</strong></div>
                        <div>{{ $Daily::DIFFICULTY[$p['difficulty'] ?? 0] ?? '—' }} </div>
                        <div>{{ \App\Support\Bui::of($p['solutions'] ?? 0, $p['grid'] ?? 39, ($p['solutions'] ?? 0).' / '.($p['grid'] ?? 39).' zərbə işləyir') }}</div>
                        <div>Toxum {{ $p['seed'] ?? '—' }} · {{ \App\Filament\Pages\WeeklyShot::SOURCES[$d['source'] ?? 'auto'] ?? ($d['source'] ?? '') }}</div>
                        @if (count($d['spread'] ?? []))
                            <div style="margin-top:.5rem"><strong>Neçə cəhddə həll edilib</strong></div>
                            @foreach ($d['spread'] as $s)
                                <div>{{ ($s['attempts'] ?? 0) >= 10 ? '10+' : $s['attempts'] }} cəhd: {{ number_format($s['players'] ?? 0) }}</div>
                            @endforeach
                        @endif
                    </div>
                </div>
            </x-filament::section>
        </div>

        <x-filament::section heading="Tapmaca seç" description="Günün zərbəsinin generatoru ilə: istənilən stolun bir günün tapmacası, ya da yeni çətin tapmaca. Bu həftəninki yalnız heç kim cəhd etməyibsə dəyişir.">
            <div class="kiy-toolbar" style="flex-wrap:wrap">
                <div>
                    <div class="kiy-label">Həftə</div>
                    <x-filament::input.wrapper>
                        <x-filament::input.select wire:model.live="pickWeek">
                            <option value="current">Bu həftə ({{ $d['current'] ?? '' }})</option>
                            <option value="next">Növbəti həftə ({{ $d['next'] ?? '' }})</option>
                        </x-filament::input.select>
                    </x-filament::input.wrapper>
                </div>
                <div>
                    <div class="kiy-label">Stol</div>
                    <x-filament::input.wrapper>
                        <x-filament::input.select wire:model.live="pickGame">
                            @foreach ($Daily::GAMES as $g)
                                <option value="{{ $g }}">{{ \App\Support\Fmt::game($g) }}</option>
                            @endforeach
                        </x-filament::input.select>
                    </x-filament::input.wrapper>
                </div>
                <div>
                    <div class="kiy-label">Necə</div>
                    <x-filament::input.wrapper>
                        <x-filament::input.select wire:model.live="pickMode">
                            @foreach (\App\Filament\Pages\WeeklyShot::MODES as $k => $label)
                                <option value="{{ $k }}">{{ $label }}</option>
                            @endforeach
                        </x-filament::input.select>
                    </x-filament::input.wrapper>
                </div>
                @if ($this->pickMode === 'day')
                    <div>
                        <div class="kiy-label">Gün</div>
                        <x-filament::input.wrapper><x-filament::input type="date" wire:model.live="pickDay" /></x-filament::input.wrapper>
                    </div>
                @elseif ($this->pickMode === 'seed')
                    <div>
                        <div class="kiy-label">Toxum</div>
                        <x-filament::input.wrapper><x-filament::input type="number" min="1" wire:model.live.debounce.500ms="pickSeed" /></x-filament::input.wrapper>
                    </div>
                @endif
                <div style="align-self:flex-end">
                    <x-filament::button wire:click="previewPick" icon="heroicon-o-eye" color="gray">Önizlə</x-filament::button>
                </div>
            </div>
            @if ($this->preview)
                @php($q = $this->preview)
                <div style="display:flex; gap:1rem; align-items:flex-start; margin-top:1rem; flex-wrap:wrap">
                    <x-kiy.puzzle :p="$q" :width="150" />
                    <div class="kiy-muted" style="font-size:.85rem; line-height:1.6">
                        <div><strong>{{ $Daily::KINDS[$q['kind'] ?? 'pot'] ?? ($q['kind'] ?? '—') }}</strong></div>
                        <div>{{ $Daily::DIFFICULTY[$q['difficulty'] ?? 0] ?? '—' }} · toxum {{ $q['seed'] ?? '' }}</div>
                        <div>{{ \App\Support\Bui::of($q['solutions'] ?? 0, $q['grid'] ?? 39, ($q['solutions'] ?? 0).' / '.($q['grid'] ?? 39).' zərbə işləyir') }}</div>
                        <div style="margin-top:.75rem">{{ $this->saveAction }}</div>
                    </div>
                </div>
            @endif
        </x-filament::section>

        <x-filament::section heading="Həftələr">
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead><tr><th>Həftə</th><th>Stol</th><th>Mənbə</th><th>Cəhd edən</th><th>Həll edən</th><th>Həll faizi</th><th>Mükafat</th></tr></thead>
                    <tbody>
                        @forelse ($this->weeks() as $w)
                            @php($pl = (int) ($w['players'] ?? 0))
                            <tr>
                                <td>{{ $w['week'] ?? '' }}</td>
                                <td><x-kiy.game :game="$w['game'] ?? '8ball'" /></td>
                                <td class="kiy-muted">{{ \App\Filament\Pages\WeeklyShot::SOURCES[$w['source'] ?? 'auto'] ?? ($w['source'] ?? '') }}</td>
                                <td>{{ number_format($pl) }}</td>
                                <td class="kiy-pos">{{ number_format($w['solvers'] ?? 0) }}</td>
                                <td>{{ $pl > 0 ? \App\Support\Bui::ticks(100 * ($w['solvers'] ?? 0) / $pl, 100, number_format(100 * ($w['solvers'] ?? 0) / $pl, 1).'%') : '—' }}</td>
                                <td>{{ ($w['paid'] ?? false) ? 'verilib' : '—' }}</td>
                            </tr>
                        @empty
                            <tr><td colspan="7" class="kiy-muted">Hələ həftə yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </div>
        </x-filament::section>
    @endif
</x-filament-panels::page>
