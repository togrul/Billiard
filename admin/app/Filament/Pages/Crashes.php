<?php

namespace App\Filament\Pages;

use App\Support\ArrayPages;
use Illuminate\Pagination\LengthAwarePaginator;
use App\Filament\Concerns\CallsKiyApi;
use BackedEnum;
use Filament\Actions\Action;
use Filament\Pages\Page;
use Filament\Tables\Columns\TextColumn;
use Filament\Tables\Concerns\InteractsWithTable;
use Filament\Tables\Contracts\HasTable;
use Filament\Tables\Filters\SelectFilter;
use Filament\Tables\Table;
use Illuminate\Support\HtmlString;
use UnitEnum;

/** Crash reports from the phones, grouped (GET /admin/crashes, /admin/crashes/{fingerprint}). */
class Crashes extends Page implements HasTable
{
    use CallsKiyApi;
    use InteractsWithTable;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-bug-ant';

    protected static string|UnitEnum|null $navigationGroup = 'Sistem';

    protected static ?int $navigationSort = 62;

    protected static ?string $title = 'Çökmələr';

    protected static ?string $navigationLabel = 'Çökmələr';

    protected static ?string $slug = 'crashes';

    protected string $view = 'filament.pages.table-page';

    public const KINDS = [
        'exception' => 'İstisna',
        'error' => 'Xəta',
        'unclean_exit' => 'Gözlənilməz bağlanma',
    ];

    public const DAYS = ['1' => 'Son 1 gün', '7' => 'Son 7 gün', '30' => 'Son 30 gün', '90' => 'Son 90 gün'];

    public function getSubheading(): ?string
    {
        return 'Telefonlardan gələn çökmə hesabatları, eyni səbəbə görə qruplaşdırılıb. "Gözlənilməz bağlanma": oyun ön planda ikən bağlanıb (adətən yaddaş və ya native çökmə).';
    }

    public function table(Table $table): Table
    {
        return $table
            ->records(function (?array $filters, int|string $page, int|string $recordsPerPage): LengthAwarePaginator {
                $days = (int) (($filters['days']['value'] ?? null) ?: 7);
                $rows = $this->tryKiy(fn ($api) => $api->crashes($days)['crashes'] ?? [], []);

                return ArrayPages::page(array_map(fn (array $r) => $r + ['__key' => $r['fingerprint']], $rows), $page, $recordsPerPage);
            })
            ->paginated(ArrayPages::OPTIONS)
            ->defaultPaginationPageOption(25)
            ->filters([
                SelectFilter::make('days')->label('Dövr')->options(self::DAYS)->default('7')->selectablePlaceholder(false),
            ])
            ->columns([
                TextColumn::make('count')->label('Say')->weight('bold')->alignEnd(),
                TextColumn::make('players')->label('Oyunçu')->alignEnd(),
                TextColumn::make('kind')->label('Növ')->badge()
                    ->formatStateUsing(fn (string $state) => self::KINDS[$state] ?? $state)
                    ->color(fn (string $state) => $state === 'unclean_exit' ? 'warning' : 'danger'),
                TextColumn::make('message')->label('Mesaj')->wrap()->limit(160)->placeholder('—'),
                TextColumn::make('versions')->label('Versiya')->placeholder('—'),
                TextColumn::make('platforms')->label('Platforma')->placeholder('—'),
                TextColumn::make('lastSeen')->label('Son dəfə')->dateTime('d.m.Y H:i'),
                TextColumn::make('firstSeen')->label('İlk dəfə')->dateTime('d.m.Y H:i')->toggleable(isToggledHiddenByDefault: true),
            ])
            ->recordActions([
                Action::make('samples')
                    ->label('Nümunələr')
                    ->icon('heroicon-o-document-magnifying-glass')
                    ->modalHeading(fn (array $record) => (self::KINDS[$record['kind']] ?? $record['kind']).' · '.$record['count'].' dəfə')
                    ->modalWidth('5xl')
                    ->modalSubmitAction(false)
                    ->modalCancelActionLabel('Bağla')
                    ->modalContent(fn (array $record) => $this->samples($record['fingerprint'])),
            ])
            ->emptyStateHeading(fn () => $this->apiError ? 'Oyun serveri əlçatan deyil' : 'Çökmə yoxdur')
            ->emptyStateDescription(fn () => $this->apiError)
            ->emptyStateIcon('heroicon-o-check-circle');
    }

    /** The latest reports of one group: where, on what device and version, and the stack. */
    protected function samples(string $fingerprint): HtmlString
    {
        $samples = $this->tryKiy(fn ($api) => $api->crash($fingerprint)['samples'] ?? [], []);
        $html = '';
        foreach ($samples as $s) {
            $meta = array_filter([
                \Illuminate\Support\Carbon::parse($s['at'])->format('d.m.Y H:i'),
                $s['version'] ?? '', $s['platform'] ?? '', $s['device'] ?? '',
                ($s['screen'] ?? '') !== '' ? 'ekran: '.$s['screen'] : '',
            ]);
            $player = ! empty($s['playerId'])
                ? ' · <a class="kiy-link" href="'.e(PlayerView::getUrl(['id' => $s['playerId']])).'">oyunçu</a>' : '';
            $html .= '<div class="kiy-crash">'
                .'<div class="kiy-crash-meta">'.e(implode(' · ', $meta)).$player.'</div>'
                .'<div class="kiy-crash-msg">'.e($s['message'] ?: '—').'</div>'
                .(($s['stack'] ?? '') !== '' ? '<pre class="kiy-crash-stack">'.e($s['stack']).'</pre>' : '')
                .'</div>';
        }

        return new HtmlString($html !== '' ? $html : '<p>Nümunə yoxdur.</p>');
    }
}
