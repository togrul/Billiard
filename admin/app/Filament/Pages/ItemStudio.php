<?php

namespace App\Filament\Pages;

use App\Filament\Concerns\CallsKiyApi;
use App\Services\KiyApiException;
use App\Support\CatalogForms;
use App\Support\StudioLooks;
use BackedEnum;
use Closure;
use Filament\Forms\Components\ColorPicker;
use Filament\Forms\Components\FileUpload;
use Filament\Forms\Components\Select;
use Filament\Forms\Components\TagsInput;
use Filament\Forms\Components\Textarea;
use Filament\Forms\Components\TextInput;
use Filament\Forms\Components\Toggle;
use Filament\Forms\Components\ToggleButtons;
use Filament\Notifications\Notification;
use Filament\Pages\Page;
use Filament\Schemas\Components\Grid;
use Filament\Schemas\Components\Section;
use Filament\Schemas\Components\Utilities\Get;
use Filament\Schemas\Components\Utilities\Set;
use Filament\Schemas\Components\Wizard;
use Filament\Schemas\Components\Wizard\Step;
use Filament\Schemas\Schema;
use Illuminate\Support\HtmlString;
use Illuminate\Support\Str;
use Livewire\Attributes\Url;

/**
 * The item studio: making or changing a cosmetic in four plain steps (what, name, look, sale) with a live preview.
 * The look is chosen with named colours and materials, never CSS or file names; the browser (public/js/kiy/kiy-art.js)
 * draws the item from them and sends the game every picture it needs: the store card, the 3D cue's skin, the 16 ball
 * textures, the frame's ring. Anyone can make an item; nothing needs an artist or an app update.
 */
class ItemStudio extends Page
{
    use CallsKiyApi;

    protected static string|BackedEnum|null $navigationIcon = 'heroicon-o-paint-brush';

    protected static bool $shouldRegisterNavigation = false;

    protected static ?string $slug = 'catalog/studio';

    protected string $view = 'filament.pages.item-studio';

    /** The item being changed (null: a new one). */
    #[Url]
    public ?string $item = null;

    public ?array $data = [];

    /** The item as the server had it when the page opened (fields the studio does not show are kept). */
    public array $before = [];

    /** @var array{0: int, 1: int} the item's price when opened (chalk, gold): kept when its sale is left "as it is" */
    public array $beforePrice = [0, 0];

    public bool $loaded = true;

    public function getTitle(): string
    {
        return $this->item ? 'Əşyanı dəyiş' : 'Yeni əşya';
    }

    public function getSubheading(): ?string
    {
        return 'Dörd addım: nədir, adı, görünüşü, satışı. Sağda oyunda necə görünəcəyi canlı göstərilir; şəkilləri studiya özü çəkir.';
    }

    public function mount(): void
    {
        if ($this->item) {
            $got = $this->tryKiy(fn ($api) => $api->catalogItem($this->item));
            if ($got === null) {
                $this->loaded = false;

                return;
            }
            $this->before = $got['item'] ?? [];
            $this->beforePrice = [(int) ($got['chalk'] ?? 0), (int) ($got['gold'] ?? 0)];
            $this->form->fill(StudioLooks::state($got) + StudioLooks::blank());

            return;
        }
        $this->form->fill(['type' => null, 'rarity' => 'rare', 'sale' => 'shop_gold', 'price' => 200, 'limitedOn' => false] + StudioLooks::blank());
    }

    public function schemaOf(): array
    {
        return once(fn () => $this->tryKiy(fn ($api) => $api->catalogSchema(), [], notify: false) ?? []);
    }

    /** @return array<string, string> items of this type, "Name" by id */
    public function itemsOfType(?string $type): array
    {
        $out = [];
        foreach ($this->tryKiy(fn ($api) => $api->catalog()['items'] ?? [], [], notify: false) ?? [] as $it) {
            if (($it['type'] ?? null) === $type) {
                $out[$it['id']] = $it['name'] ?? $it['id'];
            }
        }

        return $out;
    }

