<?php

// Filament's own az file lacks these lines (they fell back to English); Laravel merges this over it.

return [

    'skip_to_content' => [
        'label' => 'Məzmuna keç',
    ],

    'actions' => [
        'open_database_notifications' => [
            'label_with_unread_count' => 'Bildirişlər, :count oxunmamış',
        ],
        'theme_switcher' => [
            'label' => 'Tema',
        ],
    ],

    'navigation' => [
        'label' => 'Yan menyu',
    ],

    'topbar' => [
        'label' => 'Yuxarı panel',
    ],

    'tenant_menu' => [
        'search_field' => [
            'label' => 'Axtarış',
            'placeholder' => 'Axtar',
        ],
    ],

];
