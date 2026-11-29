<x-filament-panels::page>
    @php($m = $this->matrix())

    <x-filament::section>
        <x-slot name="heading">Hadisə sayları</x-slot>
        <x-slot name="afterHeader">
            <x-filament::input.wrapper>
                <x-filament::input.select wire:model.live="days">
                    <option value="1">Son 1 gün</option>
                    <option value="7">Son 7 gün</option>
                    <option value="14">Son 14 gün</option>
                    <option value="30">Son 30 gün</option>
                    <option value="90">Son 90 gün</option>
                </x-filament::input.select>
            </x-filament::input.wrapper>
        </x-slot>

        @if ($this->apiError)
            <div class="kiy-empty"><strong>Oyun serveri əlçatan deyil</strong><p>{{ $this->apiError }}</p></div>
        @elseif (empty($m['names']))
            <div class="kiy-empty"><p>Bu dövrdə hadisə yoxdur.</p></div>
        @else
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead>
                        <tr>
                            <th>Hadisə</th>
                            <th>Cəmi</th>
                            @foreach ($m['days'] as $d)<th>{{ \Illuminate\Support\Carbon::parse($d)->format('d.m') }}</th>@endforeach
                        </tr>
                    </thead>
                    <tbody>
                        @php($max = max(1, ...array_map(fn ($c) => max($c), array_values($m['counts']))))
                        @foreach ($m['names'] as $name)
                            <tr>
                                <td><strong>{{ $name }}</strong></td>
                                <td class="kiy-pos">{{ number_format($m['totals'][$name]) }}</td>
                                @foreach ($m['days'] as $d)
                                    @php($c = $m['counts'][$name][$d] ?? 0)
                                    <td style="background: rgba(39,93,245,{{ $c ? round(0.08 + 0.5 * $c / $max, 2) : 0 }})">{{ $c ?: '·' }}</td>
                                @endforeach
                            </tr>
                        @endforeach
                    </tbody>
                </table>
            </div>
        @endif
    </x-filament::section>
</x-filament-panels::page>
