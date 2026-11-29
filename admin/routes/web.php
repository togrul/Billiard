<?php

use Illuminate\Support\Facades\Route;

Route::redirect('/', '/admin');

/*
 * An item's picture for the panel (catalog thumbnails, the studio): the one uploaded to the game server if there is one,
 * else the game's built-in picture (services.kiy.art_dir). Only for signed-in panel users.
 */
Route::get('/admin/kiy-art/{name}', function (string $name) {
    abort_unless(auth()->check(), 403);
    abort_unless(preg_match('/^(card-)?[a-z0-9_\-]{3,80}$/', $name) === 1, 404);
    $headers = ['Cache-Control' => 'private, max-age=300'];
    $api = app(\App\Services\KiyApi::class);
    foreach (['png' => 'image/png', 'jpg' => 'image/jpeg'] as $ext => $type) {
        $bytes = $api->contentFile("DesignArt/{$name}.{$ext}");
        if ($bytes !== null) {
            return response($bytes, 200, ['Content-Type' => $type] + $headers);
        }
    }
    $dir = (string) config('services.kiy.art_dir');
    // store items' pictures the app does not carry live next to Resources, in RemoteArt (tools/content.py)
    $remote = dirname($dir, 2).'/RemoteArt/'.basename($dir);
    foreach ([$dir, $remote] as $folder) {
        foreach (['png' => 'image/png', 'jpg' => 'image/jpeg'] as $ext => $type) {
            $file = $folder.'/'.$name.'.'.$ext;
            if (is_file($file)) {
                return response()->file($file, ['Content-Type' => $type] + $headers);
            }
        }
    }
    abort(404);
})->middleware('web')->name('kiy.art');
