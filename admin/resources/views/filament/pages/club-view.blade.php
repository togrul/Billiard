<x-filament-panels::page>
    @php($c = $detail['club'] ?? null)
    @if (! $c)
        <x-filament::section>
            <x-kiy.api-error :heading="$apiError && $apiStatus !== 404 ? 'Klub yüklənmədi' : 'Klub tapılmadı'" :message="$apiError ?? $clubId" retry="load" />
        </x-filament::section>
    @else
        <div class="kiy-grid kiy-grid-2">
            <x-filament::section heading="Klub">
                <dl class="kiy-dl">
                    <dt>Ad</dt><dd><strong>{{ $c['name'] }}</strong></dd>
                    <dt>Kod</dt><dd class="kiy-mono">{{ $c['code'] ?? '—' }}</dd>
                    <dt>Sahib</dt>
                    <dd>
                        @if (isset($c['owner']['id']))
                            <a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $c['owner']['id']]) }}">{{ $c['owner']['name'] }}</a>
                        @else <span class="kiy-muted">—</span> @endif
                    </dd>
                    <dt>Yaradılıb</dt><dd>{{ \App\Support\Fmt::dt($c['createdAt'] ?? null) }}</dd>
                    <dt>ID</dt><dd class="kiy-muted">{{ $c['id'] }}</dd>
                </dl>
            </x-filament::section>
            <x-filament::section heading="Üzvlər" :description="count($detail['members'] ?? []).' nəfər'">
                <div class="kiy-scroll">
                    <table class="kiy-table">
                        <thead><tr><th>Oyunçu</th><th>Reytinq</th><th>Qoşulub</th><th></th></tr></thead>
                        <tbody>
                            @forelse ($detail['members'] ?? [] as $m)
                                <tr wire:key="member-{{ $m['id'] }}">
                                    <td>
                                        <a class="kiy-link" href="{{ \App\Filament\Pages\PlayerView::getUrl(['id' => $m['id']]) }}">{{ $m['name'] }}</a>
                                        @if (($c['owner']['id'] ?? null) === $m['id']) <x-filament::badge color="primary">sahib</x-filament::badge> @endif
                                    </td>
                                    <td>{{ number_format($m['rating'] ?? 0) }}</td>
                                    <td>{{ \App\Support\Fmt::dt($m['joinedAt'] ?? null) }}</td>
                                    <td>{{ ($this->removeMemberAction)(['player' => $m['id'], 'name' => $m['name']]) }}</td>
                                </tr>
                            @empty
                                <tr><td colspan="4" class="kiy-muted">Üzv yoxdur</td></tr>
                            @endforelse
                        </tbody>
                    </table>
                </div>
            </x-filament::section>
        </div>
    @endif
</x-filament-panels::page>
