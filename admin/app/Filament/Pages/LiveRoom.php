<?php

namespace App\Filament\Pages;

use Filament\Pages\Page;
use Filament\Panel;

/** One room live: the browser polls the panel's live proxy (~1 s) and draws the table with the replay renderer. */
class LiveRoom extends Page
{
    protected static ?string $slug = 'live/{id}';

    protected static bool $shouldRegisterNavigation = false;

    protected static ?string $title = 'Canlı masa';

    protected string $view = 'filament.pages.live-room';

    public string $roomId = '';

    public static function getRelativeRouteName(Panel $panel): string
    {
        return 'live-room';
    }

    public function mount(string $id): void
    {
        $this->roomId = $id;
    }

    public function getSubheading(): ?string
    {
        return 'Otaq '.$this->roomId;
    }

    public function getBreadcrumbs(): array
    {
        return [Live::getUrl() => 'Canlı', 'Masa'];
    }

    public function liveUrl(): string
    {
        return route('filament.admin.kiy.live', ['id' => $this->roomId], absolute: false);
    }
}
