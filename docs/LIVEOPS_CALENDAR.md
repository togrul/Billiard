# LiveOps təqvimi: dekabr 2026 – iyun 2027

Təqvim konfiqdədir və özü işləyir: `shared/config/economy.json` → `"events"` (tədbirlər), `catalog.json` (tədbir əşyaları və paketləri, `availability: "event"`), `economy.json` → `"bundlePrices"` (paket qiymətləri). Kod: `server/Kiy.Server/LiveOps.cs`. Yoxlama: `server/Kiy.Server.Tests/LiveOpsCalendarTests.cs`.

## Tədbir nə edir

Hər tədbir bir vaxt pəncərəsidir (`from` daxil, `to` daxil deyil). İstəsən ölkələrə bağlanır. Açıq olduğu müddətdə mövcud sistemlərlə işləyir:

| Sahə | Nə edir |
|---|---|
| `countries` | `["AZ"]`, `["TR"]`, `["AZ","TR"]`. Boşdursa hamı üçündür. |
| Paket (`catalog.json`, `"event": "<id>"`) | Tədbir mağazası. Telefon yalnız açıq tədbirin paketini göstərir. Server də yalnız açıq tədbirin paketini satır. |
| `quests` | Tədbirin hər günü 3 gündəlik tapşırığın ardınca əlavə tapşırıqlar gəlir. Mükafat Təbaşir + XP-dir. Mətn hovuzun öz mətnidir, onsuz da tərcümə olunub. Kartda ulduzların yerinə tədbirin adı görünür. |
| `cupGame` | Bu günlərdə Günün kubokunun oyunu. Yalnız qlobal tədbirdə ola bilər. |
| `cupHour` / `cupMinute` | Günün kubokunun saatı (Bakı vaxtı), məsələn iftardan sonra. Yalnız qlobal tədbirdə ola bilər. |
| `tone` | `festive`, `calm` və ya `quiet`. `quiet` tədbirin yanında eyni oyunçular üçün `festive` tədbir ola bilməz: Ramazan, 20 Yanvar. |
| `name`, `nameEn/Ru/Tr`, `theme` | Telefonda ad, sənəddə mövzu. |

**Oyunçunun ölkəsi.** Əvvəlcə profildəki ölkəyə baxılır (`set_place`). O yoxdursa, telefonun girişdə göndərdiyi təxminə baxılır: əvvəl telefonun regionu, olmasa interfeys dili (az → AZ, tr → TR). Təxmin bazada saxlanmır. Ölkəsi bilinməyən oyunçu yalnız qlobal tədbirləri görür.

**Qaydalar.** Admin saxlayanda və testdə yoxlanır (`LiveOps.CheckCalendar`):
- tədbir ≤ 45 gündür;
- kuboku dəyişən iki tədbir üst-üstə düşmür;
- `quiet` tədbirin yanında `festive` tədbir yoxdur;
- bir oyunçuya eyni anda ən çox 4 tədbir və ən çox 3 tədbir tapşırığı düşür.

Testdə bunlar da yoxlanır:
- 01.12.2026 – 30.06.2027 arasında hər 6 saatda AZ, TR və ölkəsi bilinməyən oyunçu üçün açıq tədbir mağazası var. Buna görə hansı ayda yumşaq buraxılış olsa da, sonrakı 8–12 həftə boş qalmır;
- əşyalar mövcuddur, yalnız öz tədbirinin paketində satılır, hər tədbirin öz id kodu var.

## Təqvim

Vaxtlar ISO formatındadır. AZ və qlobal tədbirlər Bakı vaxtı (+04:00), yalnız TR tədbirləri Türkiyə vaxtı (+03:00) ilə yazılıb. "→" sonrakı tarix daxil deyil.

