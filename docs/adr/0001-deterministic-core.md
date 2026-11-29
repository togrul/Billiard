# ADR 0001: Tam ədədli, deterministik oyun nüvəsi

**Qərar.** Bütün fizika və qaydalar `core/Kiy.Core`-dadır (netstandard2.1, C# 9). Float/double, `System.Random`, `DateTime`, UnityEngine istifadə olunmur; ədədlər Q31.32 fixed-point-dir (`Fx`).

**Niyə.** Server (x64, .NET 8) və telefonlar (ARM64, IL2CPP) eyni zərbə üçün bit-bit eyni nəticə verməlidir. Bu sayədə müştəri yalnız zərbə parametrlərini göndərir, nəticəni server hesablayır, müştəri isə eyni hesabı yerli canlandırır. Float ilə bu zəmanət yoxdur.

**Nəticələr.**
- Core qovluğu həm .NET layihəsi, həm də Unity yerli paketidir (`com.kiy.core`); kod bir dəfə yazılır.
- `shared/golden/shots.txt` etalonları .NET testlərində, Unity EditMode testlərində və cihazda açılışda yoxlanır.
- Fizikada istənilən dəyişiklik qayda dəyişikliyidir: `make golden` ilə etalonlar şüurlu şəkildə yenilənir.
- Ekran üçün float-a çevirmə (`ToFloat`) yalnız görüntüdədir, simulyasiyaya qayıtmır.
