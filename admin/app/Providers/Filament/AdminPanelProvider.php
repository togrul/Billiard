<?php

namespace App\Providers\Filament;

use App\Filament\Pages\Dashboard;
use App\Http\Controllers\KiyProxyController;
use Filament\Enums\ThemeMode;
use Filament\FontProviders\LocalFontProvider;
use Filament\Http\Middleware\Authenticate;
use Filament\Http\Middleware\AuthenticateSession;
use Filament\Http\Middleware\DisableBladeIconComponents;
use Filament\Http\Middleware\DispatchServingFilamentEvent;
use Filament\Navigation\NavigationGroup;
use Filament\Panel;
use Filament\PanelProvider;
use Filament\Support\Colors\Color;
use Filament\Support\Enums\Width;
use Filament\View\PanelsRenderHook;
use Illuminate\Cookie\Middleware\AddQueuedCookiesToResponse;
use Illuminate\Cookie\Middleware\EncryptCookies;
use Illuminate\Foundation\Http\Middleware\VerifyCsrfToken;
use Illuminate\Routing\Middleware\SubstituteBindings;
use Illuminate\Session\Middleware\StartSession;
use Illuminate\Support\Facades\Route;
use Illuminate\View\Middleware\ShareErrorsFromSession;

class AdminPanelProvider extends PanelProvider
{
    public function panel(Panel $panel): Panel
    {
        return $panel
            ->default()
            ->id('admin')
            ->path('admin')
            ->login()
            ->brandName('Kiy Admin')
            ->brandLogo(fn () => view('filament.brand'))
            ->topbar(false)
            // SPA navigation: pages swap without a full reload, linked pages prefetch on hover (loader + transition: public/js/kiy/page-transition.js)
            ->spa(hasPrefetching: true)
            ->sidebarWidth('16rem')
            // Beautiful UI Sidebar Nav collapse: 16rem ↔ 52px icon rail (motion in public/css/kiy-bui.css)
            ->sidebarCollapsibleOnDesktop()
            ->collapsedSidebarWidth('3.25rem')
            ->collapsibleNavigationGroups(false)
            ->darkMode(false)
            ->defaultThemeMode(ThemeMode::Light)
            ->font('Satoshi AZ', url: asset('css/kiy-fonts.css').'?v='.@filemtime(public_path('css/kiy-fonts.css')), provider: LocalFontProvider::class)
            ->colors([
                'primary' => Color::hex('#275df5'),
                'gray' => [
                    50 => 'rgb(247, 247, 249)',
                    100 => 'rgb(240, 240, 246)',
                    200 => 'rgb(231, 231, 241)',
                    300 => 'rgb(212, 214, 228)',
                    400 => 'rgb(163, 170, 196)',
                    500 => 'rgb(113, 123, 158)',
                    600 => 'rgb(71, 77, 106)',
                    700 => 'rgb(52, 56, 84)',
                    800 => 'rgb(31, 32, 56)',
                    900 => 'rgb(18, 18, 36)',
                    950 => 'rgb(11, 11, 24)',
                ],
            ])
            ->maxContentWidth(Width::Full)
            ->discoverPages(in: app_path('Filament/Pages'), for: 'App\Filament\Pages')
            ->pages([Dashboard::class])
            ->navigationGroups([
                NavigationGroup::make('Oyun'),
                NavigationGroup::make('Oyunçular'),
                NavigationGroup::make('İqtisadiyyat'),
                NavigationGroup::make('LiveOps'),
                NavigationGroup::make('Rəqabət'),
                NavigationGroup::make('Sistem'),
            ])
            // JSON for the browser-side table views; the Admin API token stays on this side (KiyProxyController)
            ->authenticatedRoutes(function () {
                Route::get('kiy/matches/{id}/replay', [KiyProxyController::class, 'replay'])->name('kiy.replay');
                Route::get('kiy/live/{id}', [KiyProxyController::class, 'live'])->name('kiy.live');
            })
            ->renderHook(PanelsRenderHook::HEAD_END, fn () => view('filament.styles'))
            ->renderHook(PanelsRenderHook::SIDEBAR_FOOTER, fn () => view('filament.sidebar-user'))
            ->middleware([
                EncryptCookies::class,
                AddQueuedCookiesToResponse::class,
                StartSession::class,
                AuthenticateSession::class,
                ShareErrorsFromSession::class,
                VerifyCsrfToken::class,
                SubstituteBindings::class,
                DisableBladeIconComponents::class,
                DispatchServingFilamentEvent::class,
            ])
            ->authMiddleware([
                Authenticate::class,
            ]);
    }
}
