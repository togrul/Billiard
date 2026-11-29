{{-- Shared by the settings pages (EditsConfigFile): the form over one config file, its problems and the save bar. --}}
<x-filament-panels::page>
    @if (! $loaded)
        <x-filament::section>
            <x-kiy.api-error :message="$apiError" heading="Ayarlar yüklənmədi" retry="load">
                <a class="kiy-link" href="{{ $this->advancedUrl() }}">Qabaqcıl JSON redaktorunu aç</a>
            </x-kiy.api-error>
        </x-filament::section>
    @else
        <form wire:submit="confirmSave" class="kiy-settings">
            @if ($saveError)
                <div class="kiy-err" role="alert"><strong>Server qəbul etmədi:</strong> {{ $saveError }}
                    <div class="kiy-muted kiy-settings-hint">Heç nə dəyişmədi. Səbəbi düzəldib yenidən saxlayın; aydın deyilsə <a class="kiy-link" href="{{ $this->advancedUrl() }}">qabaqcıl redaktorda</a> fayla baxın.</div>
                </div>
            @endif
            @if ($problems)
                <div class="kiy-err" role="alert"><strong>Saxlamadan əvvəl düzəldin:</strong>
                    <ul class="kiy-settings-problems">
                        @foreach ($problems as $p)
                            <li>{{ $p }}</li>
                        @endforeach
                    </ul>
                </div>
            @endif

            {{ $this->form }}

            <div class="kiy-settings-bar">
                <x-filament::button type="submit" icon="heroicon-o-check" wire:loading.attr="disabled" wire:target="confirmSave">Yoxla və saxla</x-filament::button>
                <x-filament::button type="button" color="gray" icon="heroicon-o-arrow-path" wire:click="load">Serverdəkini yenidən oxu</x-filament::button>
                <span class="kiy-muted">{{ $this->configName() }}.json · son dəyişiklik {{ \App\Support\Fmt::dt($modifiedAt, 'd.m.Y H:i') }} · burada olmayan sahələrə toxunulmur ·
                    <a class="kiy-link" href="{{ $this->advancedUrl() }}">qabaqcıl JSON redaktoru</a></span>
            </div>
        </form>
    @endif
</x-filament-panels::page>
