<?php

namespace App\Services;

use Closure;
use Illuminate\Http\Client\ConnectionException;
use Illuminate\Http\Client\PendingRequest;
use Illuminate\Http\Client\Response;
use Illuminate\Support\Facades\Cache;
use Illuminate\Support\Facades\Http;

/**
 * The panel's only door into the game: the game server's Admin API (docs/ADMIN_API.md).
 * Every call carries "Authorization: Bearer <KIY_API_TOKEN>" and "X-Admin-User: <panel user e-mail>" (the server's audit log);
 * failures become a KiyApiException with an Azerbaijani message. The token never leaves this class (and never reaches a browser).
 */
class KiyApi
{
    /** GET responses already fetched in this request (the dashboard widgets share /admin/kpis). */
    protected array $memo = [];

    /** Server error codes (400 {error}) phrased for the admin. */
    public const ERRORS = [
        'not_enough' => 'Balans kifayət etmir: balans sıfırdan aşağı düşə bilməz.',
        'unknown_item' => 'Belə əşya kataloqda yoxdur.',
        'already_owned' => 'Oyunçuda bu əşya artıq var.',
        'limited_sold_out' => 'Məhdud sayda əşyanın hamısı satılıb (yeni seriya nömrəsi qalmayıb).',
        'default_item' => 'Standart əşyanı silmək və ya satışa çıxarmaq olmaz: o, hər oyunçuya pulsuz verilir.',
        // the Admin API's other fixed 400 answers (server/Kiy.Server/Admin*.cs, Content.cs)
        'one price: chalk or gold (0 = not sold)' => 'Qiymət ya təbaşirlə, ya qızılla olur: biri 0 olmalıdır (0 = satılmır).',
        'events' => 'Tədbirlərin siyahısı göndərilmədi.',
        'json' => 'Fayl boşdur və ya çox böyükdür (ən çoxu 2 MB).',
        'stamp' => 'Tarixçədəki versiyanın vaxt nişanı yanlışdır.',
        'itemId and reason' => 'Əşya və səbəb göstərilməlidir.',
        'name: 2–16 letters' => 'Ad 2–16 hərfdən ibarət olmalıdır.',
        'rating 0–4000 and a reason' => 'Reytinq 0 ilə 4000 arasında olmalı, səbəb də göstərilməlidir.',
        'currency chalk|gold, a non-zero amount and a reason' => 'Valyuta (təbaşir və ya qızıl), sıfırdan fərqli məbləğ və səbəb göstərilməlidir.',
        'status cleared|confirmed' => 'Bayrağın vəziyyəti yalnız «təmizlənib» və ya «təsdiqlənib» ola bilər.',
        'title and body' => 'Başlıq və mətn doldurulmalıdır.',
        'title ≤ 80, body ≤ 300' => 'Başlıq ən çoxu 80, mətn ən çoxu 300 simvol ola bilər.',
        'path' => 'Faylın yolu yanlışdır.',
        'too_big' => 'Şəkil çox böyükdür.',
        'not_an_image' => 'Fayl PNG və ya JPEG şəkli deyil.',
    ];

    /** Fixed 400 answers that carry a detail after the code ("bad window: novruz_week"). */
    public const ERROR_PREFIXES = [
        'bad window: ' => 'Tədbirin vaxtı yanlışdır (ad ən çoxu 40 simvol, bitmə başlamadan sonra olmalıdır): ',
        'bad_replay: ' => 'Təkrar oxunmadı: ',
    ];

    /**
     * @param  Closure(): ?string|null  $adminUser  who is acting (the logged-in panel user's e-mail), sent as X-Admin-User
     */
    public function __construct(
        protected string $url,
        protected string $token,
        protected int $timeout = 8,
        protected ?Closure $adminUser = null,
    ) {}

    public static function fromConfig(): self
    {
        return new self(
            (string) config('services.kiy.url'),
            (string) config('services.kiy.token'),
            (int) config('services.kiy.timeout', 8),
            fn () => auth()->user()?->email,
        );
    }

    // ---------------------------------------------------------------- overview

    public function kpis(int $days = 14): array
    {
        return $this->get('/admin/kpis', ['days' => $days]);
    }

    /** @return array{version: string, startedAt: string, uptimeSeconds: int, schemaVersion: int, dbSizeBytes: int, online: int, rooms: int, queue: int, configDir: string, memoryMb: float|int, push: array, store: array} */
    public function system(): array
    {
        return $this->get('/admin/system');
    }

