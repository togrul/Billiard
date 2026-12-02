<x-filament-panels::page>
    @php
        $p = $profile['player'] ?? null;
        $fmt = fn ($at) => \App\Support\Fmt::dt($at);
        $cur = fn ($c) => \App\Support\Fmt::currency($c);
        $progress = $profile['progress'] ?? null;
        $club = $profile['club'] ?? null;
        $pass = $profile['pass'] ?? null;
        $trophies = $profile['trophies'] ?? [];
        $items = $profile['items'] ?? [];
        $equippedIds = array_column($profile['equipped'] ?? [], 'item_id');
        $flags = $profile['flags'] ?? [];
        $tabs = [
            'profile' => 'Profil',
            'inventory' => 'İnventar ('.count($items).')',
            'matches' => 'Matçlar ('.count($profile['matches'] ?? []).')',
            'purchases' => 'Alışlar ('.count($profile['purchases'] ?? []).')',
            'flags' => 'Anti-cheat ('.count($flags).')',
            'ledger' => 'Ledger',
        ];
    @endphp

    @if (! $p)
        <x-filament::section>
            <x-kiy.api-error :heading="$apiError && $apiStatus !== 404 ? 'Profil yüklənmədi' : 'Oyunçu tapılmadı'" :message="$apiError ?? $playerId" retry="load" />
        </x-filament::section>
    @else
        {{-- all tabs are rendered; Alpine only shows one (the tab survives Livewire re-renders and sits in the URL hash) --}}
        <div x-data="{ tab: (['profile','inventory','matches','purchases','flags','ledger'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'profile') }"
             x-init="$watch('tab', v => history.replaceState(null, '', '#' + v))" class="kiy-stack">

            <x-filament::tabs>
                @foreach ($tabs as $key => $label)
                    <x-filament::tabs.item alpine-active="tab === '{{ $key }}'" x-on:click="tab = '{{ $key }}'">{{ $label }}</x-filament::tabs.item>
                @endforeach
            </x-filament::tabs>

            {{-- ---------------------------------------------------------------- profile --}}
            <div x-show="tab === 'profile'" class="kiy-stack">
                <div class="kiy-grid kiy-grid-3">
                    <x-filament::section heading="Profil">
                        <dl class="kiy-dl">
                            <dt>Ad</dt><dd>{{ $p['name'] }}</dd>
                            <dt>Handle</dt><dd>{{ '@'.$p['handle'] }}</dd>
                            <dt>ID</dt><dd class="kiy-muted kiy-break">{{ $p['id'] }}</dd>
                            <dt>Reytinq</dt>
                            <dd>
                                {{-- each game has its own rating; 8-ball is the league one --}}
                                <div class="kiy-row-gap"><x-kiy.game game="8ball" /> {{ number_format($p['rating']) }}</div>
                                @foreach ($profile['games'] ?? [] as $g)
                                    <div class="kiy-row-gap"><x-kiy.game :game="$g['game']" /> {{ number_format($g['rating']) }}
                                        <span class="kiy-muted">·</span> {{ \App\Support\Bui::record($g['wins'] ?? 0, $g['losses'] ?? 0, count: 8) }}</div>
                                @endforeach
                            </dd>
                            <dt>Qələbə / məğlubiyyət</dt><dd>{{ \App\Support\Bui::record($p['wins'] ?? 0, $p['losses'] ?? 0) }}</dd>
                            <dt>Yer</dt><dd>{{ trim(($p['city'] ?? '').', '.($p['country'] ?? ''), ', ') ?: '—' }}</dd>
                            <dt>Qeydiyyat</dt><dd>{{ $fmt($p['createdAt']) }}</dd>
                            <dt>Bəyənmə</dt><dd>{{ $profile['likes'] ?? 0 }}</dd>
                            <dt>İndi</dt>
                            <dd>
                                @if ($profile['online'] ?? false)
                                    <x-filament::badge color="success">Onlayn</x-filament::badge>
                                @else
                                    <x-filament::badge color="gray">Oflayn</x-filament::badge>
                                @endif
                            </dd>
                            <dt>VIP</dt>
                            <dd>
                                @php $vip = $profile['vip'] ?? null; @endphp
                                @if ($vip && ($vip['active'] ?? false))
                                    <x-filament::badge color="warning">VIP · {{ $fmt($vip['expiresAt']) }}-dək</x-filament::badge>
                                    <div class="kiy-muted">{{ ['apple' => 'App Store', 'google' => 'Google Play', 'fake' => 'Test mağazası'][$vip['store']] ?? $vip['store'] }}
                                        · {{ ['active' => 'yenilənir', 'canceled' => 'ləğv edilib, müddət sonunadək', 'grace' => 'ödəniş gözlənilir (güzəşt)'][$vip['state']] ?? $vip['state'] }}</div>
                                @elseif ($vip)
                                    <x-filament::badge color="gray">{{ ($vip['state'] ?? '') === 'refunded' ? 'Geri qaytarılıb' : 'Bitib' }} · {{ $fmt($vip['expiresAt']) }}</x-filament::badge>
                                @else
                                    <span class="kiy-muted">—</span>
                                @endif
                            </dd>
                            <dt>Status</dt>
                            <dd>
                                @if ($p['bannedAt'])
                                    <x-filament::badge color="danger">Bloklanıb · {{ $fmt($p['bannedAt']) }}</x-filament::badge>
                                    @if ($p['banReason'] ?? null) <div class="kiy-muted">{{ $p['banReason'] }}</div> @endif
                                @else
                                    <x-filament::badge color="success">Aktiv</x-filament::badge>
                                @endif
                            </dd>
                        </dl>
                    </x-filament::section>

                    <x-filament::section heading="Balanslar">
                        <dl class="kiy-dl">
                            @forelse ($profile['balances'] ?? [] as $b)
                                <dt>{{ $cur($b['currency']) }}</dt><dd class="kiy-big">{{ number_format($b['balance']) }}</dd>
                            @empty
                                <dd class="kiy-muted">Pul kisəsi yoxdur</dd>
                            @endforelse
                        </dl>
                    </x-filament::section>

                    <x-filament::section heading="Taxılan əşyalar" :description="count($items).' əşya inventarda'">
                        <dl class="kiy-dl">
                            @forelse ($profile['equipped'] ?? [] as $e)
                                <dt>{{ $e['slot'] }}</dt><dd>{{ $e['item_id'] }}</dd>
                            @empty
                                <dd class="kiy-muted">Heç nə taxılmayıb</dd>
                            @endforelse
                        </dl>
                    </x-filament::section>
                </div>

                <div class="kiy-grid kiy-grid-3">
                    <x-filament::section heading="İrəliləyiş">
                        @if ($progress)
                            <dl class="kiy-dl">
                                <dt>XP</dt><dd>{{ number_format($progress['xp'] ?? 0) }}</dd>
                                <dt>Matç</dt><dd>{{ number_format($progress['matches'] ?? 0) }}</dd>
                                <dt>Salınan top</dt><dd>{{ number_format($progress['pots'] ?? 0) }}</dd>
                                <dt>Qələbə seriyası</dt><dd>{{ $progress['streak'] ?? 0 }} (rekord {{ $progress['bestStreak'] ?? 0 }})</dd>
                                <dt>Ən uzun seriya (zərbə)</dt><dd>{{ $progress['bestRun'] ?? 0 }}</dd>
                                <dt>Təmiz qələbə</dt><dd>{{ $progress['cleanWins'] ?? 0 }}</dd>
                                <dt>Kubok qələbəsi</dt><dd>{{ $progress['cupWins'] ?? 0 }}</dd>
                                <dt>Ən yüksək reytinq</dt><dd>{{ number_format($progress['maxRating'] ?? 0) }}</dd>
                                <dt>Giriş seriyası</dt><dd>{{ $progress['loginStreak'] ?? 0 }} gün</dd>
                            </dl>
                        @else
                            <p class="kiy-muted">İrəliləyiş qeydi yoxdur.</p>
                        @endif
                    </x-filament::section>

                    <x-filament::section heading="Klub və mövsüm keçidi">
                        <dl class="kiy-dl">
                            <dt>Klub</dt>
                            <dd>
                                @if ($club)
                                    <a class="kiy-link" href="{{ \App\Filament\Pages\ClubView::getUrl(['id' => $club['id']]) }}">{{ $club['name'] }}</a>
                                    <span class="kiy-muted">· {{ $club['code'] ?? '' }}</span>
                                    @if ($club['owner'] ?? false) <x-filament::badge color="primary">sahib</x-filament::badge> @endif
                                @else
                                    <span class="kiy-muted">klubda deyil</span>
                                @endif
                            </dd>
                            <dt>Mövsüm</dt><dd>{{ $pass['season'] ?? '—' }}</dd>
                            <dt>Keçid XP</dt><dd>{{ number_format($pass['xp'] ?? 0) }}</dd>
                            <dt>Keçid növü</dt>
                            <dd>
                                @php($prem = $pass['premium'] ?? 0)
                                @if ($pass === null) <span class="kiy-muted">—</span>
                                @elseif ($prem === 2 || $prem === 'plus') <x-filament::badge color="primary">Premium+</x-filament::badge>
                                @elseif ($prem) <x-filament::badge color="primary">Premium</x-filament::badge>
                                @else <x-filament::badge color="gray">Pulsuz</x-filament::badge> @endif
                            </dd>
                        </dl>
                    </x-filament::section>

                    <x-filament::section heading="Kuboklar" :description="count($trophies).' kubok'">
                        @forelse ($trophies as $t)
                            <div class="kiy-seat">
                                <span><x-filament::icon icon="heroicon-m-trophy" class="kiy-gold" style="display:inline;width:1rem;height:1rem;vertical-align:-2px" /> {{ $t['label'] ?? $t['kind'] }} @if (filled($t['place'] ?? null)) <span class="kiy-muted">· {{ $t['place'] }}-ci yer</span> @endif</span>
                                <span class="kiy-muted">{{ $fmt($t['createdAt'] ?? null) }}</span>
                            </div>
                        @empty
                            <p class="kiy-muted">Kubok yoxdur.</p>
                        @endforelse
                    </x-filament::section>
                </div>
            </div>

            {{-- ---------------------------------------------------------------- inventory --}}
            <div x-show="tab === 'inventory'" x-cloak>
                <x-filament::section heading="İnventar" description="Əşya vermək üçün yuxarıdakı “Əşya ver” düyməsi">
                    <div class="kiy-scroll">
                        <table class="kiy-table">
                            <thead><tr><th>Əşya</th><th>Seriya</th><th>Mənbə</th><th>Alınıb</th><th>Taxılıb</th><th></th></tr></thead>
                            <tbody>
                                @forelse ($items as $it)
                                    <tr wire:key="item-{{ $it['item_id'] }}">
                                        <td><strong>{{ $it['item_id'] }}</strong></td>
                                        <td>{{ filled($it['serial'] ?? null) && $it['serial'] ? '#'.$it['serial'] : '—' }}</td>
                                        <td>{{ $it['source'] ?? '—' }}</td>
                                        <td>{{ $fmt($it['acquired_at'] ?? null) }}</td>
                                        <td>@if (in_array($it['item_id'], $equippedIds, true)) <x-filament::badge color="primary">taxılıb</x-filament::badge> @endif</td>
                                        <td>{{ ($this->removeItemAction)(['item' => $it['item_id']]) }}</td>
                                    </tr>
                                @empty
                                    <tr><td colspan="6" class="kiy-muted">İnventar boşdur</td></tr>
                                @endforelse
                            </tbody>
                        </table>
                    </div>
                </x-filament::section>
            </div>

            {{-- ---------------------------------------------------------------- matches --}}
            <div x-show="tab === 'matches'" x-cloak>
                <x-filament::section heading="Son matçlar" description="Vurma faizi = top salan zərbələr / bütün zərbələr; qərar vaxtı = bir zərbəyə orta saniyə">
                    <div class="kiy-scroll">
                        <table class="kiy-table">
                            <thead><tr><th>Vaxt</th><th>Oyun</th><th>Növ</th><th>Nəticə</th><th>Zərbə</th><th>Salan zərbə</th><th>Top</th><th>Vurma faizi</th><th>Orta qərar, san</th><th>Rəqib</th><th>Replay</th></tr></thead>
                            <tbody>
                                @forelse ($this->matchRows() as $m)
                                    <tr>
                                        <td>{{ $fmt($m['at'] ?? null) }}</td>
                                        <td><x-kiy.game :game="$m['game'] ?? null" /></td>
                                        <td>{{ \App\Support\Fmt::kind($m['kind'] ?? '') }}</td>
                                        <td>@if ($m['won']) <x-filament::badge color="success">Qələbə</x-filament::badge> @else <x-filament::badge color="gray">Məğlubiyyət</x-filament::badge> @endif</td>
                                        <td>{{ $m['shots'] }}</td>
                                        <td>{{ $m['pot_shots'] }}</td>
                                        <td>{{ $m['pots'] }}</td>
                                        <td>{{ \App\Support\Bui::ticks($m['pot_rate'], 100, $m['pot_rate'] === null ? null : $m['pot_rate'].'%') }}</td>
                                        <td>{{ $m['avg_decide_s'] ?? '—' }}</td>
                                        <td>
                                            @if ($m['opponent_id'] ?? null)
                                                <a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $m['opponent_id']]) }}">{{ $m['opponent_name'] ?? \Illuminate\Support\Str::limit($m['opponent_id'], 14) }}</a>
                                            @else <span class="kiy-muted">bot</span> @endif
                                        </td>
                                        <td>
                                            @if (filled($m['match_id'] ?? null))
                                                <a class="kiy-link" href="{{ \App\Filament\Pages\MatchView::getUrl(['id' => $m['match_id']]) }}">▶ Replay</a>
                                            @endif
                                        </td>
                                    </tr>
                                @empty
                                    <tr><td colspan="11" class="kiy-muted">Matç yoxdur</td></tr>
                                @endforelse
                            </tbody>
                        </table>
                    </div>
                </x-filament::section>
            </div>

            {{-- ---------------------------------------------------------------- purchases --}}
            <div x-show="tab === 'purchases'" x-cloak>
                <x-filament::section heading="Alışlar">
                    <div class="kiy-scroll">
                        <table class="kiy-table">
                            <thead><tr><th>Vaxt</th><th>Mağaza</th><th>Məhsul</th><th>Qızıl</th><th>Status</th><th>Tranzaksiya</th></tr></thead>
                            <tbody>
                                @forelse ($profile['purchases'] ?? [] as $pu)
                                    <tr>
                                        <td>{{ $fmt($pu['created_at'] ?? null) }}</td>
                                        <td>{{ $pu['store'] ?? '' }}</td>
                                        <td>{{ $pu['product_id'] ?? '' }}</td>
                                        <td>{{ $pu['gold'] ?? '' }}</td>
                                        <td>{{ $pu['status'] ?? '' }}</td>
                                        <td class="kiy-muted">{{ \Illuminate\Support\Str::limit($pu['transaction_id'] ?? '', 20) }}</td>
                                    </tr>
                                @empty
                                    <tr><td colspan="6" class="kiy-muted">Alış yoxdur</td></tr>
                                @endforelse
                            </tbody>
                        </table>
                    </div>
                </x-filament::section>
            </div>

            {{-- ---------------------------------------------------------------- flags --}}
            <div x-show="tab === 'flags'" x-cloak>
                <x-filament::section heading="Anti-cheat qeydləri">
                    <div class="kiy-scroll">
                        <table class="kiy-table">
                            <thead><tr><th>Vaxt</th><th>Növ</th><th>Təfsilat</th><th>Status</th><th>Qeyd</th></tr></thead>
                            <tbody>
                                @forelse ($flags as $f)
                                    <tr>
                                        <td>{{ $fmt($f['at'] ?? null) }}</td>
                                        <td>{{ $f['kind'] ?? '' }}</td>
                                        <td>{{ $f['detail'] ?? '' }}</td>
                                        <td><x-filament::badge :color="['open' => 'warning', 'confirmed' => 'danger'][$f['status'] ?? ''] ?? 'gray'">{{ \App\Filament\Pages\Flags::statusLabel($f['status'] ?? '') }}</x-filament::badge></td>
                                        <td>{{ $f['note'] ?? '' }}</td>
                                    </tr>
                                @empty
                                    <tr><td colspan="5" class="kiy-muted">Qeyd yoxdur</td></tr>
                                @endforelse
                            </tbody>
                        </table>
                    </div>
                </x-filament::section>
            </div>

            {{-- ---------------------------------------------------------------- ledger --}}
            <div x-show="tab === 'ledger'" x-cloak>
                <x-filament::section heading="Ledger" description="son 50 əməliyyat">
                    <x-slot name="afterHeader">
                        <a class="kiy-link" href="{{ \App\Filament\Pages\Ledger::getUrl(['player' => $p['id']]) }}">Hamısı →</a>
                    </x-slot>
                    <div class="kiy-scroll">
                        <table class="kiy-table">
                            <thead><tr><th>Vaxt</th><th>Valyuta</th><th>Miqdar</th><th>Səbəb</th></tr></thead>
                            <tbody>
                                @forelse ($profile['ledger'] ?? [] as $l)
                                    <tr>
                                        <td>{{ $fmt($l['created_at'] ?? null) }}</td>
                                        <td>{{ $cur($l['currency'] ?? '') }}</td>
                                        <td class="{{ ($l['amount'] ?? 0) < 0 ? 'kiy-neg' : 'kiy-pos' }}">{{ ($l['amount'] ?? 0) > 0 ? '+' : '' }}{{ number_format($l['amount'] ?? 0) }}</td>
                                        <td>{{ $l['reason'] ?? '' }}</td>
                                    </tr>
                                @empty
                                    <tr><td colspan="4" class="kiy-muted">Əməliyyat yoxdur</td></tr>
                                @endforelse
                            </tbody>
                        </table>
                    </div>
                </x-filament::section>
            </div>
        </div>
    @endif

</x-filament-panels::page>
