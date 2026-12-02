<x-filament-panels::page>
    @assets
        @include('filament.partials.scripts', ['scripts' => ['kiy-art', 'studio']])
    @endassets
    @if (! $loaded)
        <x-filament::section>
            <x-kiy.api-error :message="$apiError" heading="Əşya yüklənmədi" />
        </x-filament::section>
    @else
        <div class="kiy-studio" x-data="kiyStudio($wire)" x-on:kiy-studio-save.window="save()">
            <div class="kiy-studio-form">
                {{ $this->form }}
            </div>
            <aside class="kiy-studio-side">
                <div class="kiy-studio-preview" wire:ignore>
                    <div class="kiy-studio-label">Mağazada belə görünəcək</div>
                    <div class="kiy-shop-card" x-bind:class="'is-' + (rarity || 'rare')">
                        <div class="kiy-shop-art" x-ref="art">
                            <div class="kiy-studio-empty" x-show="!drawn">
                                <span x-text="type ? 'Bu növ üçün şəkli soldan yükləyin' : 'Növü seçin, önizləmə burada görünəcək'"></span>
                            </div>
                        </div>
                        <div class="kiy-shop-meta">
                            <span class="kiy-shop-rarity" x-text="rarityName"></span>
                            <div class="kiy-shop-name" x-text="name || 'Adsız əşya'"></div>
                            <div class="kiy-shop-price" x-html="priceHtml"></div>
                        </div>
                    </div>
                    <div class="kiy-studio-extra" x-ref="extra"></div>
                    <p class="kiy-studio-note">Şəkillər seçdiyiniz rənglərdən avtomatik çəkilir və saxlayanda serverə gedir: mağaza kartı, oyundakı 3D kiy dərisi, daşların teksturaları. Öz şəkliniz varsa, "Satış → Əlavə" bölməsindən yükləyin.</p>
                </div>
                <div class="kiy-studio-busy" x-show="busy" x-cloak>
                    <x-filament::loading-indicator class="h-5 w-5" />
                    <span x-text="status"></span>
                </div>
            </aside>
        </div>
    @endif
</x-filament-panels::page>
