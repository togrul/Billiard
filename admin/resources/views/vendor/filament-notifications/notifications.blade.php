{{--
    Override of filament-notifications::notifications (Filament 5.12).
    Notifications are shown with Sonner (resources/js/toasts.jsx), not Filament's cards: each notification this component
    holds is rendered as an invisible data node the toast island reads once and then reports closed
    ('notificationsClosed', like Filament's own card). The wrapper keeps Filament's notificationsComponent, which pulls
    session-flashed and Livewire-sent notifications into this component, so every way of sending one still arrives here.
--}}
<div
    x-data="notificationsComponent()"
    data-filament-notifications="{{ $hasPulledNotificationsOnMount ? 'mounted' : 'pending' }}"
>
    <div class="fi-no kiy-no-bridge" aria-hidden="true" hidden>
        @foreach ($notifications as $notification)
            @php
                $n = $notification->toArray();
                $title = filled($n['title'] ?? null) ? (string) str($n['title'])->sanitizeHtml() : null;
                $body = filled($n['body'] ?? null) ? (string) str($n['body'])->sanitizeHtml() : null;
                $payload = [
                    'id' => $n['id'],
                    'status' => $n['status'] ?? null,
                    // Sonner's title is plain text; the body keeps the sanitised markup
                    'title' => $title !== null ? html_entity_decode(strip_tags($title), ENT_QUOTES | ENT_HTML5, 'UTF-8') : null,
                    'body' => $body,
                    'bodyText' => $body !== null ? html_entity_decode(strip_tags($body), ENT_QUOTES | ENT_HTML5, 'UTF-8') : null,
                    'duration' => $n['duration'] ?? 6000,
                    'actions' => array_values(array_map(fn ($a) => [
                        'label' => is_string($a['label'] ?? null) ? $a['label'] : null,
                        'url' => $a['url'] ?? null,
                        'shouldOpenUrlInNewTab' => (bool) ($a['shouldOpenUrlInNewTab'] ?? false),
                        'event' => $a['event'] ?? null,
                        'eventData' => $a['eventData'] ?? [],
                        'shouldClose' => (bool) ($a['shouldClose'] ?? false),
                    ], array_filter($n['actions'] ?? [], fn ($a) => is_array($a) && isset($a['label'])))),
                ];
            @endphp
            <div data-kiy-toast="{{ json_encode($payload, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES) }}" wire:key="kiy-toast-{{ $n['id'] }}"></div>
        @endforeach
    </div>

    @if ($broadcastChannel = $this->getBroadcastChannel())
        @script
            <script>
                setUpFilamentBroadcastNotifications({
                    $wire,
                    broadcastChannel: @js($broadcastChannel),
                    event: '.Illuminate\\Notifications\\Events\\BroadcastNotificationCreated',
                    onNotifications: (notifications) =>
                        $wire.handleBroadcastNotifications(notifications),
                })
            </script>
        @endscript
    @endif
</div>
