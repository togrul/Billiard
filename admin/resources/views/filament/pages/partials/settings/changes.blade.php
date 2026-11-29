{{-- The confirmation's list of what a save changes (ConfigJson::changes). --}}
<div class="kiy-changes">
    <p>Server faylı yoxlayacaq; keçərlidirsə köhnə fayl tarixçəyə düşür və oyun dərhal yeni ayarlara keçir.</p>
    <ul>
        @foreach (array_slice($changes, 0, 14) as $c)
            <li>{{ $c }}</li>
        @endforeach
    </ul>
    @if (count($changes) > 14)
        <p class="kiy-muted">və daha {{ count($changes) - 14 }} dəyişiklik</p>
    @endif
</div>
