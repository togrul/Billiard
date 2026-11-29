<?php

// Filament's own az file lacks these lines (they fell back to English); Laravel merges this over it.

return [

    'callout' => [
        'statuses' => [
            'danger' => 'Xəta:',
            'info' => 'Qeyd:',
            'success' => 'Uğurlu:',
            'warning' => 'Diqqət:',
        ],
    ],

    'section' => [
        'actions' => [
            'collapse' => ['label' => 'Bölməni bağla'],
            'expand' => ['label' => 'Bölməni aç'],
        ],
    ],

    'tabs' => [
        'actions' => [
            'more' => ['label' => 'Digər vərəqlər'],
        ],
    ],

    'wizard' => [
        'header' => [
            'step' => [
                'statuses' => [
                    'completed' => 'Tamamlanıb',
                    'upcoming' => 'Tamamlanmayıb',
                ],
            ],
        ],
    ],

];
