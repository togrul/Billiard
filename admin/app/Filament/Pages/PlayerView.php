<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Support\Fmt;
use Filament\Actions\Action;
use Filament\Actions\ActionGroup;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\Textarea;
use Filament\Forms\Components\TextInput;
use Filament\Pages\Page;
use Filament\Panel;
use Illuminate\Contracts\Support\Htmlable;

/** One player (GET /admin/players/{id}) and every admin action on them; all writes go through confirmation modals. */
class PlayerView extends Page
{
    use CallsKiyApi;

    protected static ?string $slug = 'players/{id}';

    protected static bool $shouldRegisterNavigation = false;

    protected string $view = 'filament.pages.player-view';

    public string $playerId = '';

    /** The whole GET /admin/players/{id} answer (null when it could not be loaded). */
    public ?array $profile = null;

    public static function getRelativeRouteName(Panel $panel): string
    {
        return 'player';
    }

    public function mount(string $id): void
    {
        $this->playerId = $id;
        $this->load();
    }

    public function load(): void
    {
        $this->apiError = null;
        $this->profile = $this->tryKiy(fn ($api) => $api->player($this->playerId));
    }

    public function getTitle(): string|Htmlable
    {
        return $this->profile['player']['name'] ?? 'Oyunçu';
    }

    public function getSubheading(): string|Htmlable|null
    {
        $p = $this->profile['player'] ?? null;

        return $p ? '@'.$p['handle'].' · '.$p['id'] : $this->playerId;
    }

    public function getBreadcrumbs(): array
    {
        return [Players::getUrl() => 'Oyunçular', 'Profil'];
    }

    public function isBanned(): bool
    {
        return filled($this->profile['player']['bannedAt'] ?? null);
    }

    protected function loaded(): bool
    {
        return $this->profile !== null;
    }

    protected function getHeaderActions(): array
    {
        return [
            Action::make('grant')
                ->label('Valyuta ver / al')
                ->icon('heroicon-o-banknotes')
                ->color('primary')
                ->visible(fn () => $this->loaded())
                ->schema([
                    Select::make('currency')->label('Valyuta')->required()->native(false)
                        ->options(['chalk' => 'Təbaşir', 'gold' => 'Qızıl'])->default('chalk'),
                    TextInput::make('amount')->label('Miqdar')->required()->integer()
                        ->minValue(-1_000_000)->maxValue(1_000_000)->notIn(['0'])
                        ->helperText('Mənfi ədəd balansdan çıxır (sıfırdan aşağı düşmür). Ən çox 1 000 000.'),
                    Textarea::make('reason')->label('Səbəb')->required()->maxLength(200)
                        ->helperText('Ledger-də "admin: <səbəb>" kimi yazılır.'),
                ])
                ->requiresConfirmation()
                ->modalHeading('Valyuta əməliyyatı')
                ->modalDescription('Bu əməliyyat oyunçunun balansını dərhal dəyişir və ledger-ə yazılır.')
                ->modalSubmitActionLabel('Təsdiqlə')
                ->action(function (array $data, Action $action) {
                    $this->run($action, fn ($api) => $api->grant($this->playerId, $data['currency'], (int) $data['amount'], trim($data['reason'])),
                        fn ($r) => 'Yeni balans: '.number_format((int) ($r['balance'] ?? 0)).' '.($data['currency'] === 'gold' ? 'qızıl' : 'təbaşir'));
                }),

            Action::make('giveItem')
                ->label('Əşya ver')
                ->icon('heroicon-o-gift')
                ->color('gray')
                ->visible(fn () => $this->loaded())
                ->schema([
                    Select::make('itemId')->label('Kataloq əşyası')->required()->searchable()->native(false)
                        ->options(fn () => $this->catalogOptions())
                        ->helperText('Məhdud sayda əşyada növbəti seriya nömrəsi verilir.'),
                    Textarea::make('reason')->label('Səbəb')->required()->maxLength(200),
                ])
                ->requiresConfirmation()
                ->modalHeading('Əşya ver')
                ->modalDescription('Əşya oyunçunun inventarına dərhal əlavə olunur.')
                ->modalSubmitActionLabel('Ver')
                ->action(function (array $data, Action $action) {
                    $this->run($action, fn ($api) => $api->giveItem($this->playerId, $data['itemId'], trim($data['reason'])),
                        fn () => 'Əşya verildi: '.$data['itemId']);
                }),

            ActionGroup::make([
                Action::make('rename')
                    ->label('Adı dəyiş')
                    ->icon('heroicon-o-pencil-square')
                    ->visible(fn () => $this->loaded())
                    ->fillForm(fn () => ['name' => $this->profile['player']['name'] ?? ''])
                    ->schema([
                        TextInput::make('name')->label('Yeni ad')->required()->minLength(2)->maxLength(16),
                    ])
                    ->requiresConfirmation()
                    ->modalHeading('Oyunçunun adını dəyiş')
                    ->modalDescription('Ad 2–16 simvol olmalıdır. Oyunçu yeni adı növbəti girişdə görəcək.')
                    ->modalSubmitActionLabel('Dəyiş')
                    ->action(function (array $data, Action $action) {
                        $this->run($action, fn ($api) => $api->rename($this->playerId, trim($data['name'])), fn () => 'Ad dəyişdirildi: '.trim($data['name']));
                    }),

                Action::make('setRating')
                    ->label('Reytinqi təyin et')
                    ->icon('heroicon-o-trophy')
                    ->visible(fn () => $this->loaded())
                    ->fillForm(fn () => ['rating' => $this->profile['player']['rating'] ?? 1200])
                    ->schema([
                        TextInput::make('rating')->label('Reytinq')->required()->integer()->minValue(0)->maxValue(4000),
                        Textarea::make('reason')->label('Səbəb')->required()->maxLength(200),
                    ])
                    ->requiresConfirmation()
                    ->modalHeading('Reytinqi təyin et')
                    ->modalDescription('0–4000. Reytinq cədvəli dərhal dəyişir.')
                    ->modalSubmitActionLabel('Təyin et')
                    ->action(function (array $data, Action $action) {
                        $this->run($action, fn ($api) => $api->setRating($this->playerId, (int) $data['rating'], trim($data['reason'])),
                            fn () => 'Yeni reytinq: '.(int) $data['rating']);
                    }),

                Action::make('kick')
                    ->label('Oyundan çıxar')
                    ->icon('heroicon-o-arrow-right-start-on-rectangle')
                    ->color('warning')
                    ->visible(fn () => $this->loaded())
                    ->requiresConfirmation()
                    ->modalHeading('Oyundan çıxar')
                    ->modalDescription('Oyunçunun bağlantısı kəsiləcək (bloklanmır, yenidən daxil ola bilər).')
                    ->modalSubmitActionLabel('Çıxar')
                    ->action(function (Action $action) {
                        $this->run($action, fn ($api) => $api->kick($this->playerId),
                            fn ($r) => ($r['wasOnline'] ?? false) ? 'Oyunçu oyundan çıxarıldı.' : 'Oyunçu onlayn deyildi.');
                    }),
            ])->label('Daha çox')->icon('heroicon-m-ellipsis-vertical')->button()->color('gray'),

            Action::make('ban')
                ->label('Blokla')
                ->icon('heroicon-o-no-symbol')
                ->color('danger')
                ->visible(fn () => $this->loaded() && ! $this->isBanned())
                ->schema([
                    Textarea::make('reason')->label('Səbəb')->required()->maxLength(200),
                ])
                ->requiresConfirmation()
                ->modalHeading('Oyunçunu blokla')
                ->modalDescription('Oyunçu dərhal oyundan çıxarılacaq və yenidən daxil ola bilməyəcək.')
                ->modalSubmitActionLabel('Blokla')
                ->action(function (array $data, Action $action) {
                    $this->run($action, fn ($api) => $api->ban($this->playerId, trim($data['reason'])), fn () => 'Oyunçu bloklandı.');
                }),

            Action::make('unban')
                ->label('Bloku aç')
                ->icon('heroicon-o-lock-open')
                ->color('gray')
                ->visible(fn () => $this->loaded() && $this->isBanned())
                ->requiresConfirmation()
                ->modalHeading('Bloku aç')
                ->modalDescription('Oyunçu yenidən oynaya biləcək.')
                ->modalSubmitActionLabel('Bloku aç')
                ->action(function (Action $action) {
                    $this->run($action, fn ($api) => $api->unban($this->playerId), fn () => 'Blok açıldı.');
                }),
        ];
    }

