{{-- ProgressionSettings: the quest pool by tier, worded as the player reads it. --}}
@php($byTier = collect($quests)->groupBy(fn ($q) => (string) ($q['tier'] ?? '0')))
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: oyunçu gündə hər sütundan birini alır</div>
    <div class="kiy-quests">
        @foreach (\App\Filament\Pages\ProgressionSettings::TIERS as $t => $name)
            <div class="kiy-quests-col">
                <div class="kiy-quests-head is-t{{ $t }}">{{ $name }} <span>{{ count($byTier[(string) $t] ?? []) }}</span></div>
                @forelse ($byTier[(string) $t] ?? [] as $q)
                    <div class="kiy-quest">
                        <span>{{ str_replace('{0}', (string) ($q['target'] ?? ''), (string) ($q['text'] ?? '')) ?: '—' }}</span>
                        <span class="kiy-rw">
                            @if ((int) ($q['chalk'] ?? 0) > 0)<span class="kiy-rw-chip"><i class="kiy-chalk"></i>{{ (int) $q['chalk'] }}</span>@endif
                            @if ((int) ($q['xp'] ?? 0) > 0)<span class="kiy-rw-chip">{{ (int) $q['xp'] }} XP</span>@endif
                        </span>
                    </div>
                @empty
                    <p class="kiy-warn">Bu səviyyədə tapşırıq yoxdur.</p>
                @endforelse
            </div>
        @endforeach
    </div>
</div>
