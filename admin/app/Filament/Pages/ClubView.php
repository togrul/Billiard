<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use Filament\Actions\Action;
use Filament\Pages\Page;
use Filament\Panel;
use Illuminate\Contracts\Support\Htmlable;

/** One club with its members (GET /admin/clubs/{id}); remove a member, close the club. */
class ClubView extends Page
{
    use CallsKiyApi;

    protected static ?string $slug = 'clubs/{id}';

    protected static bool $shouldRegisterNavigation = false;

    protected string $view = 'filament.pages.club-view';

    public string $clubId = '';

    public ?array $detail = null;

    public static function getRelativeRouteName(Panel $panel): string
    {
        return 'club';
    }

    public function mount(string $id): void
    {
        $this->clubId = $id;
        $this->load();
    }

    public function load(): void
    {
        $this->apiError = null;
        $this->detail = $this->tryKiy(fn ($api) => $api->club($this->clubId));
    }

    public function getTitle(): string|Htmlable
    {
        return $this->detail['club']['name'] ?? 'Klub';
    }

    public function getSubheading(): ?string
    {
        $c = $this->detail['club'] ?? null;

        return $c ? 'Kod '.($c['code'] ?? '—').' · '.count($this->detail['members'] ?? []).' üzv' : $this->clubId;
    }

    public function getBreadcrumbs(): array
    {
        return [Clubs::getUrl() => 'Klublar', 'Klub'];
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('close')
                ->label('Klubu bağla')
                ->icon('heroicon-o-x-circle')
                ->color('danger')
                ->visible(fn () => $this->detail !== null)
                ->requiresConfirmation()
                ->modalHeading(fn () => 'Klubu bağla: '.($this->detail['club']['name'] ?? ''))
                ->modalDescription('Klub silinir, bütün üzvlər klubsuz qalır. Bu geri qaytarılmır.')
                ->modalSubmitActionLabel('Bağla')
                ->action(function (Action $action) {
                    if ($this->runKiy($action, fn ($api) => $api->closeClub($this->clubId), 'Klub bağlandı.') !== null) {
                        $this->redirect(Clubs::getUrl());
                    }
                }),
        ];
    }

    /** Row action: {{ ($this->removeMemberAction)(['player' => $id, 'name' => $name]) }}. */
    public function removeMemberAction(): Action
    {
        return Action::make('removeMember')
            ->label('Çıxar')
            ->icon('heroicon-o-user-minus')
            ->color('danger')
            ->size('sm')
            ->link()
            ->requiresConfirmation()
            ->modalHeading(fn (array $arguments) => 'Klubdan çıxar: '.($arguments['name'] ?? $arguments['player'] ?? ''))
            ->modalDescription('Sahib çıxarılarsa, sahiblik ən köhnə üzvə keçir; son üzv çıxarsa klub bağlanır.')
            ->modalSubmitActionLabel('Çıxar')
            ->action(function (array $arguments, Action $action) {
                $player = (string) ($arguments['player'] ?? '');
                if ($this->runKiy($action, fn ($api) => $api->removeClubMember($this->clubId, $player), 'Üzv klubdan çıxarıldı.') !== null) {
                    $this->load();
                }
            });
    }
}
