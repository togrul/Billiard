{{-- ProgressionSettings: the login week as the phone shows it, one box a day. --}}
@php
    $days = array_values($days);
    $chalk = array_sum(array_map(fn ($d) => (int) ($d['chalk'] ?? 0), $days));
    $gold = array_sum(array_map(fn ($d) => (int) ($d['gold'] ?? 0), $days));
@endphp
<div class="kiy-preview">
    <div class="kiy-preview-label">Önizləmə: giriş həftəsi</div>
    <div class="kiy-days">
        @foreach ($days as $i => $d)
            <div class="kiy-day {{ (int) ($d['gold'] ?? 0) > 0 ? 'is-gold' : '' }}">
                <span class="kiy-day-n">{{ $i + 1 }}-ci gün</span>
                @include('filament.pages.partials.settings.reward', ['r' => $d])
            </div>
        @endforeach
    </div>
    <p class="kiy-preview-text">Tam dövr ({{ count($days) }} gün):
        <strong><i class="kiy-chalk"></i> {{ number_format($chalk) }}</strong> və <strong><i class="kiy-coin"></i> {{ number_format($gold) }}</strong></p>
</div>
