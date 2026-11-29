<x-filament-panels::page>
    <div class="kiy-grid kiy-grid-21">
        <x-filament::section heading="Yeni bildiriş">
            <form wire:submit="confirmSend" class="kiy-stack">
                {{ $this->pushForm }}
                <div class="kiy-toolbar">
                    <x-filament::button type="submit" icon="heroicon-o-paper-airplane">Göndər…</x-filament::button>
                    <x-filament::button type="button" color="gray" icon="heroicon-o-users" wire:click="previewAudience">Kimə gedəcək?</x-filament::button>
                </div>
                @if ($preview)
                    <div class="kiy-ok">
                        <strong>{{ $this->audienceLabel() }}</strong>:
                        {{ number_format($preview['players'] ?? 0) }} oyunçu
                        @isset($preview['reachable']) · {{ number_format($preview['reachable']) }} nəfərin cihazı var @endisset
                        · {{ number_format($preview['devices'] ?? 0) }} cihaz
                    </div>
                @endif
            </form>
        </x-filament::section>

        <x-filament::section heading="Son göndəriş">
            @if ($result)
                <dl class="kiy-dl">
                    <dt>Göndərildi</dt><dd class="kiy-big">{{ number_format($result['sent'] ?? 0) }} cihaz</dd>
                    <dt>Kimə</dt><dd>{{ $result['target'] ?? 'hamıya' }}</dd>
                    <dt>Apple (APNs)</dt>
                    <dd>@if ($result['apple'] ?? false)<x-filament::badge color="success">Quraşdırılıb</x-filament::badge>@else<x-filament::badge color="danger">Açar yoxdur</x-filament::badge>@endif</dd>
                    <dt>Google (FCM)</dt>
                    <dd>@if ($result['google'] ?? false)<x-filament::badge color="success">Quraşdırılıb</x-filament::badge>@else<x-filament::badge color="danger">Açar yoxdur</x-filament::badge>@endif</dd>
                </dl>
                @if (! ($result['apple'] ?? false) || ! ($result['google'] ?? false))
                    <p class="kiy-muted">Açarı olmayan platformaya bildiriş getmir: serverdə Apple/Google push açarlarını təyin edin.</p>
                @endif
            @elseif ($apiError)
                <div class="kiy-empty"><strong>Göndərilmədi</strong><p>{{ $apiError }}</p></div>
            @else
                <p class="kiy-muted">Hələ göndəriş yoxdur. Nəticədə neçə cihaza getdiyi və Apple/Google açarlarının olub-olmadığı görünəcək.</p>
            @endif
        </x-filament::section>
    </div>
</x-filament-panels::page>