    /** "Ortalama qiymət" hint: what items of this rarity cost now. */
    public function priceHint(?string $rarity, string $currency): ?string
    {
        $prices = [];
        foreach ($this->tryKiy(fn ($api) => $api->catalog()['items'] ?? [], [], notify: false) ?? [] as $it) {
            if (($it['rarity'] ?? null) === $rarity && ($it[$currency] ?? 0) > 0) {
                $prices[] = (int) $it[$currency];
            }
        }
        if (! $prices) {
            return null;
        }
        sort($prices);

        return 'Bu nadirlikdə indiki qiymətlər: '.number_format($prices[0]).' – '.number_format(end($prices)).' '.($currency === 'gold' ? 'qızıl' : 'təbaşir');
    }

    /** A starting point: another item's looks (the first of the type when a type is picked). */
    protected function useTemplate(?string $id, Set $set, Get $get): void
    {
        if (! filled($id)) {
            return;
        }
        $got = $this->tryKiy(fn ($api) => $api->catalogItem($id), null, notify: false);
        if (! $got) {
            return;
        }
        $state = StudioLooks::state($got);
        foreach (StudioLooks::LOOK_KEYS as $k) {
            $set($k, $state[$k] ?? null);
        }
        $set('tags', array_values(array_filter($state['tags'] ?? [], fn ($t) => ! str_starts_with($t, 'animated') && ! str_starts_with($t, 'source:'))));
    }

