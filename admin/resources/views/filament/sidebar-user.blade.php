@php($user = filament()->auth()->user())
@if ($user)
    <div class="kiy-sidebar-foot">
        <div class="kiy-sidebar-user">
            <span class="kiy-user-avatar" aria-hidden="true">{{ mb_strtoupper(mb_substr($user->name ?? '?', 0, 1)) }}</span>
            <span class="kiy-user-text">
                <span class="kiy-user-name">{{ $user->name }}</span>
                <span class="kiy-user-email">{{ $user->email }}</span>
            </span>
            <form method="POST" action="{{ filament()->getLogoutUrl() }}">
                @csrf
                <button type="submit" class="kiy-user-logout" title="Çıxış" aria-label="Çıxış">
                    <x-filament::icon icon="heroicon-o-arrow-right-start-on-rectangle" class="h-4 w-4" />
                </button>
            </form>
        </div>
    </div>
@endif
