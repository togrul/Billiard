@props(['game' => null])
@php($g = $game ?: '8ball')
<span {{ $attributes->merge(['class' => 'kiy-game']) }} title="{{ $g }}">
    <span class="kiy-game-dot" style="background: {{ \App\Support\Fmt::GAME_CLOTH[$g] ?? '#71717a' }}"></span>{{ \App\Support\Fmt::game($g) }}
</span>
