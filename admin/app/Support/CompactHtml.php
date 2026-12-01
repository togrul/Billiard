<?php

namespace App\Support;

/**
 * Drops the indentation Blade leaves in front of every line. Filament's views are deeply nested, so on a page with a big
 * form or table the indentation alone was over a third of the HTML (and of every Livewire update, which sends the whole
 * component again). A line break is kept wherever there was whitespace, so the page renders the same: the browser shows
 * a run of spaces and a single line break alike. <pre>, <textarea> and <script> are left exactly as they are.
 *
 * Applied to the Livewire components that implement {@see RendersCompactHtml} (AppServiceProvider).
 */
final class CompactHtml
{
    public static function strip(string $html): string
    {
        $parts = preg_split('#(<(pre|textarea|script)\b.*?</\2\s*>)#is', $html, -1, PREG_SPLIT_DELIM_CAPTURE);
        if ($parts === false) {
            return $html;
        }

        $out = '';
        // preg_split with two groups gives: text, whole protected block, its tag name, text, ...
        for ($i = 0, $n = count($parts); $i < $n; $i += 3) {
            $out .= preg_replace('/\n\s+/', "\n", $parts[$i]) ?? $parts[$i];
            if (isset($parts[$i + 1])) {
                $out .= $parts[$i + 1];
            }
        }

        return $out;
    }
}
