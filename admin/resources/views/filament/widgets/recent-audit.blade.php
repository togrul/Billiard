<x-filament-widgets::widget>
    <x-filament::section heading="Son admin əməliyyatları" icon="heroicon-o-clipboard-document-list">
        <x-slot name="afterHeader"><a class="kiy-link" href="{{ $this->auditUrl() }}">Bütün jurnal →</a></x-slot>
        @php($rows = $this->rows())
        @if ($rows === null)
            <x-kiy.api-error :message="$this->apiError" />
        @else
            <div class="kiy-scroll">
                <table class="kiy-table">
                    <thead><tr><th>Vaxt</th><th>Admin</th><th>Əməliyyat</th><th>Hədəf</th><th>Təfsilat</th></tr></thead>
                    <tbody>
                        @forelse ($rows as $r)
                            <tr>
                                <td>{{ \App\Support\Fmt::dt($r['at'] ?? null, 'd.m H:i') }}</td>
                                <td>{{ $r['user'] ?? '—' }}</td>
                                <td><x-filament::badge color="gray">{{ $r['action'] ?? '' }}</x-filament::badge></td>
                                <td>{{ \Illuminate\Support\Str::limit($r['target'] ?? '', 36) }}</td>
                                <td class="kiy-muted">{{ \Illuminate\Support\Str::limit($r['detail'] ?? '', 80) }}</td>
                            </tr>
                        @empty
                            <tr><td colspan="5" class="kiy-muted">Hələ admin əməliyyatı yoxdur</td></tr>
                        @endforelse
                    </tbody>
                </table>
            </div>
        @endif
    </x-filament::section>
</x-filament-widgets::widget>
