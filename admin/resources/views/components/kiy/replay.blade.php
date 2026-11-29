@props(['url'])
{{-- Replay viewer: JSON comes from the panel's replay proxy (token stays server-side); drawing is public/js/kiy/table.js --}}
<div wire:ignore x-data="kiyReplay({ url: @js($url) })" class="kiy-replay" tabindex="0"
     @keydown.space.prevent="toggle()" @keydown.arrow-left.prevent="prev()" @keydown.arrow-right.prevent="next()">

    <div x-show="loading" class="kiy-empty"><x-filament::loading-indicator class="h-6 w-6" /><p>Replay yüklənir… (server matçı yenidən simulyasiya edir)</p></div>

    <template x-if="error">
        <div class="kiy-empty">
            <strong>Replay yüklənmədi</strong>
            <p x-text="error"></p>
        </div>
    </template>

    <div x-show="!loading && !error" x-cloak class="kiy-replay-grid">
        <div class="kiy-replay-main">
            <template x-if="!valid">
                <div class="kiy-warn">
                    <strong>Diqqət:</strong>
                    <span x-text="'Replay ' + (mismatchAt + 1) + '-ci addımdan (mismatchAt = ' + mismatchAt + ') etibarən oynanılan matçdan fərqlənir. Həmin addımdan sonrakı vəziyyətə etibar etməyin.'"></span>
                </div>
            </template>

            <div class="kiy-canvas-wrap"><canvas x-ref="canvas" aria-label="Bilyard masası"></canvas></div>

            <div class="kiy-controls">
                <button type="button" class="kiy-btn" @click="prev()" title="Əvvəlki zərbə (←)">
                    <x-filament::icon icon="heroicon-m-backward" class="h-5 w-5" />
                </button>
                <button type="button" class="kiy-btn kiy-btn-primary" @click="toggle()" :title="playing ? 'Pauza (boşluq)' : 'Oynat (boşluq)'">
                    <span x-show="!playing"><x-filament::icon icon="heroicon-m-play" class="h-5 w-5" /></span>
                    <span x-show="playing"><x-filament::icon icon="heroicon-m-pause" class="h-5 w-5" /></span>
                </button>
                <button type="button" class="kiy-btn" @click="next()" title="Növbəti zərbə (→)">
                    <x-filament::icon icon="heroicon-m-forward" class="h-5 w-5" />
                </button>
                <input type="range" class="kiy-scrub" min="0" :max="Math.max(0, total - 1)" :value="pos" @input="seek($event.target.value)" aria-label="Matç boyu sürüşdür">
                <span class="kiy-time" x-text="'Zərbə ' + (step + 1) + '/' + shots.length + ' · ' + timeLabel()"></span>
                <div class="kiy-seg" role="group" aria-label="Sürət">
                    <template x-for="s in [0.5, 1, 2, 4]" :key="s">
                        <button type="button" :class="speed === s ? 'is-on' : ''" @click="setSpeed(s)" x-text="s + '×'"></button>
                    </template>
                </div>
                <button type="button" class="kiy-btn" :class="trails ? 'is-on' : ''" @click="toggleTrails()" title="Top izləri">
                    <x-filament::icon icon="heroicon-m-arrow-trending-up" class="h-5 w-5" />
                </button>
                <button type="button" class="kiy-btn" @click="rotate()" title="Masanı çevir">
                    <x-filament::icon icon="heroicon-m-arrow-path-rounded-square" class="h-5 w-5" />
                </button>
            </div>

            <template x-if="info && !info.empty">
                <div class="kiy-shotinfo">
                    <div class="kiy-shotinfo-head">
                        <span class="kiy-shot-n" x-text="'#' + info.n"></span>
                        <strong x-text="info.name"></strong>
                        <span class="kiy-muted" x-text="'(' + (info.by + 1) + '-ci oyunçu) · ' + info.kind"></span>
                        <template x-if="info.foul"><span class="kiy-tag kiy-tag-danger" x-text="'Faul: ' + info.foul"></span></template>
                        <template x-if="info.kept"><span class="kiy-tag kiy-tag-success">Növbə saxlanıldı</span></template>
                        <template x-if="!info.kept"><span class="kiy-tag" x-text="'Növbə: ' + info.turnAfter"></span></template>
                        <template x-if="info.winner"><span class="kiy-tag kiy-tag-gold" x-text="'Qalib: ' + info.winner"></span></template>
                        <template x-if="info.bad"><span class="kiy-tag kiy-tag-danger">fərqli addım</span></template>
                    </div>
                    <div class="kiy-shotinfo-grid" x-show="info.isShot">
                        <div>
                            <div class="kiy-label">Bucaq</div>
                            <div class="kiy-value" x-text="info.angle"></div>
                        </div>
                        <div>
                            <div class="kiy-label">Güc</div>
                            <div class="kiy-power"><span :style="'width:' + info.powerPct + '%'"></span></div>
                            <div class="kiy-muted" x-text="info.isShot ? info.power + ' / 1000' : '—'"></div>
                        </div>
                        <div>
                            <div class="kiy-label">Fırlanma</div>
                            <div class="kiy-spin-row">
                                <div class="kiy-spin"><span :style="'left:' + info.spinLeft + '%; top:' + info.spinTop + '%'"></span></div>
                                <div class="kiy-muted" x-text="'x ' + info.spinX + ' · y ' + info.spinY"></div>
                            </div>
                        </div>
                        <div>
                            <div class="kiy-label">Salınan toplar</div>
                            <div class="kiy-chips">
                                <template x-for="b in info.potted" :key="b"><span class="kiy-chip" :style="chip(b)" x-text="b === 0 ? '' : b"></span></template>
                                <span x-show="info.potted.length === 0" class="kiy-muted">yoxdur</span>
                            </div>
                        </div>
                        <div>
                            <div class="kiy-label">Qruplar</div>
                            <div class="kiy-muted"><span x-text="players[0] + ': ' + info.groups[0]"></span><br><span x-text="players[1] + ': ' + info.groups[1]"></span></div>
                        </div>
                        <div>
                            <div class="kiy-label">Toxunuşlar</div>
                            <div class="kiy-muted">
                                <span x-text="info.firstBall === null ? 'Ağ top heç bir topa dəymədi' : 'İlk dəyən: ' + info.firstBall + '-ci top'"></span><br>
                                <span x-text="info.cushions + ' bort · ' + info.duration + ' s'"></span>
                                <template x-if="info.place"><span><br>Əldə top: <span x-text="info.place"></span></span></template>
                            </div>
                        </div>
                    </div>
                    <div x-show="!info.isShot" class="kiy-muted">
                        <span x-text="info.kind + ': zərbə vurulmayıb, növbə keçir.'"></span>
                        <span x-text="' Qruplar — ' + players[0] + ': ' + info.groups[0] + ', ' + players[1] + ': ' + info.groups[1] + '.'"></span>
                    </div>
                </div>
            </template>
        </div>

        <aside class="kiy-shotlist">
            <div class="kiy-shotlist-head"><span x-text="shots.length + ' addım'"></span><span class="kiy-muted">boşluq · ← →</span></div>
            <ol x-ref="list">
                <template x-for="s in shots" :key="s.i">
                    <li :data-step="s.i" :class="{ 'is-on': s.i === step, 'is-bad': s.bad }" @click="go(s.i, 0)">
                        <span class="kiy-shot-n" x-text="s.n"></span>
                        <span class="kiy-shot-who" :class="s.by === 1 ? 'is-p2' : ''" x-text="s.name"></span>
                        <span class="kiy-chips">
                            <template x-for="b in s.potted" :key="b"><span class="kiy-chip kiy-chip-sm" :style="chip(b)" x-text="b === 0 ? '' : b"></span></template>
                        </span>
                        <template x-if="s.kind !== 'shot'"><span class="kiy-tag" x-text="s.kindLabel"></span></template>
                        <template x-if="s.foul"><span class="kiy-tag kiy-tag-danger" :title="s.foul">faul</span></template>
                        <template x-if="s.winner >= 0"><span class="kiy-tag kiy-tag-gold">son</span></template>
                    </li>
                </template>
            </ol>
        </aside>
    </div>
</div>
