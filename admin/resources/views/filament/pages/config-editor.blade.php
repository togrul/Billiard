<x-filament-panels::page>
    @if ($apiError && ! $loaded)
        <x-filament::section>
            <x-kiy.api-error :message="$apiError" heading="Konfiqurasiya yüklənmədi" retry="reload" />
        </x-filament::section>
    @else
        <x-filament::tabs>
            @foreach ($files as $f)
                <x-filament::tabs.item :active="$file === $f['name']" wire:click="open('{{ $f['name'] }}')" :badge="\App\Support\Fmt::bytes($f['size'] ?? 0)">
                    {{ $this->label($f['name']) }}
                </x-filament::tabs.item>
            @endforeach
        </x-filament::tabs>

        <div class="kiy-grid kiy-grid-21">
            <x-filament::section :heading="$this->label($file)">
                <x-slot name="description">Son dəyişiklik: {{ \App\Support\Fmt::dt($modifiedAt, 'd.m.Y H:i:s') }} UTC</x-slot>

                {{-- JSON is checked in the browser on every keystroke; Save opens the Filament confirmation only when it parses --}}
                <div wire:key="editor-{{ $file }}-{{ md5($original) }}"
                     x-data="{
                        text: $wire.entangle('json'),
                        original: @js($original),
                        error: null,
                        check() {
                            try { JSON.parse(this.text); this.error = null; }
                            catch (e) { this.error = e.message; }
                            return this.error === null;
                        },
                        format() { if (this.check()) this.text = JSON.stringify(JSON.parse(this.text), null, 2) + '\n'; },
                        save() { if (this.check()) $wire.mountAction('save'); },
                        get dirty() { return this.text !== this.original; },
                     }"
                     x-init="check(); $watch('text', () => check())"
                     class="kiy-stack">
                    <textarea x-model="text" class="kiy-json" :class="error ? 'is-bad' : ''" spellcheck="false" autocomplete="off" autocapitalize="off"
                              aria-label="JSON mətni" @keydown.ctrl.s.prevent="save()" @keydown.meta.s.prevent="save()"></textarea>

                    <div x-show="error" class="kiy-err"><strong>JSON səhvdir:</strong> <span x-text="error"></span></div>
                    <div x-show="!error" class="kiy-muted">JSON sintaksisi düzgündür. Məzmunu server yoxlayacaq.</div>
                    @if ($saveError)
                        <div class="kiy-err"><strong>Server qəbul etmədi:</strong> {{ $saveError }}</div>
                    @endif

                    <div class="kiy-toolbar">
                        <x-filament::button type="button" icon="heroicon-o-check" x-on:click="save()" x-bind:disabled="!!error">Saxla</x-filament::button>
                        <x-filament::button type="button" color="gray" icon="heroicon-o-sparkles" x-on:click="format()">Formatla</x-filament::button>
                        <x-filament::button type="button" color="gray" icon="heroicon-o-arrow-path" wire:click="open('{{ $file }}')">Serverdəkini yenidən oxu</x-filament::button>
                        <span x-show="dirty" x-cloak><x-filament::badge color="warning">saxlanılmamış dəyişiklik var</x-filament::badge></span>
                        <span class="kiy-muted">Ctrl/⌘+S</span>
                    </div>
                </div>
            </x-filament::section>

            <x-filament::section heading="Tarixçə" description="hər saxlamada köhnə fayl bura düşür">
                <div class="kiy-stack">
                    @forelse ($history as $h)
                        <div class="kiy-seat" wire:key="hist-{{ $h['stamp'] }}">
                            <span><span class="kiy-mono">{{ $h['stamp'] }}</span><br><span class="kiy-muted">{{ \App\Support\Fmt::bytes($h['size'] ?? 0) }}</span></span>
                            {{ ($this->restoreAction)(['stamp' => $h['stamp']]) }}
                        </div>
                    @empty
                        <p class="kiy-muted">Tarixçə boşdur.</p>
                    @endforelse
                </div>
            </x-filament::section>
        </div>
    @endif
</x-filament-panels::page>
