{{-- League ladder (economy.json leagues), highest on top; with season-end rewards (by league id) and the soft reset when given. --}}
@php
    $leagues = array_values($leagues);
    $reset = $softReset ?? null;
    $rewards = $rewards ?? [];
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: liqa nərdivanı</div>
    <ol class="kiy-ladder">
        @foreach (array_reverse($leagues, true) as $i => $l)
            @php($to = isset($leagues[$i + 1]) ? ((int) $leagues[$i + 1]['from']) - 1 : null)
            <li class="kiy-ladder-step" style="--step: {{ $i }}">
                <span class="kiy-ladder-badge">{{ ($l['roman'] ?? '') ?: '·' }}</span>
                <span class="kiy-ladder-name">{{ ($l['name'] ?? '') ?: '—' }}<small>{{ (int) $l['from'] }}{{ $to !== null ? '–'.$to : '+' }}</small></span>
                @if (isset($rewards[$l['id'] ?? '']))
                    @include('filament.pages.partials.settings.reward', ['r' => $rewards[$l['id']], 'info' => $info ?? null])
                @endif
                @if ($reset !== null && (int) $l['from'] > 1000)
                    <span class="kiy-muted" title="Mövsüm sonunda bu reytinq belə olur">{{ (int) $l['from'] }} → {{ 1000 + (int) round(((int) $l['from'] - 1000) * $reset) }}</span>
                @endif
            </li>
        @endforeach
    </ol>
</div>
