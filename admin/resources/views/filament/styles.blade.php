{{-- Panel theme (public/css/kiy-admin.css) and the panel's own scripts. --}}
{{-- The scripts are deferred: they run after the page is parsed, in this order, and still before DOMContentLoaded, which is
     when Livewire starts Alpine. So table.js's alpine:init components (kiyReplay, kiyLive), bui.js's buiInsights,
     window.kiyStudio / KiyArt and the navigation listeners all exist before any x-data is evaluated. --}}
<link rel="stylesheet" href="{{ asset('css/kiy-admin.css') }}?v={{ @filemtime(public_path('css/kiy-admin.css')) }}">
{{-- Beautiful UI components (confirmation cards, wizard steps, sidebar glide, insight cards); loaded after the base theme --}}
<link rel="stylesheet" href="{{ asset('css/kiy-bui.css') }}?v={{ @filemtime(public_path('css/kiy-bui.css')) }}">
<script defer src="{{ asset('js/kiy/table.js') }}?v={{ @filemtime(public_path('js/kiy/table.js')) }}"></script>
<script defer src="{{ asset('js/kiy/admin-ui.js') }}?v={{ @filemtime(public_path('js/kiy/admin-ui.js')) }}"></script>
<script defer src="{{ asset('js/kiy/kiy-art.js') }}?v={{ @filemtime(public_path('js/kiy/kiy-art.js')) }}"></script>
<script defer src="{{ asset('js/kiy/studio.js') }}?v={{ @filemtime(public_path('js/kiy/studio.js')) }}"></script>
<script defer src="{{ asset('js/kiy/page-transition.js') }}?v={{ @filemtime(public_path('js/kiy/page-transition.js')) }}"></script>
<script defer src="{{ asset('js/kiy/bui.js') }}?v={{ @filemtime(public_path('js/kiy/bui.js')) }}"></script>
{{-- Sonner toasts for every Filament notification (resources/js/toasts.jsx, built by `npm run build` into public/build; a module script, so deferred) --}}
@vite('resources/js/toasts.jsx')