    public function form(Schema $schema): Schema
    {
        $creating = $this->item === null;

        return $schema->statePath('data')->components([
            Wizard::make([
                Step::make('Nədir?')
                    ->icon('heroicon-o-squares-2x2')
                    ->description('Əşyanın növü')
                    ->schema([
                        ToggleButtons::make('type')->hiddenLabel()->required()->live()
                            ->options(StudioLooks::TYPES)->icons(StudioLooks::TYPE_ICONS)->columns(['default' => 2, 'md' => 3, 'xl' => 4])
                            ->disabled(! $creating)->dehydrated()
                            ->afterStateUpdated(function (?string $state, Set $set, Get $get) {
                                $first = array_key_first($this->itemsOfType($state));
                                $set('template', $first);
                                $set('slot', $this->schemaOf()['types'][$state]['slot'] ?? '');
                                $this->useTemplate($first, $set, $get);
                            }),
                        Select::make('template')->label('Hansı əşyaya bənzəsin?')->live()
                            ->helperText('Rəngləri və materialları bu əşyadan götürüb başlayırsınız; sonra istədiyinizi dəyişin.')
                            ->options(fn (Get $get) => $this->itemsOfType($get('type')))
                            ->visible(fn (Get $get) => $creating && filled($get('type')))
                            ->afterStateUpdated(fn (?string $state, Set $set, Get $get) => $this->useTemplate($state, $set, $get)),
                    ]),
                Step::make('Adı')
                    ->icon('heroicon-o-tag')
                    ->description('Ad və nadirlik')
                    ->schema([
                        TextInput::make('name')->label('Adı')->required()->maxLength(40)->live(onBlur: true)
                            ->placeholder('məs. Novruz kiyi')
                            ->helperText(fn (Get $get) => in_array($get('type'), ['emote'], true) ? 'Emosiyanın mətni: matçda balonda bu yazılır.' : null),
                        ToggleButtons::make('rarity')->label('Nadirlik')->required()->inline()->options(CatalogForms::RARITIES)
                            ->colors(['common' => 'gray', 'rare' => 'info', 'epic' => 'primary', 'legendary' => 'warning', 'mythic' => 'danger'])
                            ->icons(['common' => 'heroicon-m-minus', 'rare' => 'heroicon-m-sparkles', 'epic' => 'heroicon-m-star', 'legendary' => 'heroicon-m-fire', 'mythic' => 'heroicon-m-bolt']),
                        Textarea::make('desc')->label('Qısa təsvir (mağaza kartında)')->rows(2)->maxLength(160)
                            ->placeholder('məs. Səməni yaşılı, qızıl uclar. Bayram həftəsinin kiyi.'),
                        Section::make('Başqa dillərdə ad')->description('Boş qalsa oyun ingiliscə adı, o da yoxdursa azərbaycanca adı göstərir.')
                            ->collapsible()->collapsed()->columns(3)->schema([
                                TextInput::make('nameEn')->label('İngiliscə')->maxLength(40),
                                TextInput::make('nameRu')->label('Rusca')->maxLength(40),
                                TextInput::make('nameTr')->label('Türkcə')->maxLength(40),
                            ]),
                    ]),
                Step::make('Görünüşü')
                    ->icon('heroicon-o-swatch')
                    ->description('Rənglər və materiallar')
                    ->schema(fn (Get $get) => StudioLooks::fields($get('type'))),
                Step::make('Satış')
                    ->icon('heroicon-o-shopping-bag')
                    ->description('Necə əldə olunur')
                    ->schema([
                        ToggleButtons::make('sale')->label('Oyunçu bunu necə əldə edir?')->required()->live()
                            ->options(fn () => StudioLooks::saleOptions($this->before))
                            ->icons(StudioLooks::SALE_ICONS + ['keep' => 'heroicon-o-lock-closed'])->columns(['default' => 1, 'md' => 2])
                            ->disableOptionWhen(fn (string $value) => ($this->before['isDefault'] ?? false) && $value !== 'free')
                            ->helperText(fn () => ($this->before['isDefault'] ?? false)
                                ? 'Bu, hər oyunçunun başlanğıc əşyasıdır: yalnız pulsuz qala bilər.' : null),
                        TextInput::make('price')->label(fn (Get $get) => $get('sale') === 'shop_chalk' ? 'Qiymət (təbaşir)' : 'Qiymət (qızıl)')
                            ->integer()->minValue(1)->maxValue(fn (Get $get) => $get('sale') === 'shop_chalk' ? 10_000_000 : 1_000_000)
                            ->required(fn (Get $get) => in_array($get('sale'), ['shop_chalk', 'shop_gold'], true))
                            ->visible(fn (Get $get) => in_array($get('sale'), ['shop_chalk', 'shop_gold'], true))
                            ->helperText(fn (Get $get) => $this->priceHint($get('rarity'), $get('sale') === 'shop_chalk' ? 'chalk' : 'gold')),
                        Grid::make(2)->schema([
                            Toggle::make('limitedOn')->label('Məhdud tiraj (nömrəli)')->live()
                                ->helperText('Hər nüsxənin öz nömrəsi olur (№ 001 / 500); tiraj bitəndə satış bitir.'),
                            TextInput::make('limited')->label('Neçə ədəd?')->integer()->minValue(1)->maxValue(1_000_000)
                                ->required(fn (Get $get) => (bool) $get('limitedOn'))->visible(fn (Get $get) => (bool) $get('limitedOn')),
                        ]),
                        Toggle::make('hidden')->label('Hələ mağazada göstərmə')
                            ->helperText('Hazırlayıb sonra açmaq üçün. Sahibləri olsa, onlar saxlayır və geyinir.'),
                        Section::make('Əlavə (məcburi deyil)')->collapsible()->collapsed()->columns(2)->schema([
                            TextInput::make('id')->label('ID')->disabled(! $creating)->dehydrated()->regex('/^[a-z0-9_]{3,60}$/')
                                ->placeholder('boş qalsa addan yaranır')
                                ->helperText('Kiçik latın hərfi, rəqəm, _. Sonra dəyişmir.'),
                            Select::make('slot')->label('Yer (slot)')
                                ->options(fn (Get $get) => self::pairs($this->schemaOf()['types'][$get('type')]['slots'] ?? []))
                                ->visible(fn (Get $get) => count($this->schemaOf()['types'][$get('type')]['slots'] ?? []) > 1),
                            TagsInput::make('tags')->label('Teqlər')->columnSpanFull()
                                ->helperText('Adətən lazım deyil: nümunə əşyadan gəlir.'),
                            FileUpload::make('ownCard')->label('Öz kart şəklim (studiyanın şəkli əvəzinə)')->disk('local')->directory('kiy-content-upload')
                                ->image()->acceptedFileTypes(['image/png', 'image/jpeg'])->maxSize(4096),
                            // an avatar or decor picture is uploaded in the look step into the same field: a second uploader
                            // bound to it here would push its own empty list back and the picture would never reach the game
                            FileUpload::make('ownArt')->label('Öz əşya şəklim')->disk('local')->directory('kiy-content-upload')
                                ->image()->acceptedFileTypes(['image/png', 'image/jpeg'])->maxSize(4096)
                                ->visible(fn (Get $get) => ! in_array($get('type'), StudioLooks::PICTURE_TYPES, true)),
                        ]),
                    ]),
            ])
                ->skippable(! $creating)
                ->submitAction(new HtmlString(view('filament.pages.partials.studio-submit', ['creating' => $creating])->render())),
        ]);
    }

