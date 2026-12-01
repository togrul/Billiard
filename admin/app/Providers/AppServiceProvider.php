<?php

namespace App\Providers;

use App\Services\KiyApi;
use App\Support\CompactHtml;
use App\Support\RendersCompactHtml;
use Livewire\Livewire;
use Illuminate\Support\ServiceProvider;

class AppServiceProvider extends ServiceProvider
{
    public function register(): void
    {
        // one client per request, so the dashboard widgets share a single /admin/kpis call
        $this->app->scoped(KiyApi::class, fn () => KiyApi::fromConfig());
    }

    public function boot(): void
    {
        // the heavy pages (big settings forms, the catalog table) render without Blade's indentation, first load and updates
        Livewire::listen('render', function ($component) {
            if (! $component instanceof RendersCompactHtml) {
                return null;
            }

            return fn (string $html) => CompactHtml::strip($html);
        });
    }
}
