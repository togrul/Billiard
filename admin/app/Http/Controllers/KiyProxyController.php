<?php

namespace App\Http\Controllers;

use App\Services\KiyApi;
use App\Services\KiyApiException;
use Illuminate\Http\JsonResponse;

/**
 * The browser-side table views (replay viewer, live table) read through here: the panel session authenticates the browser,
 * and this controller calls the Admin API with the token server-side. The token never reaches the page.
 * Registered as authenticated panel routes (AdminPanelProvider), so a guest gets the login redirect / 401.
 */
class KiyProxyController extends Controller
{
    public function replay(KiyApi $api, string $id): JsonResponse
    {
        return $this->answer(fn () => $api->replay($id));
    }

    public function live(KiyApi $api, string $id): JsonResponse
    {
        return $this->answer(fn () => $api->liveRoom($id));
    }

    protected function answer(callable $call): JsonResponse
    {
        try {
            $body = $call();
            $status = 200;
        } catch (KiyApiException $e) {
            // 404 stays 404 (a finished room, a missing match); everything else is the game server's fault from the browser's view
            $status = $e->isNotFound() ? 404 : 502;
            $body = ['error' => $e->getMessage()];
        }

        return response()->json($body, $status)->header('Cache-Control', 'no-store, private');
    }
}
