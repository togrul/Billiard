@props(['n'])
@php
    $colors = [1 => '#f7be14', 2 => '#184cbe', 3 => '#d62422', 4 => '#682c96', 5 => '#f07016', 6 => '#128046', 7 => '#801e24', 8 => '#121214'];
    $n = (int) $n;
    $c = $n === 0 ? '#f6f1e2' : $colors[$n <= 8 ? $n : $n - 8];
    $bg = $n >= 9 ? "linear-gradient(180deg, #f6f1e2 0 24%, {$c} 24% 76%, #f6f1e2 76%)" : $c;
@endphp
<span class="kiy-chip" style="background: {{ $bg }}" title="{{ $n === 0 ? 'Ağ top' : $n.'-ci top' }}">{{ $n === 0 ? '' : $n }}</span>
