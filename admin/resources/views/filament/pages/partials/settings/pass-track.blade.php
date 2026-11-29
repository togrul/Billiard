{{-- ProgressionSettings: the Club Pass track, free rewards above, premium below, one column a level. --}}
<div class="kiy-preview kiy-pass">
    <div class="kiy-preview-label">Önizləmə: Pass yolu</div>
    <div class="kiy-pass-scroll">
        <div class="kiy-pass-row is-labels"><span>Pulsuz</span><span class="kiy-pass-lvl"></span><span>Premium</span></div>
        @foreach (array_values($track) as $i => $row)
            <div class="kiy-pass-col">
                <div class="kiy-pass-cell">@include('filament.pages.partials.settings.reward', ['r' => ['chalk' => $row['free_chalk'] ?? 0, 'gold' => $row['free_gold'] ?? 0, 'item' => $row['free_item'] ?? null]])</div>
                <div class="kiy-pass-lvl">{{ $i + 1 }}</div>
                <div class="kiy-pass-cell is-premium">@include('filament.pages.partials.settings.reward', ['r' => ['chalk' => $row['prem_chalk'] ?? 0, 'gold' => $row['prem_gold'] ?? 0, 'item' => $row['prem_item'] ?? null]])</div>
            </div>
        @endforeach
    </div>
</div>
