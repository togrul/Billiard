<?php

namespace App\Http\Controllers;

use App\Services\KiyApi;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Cache;
use Symfony\Component\HttpFoundation\Response;

/**
 * An item's picture for the panel (catalog thumbnails): the one uploaded to the game server if there is one, else the
 * game's built-in picture (services.kiy.art_dir). Only for signed-in panel users.
 *
 * ?w=<width> asks for a small WebP made from it (the catalog shows 92 × 44 px). The full card PNGs are ~60 KB each, so a
 * catalog page loaded over a megabyte of pictures; the thumbnails are a few KB and are kept in the cache per picture.
 */
class KiyArtController extends Controller
{
    /** Thumbnail widths the panel asks for (2× the displayed size); anything else gets the full picture. */
    public const WIDTHS = [184];

    /** Thumbnail height per width: the catalog's 92 × 44 cell, doubled. */
    private const HEIGHTS = [184 => 88];

    private const HEADERS = ['Cache-Control' => 'private, max-age=300'];

    public function __invoke(Request $request, KiyApi $api, string $name): Response
    {
        abort_unless(auth()->check(), 403);
        abort_unless(preg_match('/^(card-)?[a-z0-9_\-]{3,80}$/', $name) === 1, 404);

        $width = (int) $request->query('w');
        if (in_array($width, self::WIDTHS, true)) {
            $thumb = $this->thumbnail($api, $name, $width);
            abort_if($thumb === null, 404);
            if ($thumb !== '') {
                return response($thumb, 200, ['Content-Type' => 'image/webp'] + self::HEADERS);
            }
            // a picture GD cannot read: sent full size below
        }

        foreach (['png' => 'image/png', 'jpg' => 'image/jpeg'] as $ext => $type) {
            $bytes = $api->contentFile("DesignArt/{$name}.{$ext}");
            if ($bytes !== null) {
                return response($bytes, 200, ['Content-Type' => $type] + self::HEADERS);
            }
        }
        $file = self::builtIn($name);
        abort_if($file === null, 404);

        return response()->file($file, ['Content-Type' => str_ends_with($file, '.png') ? 'image/png' : 'image/jpeg'] + self::HEADERS);
    }

    /** The picture's bytes: uploaded to the server first, else the game's own file. */
    protected function source(KiyApi $api, string $name): ?string
    {
        foreach (['png', 'jpg'] as $ext) {
            $bytes = $api->contentFile("DesignArt/{$name}.{$ext}");
            if ($bytes !== null) {
                return $bytes;
            }
        }
        $file = self::builtIn($name);

        return $file !== null ? (string) file_get_contents($file) : null;
    }

    /**
     * A WebP that covers width × height, cached by the source's hash (a new upload makes a new one).
     * Null: no picture at all; '': a picture GD cannot read.
     */
    protected function thumbnail(KiyApi $api, string $name, int $width): ?string
    {
        $source = $this->source($api, $name);
        if ($source === null) {
            return null;
        }

        return (string) Cache::remember('kiy-thumb:'.$width.':'.md5($source), now()->addDays(7), fn () => self::resize($source, $width, self::HEIGHTS[$width]));
    }

    /** Scales the picture down to cover width × height (the cell crops it with object-fit: cover); keeps transparency. */
    public static function resize(string $bytes, int $width, int $height): string
    {
        $src = @imagecreatefromstring($bytes);
        if ($src === false) {
            return '';
        }
        $w = imagesx($src);
        $h = imagesy($src);
        $scale = min(1.0, max($width / $w, $height / $h));
        $tw = max(1, (int) round($w * $scale));
        $th = max(1, (int) round($h * $scale));
        $dst = imagecreatetruecolor($tw, $th);
        imagealphablending($dst, false);
        imagesavealpha($dst, true);
        imagefill($dst, 0, 0, imagecolorallocatealpha($dst, 0, 0, 0, 127));
        imagecopyresampled($dst, $src, 0, 0, 0, 0, $tw, $th, $w, $h);
        ob_start();
        imagewebp($dst, null, 82);

        return (string) ob_get_clean();
    }

    /** The game's built-in picture (Resources/DesignArt, or RemoteArt for store items the app does not carry). */
    protected static function builtIn(string $name): ?string
    {
        $dir = (string) config('services.kiy.art_dir');
        $remote = dirname($dir, 2).'/RemoteArt/'.basename($dir);
        foreach ([$dir, $remote] as $folder) {
            foreach (['png', 'jpg'] as $ext) {
                $file = $folder.'/'.$name.'.'.$ext;
                if (is_file($file)) {
                    return $file;
                }
            }
        }

        return null;
    }
}