    /** @param  int  $page  zero-based */
    public function audit(int $page = 0): array
    {
        return $this->get('/admin/audit', ['page' => $page]);
    }

    public function events(int $days = 7): array
    {
        return $this->get('/admin/events', ['days' => $days]);
    }

    /** Crash reports from the phones, grouped by fingerprint (most frequent first). */
    public function crashes(int $days = 7): array
    {
        return $this->get('/admin/crashes', ['days' => $days]);
    }

    // ---------------------------------------------------------------- shared strokes

    public function shares(int $days = 7): array
    {
        return $this->get('/admin/shares', ['days' => $days]);
    }

    /** Pins a shared stroke as the shot of the week (or unpins it). */
    public function featureShare(string $id, bool $featured = true): array
    {
        return $this->post('/admin/shares/'.rawurlencode($id).'/feature', ['featured' => $featured]);
    }

    // ---------------------------------------------------------------- content (art served to phones)

    public function content(): array
    {
        return $this->get('/admin/content');
    }

    /** Uploads one picture to the server's content folder (path like "DesignArt/card-cue_x.png"). */
    public function putContent(string $path, string $bytes): array
    {
        $this->memo = [];
        Cache::forget('kiy-content:'.$path);

        return $this->send(fn (PendingRequest $http) => $http->withBody($bytes, 'application/octet-stream')->put('/admin/content/'.self::contentPath($path)));
    }

    /**
     * A picture the server hands to phones (/content/<path>), or null when it has none. Cached for a minute, "none" too
     * (as ''): the cache does not keep null, so every missing picture used to ask the server again on every request.
     * An unreachable server is not cached.
     */
    public function contentFile(string $path): ?string
    {
        return Cache::remember('kiy-content:'.$path, 60, function () use ($path) {
            try {
                $r = Http::baseUrl($this->url)->timeout(min(4, $this->timeout))->connectTimeout(2)->get('/content/'.self::contentPath($path));
            } catch (ConnectionException) {
                return null;
            }

            return $r->successful() ? $r->body() : '';
        }) ?: null;
    }

    public function deleteContent(string $path): array
    {
        return $this->delete('/admin/content/'.self::contentPath($path));
    }

    protected static function contentPath(string $path): string
    {
        return implode('/', array_map('rawurlencode', explode('/', $path)));
    }

    /** The latest samples (stack, device, version) of one crash group. */
    public function crash(string $fingerprint): array
    {
        return $this->get('/admin/crashes/'.rawurlencode($fingerprint));
    }

    // ---------------------------------------------------------------- players

    /**
     * @param  int  $page  zero-based, 50 per page
     * @param  string|null  $sort  created|rating
     * @param  bool|null  $banned  null = everyone
     */
    public function players(string $q = '', int $page = 0, ?string $sort = null, ?bool $banned = null): array
    {
        $query = ['q' => $q, 'page' => $page];
        if (filled($sort)) {
            $query['sort'] = $sort;
        }
        if ($banned !== null) {
            $query['banned'] = $banned ? 1 : 0;
        }

        return $this->get('/admin/players', $query);
    }

    public function player(string $id): array
    {
        return $this->get('/admin/players/'.self::seg($id));
    }

