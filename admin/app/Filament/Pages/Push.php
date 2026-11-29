<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Forms\Components\Textarea;
use Filament\Forms\Components\TextInput;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Schemas\Components\Fieldset;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Schema;
use UnitEnum;

/**
 * Push notification to one player, a segment or everyone (POST /admin/push).
 * "Kimə gedəcək?" asks POST /admin/push/preview (sends nothing); sending asks for confirmation with that count.
 */
class Push extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-bell-alert';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 42;

    protected static ?string $title = 'Push bildiriş';

    protected static ?string $slug = 'push';

    public function getSubheading(): ?string
    {
        return 'Oyunçulara push bildiriş göndərin.';
    }

    protected string $view = 'filament.pages.push';

    public ?array $pushData = [];

    /** Last answer: {sent, apple, google, target}. */
    public ?array $result = null;

    /** Last preview: {players, reachable, devices}. */
    public ?array $preview = null;

    public function mount(): void
    {
        $this->pushForm->fill();
    }

    public function pushForm(Schema $schema): Schema
    {
        return $schema
            ->statePath('pushData')
            ->components([
                TextInput::make('title')->label('Başlıq')->required()->maxLength(80),
                Textarea::make('body')->label('Mətn')->required()->maxLength(240)->rows(3),
                TextInput::make('playerId')->label('Oyunçu ID (istəyə bağlı)')->maxLength(64)
                    ->helperText('Boş qalsa bildiriş seqmentə, seqment də boşdursa hamıya gedir.')
                    ->live(onBlur: true)->afterStateUpdated(fn () => $this->preview = null),
                Fieldset::make('Seqment (istəyə bağlı)')
                    ->columns(['default' => 2, 'xl' => 4])
                    ->schema([
                        TextInput::make('country')->label('Ölkə')->placeholder('AZ')->maxLength(2)
                            ->live(onBlur: true)->afterStateUpdated(fn () => $this->preview = null),
                        TextInput::make('minRating')->label('Min reytinq')->integer()->minValue(0)->maxValue(4000)
                            ->live(onBlur: true)->afterStateUpdated(fn () => $this->preview = null),
                        TextInput::make('maxRating')->label('Maks reytinq')->integer()->minValue(0)->maxValue(4000)
                            ->rules([fn (Get $get) => function (string $attribute, $value, \Closure $fail) use ($get) {
                                if (filled($value) && filled($get('minRating')) && (int) $value < (int) $get('minRating')) {
                                    $fail('Maks reytinq min reytinqdən kiçik ola bilməz.');
                                }
                            }])
                            ->live(onBlur: true)->afterStateUpdated(fn () => $this->preview = null),
                        TextInput::make('inactiveDays')->label('Ən azı N gün gəlməyib')->integer()->minValue(1)->maxValue(365)
                            ->live(onBlur: true)->afterStateUpdated(fn () => $this->preview = null),
                    ])
                    ->visible(fn (Get $get) => blank($get('playerId'))),
            ]);
    }

    /** @return array{0: ?string, 1: ?array} playerId and segment from the form (segment ignored when a player is given) */
    protected function audience(array $data): array
    {
        $player = filled($data['playerId'] ?? null) ? trim($data['playerId']) : null;
        if ($player !== null) {
            return [$player, null];
        }
        $segment = [];
        if (filled($data['country'] ?? null)) {
            $segment['country'] = strtoupper(trim($data['country']));
        }
        foreach (['minRating', 'maxRating', 'inactiveDays'] as $k) {
            if (filled($data[$k] ?? null)) {
                $segment[$k] = (int) $data[$k];
            }
        }

        return [null, $segment ?: null];
    }

    public function audienceLabel(?array $data = null): string
    {
        [$player, $segment] = $this->audience($data ?? $this->pushData ?? []);
        if ($player) {
            return 'oyunçu '.$player;
        }
        if (! $segment) {
            return 'hamıya';
        }
        $parts = [];
        if (isset($segment['country'])) {
            $parts[] = 'ölkə '.$segment['country'];
        }
        if (isset($segment['minRating']) || isset($segment['maxRating'])) {
            $parts[] = 'reytinq '.($segment['minRating'] ?? 0).'–'.($segment['maxRating'] ?? '∞');
        }
        if (isset($segment['inactiveDays'])) {
            $parts[] = $segment['inactiveDays'].'+ gün gəlməyənlər';
        }

        return 'seqment: '.implode(', ', $parts);
    }

    /** "Kimə gedəcək?": POST /admin/push/preview, sends nothing. */
    public function previewAudience(): void
    {
        [$player, $segment] = $this->audience($this->pushData ?? []);
        try {
            $this->preview = $this->kiy()->pushPreview($player, $segment);
            $this->apiError = null;
        } catch (KiyApiException $e) {
            $this->preview = null;
            $this->apiError = $e->getMessage();
            static::notifyKiyError($e);
        }
    }

    /** Form submit: validate, count the audience, then confirm in a modal. */
    public function confirmSend(): void
    {
        $this->pushForm->getState();
        $this->previewAudience();
        $this->mountAction('sendPush');
    }

    public function sendPushAction(): Action
    {
        return Action::make('sendPush')
            ->requiresConfirmation()
            ->icon('heroicon-o-paper-airplane')
            ->modalHeading('Bildirişi göndər')
            ->modalDescription(fn () => 'Kimə: '.$this->audienceLabel().'. '
                .($this->preview ? number_format($this->preview['players'] ?? 0).' oyunçu, '.number_format($this->preview['devices'] ?? 0).' cihaz. ' : '')
                .'Göndərilən bildirişi geri qaytarmaq olmur.')
            ->modalSubmitActionLabel('Göndər')
            ->action(fn () => $this->send());
    }

    public function send(): void
    {
        $data = $this->pushForm->getState();
        [$player, $segment] = $this->audience($data);
        try {
            $this->result = $this->kiy()->push(trim($data['title']), trim($data['body']), $player, $segment);
            $this->result['target'] = $this->audienceLabel($data);
        } catch (KiyApiException $e) {
            $this->apiError = $e->getMessage();
            static::notifyKiyError($e);

            return;
        }
        $this->apiError = null;
        $this->preview = null;
        Notification::make()->title('Göndərildi: '.($this->result['sent'] ?? 0).' cihaz')->success()->send();
        $this->pushForm->fill();
    }
}
