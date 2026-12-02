{{-- Page-only scripts, by name: @include('filament.partials.scripts', ['scripts' => ['table']]) inside a page's @assets block.
     Each is loaded once per browser page (Livewire dedupes @assets), versioned by its file time. --}}
@foreach ($scripts as $s)
    <script src="{{ asset('js/kiy/'.$s.'.js') }}?v={{ @filemtime(public_path('js/kiy/'.$s.'.js')) }}"></script>
@endforeach
