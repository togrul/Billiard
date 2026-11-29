<?php

namespace App\Providers;

use App\Services\KiyApi;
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
        //
    }
}
