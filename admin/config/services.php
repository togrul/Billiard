<?php

return [

    /*
    |--------------------------------------------------------------------------
    | Third Party Services
    |--------------------------------------------------------------------------
    |
    | This file is for storing the credentials for third party services such
    | as Mailgun, Postmark, AWS and more. This file provides the de facto
    | location for this type of information, allowing packages to have
    | a conventional file to locate the various service credentials.
    |
    */

    'postmark' => [
        'key' => env('POSTMARK_API_KEY'),
    ],

    'resend' => [
        'key' => env('RESEND_API_KEY'),
    ],

    'ses' => [
        'key' => env('AWS_ACCESS_KEY_ID'),
        'secret' => env('AWS_SECRET_ACCESS_KEY'),
        'region' => env('AWS_DEFAULT_REGION', 'us-east-1'),
    ],

    'slack' => [
        'notifications' => [
            'bot_user_oauth_token' => env('SLACK_BOT_USER_OAUTH_TOKEN'),
            'channel' => env('SLACK_BOT_USER_DEFAULT_CHANNEL'),
        ],
    ],

    // The game server's Admin API (server/Kiy.Server/AdminApi.cs). The panel never touches the game database.
    'kiy' => [
        'url' => rtrim(env('KIY_API_URL', 'http://localhost:8787'), '/'),
        'token' => env('KIY_API_TOKEN', ''),
        'timeout' => (int) env('KIY_API_TIMEOUT', 8),
        // the game's built-in item pictures (catalog thumbnails); pictures uploaded to the server win over them
        'art_dir' => env('KIY_ART_DIR', base_path('../client/Assets/_Project/Resources/DesignArt')),
    ],

];