    /** Row action in the inventory tab: {{ ($this->removeItemAction)(['item' => $id]) }}. */
    public function removeItemAction(): Action
    {
        return Action::make('removeItem')
            ->label('Sil')
            ->icon('heroicon-o-trash')
            ->color('danger')
            ->size('sm')
            ->link()
            ->requiresConfirmation()
            ->modalHeading(fn (array $arguments) => 'Əşyanı sil: '.($arguments['item'] ?? ''))
            ->modalDescription('Əşya inventardan çıxarılır, taxılıbsa çıxarılır. Standart əşyalar silinmir.')
            ->modalSubmitActionLabel('Sil')
            ->action(function (array $arguments, Action $action) {
                $item = (string) ($arguments['item'] ?? '');
                $this->run($action, fn ($api) => $api->removeItem($this->playerId, $item), fn () => 'Əşya silindi: '.$item);
            });
    }

    /** Catalog items the player does not own yet, for the "give item" picker (loaded only when the modal opens). */
    public function catalogOptions(): array
    {
        $items = $this->tryKiy(fn ($api) => $api->catalog()['items'] ?? [], []);
        $owned = array_flip(array_column($this->profile['items'] ?? [], 'item_id'));
        $options = [];
        foreach ($items as $it) {
            if (isset($owned[$it['id']])) {
                continue;
            }
            $sold = ($it['limited'] ?? null) ? ' · '.($it['sold'] ?? 0).'/'.$it['limited'] : '';
            $options[$it['id']] = ($it['name'] ?? $it['id']).' — '.$it['id'].' ('.($it['slot'] ?? '').', '.($it['rarity'] ?? '').$sold.')';
        }

        return $options;
    }

    /** Runs a write, then reloads the profile; errors stay on the page as a notification. */
    protected function run(Action $action, callable $call, \Closure $success): void
    {
        if ($this->runKiy($action, $call, $success) !== null) {
            $this->load();
        }
    }

    /** Matches with pot rate (strokes that potted / all strokes) and average decision time per stroke. */
    public function matchRows(): array
    {
        return array_map(function (array $m) {
            $shots = (int) ($m['shots'] ?? 0);

            return $m + [
                'pot_rate' => $shots > 0 ? round(100 * ($m['pot_shots'] ?? 0) / $shots, 1) : null,
                'avg_decide_s' => $shots > 0 ? round(($m['decide_ms'] ?? 0) / $shots / 1000, 2) : null,
            ];
        }, $this->profile['matches'] ?? []);
    }

    public static function fmt(mixed $at): string
    {
        return Fmt::dt($at);
    }
}
