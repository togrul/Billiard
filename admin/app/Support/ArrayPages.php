<?php

namespace App\Support;

use Illuminate\Pagination\LengthAwarePaginator;

/**
 * Pages an in-memory list for a Filament table that uses ->records(): Filament does not page custom data itself,
 * so without this ->paginated() does nothing and every row (with its action buttons) is rendered on one page.
 */
final class ArrayPages
{
    /** Page sizes offered by these tables. */
    public const OPTIONS = [25, 50, 100, 'all'];

    /** @param array<array-key, mixed> $rows already filtered and sorted; keys are kept (Filament uses them as record keys) */
    public static function page(array $rows, int|string $page, int|string $perPage): LengthAwarePaginator
    {
        $total = count($rows);
        $size = $perPage === 'all' ? max(1, $total) : max(1, (int) $perPage);
        $page = max(1, (int) $page);

        return new LengthAwarePaginator(array_slice($rows, ($page - 1) * $size, $size, preserve_keys: true), $total, $size, $page);
    }
}
