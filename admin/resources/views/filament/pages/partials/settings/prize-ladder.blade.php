{{-- TournamentSettings: who gets what, place ranges worked out as the server pays them (Progression.PrizeFor). --}}
@php
    $prizes = collect($prizes)->sortBy(fn ($p) => (int) ($p['place'] ?? 0))->values()->all();
    $ranges = \App\Support\SettingsForms::placeRanges($prizes, $size ?: null);
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: {{ $title }}</div>
    @if (! empty($week))
        <div class="kiy-week">
            @foreach ($week as [$day, $game])
                <span class="kiy-week-day"><small>{{ mb_substr($day, 0, 3) }}</small><span class="kiy-dot" style="background: {{ \App\Support\Fmt::GAME_CLOTH[$game] ?? '#a1a1aa' }}"></span>{{ \App\Support\Fmt::game($game) }}</span>
            @endforeach
        </div>
    @endif
    @if ($size)
        <p class="kiy-preview-text">{{ $size }} oyunçu · {{ (int) round(log($size, 2)) }} raund</p>
    @endif
    <ol class="kiy-prizes">
        @forelse ($prizes as $i => $p)
            <li class="{{ $i === 0 ? 'is-first' : '' }}">
                <span class="kiy-prizes-place">{{ $ranges[$i] }}<small>-ci yer</small></span>
                @include('filament.pages.partials.settings.reward', ['r' => $p])
            </li>
        @empty
            <li class="kiy-preview-text">Mükafat yoxdur.</li>
        @endforelse
    </ol>
    <p class="kiy-preview-text">Giriş pulsuzdur; mükafatlar sabitdir.</p>
</div>