    /** @return array{balance: int|null} */
    public function grant(string $playerId, string $currency, int $amount, string $reason): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/grant', [
            'currency' => $currency,
            'amount' => $amount,
            'reason' => $reason,
        ]);
    }

    public function ban(string $playerId, string $reason): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/ban', ['reason' => $reason]);
    }

    public function unban(string $playerId): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/unban', []);
    }

    /** Gives a catalog item (limited items get the next serial). */
    public function giveItem(string $playerId, string $itemId, string $reason): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/items', ['itemId' => $itemId, 'reason' => $reason]);
    }

    /** Takes an item away (and unequips it). */
    public function removeItem(string $playerId, string $itemId): array
    {
        return $this->delete('/admin/players/'.self::seg($playerId).'/items/'.self::seg($itemId));
    }

    public function rename(string $playerId, string $name): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/rename', ['name' => $name]);
    }

    public function setRating(string $playerId, int $rating, string $reason): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/rating', ['rating' => $rating, 'reason' => $reason]);
    }

    /** @return array{ok: bool, wasOnline: bool} */
    public function kick(string $playerId): array
    {
        return $this->post('/admin/players/'.self::seg($playerId).'/kick', []);
    }

    // ---------------------------------------------------------------- anti-cheat

    public function flags(string $status = 'open'): array
    {
        return $this->get('/admin/flags', ['status' => $status]);
    }

    /** @param  string  $status  cleared|confirmed */
    public function updateFlag(int|string $id, string $status, string $note = ''): array
    {
        return $this->post('/admin/flags/'.self::seg((string) $id), ['status' => $status, 'note' => $note]);
    }

    // ---------------------------------------------------------------- matches and live

    /** @param  int  $page  zero-based, 50 per page */
    public function matches(string $q = '', ?string $kind = null, int $page = 0, ?string $game = null): array
    {
        $query = ['q' => $q, 'page' => $page];
        if (filled($kind)) {
            $query['kind'] = $kind;
        }
        if (filled($game)) {
            $query['game'] = $game;
        }

        return $this->get('/admin/matches', $query);
    }

    public function match(string $id): array
    {
        return $this->get('/admin/matches/'.self::seg($id));
    }

    /** The whole match re-simulated by the server (frames per stroke); can be large. */
    public function replay(string $id): array
    {
        return $this->get('/admin/matches/'.self::seg($id).'/replay');
    }

    public function live(): array
    {
        return $this->get('/admin/live');
    }

    public function liveRoom(string $roomId): array
    {
        return $this->get('/admin/live/'.self::seg($roomId));
    }

    // ---------------------------------------------------------------- economy

    public function purchases(int $page = 0): array
    {
        return $this->get('/admin/purchases', ['page' => $page]);
    }

    /** @return array{items: list<array>, bundles: list<array>, goldPacks: list<array>, events: array} */
    public function catalog(): array
    {
        return $this->get('/admin/catalog');
    }

    /** One of chalk / gold is 0. */
    public function setPrice(string $itemId, int $chalk, int $gold): array
    {
        return $this->post('/admin/catalog/'.self::seg($itemId).'/price', ['chalk' => $chalk, 'gold' => $gold]);
    }

    /** Per item type: slot, look fields (color | list | word, with values in use) and card style fields. */
    public function catalogSchema(): array
    {
        return $this->get('/admin/catalog/schema');
    }

    /** @return array{item: array, style: array, chalk: int, gold: int} the item exactly as catalog.json has it */
    public function catalogItem(string $id): array
    {
        return $this->get('/admin/catalog/items/'.self::seg($id));
    }

    /** Makes or replaces an item (catalog.json) with its price (economy.json); $style null leaves the card style, [] removes it. */
    public function saveItem(string $id, array $item, ?array $style, int $chalk, int $gold): array
    {
        $payload = ['item' => $item, 'chalk' => $chalk, 'gold' => $gold];
        if ($style !== null) {
            $payload['style'] = $style === [] ? new \stdClass : $style;
        }

        return $this->put('/admin/catalog/items/'.self::seg($id), $payload);
    }

    public function hideItem(string $id, bool $hidden = true): array
    {
        return $this->post('/admin/catalog/items/'.self::seg($id).'/hidden', ['hidden' => $hidden]);
    }

    /** Only an item nobody owns and nothing points at; otherwise the server answers with the reason. */
    public function deleteItem(string $id): array
    {
        return $this->delete('/admin/catalog/items/'.self::seg($id));
    }

    /** @return array{bundle: array, style: array, gold: int, list: int, usd: float} */
    public function catalogBundle(string $id): array
    {
        return $this->get('/admin/catalog/bundles/'.self::seg($id));
    }

    public function saveBundle(string $id, array $bundle, ?array $style, int $gold, int $list, float $usd = 0): array
    {
        $payload = ['bundle' => $bundle, 'gold' => $gold, 'list' => $list, 'usd' => $usd];
        if ($style !== null) {
            $payload['style'] = $style === [] ? new \stdClass : $style;
        }

        return $this->put('/admin/catalog/bundles/'.self::seg($id), $payload);
    }

    public function hideBundle(string $id, bool $hidden = true): array
    {
        return $this->post('/admin/catalog/bundles/'.self::seg($id).'/hidden', ['hidden' => $hidden]);
    }

    public function deleteBundle(string $id): array
    {
        return $this->delete('/admin/catalog/bundles/'.self::seg($id));
    }

    /** @param  int  $page  zero-based, 100 per page */
    public function ledger(?string $playerId = null, ?string $currency = null, int $page = 0): array
    {
        $query = ['page' => $page];
        if (filled($playerId)) {
            $query['playerId'] = trim($playerId);
        }
        if (filled($currency)) {
            $query['currency'] = $currency;
        }

        return $this->get('/admin/ledger', $query);
    }

    // ---------------------------------------------------------------- live-ops

    /** @return array{events: array<string, array{from: string, to: string}>, now: string} */
    public function liveopsEvents(): array
    {
        return $this->get('/admin/liveops/events');
    }

    /** @param  array<string, array{from: string, to: string}>  $events */
    public function saveLiveopsEvents(array $events): array
    {
        return $this->put('/admin/liveops/events', ['events' => $events === [] ? new \stdClass : $events]);
    }

    /** @return array{files: list<array{name: string, modifiedAt: string, size: int}>} */
    public function configFiles(): array
    {
        return $this->get('/admin/config');
    }

    /** @return array{name: string, json: string, modifiedAt: string, history: list<array{stamp: string, size: int}>} */
    public function configFile(string $name): array
    {
        return $this->get('/admin/config/'.self::seg($name));
    }

    /** The file as the server has it right now (not the copy read earlier in this request): a settings page saves onto it. */
    public function configFileNow(string $name): array
    {
        unset($this->memo['/admin/config/'.self::seg($name).'?']);

        return $this->configFile($name);
    }

    /** @param  string  $json  the whole file text */
    public function saveConfigFile(string $name, string $json): array
    {
        return $this->put('/admin/config/'.self::seg($name), ['json' => $json]);
    }

    public function restoreConfigFile(string $name, string $stamp): array
    {
        return $this->post('/admin/config/'.self::seg($name).'/restore', ['stamp' => $stamp]);
    }

    // ---------------------------------------------------------------- competition and social

    /** @param  int  $page  zero-based, 100 per page */
    public function leaderboard(?string $country = null, int $page = 0): array
    {
        $query = ['page' => $page];
        if (filled($country)) {
            $query['country'] = trim($country);
        }

        return $this->get('/admin/leaderboard', $query);
    }

    public function grandPrix(?string $weekend = null): array
    {
        return $this->get('/admin/grandprix', filled($weekend) ? ['weekend' => $weekend] : []);
    }

    public function trophies(int $page = 0): array
    {
        return $this->get('/admin/trophies', ['page' => $page]);
    }

    public function season(): array
    {
        return $this->get('/admin/season');
    }

    public function dailyShot(int $days = 14): array
    {
        return $this->get('/admin/dailyshot', ['days' => $days]);
    }

    /** The weekly trick-shot contest: the week's puzzle, numbers, top solvers and the weeks before (null = this week). */
    public function weeklyShot(?string $week = null): array
    {
        return $this->get('/admin/weeklyshot', array_filter(['week' => $week]));
    }

    /**
     * A contest puzzle without keeping it. $pick: game and one of seed (int), day (Y-m-d: that day's daily puzzle), random (true).
     *
     * @param  array{game: string, seed?: int, day?: string, random?: bool}  $pick
     */
    public function previewWeeklyShot(array $pick): array
    {
        return $this->post('/admin/weeklyshot/preview', $pick);
    }

    /** Makes a puzzle the contest of a week ($pick as for the preview, plus week = its Monday; none = this week). */
    public function setWeeklyShot(array $pick): array
    {
        return $this->put('/admin/weeklyshot', $pick);
    }

    public function clubs(string $q = '', int $page = 0): array
    {
        return $this->get('/admin/clubs', ['q' => $q, 'page' => $page]);
    }

    public function club(string $id): array
    {
        return $this->get('/admin/clubs/'.self::seg($id));
    }

    public function removeClubMember(string $clubId, string $playerId): array
    {
        return $this->delete('/admin/clubs/'.self::seg($clubId).'/members/'.self::seg($playerId));
    }

    public function closeClub(string $clubId): array
    {
        return $this->delete('/admin/clubs/'.self::seg($clubId));
    }

    // ---------------------------------------------------------------- push

    /**
     * @param  array{country?: string, minRating?: int, maxRating?: int, inactiveDays?: int}|null  $segment
     * @return array{sent: int, apple: bool, google: bool}
     */
    public function push(string $title, string $body, ?string $playerId = null, ?array $segment = null): array
    {
        return $this->post('/admin/push', ['title' => $title, 'body' => $body] + self::audience($playerId, $segment));
    }

    /** @return array{players: int, devices: int} */
    public function pushPreview(?string $playerId = null, ?array $segment = null): array
    {
        return $this->post('/admin/push/preview', self::audience($playerId, $segment));
    }

    /** playerId / segment only when given; empty segment fields are dropped. */
    protected static function audience(?string $playerId, ?array $segment): array
    {
        $out = [];
        if (filled($playerId)) {
            $out['playerId'] = trim($playerId);
        }
        $segment = array_filter($segment ?? [], fn ($v) => filled($v));
        if ($segment !== []) {
            $out['segment'] = $segment;
        }

        return $out;
    }

    // ---------------------------------------------------------------- transport

    protected static function seg(string $s): string
    {
        return rawurlencode($s);
    }

    protected function get(string $path, array $query = []): array
    {
        $key = $path.'?'.http_build_query($query);

        return $this->memo[$key] ??= $this->send(fn (PendingRequest $http) => $http->get($path, $query));
    }

    protected function post(string $path, array $payload): array
    {
        $this->memo = [];   // writes change what reads return

        return $this->send(fn (PendingRequest $http) => $http->post($path, $payload === [] ? new \stdClass : $payload));
    }

    protected function put(string $path, array $payload): array
    {
        $this->memo = [];

        return $this->send(fn (PendingRequest $http) => $http->put($path, $payload === [] ? new \stdClass : $payload));
    }

    protected function delete(string $path): array
    {
        $this->memo = [];

        return $this->send(fn (PendingRequest $http) => $http->delete($path));
    }

    protected function send(callable $call): array
    {
        if (strlen($this->token) < 16) {
            throw new KiyApiException('KIY_API_TOKEN təyin edilməyib (ən azı 16 simvol, serverin Admin:Token dəyəri ilə eyni olmalıdır).');
        }

        $http = Http::baseUrl($this->url)
            ->withToken($this->token)
            ->acceptJson()
            ->asJson()
            ->timeout($this->timeout)
            ->connectTimeout(min(3, $this->timeout));

        $user = $this->adminUser ? ($this->adminUser)() : null;
        if (filled($user)) {
            $http = $http->withHeaders(['X-Admin-User' => (string) $user]);
        }

        try {
            /** @var Response $response */
            $response = $call($http);
        } catch (ConnectionException) {
            throw new KiyApiException("Oyun serveri əlçatan deyil ({$this->url}). Serverin işlədiyini yoxlayın.", unreachable: true);
        }

        if ($response->successful()) {
            $json = $response->json();

            return is_array($json) ? $json : [];
        }

        $error = $response->json('error');
        $error = is_string($error) ? $error : null;
        $message = match (true) {
            $response->status() === 401 => 'Admin API tokeni qəbul edilmədi (KIY_API_TOKEN serverin Admin:Token dəyəri ilə eyni deyil, yaxud serverdə token yoxdur).',
            $response->status() === 404 => 'Tapılmadı (serverdə bu ünvan və ya qeyd yoxdur).',
            $error !== null && isset(self::ERRORS[$error]) => self::ERRORS[$error],
            $error !== null && ($prefix = self::errorPrefix($error)) !== null => self::ERROR_PREFIXES[$prefix].substr($error, strlen($prefix)),
            // anything else (a config file the server would not run) is the server's own text, shown as it is
            $response->status() === 400 => 'Yanlış sorğu'.($error ? ": {$error}" : '.'),
            $response->serverError() => "Oyun serverində xəta baş verdi (HTTP {$response->status()}).",
            default => "Gözlənilməz cavab (HTTP {$response->status()}).",
        };

        throw new KiyApiException($message, $response->status(), serverError: $error);
    }

    /** True when the panel has its own Azerbaijani text for this server error (else the server's text is shown as it is). */
    public static function knowsError(?string $error): bool
    {
        return $error !== null && (isset(self::ERRORS[$error]) || self::errorPrefix($error) !== null);
    }

    private static function errorPrefix(string $error): ?string
    {
        foreach (array_keys(self::ERROR_PREFIXES) as $prefix) {
            if (str_starts_with($error, $prefix)) {
                return $prefix;
            }
        }

        return null;
    }
}
