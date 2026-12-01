<?php

namespace App\Filament\Pages;

use App\Support\ArrayPages;
use Illuminate\Pagination\LengthAwarePaginator;
use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Forms\Components\FileUpload;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\TextInput;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Table;
use Illuminate\Support\Facades\Storage;
use UnitEnum;

/**
 * Cosmetic art served to phones (GET/PUT/DELETE /admin/content): a new item's pictures, or a fixed picture, reach
 * every phone at its next start without an app update. Add the item itself in Konfiq redaktoru → catalog.
 */
class Content extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-photo';

    protected static string|UnitEnum|null $navigationGroup = 'LiveOps';

    protected static ?int $navigationSort = 43;

    protected static ?string $title = 'Məzmun (şəkillər)';

    protected static ?string $navigationLabel = 'Məzmun';

    protected static ?string $slug = 'content';

    protected string $view = 'filament.pages.table-page';

    /** Where a picture goes, by what it is (the app's Resources folders). */
    public const FOLDERS = [
        'DesignArt' => 'Əşya şəkli (mağaza, kolleksiya): <id>.png, kart: card-<id>.png',
        'CueSkins' => 'Kiyin dərisi (3D): <id>.png',
        'Felts' => 'Stolun mahudu (3D): <id>.png',
        'Table3D' => 'Stol materialı (ağac, mərmər): <ad>.jpg',
        'BallSets' => 'Daş dəsti: BallSets/<id>/ball_00.png … ball_15.png',
    ];

    public function getSubheading(): ?string
    {
        return 'Telefonlar bu şəkilləri növbəti açılışda yükləyir: yeni əşyalar tətbiqi yeniləmədən görünür. Əşyanın özünü Konfiq redaktorunda catalog-a əlavə edin.';
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (int|string $page, int|string $recordsPerPage): LengthAwarePaginator {
                $files = $this->tryKiy(fn ($api) => $api->content()['files'] ?? [], []);

                return ArrayPages::page(array_map(fn (array $f) => $f + ['__key' => $f['path']], $files), $page, $recordsPerPage);
            })
            ->paginated(ArrayPages::OPTIONS)
            ->defaultPaginationPageOption(25)
            ->columns([
                TextColumn::make('path')->label('Yol')->weight('bold')->copyable()->searchable(),
                TextColumn::make('size')->label('Ölçü')->alignEnd()
                    ->formatStateUsing(fn ($state) => $state >= 1048576 ? round($state / 1048576, 1).' MB' : round($state / 1024).' KB'),
                TextColumn::make('modified')->label('Yüklənib')->dateTime('d.m.Y H:i'),
            ])
            ->headerActions([
                Action::make('upload')
                    ->label('Şəkil yüklə')
                    ->icon('heroicon-o-arrow-up-tray')
                    ->schema([
                        Select::make('folder')->label('Qovluq')->options(array_combine(array_keys(self::FOLDERS), array_keys(self::FOLDERS)))
                            ->helperText(fn (Get $get) => self::FOLDERS[$get('folder')] ?? '')->live()->required(),
                        TextInput::make('set')->label('Daş dəstinin id-si')->visible(fn (Get $get) => $get('folder') === 'BallSets')
                            ->regex('/^[a-z0-9_\-]+$/')->required(fn (Get $get) => $get('folder') === 'BallSets'),
                        TextInput::make('name')->label('Fayl adı (uzantısız)')->required()->regex('/^[a-z0-9_\-]+$/')
                            ->helperText('Kiçik hərf, rəqəm, _ və -; məs. card-cue_novruz'),
                        FileUpload::make('file')->label('Şəkil (PNG və ya JPG, ≤ 4 MB)')->required()
                            ->disk('local')->directory('kiy-content-upload')->acceptedFileTypes(['image/png', 'image/jpeg'])->maxSize(4096),
                    ])
                    ->action(function (array $data, Action $action) {
                        $stored = is_array($data['file']) ? reset($data['file']) : $data['file'];
                        $bytes = Storage::disk('local')->get($stored);
                        $ext = str_starts_with($bytes, "\x89PNG") ? 'png' : 'jpg';
                        $folder = $data['folder'] === 'BallSets' ? 'BallSets/'.$data['set'] : $data['folder'];
                        $path = $folder.'/'.$data['name'].'.'.$ext;
                        try {
                            $this->kiy()->putContent($path, $bytes);
                        } catch (KiyApiException $e) {
                            static::notifyKiyError($e);
                            $action->halt();
                        } finally {
                            Storage::disk('local')->delete($stored);
                        }
                        Notification::make()->title($path.' yükləndi')->success()->send();
                    }),
            ])
            ->recordActions([
                Action::make('delete')
                    ->label('Sil')
                    ->icon('heroicon-o-trash')
                    ->color('danger')
                    ->requiresConfirmation()
                    ->modalHeading(fn (array $record) => $record['path'].' silinsin?')
                    ->modalDescription('Telefonlar yenidən tətbiqin öz şəklini göstərəcək (varsa).')
                    ->action(function (array $record, Action $action) {
                        try {
                            $this->kiy()->deleteContent($record['path']);
                        } catch (KiyApiException $e) {
                            static::notifyKiyError($e);
                            $action->halt();
                        }
                        Notification::make()->title($record['path'].' silindi')->success()->send();
                    }),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Oyun serveri əlçatan deyil' : 'Serverdə əlavə şəkil yoxdur')
            ->emptyStateDescription(fn () => $this->apiError ?: 'Hamısı tətbiqin içindəki şəkillərdir.')
            ->emptyStateIcon('heroicon-o-photo');
    }
}
