<x-filament-panels::page>
    @assets
        @include('filament.partials.scripts', ['scripts' => ['table']])
    @endassets
    <div wire:ignore x-data="kiyLive({ url: @js($this->liveUrl()), interval: 1000 })" class="kiy-replay">
        <div x-show="status === 'loading'" class="kiy-empty"><x-filament::loading-indicator class="h-6 w-6" /><p>Masa yüklənir…</p></div>

        <template x-if="status === 'error'">
            <x-filament::section>
                <div class="kiy-empty"><strong>Canlı masa yüklənmədi</strong><p x-text="error"></p><p class="kiy-muted">Hər saniyə yenidən yoxlanılır.</p></div>
            </x-filament::section>
        </template>

        <template x-if="status === 'gone' && !room">
            <x-filament::section>
                <div class="kiy-empty"><strong>Otaq tapılmadı</strong><p>Matç bitib və ya belə otaq yoxdur.</p><a class="kiy-link" href="{{ \App\Filament\Pages\Live::getUrl() }}">Canlı siyahıya qayıt</a></div>
            </x-filament::section>
        </template>

        <div x-show="room" x-cloak class="kiy-live-grid">
            <x-filament::section>
                <div class="kiy-stack">
                    <template x-if="status === 'gone'">
                        <div class="kiy-warn">Otaq artıq yoxdur: matç bitib və ya oyunçular çıxıb. <a class="kiy-link" href="{{ \App\Filament\Pages\Live::getUrl() }}">Canlı siyahıya qayıt</a></div>
                    </template>
                    <template x-if="status === 'stale'">
                        <div class="kiy-warn"><span>Bağlantı kəsildi, son vəziyyət göstərilir: </span><span x-text="error"></span></div>
                    </template>
                    <template x-if="status === 'finished'">
                        <div class="kiy-ok">Matç bitdi. Qalib: <strong x-text="room.winner >= 0 ? seatName(room.winner) : '—'"></strong></div>
                    </template>
                    <div class="kiy-canvas-wrap"><canvas x-ref="canvas" aria-label="Canlı masa"></canvas></div>
                    <div class="kiy-controls">
                        <span class="kiy-tag" :class="status === 'ok' ? 'kiy-tag-success' : ''"><span class="kiy-dot" :class="status === 'ok' ? 'kiy-dot-on' : 'kiy-dot-off'"></span><span x-text="status === 'ok' ? 'CANLI' : 'dayanıb'"></span></span>
                        <span class="kiy-muted" x-text="'yeniləndi ' + (updated || '—')"></span>
                        <span style="flex:1"></span>
                        <button type="button" class="kiy-btn" @click="rotate()" title="Masanı çevir"><x-filament::icon icon="heroicon-m-arrow-path-rounded-square" class="h-5 w-5" /></button>
                    </div>
                </div>
            </x-filament::section>

            <x-filament::section heading="Vəziyyət">
                <template x-if="room">
                    <div class="kiy-stack">
                        <template x-for="(seat, i) in (room.seats || [])" :key="i">
                            <div class="kiy-card" :style="room.turn === i ? 'box-shadow: inset 0 0 0 1px rgb(39 93 245 / .7)' : ''">
                                <div class="kiy-card-head">
                                    <strong :class="room.turn === i ? 'kiy-gold' : ''" x-text="seatName(i)"></strong>
                                    <span class="kiy-muted" x-text="seat ? (seat.rating ?? '') : ''"></span>
                                </div>
                                <div class="kiy-muted">
                                    <span class="kiy-dot" :class="seat && seat.connected ? 'kiy-dot-on' : 'kiy-dot-off'"></span>
                                    <span x-text="seat && seat.bot ? 'bot' : (seat && seat.connected ? 'qoşulub' : 'bağlantı yoxdur')"></span>
                                    · <span x-text="group(i)"></span>
                                </div>
                                <template x-if="room.turn === i && !room.finished"><span class="kiy-tag kiy-tag-gold" x-text="'Növbə' + (room.ballInHand ? ' · əldə top' : '') + (room.breakShot ? ' · açılış' : '')"></span></template>
                            </div>
                        </template>
                        <dl class="kiy-dl">
                            <dt>Oyun</dt><dd><span class="kiy-game"><span class="kiy-game-dot" :style="'background:' + (@js(\App\Support\Fmt::GAME_CLOTH)[room.game || '8ball'] || '#71717a')"></span><span x-text="@js(\App\Support\Fmt::GAMES)[room.game || '8ball'] || room.game"></span></span></dd>
                            <dt>Növ</dt><dd x-text="room.kind || '—'"></dd>
                            <dt>Zərbə</dt><dd x-text="room.shots ?? 0"></dd>
                            <dt>Vaxt qalıb</dt><dd x-text="room.secondsLeft != null ? Math.max(0, Math.round(room.secondsLeft)) + ' san' : '—'"></dd>
                            <dt>Masada</dt><dd><span class="kiy-chips"><template x-for="b in onTable()" :key="b"><span class="kiy-chip kiy-chip-sm" :style="chip(b)" x-text="b"></span></template></span></dd>
                            <dt>Salınıb</dt><dd><span class="kiy-chips"><template x-for="b in potted()" :key="b"><span class="kiy-chip kiy-chip-sm" :style="chip(b)" x-text="b"></span></template></span></dd>
                        </dl>
                    </div>
                </template>
            </x-filament::section>
        </div>
    </div>
</x-filament-panels::page>
