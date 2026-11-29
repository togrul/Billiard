<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Closure;
use Filament\Actions\Action;
use Filament\Forms\Components\DateTimePicker;
use Filament\Forms\Components\Repeater;
use Filament\Forms\Components\TextInput;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Schema;
use Illuminate\Support\Carbon;
use UnitEnum;

/** Event windows in economy.json (GET / PUT /admin/liveops/events). Times are UTC. */
class LiveOpsEvents extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-calendar-days';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 40;

    protected static ?string $title = 'Tədbir pəncərələri';

    protected static ?string $slug = 'liveops/events';

    public function getSubheading(): ?string
    {
        return 'Tədbir pəncərələri və onların vaxtı.';
    }

    protected string $view = 'filament.pages.liveops-events';

    public ?array $eventsData = [];

    public ?string $now = null;

    public bool $loaded = false;

    /** The server's 400 reason from the last save (e.g. a bundle's event lost its window). */
    public ?string $saveError = null;

    /** Validated windows waiting for the confirmation modal. */
    public ?array $pending = null;

    public function mount(): void
    {
        $this->load();
    }

    public function load(): void
    {
        $this->apiError = null;
        $r = $this->tryKiy(fn ($api) => $api->liveopsEvents());
        $this->loaded = $r !== null;
        $this->now = $r['now'] ?? null;
        $rows = [];
        foreach ($r['events'] ?? [] as $name => $w) {
            $rows[] = ['name' => $name, 'from' => self::toLocal($w['from'] ?? null), 'to' => self::toLocal($w['to'] ?? null)];
        }
        $this->eventsForm->fill(['events' => $rows]);
    }

    public static function toLocal(?string $iso): ?string
    {
        return filled($iso) ? Carbon::parse($iso)->utc()->format('Y-m-d H:i:s') : null;
    }

    public static function toIso(?string $local): string
    {
        return Carbon::parse($local, 'UTC')->utc()->format('Y-m-d\TH:i:s\Z');
    }

    public function eventsForm(Schema $schema): Schema
    {
        return $schema
            ->statePath('eventsData')
            ->components([
                Repeater::make('events')
                    ->label('Tədbirlər')
                    ->hiddenLabel()
                    ->addActionLabel('Tədbir əlavə et')
                    ->reorderable(false)
                    ->columns(3)
                    ->defaultItems(0)
                    ->itemLabel(fn (array $state) => $state['name'] ?? null)
                    ->schema([
                        TextInput::make('name')->label('Ad')->required()->maxLength(64)->distinct()
                            ->regex('/^[a-z0-9_]+$/')
                            ->validationMessages(['regex' => 'Yalnız kiçik latın hərfləri, rəqəm və _ (məsələn novruz_week).', 'distinct' => 'Bu ad təkrarlanır.'])
                            ->helperText('Paketlərin "event" sahəsi bu adla bağlanır.'),
                        DateTimePicker::make('from')->label('Başlayır (UTC)')->required()->seconds(false)->native(false)->timezone('UTC'),
                        DateTimePicker::make('to')->label('Bitir (UTC)')->required()->seconds(false)->native(false)->timezone('UTC')
                            ->rules([fn (Get $get) => function (string $attribute, $value, Closure $fail) use ($get) {
                                if (filled($get('from')) && filled($value) && Carbon::parse($value)->lte(Carbon::parse($get('from')))) {
                                    $fail('Bitmə vaxtı başlamadan sonra olmalıdır.');
                                }
                            }]),
                    ]),
            ]);
    }

    /** Form submit: validate here, then ask in a Filament modal. */
    public function confirmSave(): void
    {
        $state = $this->eventsForm->getState();
        $events = [];
        foreach ($state['events'] ?? [] as $row) {
            $events[trim($row['name'])] = ['from' => self::toIso($row['from']), 'to' => self::toIso($row['to'])];
        }
        $this->pending = $events;
        $this->mountAction('save');
    }

    public function saveAction(): Action
    {
        return Action::make('save')
            ->requiresConfirmation()
            ->modalHeading('Tədbir pəncərələrini saxla')
            ->modalDescription(fn () => count($this->pending ?? []).' tədbir economy.json-a yazılacaq və server dərhal yenidən yükləyəcək.')
            ->modalSubmitActionLabel('Saxla')
            ->action(function () {
                try {
                    $this->kiy()->saveLiveopsEvents($this->pending ?? []);
                } catch (KiyApiException $e) {
                    $this->saveError = $e->serverError ?? $e->getMessage();
                    static::notifyKiyError($e);

                    return;
                }
                $this->saveError = null;
                $this->pending = null;
                Notification::make()->title('Tədbir pəncərələri saxlanıldı')->success()->send();
                $this->load();
            });
    }

    /** Running / upcoming / over, relative to the server's clock. */
    public function statusOf(?string $from, ?string $to): array
    {
        if (blank($from) || blank($to)) {
            return ['—', 'gray'];
        }
        $now = $this->now ? Carbon::parse($this->now) : now();
        $f = Carbon::parse($from, 'UTC');
        $t = Carbon::parse($to, 'UTC');

        return match (true) {
            $now->lt($f) => ['Gələcək', 'info'],
            $now->gte($t) => ['Bitib', 'gray'],
            default => ['Gedir', 'success'],
        };
    }
}
