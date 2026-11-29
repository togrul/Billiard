{{-- ProgressionSettings: the win-streak tiers as the player climbs them. --}}
@php($tiers = collect($tiers)->sortBy(fn ($t) => (int) ($t['at'] ?? 0))->values())
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: seriya</div>
    <ol class="kiy-steps">
        @forelse ($tiers as $t)
            @php($mult = (float) ($t['mult'] ?? 1))
            <li>
                <span class="kiy-steps-n">{{ (int) ($t['at'] ?? 0) }}</span>
                <span class="kiy-steps-body"><strong>{{ ($t['name'] ?? '') ?: 'Pillə' }}</strong>
                    <small>hər qələbə ×{{ rtrim(rtrim(number_format($mult, 2), '0'), '.') }} · reytinqli qələbə {{ (int) round($win * $mult) }} XP</small></span>
                @if ((int) ($t['gold'] ?? 0) > 0)<span class="kiy-rw-chip is-gold"><i class="kiy-coin"></i>{{ (int) $t['gold'] }}</span>@endif
            </li>
        @empty
            <li class="kiy-preview-text">Pillə yoxdur: seriya heç nə qazandırmır.</li>
        @endforelse
    </ol>
</div>