| Tədbir (id) | Tarix | Ölkə | Ton | Mövzu | Mexanika | Mağaza (paket · qızıl): əşyalar |
|---|---|---|---|---|---|---|
| Qış axşamı (`qis_axsami`) | 01.12 → 22.12.2026 | hamı | sakit | İlk qar, isti lampa işığı | Tapşırıq: 3 matç oyna | `bundle_qa26` · 690: Kamin kiyi, Qar dənəsi stolu, Şaxta çərçivəsi |
| Yeni il (`yeni_il`) | 22.12.2026 → 10.01.2027 | hamı | bayram | Şam yaşılı, qızılı fişəng | Tapşırıqlar: 2 qələbə, 20 daş | `bundle_yi27` · 1190: Şam ağacı kiyi, Gecə yarısı qələbə effekti, 2027 ad lövhəsi |
| Həmrəylik günü (`hemreylik`) | 30.12.2026 → 02.01.2027 | AZ | bayram | 31 Dekabr, üçrəngli bayraq | Mağaza | `bundle_hm26` · 290: Üçrəngli çərçivə, "Bir millət" lövhəsi |
| Qış duelləri (`qis_duelleri`) | 10.01 → 19.01.2027 | hamı | sakit | 9-top həftəsi, buz | Günün kuboku 9-top; tapşırıq: reytinqli qələbə | `bundle_qd27` · 790: Buz stolu, Buz kristalı daşları |
| 20 Yanvar (`huzn_20yanvar`) | 20.01 → 21.01.2027 | AZ | **sakit (quiet)** | Ümumxalq Hüzn Günü | Mexanika yoxdur: bu gün AZ üçün bayram məzmunu, push və endirim olmasın | — |
| Klassik ağac (`klassik_agac`) | 19.01 → 08.02.2027 | hamı | sakit | Qoz, palıd, sakit klub | Tapşırıq: faulsuz qələbə | `bundle_ka27` · 590: Palıd kiyi, Köhnə klub stolu |
| Ramazan axşamları (`ramazan`) | 08.02 → 09.03.2027 | hamı | **sakit (quiet)** | İftar süfrəsi, fənər, gecə göyü, hilal | Günün kuboku **21:30**-da (iftardan sonra), oyun həftə gününə görədir; sakit tapşırıq: 2 matç | `bundle_rm27` · 990: Fənər kiyi, İftar süfrəsi stolu, Hilal çərçivəsi, "Səbirli" lövhəsi |
| Ramazan bayramı (`ramazan_bayrami`) | 09.03 → 12.03.2027 | AZ, TR | bayram | Bayram süfrəsi, zümrüd və qızılı | Tapşırıq: 1 qələbə | `bundle_rb27` · 490: Bayram çərçivəsi, Şəkərbura luza effekti |
| Bahar gəlir (`bahar_gelir`) | 09.03 → 16.03.2027 | hamı | sakit | İlk çiçəklər, bənövşə | Günün kuboku piramida | `bundle_bg27` · 590: Bənövşə kiyi, Çiçək luza effekti |
| Novruz (`novruz_week`) | 16.03 → 29.03.2027 | AZ | bayram | Səməni, tonqal, xonça, nar | Tapşırıqlar: qırışda daş, 25 daş | `bundle_novruz` · 1990 (Nar kiyi, Səməni stolu, Nar daşları, Nar çərçivəsi, Nar dənələri) + `bundle_nv27` · 690: Tonqal çərçivəsi, Xonça lövhəsi |
| Bahar kuboku (`bahar_kuboku`) | 16.03 → 12.04.2027 | hamı | sakit | Təzə yaşıl mahud | Tapşırıq: 2 qələbə | `bundle_bk27` · 790: Çəmən stolu, Bahar daşları |
| Lalə bağı (`lale`) | 12.04 → 03.05.2027 | hamı | bayram | Aprel lalələri | Tapşırıq: bir zərbədə 2 daş | `bundle_ll27` · 690: Lalə kiyi, Ləçək çərçivəsi |
| 23 Nisan (`cocuk_bayrami`) | 20.04 → 26.04.2027 | TR | bayram | Uşaq bayramı, uçurtma rəngləri | Tapşırıq: 3 matç | `bundle_cb27` · 390: Uçurtma daşları, "23 Nisan" lövhəsi |
| Snuker həftəsi (`snuker_heftesi`) | 03.05 → 10.05.2027 | hamı | sakit | Klassik snuker zalı | Günün kuboku snuker; tapşırıq: bir növbədə 4 daş | `bundle_sh27` · 890: Snuker zalı stolu, Ustad kiyi |
| Zümrüd bağ (`zumrud_bag`) | 10.05 → 01.06.2027 | hamı | sakit | May yaşıllığı | Tapşırıq: 2 qələbə | `bundle_zb27` · 790: Sarmaşıq kiyi, Gecə bağı stolu |
| Qurban bayramı (`qurban_bayrami`) | 15.05 → 20.05.2027 | AZ, TR | bayram | Paylaşmaq, bərəkət, ağ və qızılı | Tapşırıq: 2 matç | `bundle_qb27` · 490: Bərəkət çərçivəsi, "Paylaşan" lövhəsi |
| 19 Mayıs (`genclik_19mayis`) | 19.05 → 20.05.2027 | TR | bayram | Gənclik və idman, qırmızı-ağ | Mağaza | `bundle_gs27` · 290: Gençlik çərçivəsi |
| Müstəqillik Günü (`musteqillik_gunu`) | 27.05 → 30.05.2027 | AZ | bayram | 28 May, 1918 | Mağaza | `bundle_mg27` · 290: "1918" lövhəsi + Üçrəngli çərçivə |
| Yay gecəsi (`yay_gecesi`) | 01.06 → 21.06.2027 | hamı | sakit | Terras, neon şəhər | Tapşırıq: 3 qələbə dalbadal | `bundle_yg27` · 1190: Şəhər işığı kiyi, Terras stolu, Ulduz axını qırış izi |
| Xəzər sahili (`xezer_sahili`) | 21.06 → 12.07.2027 | hamı | sakit | Qum, dəniz, gün batımı | Tapşırıq: 25 daş | `bundle_xs27` · 790: Sahil qumu stolu, Dəniz daşları, Dalğa çərçivəsi |

