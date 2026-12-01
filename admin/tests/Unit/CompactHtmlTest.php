<?php

namespace Tests\Unit;

use App\Support\CompactHtml;
use PHPUnit\Framework\TestCase;

class CompactHtmlTest extends TestCase
{
    public function test_indentation_goes_and_a_line_break_stays(): void
    {
        $this->assertSame("<div>\n<span>a</span>\n<span>b</span>\n</div>", CompactHtml::strip("<div>\n    <span>a</span>\n\n        <span>b</span>\n</div>"));
        $this->assertSame('<b>a</b> <b>b</b>', CompactHtml::strip('<b>a</b> <b>b</b>'));
    }

    public function test_pre_textarea_and_script_are_left_alone(): void
    {
        $pre = "<pre class=\"kiy-pre\">{\n    \"a\": 1\n}</pre>";
        $area = "<textarea>\n  line\n    indented</textarea>";
        $script = "<script>\n    const x = `a\n      b`;\n</script>";
        $html = "<div>\n    ".$pre."\n    ".$area."\n    ".$script."\n    <i>x</i>\n</div>";

        $this->assertSame("<div>\n".$pre."\n".$area."\n".$script."\n<i>x</i>\n</div>", CompactHtml::strip($html));
    }
}
