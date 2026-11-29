<?php

namespace App\Services;

use RuntimeException;

/**
 * Anything that went wrong talking to the game server's Admin API, already phrased for the admin.
 * $serverError keeps the raw "error" text of a 400 answer (config validation shows it verbatim).
 */
class KiyApiException extends RuntimeException
{
    public function __construct(
        string $message,
        public readonly ?int $status = null,
        public readonly bool $unreachable = false,
        public readonly ?string $serverError = null,
    ) {
        parent::__construct($message);
    }

    public function isNotFound(): bool
    {
        return $this->status === 404;
    }
}