Qlobal xətt (qış axşamı → … → Xəzər sahili) arasız davam edir. Ölkə tədbirləri onun üstünə gəlir.

**Ramazan.** Bütün ay `quiet`-dir. Bu müddətdə heç bir `festive` tədbir başlaya bilməz, server bunu saxlamağa qoymur. Kosmetika sakitdir: tünd göy, fənər kəhrəbası, qızılı hilal. Konfeti, fişəng və "parti" sözü yoxdur. Kubok iftardan sonra, 21:30-da başlayır (Bakı vaxtı). Bakıda fevral-mart iftarı ~18:00–18:40-dadır. İstanbulda ~18:30–19:20-dədir, bu da Bakı vaxtı ilə 19:30–20:20 edir. Push mətnləri də sakit olmalıdır, məsələn "Axşamınız xeyir, kubok 21:30-da".

**Novruz.** Pəncərə Axır çərşənbədən (16 mart) başlayır və rəsmi istirahət günlərini (gözlənilən 20–24 mart) həftə sonu ilə birlikdə əhatə edir. Su, Od və Yel çərşənbələri (23 fevral, 2 və 9 mart) Ramazana düşür. Ona görə onlar üçün ayrıca bayram tədbiri qoyulmayıb.

**Qoyulmayanlar.** 15 İyun (Milli Qurtuluş Günü) və 26 İyun (Silahlı Qüvvələr Günü) rəsmi və hərbi günlərdir, oyun kosmetikası üçün uyğun deyil. 8 Mart TR-də rəsmi bayram deyil, Ramazanın son günü ilə də üst-üstə düşür. 29 Ekim (2027-10-29) və növbəti Yılbaşı bu təqvimdən sonradır. Onları növbəti təqvimə əlavə et: TR, `festive`, qırmızı-ağ.

## Mənbələr

Tarixlər 29.11.2026-da yoxlanıb.

