<?php

namespace Tests\Unit;

use App\Support\ArrayPages;
use PHPUnit\Framework\TestCase;

class ArrayPagesTest extends TestCase
{
    public function test_pages_keep_keys_and_count_the_whole_list(): void
    {
        $rows = [];
        for ($i = 1; $i <= 60; $i++) {
            $rows['r'.$i] = ['n' => $i];
        }

        $first = ArrayPages::page($rows, 1, 25);
        $this->assertSame(60, $first->total());
        $this->assertCount(25, $first->items());
        $this->assertSame('r1', array_key_first($first->items()));

        $last = ArrayPages::page($rows, '3', '25');
        $this->assertCount(10, $last->items());
        $this->assertSame('r51', array_key_first($last->items()));

        $this->assertCount(60, ArrayPages::page($rows, 1, 'all')->items());
        $this->assertCount(0, ArrayPages::page([], 1, 'all')->items());
    }
}
