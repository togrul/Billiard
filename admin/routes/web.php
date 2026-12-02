<?php

use App\Http\Controllers\KiyArtController;
use Illuminate\Support\Facades\Route;

Route::redirect('/', '/admin');

// an item's picture for the panel (catalog thumbnails with ?w=184): KiyArtController; only for signed-in panel users
Route::get('/admin/kiy-art/{name}', KiyArtController::class)->middleware('web')->name('kiy.art');
