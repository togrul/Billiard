<?php

namespace Tests;

use Illuminate\Foundation\Testing\TestCase as BaseTestCase;

abstract class TestCase extends BaseTestCase
{
    protected function setUp(): void
    {
        parent::setUp();

        // the Sonner island (@vite in filament/styles.blade.php) needs a built manifest; tests don't build the front end
        $this->withoutVite();
    }
}
