{{-- EconomySettings: the gold packs as the store shows them, with gold per dollar and the first-purchase bonus. --}}
@php
    $packs = array_values(array_filter($packs, fn ($p) => (int) ($p['gold'] ?? 0) > 0 && (float) ($p['priceUsd'] ?? 0) > 0));
    $base = $packs ? (int) $packs[0]['gold'] / (float) $packs[0]['priceUsd'] : 0;
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: mağaza</div>
    <div class="kiy-packs">
        @forelse ($packs as $p)
            @php($per = (int) $p['gold'] / (float) $p['priceUsd'])
            <div class="kiy-pack">
                <div class="kiy-pack-gold"><i class="kiy-coin"></i>{{ number_format((int) $p['gold']) }}</div>
                @if ($mult > 1)
                    <div class="kiy-pack-first">ilk alışda {{ number_format((int) $p['gold'] * $mult) }}</div>
                @endif
                <div class="kiy-pack-price">${{ number_format((float) $p['priceUsd'], 2) }}</div>
                <div class="kiy-pack-per">{{ number_format($per) }} qızıl / $
                    @if ($base > 0 && $per > $base * 1.01)<span class="kiy-pack-bonus">+{{ (int) round(($per / $base - 1) * 100) }}%</span>@endif
                </div>
            </div>
        @empty
            <p class="kiy-preview-text">Paket yoxdur.</p>
        @endforelse
    </div>
    <p class="kiy-preview-text">"+%": birinci paketə görə bir dollara nə qədər çox qızıl düşür.</p>
</div>
