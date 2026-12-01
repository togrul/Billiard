{{--
    Insight Cards, ported from Beautiful UI (https://www.beautifului.dev) — MIT License, Copyright (c) 2026 Shane Levine.
    Pages come from App\Filament\Widgets\InsightCards; buiInsights (public/js/kiy/bui.js) pages them and draws/scrubs the charts.
--}}
<x-filament-widgets::widget>
    <x-filament::section>
        @php($data = $this->insights())
        @if ($data === null)
            <x-kiy.api-error :message="$this->apiError" />
        @else
            @php($pages = $data['pages'])
            <div class="bui-insights" wire:ignore x-data="buiInsights(@js($pages))" x-on:keydown.left.prevent="move(-1)" x-on:keydown.right.prevent="move(1)">
                <div class="bui-insights-head">
                    <span class="bui-insights-title"><b>Müşahidələr</b><span>{{ count($pages) }}</span></span>
                    <span class="bui-insights-pager">
                        <span class="bui-insights-dots" role="tablist" aria-label="Səhifələr">
                            @foreach ($pages as $i => $p)
                                <button type="button" role="tab" x-bind:aria-current="page === {{ $i }} ? 'true' : 'false'" x-bind:aria-selected="page === {{ $i }} ? 'true' : 'false'"
                                    x-on:click="go({{ $i }})" aria-label="Səhifə {{ $i + 1 }}: {{ $p['title'] }}"></button>
                            @endforeach
                        </span>
                        <button type="button" class="bui-icon-btn" aria-label="Əvvəlki" x-on:click="move(-1)">
                            <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M15 18l-6-6 6-6"/></svg>
                        </button>
                        <button type="button" class="bui-icon-btn" aria-label="Növbəti" x-on:click="move(1)">
                            <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M9 6l6 6-6 6"/></svg>
                        </button>
                    </span>
                </div>

                <div class="bui-insights-page" x-bind:class="{ 'is-out': leaving }" aria-live="polite">
                    @foreach ($pages as $i => $p)
                        <div x-show="page === {{ $i }}" @if ($i > 0) x-cloak style="display: none" @endif data-bui-page="{{ $i }}">
                            <p class="bui-insights-prose">{!! $p['prose'] !!}</p>

                            @if ($p['kind'] === 'compare')
                                <div class="bui-insight-card">
                                    <div class="bui-legend">
                                        @foreach ($p['series'] as $s)
                                            <div>
                                                <span class="bui-legend-name"><i style="background: {{ $s['color'] }}"></i>{{ $s['name'] }}</span>
                                                <span class="bui-big">{{ $s['last'] }}</span>
                                                <span class="bui-sub {{ $s['up'] ? 'bui-delta-green' : 'bui-delta-red' }}">{{ $s['delta'] }}</span>
                                                <span class="bui-sub">ortaya görə</span>
                                            </div>
                                        @endforeach
                                    </div>
                                    <div class="bui-chart-box">
                                        <div class="bui-chart-bar">
                                            <span x-text="hoverLabel({{ $i }}) || @js($p['title'])">{{ $p['title'] }}</span>
                                            <span class="bui-tag">Bu gün</span>
                                        </div>
                                        <div class="bui-chart-stage" data-bui-chart="{{ $i }}" role="img"
                                            aria-label="{{ $p['series'][0]['name'] }} və {{ $p['series'][1]['name'] }}, son 14 gün. Dəyərləri görmək üçün siçanı qrafik üzərində gəzdirin və ya ox düymələri ilə gəzin." tabindex="0"></div>
                                    </div>
                                </div>
                            @elseif ($p['kind'] === 'anomaly')
                                <div class="bui-insight-card">
                                    <div class="bui-chart-bar" style="padding: 0; border: 0">
                                        <span class="bui-legend-name" style="font-size: 12px; color: var(--bui-ink)">
                                            <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="{{ $p['up'] ? 'var(--bui-green)' : 'var(--bui-red)' }}" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" style="{{ $p['up'] ? '' : 'transform: rotate(180deg)' }}"><path d="M12 19V5M5 12l7-7 7 7"/></svg>
                                            {{ $p['title'] }}
                                        </span>
                                        <span class="bui-tag">Son 14 gün</span>
                                    </div>
                                    <div class="bui-chart-box">
                                        <div class="bui-chart-bar">
                                            <span x-text="hoverLabel({{ $i }}) || threshold({{ $i }})">{{ $p['metrics'][0]['threshold'] }}</span>
                                            <span class="bui-seg" role="group" aria-label="Göstərici">
                                                @foreach ($p['metrics'] as $m => $metric)
                                                    <button type="button" x-bind:aria-pressed="(metric[{{ $i }}] ?? 0) === {{ $m }} ? 'true' : 'false'" x-on:click="setMetric({{ $i }}, {{ $m }})">{{ $metric['label'] }}</button>
                                                @endforeach
                                            </span>
                                        </div>
                                        <div class="bui-chart-stage" data-bui-chart="{{ $i }}" role="img" tabindex="0"
                                            aria-label="{{ $p['title'] }}, son 14 gün. Dəyərləri görmək üçün siçanı qrafik üzərində gəzdirin və ya ox düymələri ilə gəzin."></div>
                                    </div>
                                    <div style="margin-top: 6px; display: flex; flex-wrap: wrap; align-items: baseline; gap: 8px">
                                        <span class="bui-big">{{ $p['big'] }}</span>
                                        <span class="bui-sub {{ $p['subUp'] ? 'bui-delta-green' : 'bui-delta-red' }}">{{ $p['sub'] }}</span>
                                        <span class="bui-sub">{{ $p['subNote'] }}</span>
                                    </div>
                                </div>
                            @else
                                <div class="bui-insight-card" x-data="{ sel: 0 }">
                                    <span class="bui-legend-name" style="font-size: 12px; color: var(--bui-ink)">
                                        <span class="bui-mono" x-bind:style="'width:14px;height:14px;flex-basis:14px;font-size:8px;background:' + @js(array_column($p['segments'], 'color'))[sel]" aria-hidden="true">{{ mb_substr($p['segments'][0]['label'] ?? '?', 0, 1) }}</span>
                                        {{ $p['title'] }} · {{ $p['total'] }} matç
                                    </span>
                                    <span class="bui-big bui-big-20" x-text="@js(array_column($p['segments'], 'amount'))[sel]">{{ $p['segments'][0]['amount'] ?? '' }}</span>
                                    <div class="bui-alloc" role="group" aria-label="Oyun növləri">
                                        @foreach ($p['segments'] as $s => $seg)
                                            <button type="button" x-on:click="sel = {{ $s }}" x-bind:aria-pressed="sel === {{ $s }} ? 'true' : 'false'"
                                                aria-label="{{ $seg['label'] }}: {{ $seg['pct'] }}%"
                                                x-bind:style="'width: {{ max($seg['pct'], 2) }}%; background: {{ $seg['color'] }}; opacity: ' + (sel === {{ $s }} ? 1 : .58)"
                                                style="width: {{ max($seg['pct'], 2) }}%; background: {{ $seg['color'] }}"><i></i></button>
                                        @endforeach
                                    </div>
                                    <div class="bui-alloc-legend">
                                        @foreach ($p['segments'] as $s => $seg)
                                            <button type="button" x-on:click="sel = {{ $s }}" x-bind:aria-pressed="sel === {{ $s }} ? 'true' : 'false'">
                                                <i style="background: {{ $seg['color'] }}"></i>{{ $seg['label'] }} <span>{{ $seg['pct'] }}%</span>
                                            </button>
                                        @endforeach
                                    </div>
                                    <div class="bui-note">
                                        <b x-text="@js(array_column($p['segments'], 'label'))[sel]" x-bind:style="'color:' + @js(array_column($p['segments'], 'color'))[sel]">{{ $p['segments'][0]['label'] ?? '' }}</b>
                                        <span>Son 14 gündə bitmiş matçların oyun növünə görə bölgüsü. Seqment seçmək kartı yerindən tərpətmir, yalnız baxılan növü dəyişir.</span>
                                    </div>
                                </div>
                            @endif

                            <a class="bui-insights-pill" href="{{ $p['url'] }}" wire:navigate>{{ $p['pill'] }}</a>
                        </div>
                    @endforeach
                </div>
            </div>
        @endif
    </x-filament::section>
</x-filament-widgets::widget>
