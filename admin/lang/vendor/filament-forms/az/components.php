<?php

// Filament's own az file lacks these lines (they fell back to English); Laravel merges this over it.

return [

    'checkbox_list' => [
        'required_description' => 'Ən azı bir variant seçin.',
    ],

    'color_picker' => [
        'panel_label' => 'Rəng seçimi',
    ],

    'date_time_picker' => [
        'month_select' => ['label' => 'Ay'],
        'year_input' => ['label' => 'İl'],
        'hour_input' => ['label' => 'Saat'],
        'minute_input' => ['label' => 'Dəqiqə'],
        'second_input' => ['label' => 'Saniyə'],
    ],

    'file_upload' => [
        'placeholder' => 'Fayl yüklənməyib',
        'actions' => [
            'download' => ['label' => 'Yüklə'],
            'open' => ['label' => 'Yeni vərəqdə aç'],
        ],
        'editor' => [
            'label' => 'Şəkil redaktoru',
        ],
    ],

    'key_value' => [
        'actions' => [
            'move_down' => ['label' => 'Aşağı köçür'],
            'move_up' => ['label' => 'Yuxarı köçür'],
        ],
        'columns' => [
            'actions' => ['label' => 'Əməliyyatlar'],
            'reorder' => ['label' => 'Sırala'],
        ],
        'reordering' => [
            'row' => 'Sətir',
            'position' => ':label, yer :position / :count',
            'moved' => ':label yer :position / :count mövqeyinə köçdü',
        ],
    ],

    'repeater' => [
        'reordering' => [
            'item' => 'Element',
            'position' => ':label, yer :position / :count',
            'moved' => ':label yer :position / :count mövqeyinə köçdü',
        ],
        'columns' => [
            'actions' => ['label' => 'Əməliyyatlar'],
            'reorder' => ['label' => 'Sırala'],
        ],
    ],

    'select' => [
        'actions' => [
            'clear' => ['label' => 'Seçimi təmizlə'],
            'create_option' => ['label' => 'Yarat'],
            'edit_option' => ['label' => 'Dəyiş'],
            'remove_option' => ['label' => ':label sil'],
        ],
        'error_message' => 'Variantlar yüklənmədi. Yenidən yoxlayın.',
        'no_options_message' => 'Variant yoxdur.',
        'required_description' => 'Bir variant seçin.',
        'search_label' => 'Axtar',
    ],

    'tags_input' => [
        'actions' => [
            'delete' => ['label' => 'Sil'],
        ],
        'tag_added' => 'Əlavə olundu: :tag',
        'tag_removed' => 'Silindi: :tag',
    ],

    'text_input' => [
        'actions' => [
            'copy' => [
                'label' => 'Köçür',
                'message' => 'Köçürüldü',
            ],
        ],
    ],

    'toggle_buttons' => [
        'required_description' => 'Ən azı bir variant seçin.',
    ],

];
