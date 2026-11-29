@props(['message' => null, 'heading' => 'Məlumat yüklənmədi', 'retry' => null])
<div class="kiy-empty">
    <x-filament::icon icon="heroicon-o-signal-slash" class="kiy-empty-icon" />
    <strong>{{ $heading }}</strong>
    @if ($message)<p>{{ $message }}</p>@endif
    @if ($retry)
        <x-filament::button wire:click="{{ $retry }}" icon="heroicon-o-arrow-path" color="gray" size="sm">Yenidən yoxla</x-filament::button>
    @endif
    {{ $slot }}
</div>