    /**
     * Step 1 of saving (the browser draws the pictures after): checks the form and writes the item and its price.
     * Returns the item id, or null when the form or the server said no.
     */
    public function saveItem(): ?string
    {
        $data = $this->form->getState();
        $type = (string) ($data['type'] ?? '');
        $id = $this->item ?? $this->newId($type, (string) ($data['id'] ?? ''), (string) $data['name']);
        $item = StudioLooks::itemJson($data, $this->before, $this->schemaOf()['types'][$type]['slot'] ?? '');
        $style = StudioLooks::styleJson($type, $data);
        [$chalk, $gold] = ($data['sale'] ?? '') === 'keep' ? $this->beforePrice : StudioLooks::price($data);
        try {
            $this->kiy()->saveItem($id, $item, $style, $chalk, $gold);
        } catch (KiyApiException $e) {
            static::notifyKiyError($e);

            return null;
        }
        $this->before = $item + ['id' => $id];

        return $id;
    }

    /** Step 2: one picture the browser drew ("data:image/png;base64,…"), sent to the game server's content folder. */
    public function putArt(string $id, string $path, string $dataUrl): bool
    {
        $id = Str::lower($id);
        $safe = preg_quote($id, '/');
        if (! preg_match('/^(DesignArt\/(card-)?'.$safe.'(-mini[0-3])?|CueSkins\/'.$safe.'|Felts\/'.$safe.'|BallSets\/'.$safe.'\/ball_(0\d|1[0-5]))\.(png|jpg)$/', $path)) {
            return false;
        }
        if (! preg_match('/^data:image\/(png|jpeg);base64,(.+)$/', $dataUrl, $m)) {
            return false;
        }
        $bytes = base64_decode($m[2], true);
        if ($bytes === false || strlen($bytes) > 4 * 1024 * 1024) {
            return false;
        }
        try {
            $this->kiy()->putContent($path, $bytes);
        } catch (KiyApiException $e) {
            static::notifyKiyError($e);

            return false;
        }

        return true;
    }

    /** Step 3: the pictures the user brought themselves (they win over the drawn ones), then back to the item. */
    public function finish(string $id, int $pictures): void
    {
        $data = $this->data ?? [];
        $own = ['ownCard' => 'pic_card', 'ownArt' => 'pic_art'];
        $files = [];
        foreach ($own as $field => $as) {
            $v = $data[$field] ?? null;
            $files[$as] = is_array($v) ? (reset($v) ?: null) : $v;
        }
        try {
            $pictures += count(CatalogForms::uploadPictures($this->kiy(), $id, $files));
        } catch (KiyApiException $e) {
            static::notifyKiyError($e);
        }
        Notification::make()->success()
            ->title(($this->item ? 'Yadda saxlandı: ' : 'Yaradıldı: ').($data['name'] ?? $id))
            ->body($pictures.' şəkil serverə göndərildi. Telefonlar onları növbəti açılışda alır; onlayn olanlara kataloq dərhal gedir.')
            ->send();
        $this->redirect(Catalog::getUrl(), navigate: false);
    }

    protected function newId(string $type, string $wanted, string $name): string
    {
        $taken = array_column($this->tryKiy(fn ($api) => $api->catalog()['items'] ?? [], [], notify: false) ?? [], 'id');
        $base = filled($wanted) ? $wanted : StudioLooks::prefix($type).StudioLooks::slug($name);
        $base = substr(preg_replace('/[^a-z0-9_]/', '', $base), 0, 56) ?: StudioLooks::prefix($type).'yeni';
        $id = $base;
        for ($i = 2; in_array($id, $taken, true); $i++) {
            $id = $base.'_'.$i;
        }

        return $id;
    }

    /** @return array<string, string> */
    protected static function pairs(array $values): array
    {
        $values = array_values(array_filter($values, 'filled'));

        return $values ? array_combine($values, $values) : [];
    }
}
