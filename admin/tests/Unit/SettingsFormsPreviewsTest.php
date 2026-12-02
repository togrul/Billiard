<?php

namespace Tests\Unit;

use App\Support\SettingsForms as F;
use Filament\Forms\Components\TextInput;
use Tests\TestCase;

/** Live fields in a long settings form redraw only their previews, never the whole form (2.2 MB per change before). */
class SettingsFormsPreviewsTest extends TestCase
{
    public function test_fields_inside_previews_redraw_only_those_blocks(): void
    {
        $field = F::previews(['streakPreview', 'roadPreview'], fn () => F::amount('xp.win', 'Qələbə'));

        $this->assertSame(['/form.streakPreview', '/form.roadPreview'], $field->getComponentsToPartiallyRenderAfterStateUpdated());
        $this->assertFalse($field->isRenderlessAfterStateUpdated());
    }

    public function test_without_previews_nothing_is_redrawn_and_outside_the_full_render_stays(): void
    {
        $quiet = F::previews([], fn () => F::light(TextInput::make('ghost.hours')->live(onBlur: true)));
        $this->assertTrue($quiet->isRenderlessAfterStateUpdated());

        $outside = F::amount('pass.levels', 'Səviyyə sayı');
        $this->assertSame([], $outside->getComponentsToPartiallyRenderAfterStateUpdated());
        $this->assertFalse($outside->isRenderlessAfterStateUpdated());
    }

    public function test_the_context_ends_with_the_block_even_after_an_error(): void
    {
        try {
            F::previews(['x'], fn () => throw new \RuntimeException('boom'));
        } catch (\RuntimeException) {
        }

        $this->assertSame([], F::amount('a', null)->getComponentsToPartiallyRenderAfterStateUpdated());
    }
}
