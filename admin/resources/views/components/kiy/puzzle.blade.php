@props(['p', 'width' => 180])
{{-- A daily/weekly puzzle layout (server PuzzleInfo: metres, the far end at the top), drawn as the phone draws it:
     the goal ball ringed in gold, the ball to hit first in white, the goal pocket lit. --}}
@php
    $hw = max(0.1, (float) ($p['halfWidth'] ?? 0.635));
    $hl = max(0.1, (float) ($p['halfLength'] ?? 1.27));
    $w = (float) $width;
    $h = round($w * $hl / $hw, 1);
    $sx = fn ($x) => round(((float) $x / $hw * 0.5 + 0.5) * $w, 2);
    $sy = fn ($y) => round((0.5 - (float) $y / $hl * 0.5) * $h, 2);
    $r = max(2.5, round((float) ($p['radius'] ?? 0.028) / (2 * $hw) * $w, 2));
    $game = $p['game'] ?? '8ball';
    $pool = [1 => '#f7be14', 2 => '#184cbe', 3 => '#d62422', 4 => '#682c96', 5 => '#f07016', 6 => '#128046', 7 => '#801e24', 8 => '#121214'];
    $snooker = [16 => '#f2c91e', 17 => '#1e8a4c', 18 => '#7a4822', 19 => '#2258c4', 20 => '#f08cb4', 21 => '#161616'];
    $color = function (int $i) use ($game, $pool, $snooker) {
        if ($i === 0) return $game === 'pyramid' ? '#ee9e33' : '#f6f1e2';
        if ($game === 'pyramid') return '#f2ede0';
        if ($game === 'snooker') return $snooker[$i] ?? '#bf1a1e';
        return $pool[$i <= 8 ? $i : $i - 8] ?? '#999';
    };
    $kind = $p['kind'] ?? 'pot';
    $marked = $kind === 'escape' ? (int) ($p['via'] ?? -1) : (int) ($p['target'] ?? -1);
    $via = in_array($kind, ['combination', 'carom'], true) ? (int) ($p['via'] ?? -1) : -1;
    $pockets = [[0, $h], [$w, $h], [0, 0], [$w, 0], [-3, $h / 2], [$w + 3, $h / 2]];
    $goal = (int) ($p['pocket'] ?? -1);
@endphp
<svg viewBox="-10 -10 {{ $w + 20 }} {{ $h + 20 }}" width="{{ $w + 20 }}" height="{{ $h + 20 }}" class="kiy-puzzle" role="img" aria-label="Tapmacanın düzülüşü">
    <rect x="-10" y="-10" width="{{ $w + 20 }}" height="{{ $h + 20 }}" rx="10" fill="#3b2614" />
    <rect x="0" y="0" width="{{ $w }}" height="{{ $h }}" rx="3" fill="{{ $game === 'snooker' ? '#1d6b3a' : ($game === 'pyramid' ? '#25624a' : '#1f5e8c') }}" />
    @foreach ($pockets as $k => [$px, $py])
        <circle cx="{{ $px }}" cy="{{ $py }}" r="{{ $r * 1.6 }}" fill="#0b0b0b" />
        @if ($k === $goal)
            <circle cx="{{ $px }}" cy="{{ $py }}" r="{{ $r * 2.5 }}" fill="none" stroke="#e3bd6a" stroke-width="2" />
        @endif
    @endforeach
    @if ($goal >= 0 && $marked >= 0)
        @foreach ($p['balls'] ?? [] as $b)
            @if ((int) $b['i'] === (int) ($p['target'] ?? -1))
                <line x1="{{ $sx($b['x']) }}" y1="{{ $sy($b['y']) }}" x2="{{ $pockets[$goal][0] }}" y2="{{ $pockets[$goal][1] }}" stroke="#f6f1e2" stroke-opacity=".5" stroke-dasharray="3 4" />
            @endif
        @endforeach
    @endif
    @foreach ($p['balls'] ?? [] as $b)
        @php($i = (int) $b['i'])
        @if ($i === $marked || $i === $via)
            <circle cx="{{ $sx($b['x']) }}" cy="{{ $sy($b['y']) }}" r="{{ $r + 3 }}" fill="none" stroke="{{ $i === $marked ? '#e3bd6a' : 'rgba(255,255,255,.55)' }}" stroke-width="1.5" />
        @endif
        <circle cx="{{ $sx($b['x']) }}" cy="{{ $sy($b['y']) }}" r="{{ $r }}" fill="{{ $color($i) }}" stroke="rgba(0,0,0,.35)" stroke-width=".6">
            <title>{{ $i === 0 ? 'Ağ / vuran daş' : $i }}</title>
        </circle>
        @if ($game !== 'snooker' && $i > 0 && $r >= 5)
            <text x="{{ $sx($b['x']) }}" y="{{ $sy($b['y']) + $r * 0.38 }}" font-size="{{ $r * 1.05 }}" text-anchor="middle" fill="{{ $game === 'pyramid' ? '#222' : '#fff' }}" font-weight="700">{{ $i }}</text>
        @endif
    @endforeach
</svg>
