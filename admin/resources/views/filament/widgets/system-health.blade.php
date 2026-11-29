<x-filament-widgets::widget>
    <x-filament::section heading="Server sağlamlığı" icon="heroicon-o-server-stack">
        @php($s = $this->system())
        @if ($s === null)
            <x-kiy.api-error :message="$this->apiError" />
        @else
            <x-slot name="afterHeader"><x-filament::badge color="success"><span class="kiy-dot kiy-dot-on"></span>işləyir</x-filament::badge></x-slot>
            <dl class="kiy-dl">
                <dt>Versiya</dt><dd>{{ $s['version'] ?? '—' }} <span class="kiy-muted">· sxem {{ $s['schemaVersion'] ?? '—' }}</span></dd>
                <dt>İşləyir</dt><dd>{{ \App\Support\Fmt::duration($s['uptimeSeconds'] ?? 0) }} <span class="kiy-muted">· {{ \App\Support\Fmt::dt($s['startedAt'] ?? null) }}-dən</span></dd>
                <dt>Yaddaş</dt><dd>{{ number_format((float) ($s['memoryMb'] ?? 0)) }} MB</dd>
                <dt>Baza</dt><dd>{{ \App\Support\Fmt::bytes($s['dbSizeBytes'] ?? 0) }}</dd>
                <dt>Push</dt>
                <dd>
                    @foreach (['apple' => 'Apple', 'google' => 'Google'] as $k => $label)
                        <x-filament::badge :color="($s['push'][$k] ?? false) ? 'success' : 'danger'">{{ $label }} {{ ($s['push'][$k] ?? false) ? '✓' : 'açar yoxdur' }}</x-filament::badge>
                    @endforeach
                </dd>
                <dt>Mağaza</dt>
                <dd>
                    @foreach (['apple' => 'App Store', 'google' => 'Google Play'] as $k => $label)
                        <x-filament::badge :color="($s['store'][$k] ?? false) ? 'success' : 'gray'">{{ $label }} {{ ($s['store'][$k] ?? false) ? '✓' : '—' }}</x-filament::badge>
                    @endforeach
                    @if ($s['store']['fake'] ?? false)<x-filament::badge color="warning">saxta ödəniş açıqdır</x-filament::badge>@endif
                </dd>
                <dt>Konfiq qovluğu</dt><dd class="kiy-muted kiy-break">{{ $s['configDir'] ?? '—' }}</dd>
            </dl>
        @endif
    </x-filament::section>
</x-filament-widgets::widget>
