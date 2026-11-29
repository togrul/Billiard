<?php

namespace App\Filament\Concerns;

use App\Services\KiyApi;
use App\Services\KiyApiException;
use Filament\Actions\Action;
use Filament\Notifications\Notification;
use Illuminate\Pagination\Paginator;

/**
 * Pages and widgets call the Admin API through here: a failure becomes a red notification
 * (and $apiError for an inline message) instead of a 500 page.
 */
trait CallsKiyApi
{
    public ?string $apiError = null;

    /** HTTP status of the last failed call (404 = not found; null = unreachable / not configured). */
    public ?int $apiStatus = null;

    protected function kiy(): KiyApi
    {
        return app(KiyApi::class);
    }

    /**
     * @template T
     *
     * @param  callable(KiyApi): T  $call
     * @param  T  $fallback
     * @return T
     */
    protected function tryKiy(callable $call, mixed $fallback = null, bool $notify = true): mixed
    {
        try {
            return $call($this->kiy());
        } catch (KiyApiException $e) {
            $this->apiError = $e->getMessage();
            $this->apiStatus = $e->status;
            if ($notify) {
                static::notifyKiyError($e);
            }

            return $fallback;
        }
    }

    public static function notifyKiyError(KiyApiException $e): void
    {
        Notification::make('kiy-api-error')
            ->title($e->unreachable ? 'Oyun serveri əlçatan deyil' : 'Admin API xətası')
            ->body($e->getMessage())
            ->danger()
            ->persistent()
            ->send();
    }

    /**
     * A write from an action: on failure the modal stays open with a red notification; on success a green one.
     *
     * @param  callable(KiyApi): mixed  $call
     * @param  string|\Closure(mixed): string  $success
     */
    protected function runKiy(?Action $action, callable $call, string|\Closure $success): mixed
    {
        try {
            $result = $call($this->kiy());
        } catch (KiyApiException $e) {
            static::notifyKiyError($e);
            $action?->halt();

            return null;
        }
        Notification::make()->title($success instanceof \Closure ? $success($result) : $success)->success()->send();

        return $result ?? [];
    }

    /**
     * The API pages by a fixed size without a total; "more" when a full page came back.
     * (If the server sends more rows than expected, none are cut off.)
     */
    protected static function pageOf(array $rows, int $page, int $size, string|\Closure $key = 'id'): Paginator
    {
        $rows = array_values(array_map(function (array $r, int $i) use ($key, $page) {
            $k = $key instanceof \Closure ? $key($r, $i) : ($r[$key] ?? null);

            return $r + ['__key' => (string) ($k ?? ($page.':'.$i))];
        }, $rows, array_keys($rows)));

        return (new Paginator($rows, max($size, count($rows)), $page))->hasMorePagesWhen(count($rows) >= $size);
    }
}
