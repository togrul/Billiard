<?php

// Filament's own az file lacks these lines (they fell back to English); Laravel merges this over it.

return [

    'actions' => [
        'filter' => ['label' => 'Filtr'],
    ],

    'filter' => [
        'label' => 'Qrafikin məlumatını süz',
    ],

    'filters' => [
        'actions' => [
            'apply' => ['label' => 'Tətbiq et'],
            'reset' => ['label' => 'Sıfırla'],
        ],
    ],

    'empty' => [
        'heading' => 'Göstəriləcək məlumat yoxdur',
    ],

];