**Azərbaycan**
- Əmək Məcəlləsi, maddə 105 (Nazirlər Kabineti, "Bayramlar"): Yeni il 1–2 yanvar, Novruz 5 gün, Ramazan 2 gün, Qurban 2 gün, Həmrəylik Günü 31 dekabr. Novruz və bayram günlərini hər il icra hakimiyyəti dekabrın sonunadək elan edir. Bayram həftə sonuna düşəndə növbəti iş günü istirahətdir. https://nk.gov.az/en/azerbaycan/bayramlar
- 2027 üçün Nazirlər Kabinetinin qərarı hələ dərc olunmayıb. Əvvəlki illərin qərarlarında Novruz 20–24 mart olub: 2024 (https://nk.gov.az/uploads/doc/docs/65740d18cdce0.pdf), 2026 (https://nk.gov.az/uploads/doc/docs/692e89d45e806.pdf).
- 2027 üzrə ilkin siyahı (rəsmi deyil): Novruz 21–24 mart, Ramazan bayramı 9–10 mart, Qurban bayramı 16–17 may, Həmrəylik 31 dekabr. https://www.officeholidays.com/countries/azerbaijan/2027
- **Edilməli:** dekabrın sonunda nk.gov.az-da 2027 qərarını yoxla. Novruz, Ramazan və Qurban günləri fərqlidirsə, admin paneldə pəncərəni sürüşdür (aşağıya bax). Pəncərələr hər tərəfdən 1–2 gün ehtiyatla qoyulub.

**Türkiyə və Ramazan ayı**
- Diyanet, 2027 dini günləri: Ramazan 8 fevral 2027-də başlayır, Kadir Gecesi 5 mart. Ramazan Bayramı: arife 8 mart, bayram 9–11 mart. Kurban Bayramı: arife 15 may, bayram 16–19 may. https://vakithesaplama.diyanet.gov.tr/icerik.php?icerik=154
- 2429 saylı "Ulusal Bayram ve Genel Tatiller Hakkında Kanun": 23 Nisan, 19 Mayıs, 29 Ekim, Yılbaşı, dini bayramlar. https://www.mevzuat.gov.tr/mevzuatmetin/1.5.2429.pdf
- Azərbaycanda Ramazan ayının başlanğıcını QMİ elan edir. Adətən Diyanetlə eyni gündür, ±1 gün fərq ola bilər. Ramazan pəncərəsi QMİ təqvimi çıxanda yoxlanmalıdır.

## Adminlə idarə

**Tədbiri sürüşdürmək və ya ölkəsini dəyişmək:** Admin → LiveOps → Tədbir pəncərələri.
1. Tədbirin "Başlayır / Bitir" vaxtlarını dəyiş. Vaxtlar UTC-dir: Bakı 00:00 = UTC 20:00 (əvvəlki gün), İstanbul 00:00 = UTC 21:00.
2. "Ölkələr" sahəsinə `AZ, TR` yaz. Boş qalsa, tədbir hamı üçündür.
3. "Saxla"ya bas. Server faylı yoxlayır: pəncərə qaydaları, `quiet`/`festive`, kubok. Hər şey düzdürsə dərhal yenidən yükləyir, köhnə fayl `.history`-də qalır.

Panel yalnız vaxtı və ölkəni dəyişir. Tədbirin adı, mövzusu, tapşırıqları və kuboku olduğu kimi saxlanır. Onlayn telefonlar yeni açıq tədbirləri növbəti girişdə və ya ölkə dəyişəndə alır. Satışı server hər alışda özü yoxlayır.

**Yeni tədbir əlavə etmək:**
1. Admin → LiveOps → Konfiq redaktoru → `economy.json` → `"events"`-ə yeni açar əlavə et. Nümunə üçün `bahar_gelir`-ə bax: `from`, `to`, `name` + tərcümələr, `countries`, `theme`, `tone`, istəsən `quests` / `cupGame` / `cupHour`.
2. Əşyalar: Admin → Kataloq → "Yeni əşya" (Əşya studiyası). Satış üsulu "Yalnız paketin içində" olsun. Id növün prefiksi + tədbir kodu + söz olsun (`cue_xx27_ad`). Teqi `liveops:<tədbir id>` qoy.
3. Paket: Admin → Kataloq → Paketlər. "Mövcudluq" = event, "Tədbir" = tədbirin id-si, qiyməti qızılla.
4. Testi işlət: `make server-test` (`LiveOpsCalendarTests`). Boşluq, üst-üstə düşmə və ya Ramazanda bayram olsa, test göstərəcək.

**Əşyaların şəkilləri.** Bu təqvimin 42 əşyası yalnız studiyanın "görünüş" sahələri ilə yazılıb: rənglər, ağac, naxış, çərçivə halqası, lövhə şrifti. Oyundakı 3D görünüş bu sahələrdən qurulur. Mağaza kartının şəkli, kiy dərisi və daş teksturaları isə əşya studiyada açılıb saxlananda brauzerdə çəkilir. Tədbir başlamazdan əvvəl hər əşya üçün bunu bir dəfə et: Kataloq → əşya → "Redaktə" → "Saxla". Yoxsa kartda yer tutucu görünür.

## Dizaynerin əsl rəsminə layiq əşyalar

Bunlar tədbirin "üz"üdür. Prosedur görünüş işləyir, amma əl ilə çəkilmiş rəsm daha yaxşı olar:
- `cue_rm27_fener`, `table_rm27_iftar`, `frame_rm27_hilal`: Ramazanın əsas dəsti. Fənər naxışı, mahudda incə hilal emblemi, çərçivədə hilal forması.
- `frame_nv27_tonqal`: animasiyalı tonqal alovu (`kiy-animated` üslubunda).
- `cue_yi27_sam` + `victory_yi27_fisheng`: Yeni il. Kiydə şam budağı naxışı, qələbədə özünəməxsus fişəng.
- `table_yg27_terras`: neon terras. Mahudda şəhər siluetinin işıqları.
- `cue_ll27_lale`: lalə naxışı (hazırda yalnız rəng).
- `balls_cb27_ucurtma`: uçurtma naxışlı daşlar.
- `frame_hm26_ucreng`: bayraq rəngləri düzgün ardıcıllıqla, ay-ulduzla. Rəsmi rəmzlərin istifadəsini hüquqi baxımdan yoxla.
