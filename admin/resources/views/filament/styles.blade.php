{{-- Panel theme (public/css/kiy-admin.css) and the canvas table viewer script. --}}
<link rel="stylesheet" href="{{ asset('css/kiy-admin.css') }}?v={{ @filemtime(public_path('css/kiy-admin.css')) }}">
<script src="{{ asset('js/kiy/table.js') }}?v={{ @filemtime(public_path('js/kiy/table.js')) }}"></script>
<script defer src="{{ asset('js/kiy/admin-ui.js') }}?v={{ @filemtime(public_path('js/kiy/admin-ui.js')) }}"></script>
<script src="{{ asset('js/kiy/kiy-art.js') }}?v={{ @filemtime(public_path('js/kiy/kiy-art.js')) }}"></script>
<script src="{{ asset('js/kiy/studio.js') }}?v={{ @filemtime(public_path('js/kiy/studio.js')) }}"></script>
<script src="{{ asset('js/kiy/page-transition.js') }}?v={{ @filemtime(public_path('js/kiy/page-transition.js')) }}"></script>
