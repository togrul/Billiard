{{-- TournamentSettings: the next Grand Prix weekends with their game, and what one good match scores. --}}
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: növbəti həftəsonları</div>
    <ol class="kiy-rotation">
        @foreach ($weekends as $i => $w)
            <li class="{{ $i === 0 ? 'is-now' : '' }}">
                <span>{{ $w['friday'] }}</span>
                <span><span class="kiy-dot" style="background: {{ \App\Support\Fmt::GAME_CLOTH[$w['game']] ?? '#a1a1aa' }}"></span>{{ $w['label'] }}</span>
            </li>
        @endforeach
    </ol>
    <p class="kiy-preview-text">5 daşla, 3-cü dalbadal qələbə: <strong>{{ number_format($points) }} xal</strong>. Ən yaxşı {{ $countBest }} matç sayılır: ən çox ≈ {{ number_format($points * max(1, $countBest)) }} xal.</p>
</div>
