<?php

// Filament's own az file lacks these lines (they fell back to English); Laravel merges this over it.

return [

    'column_manager' => [
        'position' => 'Yer :position / :count.',
        'position_in_group' => '«:group» qrupunda yer :position / :count.',
        'reordered' => ':column yer :position / :count mövqeyinə köçdü.',
        'reordered_deferred' => ':column yer :position / :count mövqeyinə köçdü. Saxlamaq üçün sütunları tətbiq edin.',
        'reordered_in_group' => ':column «:group» qrupunda yer :position / :count mövqeyinə köçdü.',
        'reordered_in_group_deferred' => ':column «:group» qrupunda yer :position / :count mövqeyinə köçdü. Saxlamaq üçün sütunları tətbiq edin.',
        'actions' => [
            'apply' => ['label' => 'Sütunları tətbiq et'],
            'move_up' => ['label' => ':column yuxarı'],
            'move_down' => ['label' => ':column aşağı'],
            'reorder' => ['label' => 'Sütunu köçür'],
            'reset' => ['label' => 'Sıfırla'],
        ],
    ],

    'columns' => [
        'editable' => [
            'saving' => 'Dəyişiklik saxlanılır...',
            'saved' => 'Dəyişiklik saxlanıldı.',
            'failure' => 'Saxlanması təsdiqlənmədi. Yenidən yoxlamazdan əvvəl səhifəni yeniləyin.',
            'unavailable' => 'Bu qeydi artıq dəyişmək olmur.',
        ],
        'icon' => [
            'boolean' => [
                'true' => 'Bəli',
                'false' => 'Xeyr',
            ],
        ],
        'select' => [
            'loading_message' => 'Yüklənir...',
            'no_options_message' => 'Variant yoxdur.',
            'no_search_results_message' => 'Axtarışa uyğun variant yoxdur.',
            'placeholder' => 'Variant seçin',
            'searching_message' => 'Axtarılır...',
            'search_prompt' => 'Axtarmaq üçün yazın',
        ],
    ],

    'actions' => [
        'reorder_record' => ['label' => ':key qeydini köçür'],
        'move_record_up' => ['label' => ':label yuxarı'],
        'move_record_down' => ['label' => ':label aşağı'],
        'toggle_record_content' => ['label' => ':key qeydini aç/bağla'],
    ],

    'filters' => [
        'select' => [
            'relationship' => [
                'empty_option_label' => 'Yoxdur',
            ],
        ],
    ],

    'loading' => 'Yüklənir...',

    'reordering' => [
        'position' => ':label, yer :position / :count.',
        'moved' => ':label yer :position / :count mövqeyinə köçdü.',
    ],

    'result_count' => '{0} Nəticə yoxdur|[1,*] :count nəticə',

    'default_model_label' => 'qeyd',

];
