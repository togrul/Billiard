# Tərəqqi: yol, seriya, tapşırıqlar, nailiyyətlər, Pass, turnirlər

Bütün rəqəmlər `shared/config/progression.json`-dadır; server onu oxuyur və hesablayır, telefon yalnız göstərir (Resources-a kopyalanır). Kodda sabit rəqəm yoxdur. Qumar yoxdur: heç bir mükafat təsadüfi deyil, heç nə şansa satılmır, turnirlərə giriş pulsuzdur (ADR 0003).

## Bir matçdan sonra nə olur

`ResultWriter` → `Progress.ApplyMatch` (bir tranzaksiya, açar `match:<otaq>:<oyunçu>`; təkrar gələn nəticə heç nəyi dəyişmir):

1. **Seriya:** reytinqli, məşq və kubok qələbəsi seriyanı 1 artırır; məğlubiyyət, təslim, qaçmaq sıfırlayır; dost oyunu toxunmur.
2. **Təbaşir:** matç mükafatı × seriya çarpanı (3 → ×1.25, 5 → ×1.5, 10 → ×2, 15 → ×2.5, 20 → ×3). Pilləyə tam çatanda bir dəfə Qızıl (5 → 10, 10 → 30, 15 → 50, 20 → 100). Günün ilk qələbəsi +60.
3. **XP:** matç XP-si (qələbə/məğlubiyyət + hər daşa 2) × seriya çarpanı. Həm karyera yoluna, həm mövsümün Pass-ına gedir.
4. **Karyera yolu:** 60 səviyyə, n → n+1 üçün `200 + 40·(n−1)` XP. Hər səviyyə Təbaşir verir; xüsusi səviyyələr Qızıl və ya kataloq əşyası (5 → `cue_gece_abanozu`, 15 → `table_turnir_mavisi`, 20 → `balls_pastel`, 30 → `cue_gece_benovsesi`, 40 → `frame_defne`, 50 → `table_mermer_saray`, 60 → `cue_sahdag_kehrebasi`). Club Pass premium: 5 → `balls_xezer`, 10 → `table_bordo_klub`, 15 → `cue_xezer_dalgasi`, 20 → `cue_nar`. Mərhələlər: Həvəskar (1), Klub oyunçusu (10), Peşəkar (20), Ekspert (30), Elit (40), Əfsanə (50). Artıq sahib olunan əşya Təbaşirə çevrilir.
5. **Gündəlik tapşırıqlar:** hər gün 3 (asan, orta, çətin), oyunçu və tarixdən hash ilə seçilir; Bakı vaxtı ilə gecə yarısı yenilənir. Bitən tapşırıq əl ilə götürülür (Təbaşir + XP).
6. **Qran-pri xalı:** cümə 00:00 – bazar 20:00 açıqdır; hər matç xal verir, ən yaxşı 10 matç sayılır. Bağlananda `GrandPrixPayer` yerləri bir dəfə ödəyir (1: "Qızıl Dövr" kiyi `cue_qizil_dovr`, nömrəli, cəmi 100 ədəd; 2–3: "Qızıl Dövr" stolu `table_qizil_dovr`; hamısına kubok + Qızıl). Bu iki əşya satılmır (`earnOnly`). Nömrəli mükafat alış kimi tiraj sayğacından nömrə alır; tiraj bitibsə və ya əşya artıq varsa, Təbaşirə çevrilir.
7. **Nailiyyətlər:** 11 nailiyyət, hər birinin pillələri var (məs. "Seriya ustası": 3/5/10/20 dalbadal). Pillə açılan kimi ödənilir.

Telefona `progress` mesajı gedir: bütün vəziyyət (`ProgressDto`) + bu matçın hesabatı (`report`).

## Telefonda

- **Nəticə ekranı:** qələbədə konfetti, başlıq yaylanaraq gəlir, şüalar fırlanır; Təbaşir sayılaraq artır, seriya sətri (×çarpan) və XP sətri görünür; yeni səviyyə sətri parıldayır.
- **Bannerlər** (üstdən düşür, ardıcıl): seriya pilləsi, kubok yeri, yeni səviyyə, nailiyyət, bitmiş tapşırıq. Yeni mərhələyə (Elit və s.) çatanda ekran dayanır: böyük daş, mərhələnin adı, mükafat.
- **Səhifələr** (dizaynın üslubunda koddan, `Kit` + `Pages`): Karyera yolu (yuxarı qalxan əyri yol, cari səviyyə nəfəs alır), Nailiyyətlər, Gündəlik tapşırıqlar + seriya pilləkəni, Sürətli kubok (toplanma, cədvəl, yer).
- **Dizayn ekranları:** Lobbi (mövsüm, səviyyə nişanı, kubok, Pass, 2 tapşırıq + taymer), Liqa (reytinq cədvəli, həftəlik dəyişmə), Turnirlər (Qran-pri, kubok), Klub Pass (20 səviyyə, pulsuz/premium, Qızılla açılır), Profil (yol və nailiyyət kartları, kubok sayı).

## Gündəlik giriş bonusu

Günün (Bakı vaxtı) ilk qoşulmasında ödənilir: 100, 150, 200, 250 Təbaşir, 5 Qızıl, 350 Təbaşir, 25 Qızıl. Dalbadal günlər həftəni irəlilədir, 7-ci gündən sonra həftə yenidən başlayır; bir gün buraxılsa 1-ci gündən. Telefonda həftə təqvimi göstərilir (keçən günlər işarəli, bu gün işıqlı). Açar `login:<gün>:<oyunçu>`: eyni gün ikinci dəfə ödənilmir.

## Dillər

Mənbə dil Azərbaycancadır (dizaynlar, kod, konfiq). Tərcümə həmin mətnin özü ilə axtarılır (`Runtime/UI/Loc.cs`, `Resources/Locale/{en,ru,tr}.json`), şablonlar `{0}` daşıyır. İlk açılışda sistem dili seçilir, Ayarlar → Dil dövr edir, ekranlar dərhal yenidən qurulur. Editor həmişə Azərbaycanca açılır (dizayn yoxlaması üçün).

## Sürətli kubok

8 nəfər, pley-off, giriş pulsuz. `cup_join` gözləyən kuboka yazır; dolanda və ya 25 saniyədən sonra boş yerlərə məşq rəqibləri gəlir. İnsanların matçları adi otaqdır (`MatchKind.Cup`, reytinqsiz); iki botun matçı dərhal oynanır. Çıxan oyunçu yerini öyrənir (`cup_end`), mükafat `CupWriter` ilə ödənilir: 1 → 60 Qızıl + kubok, 2 → 25 Qızıl, 3–4 → 300 Təbaşir, 5–8 → 100 Təbaşir.

## Günün kuboku

Hər gün 20:00-da (Bakı vaxtı, `tournaments.dailyCup.hour/minute`) 64 nəfərlik pley-off, giriş pulsuz. `daily_join` növbəti kuboka yazır (bu günün 20:00-ı keçibsə, sabahkına), `daily_leave` yazılışı geri alır. Başlanğıc anında yalnız onlayn olan yazılmışlar oturur (yazılış sırası ilə, 64-dən artığı yer tapmır), boş yerlərə müxtəlif gücdə məşq rəqibləri gəlir. Axın sürətli kubokla eynidir (`cup`, `match_start` + `cup` = raund, `cup_end` + yer), sadəcə 6 raund var. İki botun matçı fizikasız, bot səviyyəsinə görə çəkili təsadüflə dərhal həll olunur (64 yerlik kubokda raundda 31-ə qədər belə cüt olur, kilid altında simulyasiya çox ağırdır). Başqa matçda olan oyunçunun kubok matçı o matç bitəndə başlayır; kubokda qalan oyunçu növbəyə, dost duelinə, sürətli kuboka yazıla bilmir (`in_cup`). Mükafat (`CupWriter`, açar `cup:<kubok>:<oyunçu>`): 1 → 150 Qızıl + "Günün kuboku" kuboku, 2 → 60 Qızıl, 3–4 → 30 Qızıl, 5–8 → 500 Təbaşir, 9–16 → 300, 17–32 → 150, 33–64 → 50. "Kubok qalibi" nailiyyəti yalnız sürətli kuboku sayır. Yazılışlar yaddaşdadır: server yenidən başlasa, itir.

Lokal sınaq üçün: `dotnet run --project server/Kiy.Server -- --Store:AllowFake=true --Game:DailyCupDelaySeconds=30` (kubok ilk yazılışdan 30 saniyə sonra başlayır).

## Canlı izləmə

`live` gedən matçların siyahısını verir (ən çox 10): əvvəl Günün kubokunun finalı, sonra iki insanın matçları ən yüksək reytinqə görə, sonra qalanları. `spectate` ilə izləyici masanı (`spectate_start`), sonra otağın nişan almasını, zərbələrini, vaxt bitməsini, bağlantı vəziyyətini və sonunu (`match_end`: qalib və səbəb, mükafatsız) alır. İzləyicinin göndərdiyi zərbə və nişan heç yerə çatmır. Öz matçında olan izləyə bilmir; öz matçı başlayanda, `spectate_leave` və ya bağlantı kəsiləndə izləmə bitir.

## Liqa bölmələri, dostlar, klublar

- **Bölmələr:** `leaderboard` + `code` = `global` (susmaya görə), `country`, `city` (eyni ölkə və şəhər), `friends` (mən + dostlarım), `club`. Yer və oyunçu sayı bölmənin içində sayılır. Ölkə/şəhər `set_place` ilə yazılır (ISO 3166 iki hərf, şəhər adı kimi təmizlənir, 32 simvola qədər); boş dəyər silir.
- **Dostlar:** dost kodu ilə duel başlayanda iki oyunçu avtomatik dost olur (qarşılıqlı, `friendships`). `friends` ad, reytinq və onlayn olub-olmamağı verir; id və sirr getmir.
- **Klublar:** ad 3–20 simvol, böyük-kiçik hərfə baxmadan unikal; 6 hərflik kodla (dost kodunun əlifbası) qoşulurlar; oyunçu yalnız bir klubda; ən çox 30 üzv (`clubs.maxMembers`). Sahib çıxanda klub ən köhnə üzvə keçir, son üzv çıxanda klub silinir. Hesab silinəndə üzvlük də gedir.

## Klub həftəlik liqası: mükafatlar

Həftə (B.e. 00:00 – B. 23:59 Bakı) bağlananda `ClubWeekCloser` klubları xala görə sıralayır və yerin mükafatını klubun **hər üzvünə** eyni verir (`progression.json clubWeek.prizes`). Yalnız Təbaşir: konfiq yoxlaması qızıl və kubok qəbul etmir (klub üzvü olmaq üçün heç nə ödənmir, qızıl isə alınan valyutadır; kubok fərdi turnirlərindir). Kosmetika mümkündür, amma hələ klub əşyası yoxdur.

| Yer | Təbaşir (hər üzvə) |
|---|---|
| 1 | 500 |
| 2 | 400 |
| 3 | 300 |
| 4–10 | 200 |
| 11–25 | 100 |
| 26+ | yalnız lent sətri |

Necə seçildi (rəqəmlər konfiqdən):
- **Aktiv pulsuz oyunçunun həftəsi ≈ 9 800 Təbaşir:** giriş həftəsi 1 050 (+30 Qızıl); 3 tapşırıq/gün orta 632 → 4 420; gündə 8 reytinqli matç, yarısı qələbə (4·40 + 4·10 + günün ilk qələbəsi 60 = 260) → 1 820; Günün zərbəsi 1 stol orta çətinlikdə (150·1.25) → 1 310; pulsuz Pass 4 950/ay → ~1 240. Seriya, nailiyyət, Həftənin zərbəsi (həll edənə 300), Ruh dueli (gündə ≤ 6 ödəniş, ≤ 120) sayılmır, yəni həftə bundan çoxdur.
- **1-ci yer 500 = bu həftənin ~5%-i:** təxminən bir günün tapşırıqları; arxasınca getməyə dəyər, amma klub mükafatı fərdi oyunu əvəz etmir.
- **Turnirlərin üst yerlərindən aşağıda:** Qran-pri 1–3 əşya + 300/200/100 Qızıl, 4–16 100 Qızıl, 17–100 500 Təbaşir; Günün kuboku 1–4 Qızıl (150/60/30), 5–8 500 Təbaşir; Sürətli kubok 1–2 Qızıl. Klubun 1-ci yeri Təbaşirdə ən aşağı adlı turnir yerinə (500) bərabərdir, heç vaxt üstündə deyil, qızıl isə yoxdur. Həftənin zərbəsinin 1-ci yeri (kubok + `frame_tacli`) də öndədir.
- **Pilləli, sonlu:** 2–3-cü yer 400/300 (podium hissi), 4–10 200 (lövhədə görünən 10 klub), 11–25 100 (Həftənin zərbəsini həll etməkdən az, iştirak üçün). 26-dan aşağı heç nə: çoxlu kiçik klub açıb paylamaq qazanc vermir.
- **İnflyasiya:** ən yaxşı klub 30 × 500 = 15 000 Təbaşir/həftə paylayır; ilk 25 klubun hamısı dolu olsa ~150 000/həftə, yəni ~15 aktiv oyunçunun öz həftəlik qazancı qədər.
- **Bilinən boşluq:** mükafat bağlanma anındakı üzvlərədir, xal gətirib-gətirməməsindən asılı deyil. 30 nəfərlik hədd və kiçik məbləğ bazar axşamı güclü kluba qoşulmanı az cəlbedici edir; lazım olsa, sonra "bu həftə ən azı 1 qələbə" şərti əlavə oluna bilər (üzv başına xal hələ yazılmır).

Yoxlama: `ProgressionTests.Club_week_prizes_are_small_chalk_below_the_tournament_places_and_a_small_share_of_a_free_week` (yalnız Təbaşir, yerlə azalır, son giriş 0; 1-ci yer ≤ Qran-pri 17–100 və Günün kuboku 5–8, Qran-pri 16-cı yer qızıl verir; 1-ci yer ≤ yuxarıdakı pulsuz həftənin 8%-i, həftə təxmini 8 000–14 000 aralığında). Ayrıca balans simulyatoru (GAME_PLAN-dakı 30 günlük test) hələ yoxdur.

## Hələ yoxdur

Avatar çərçivəsi, emosiya, luza effekti kimi kosmetik növlər (Pass-da yalnız Təbaşir, Qızıl və mövcud əşya növləri var). Klubun öz söhbəti və klub turniri. Günün kubokunun yazılışlarını bazada saxlamaq.

## Protokol

Miqrasiya 5: `players.country`, `players.city`, `friendships`, `clubs`, `club_members`. Konfiq: `tournaments.dailyCup` {size, hour, minute, prizes}, `clubs.maxMembers`; `Game:DailyCupDelaySeconds` (0 = söndürülüb).

Yeni `Msg` sahələri: `country`, `city` (string).

Telefondan serverə:
- `daily_join`, `daily_leave` → `daily`
- `live` → `live`
- `spectate` (`code` = otaq id, boş = ən yaxşısı) → `spectate_start` və ya `error` `no_live` / `in_match`
- `spectate_leave` (cavabsız)
- `leaderboard` (`code` = `global` | `country` | `city` | `friends` | `club`) → `leaderboard` (`code` = bölmə) və ya `error` `no_place` / `no_club` / `bad_scope`
- `set_place` (`country`, `city`) → `profile` (səhv ölkədə əvvəl `error` `bad_place`)
- `friends` → `friends`
- `club`, `club_create` (`name`), `club_join` (`code`), `club_leave` → `club` (səhvdə əvvəl `error` `bad_name` / `club_name_taken` / `club_not_found` / `club_full` / `in_club`)
- `queue`, `friend_create`, `friend_join`, `cup_join` Günün kubokunda qalan oyunçuya `error` `in_cup` qaytarır

Serverdən telefona:
- `daily`: `data` = `{registered, players, secondsToStart, running, playing, size, code}` (`players` = növbəti kuboka yazılanlar, `playing` = gedən kubokda hələ varam, `code` = gedən kubokun id-si). Yazılış dəyişəndə bütün yazılmışlara, kubok başlayanda da gedir.
- Günün kuboku üçün `cup` (`items` = adlar cədvəl sırası ilə, `serials` = çıxanların yeri, `turn` = raund, `winner` = 64, `code` = kubok), `match_start` (`cup` = raund), `cup_end` (`rating` = yer, `winner` = ölçü, `code` = kubok). `cup_end`-ə `winner` = ölçü sürətli kubokda da əlavə olunub.
- `live`: `data` = `{rooms: [{id, name0, name1, rating0, rating1, kind, round, spectators}]}`, `kind` = `daily_final` | `cup` | `ranked` | `friend` | `practice`.
- `spectate_start`: `code` = otaq, `name`/`rating`/`cue`/`myBalls` = 0-cı yer, `opponentName`/`opponentRating`/`oppCue`/`oppBalls` = 1-ci yer, `table`/`balls` = qıranın stolu, `cup` = raund, `bot`, `ranked`, `connected`, `deadlineMs`, `you` = -1, masa (`px`, `py`, `on`, `pk`, `turn`, `g0`, `g1`, `ballInHand`, ...).
- İzləyiciyə: `aim` (`by` = yer), `shot`, `timeout`, `opponent_status` (`by` = yer, `connected`), `match_end` (`winner`, `reason`, `you` = -1).
- `friends`: `data` = `{friends: [{name, rating, online, me}]}`.
- `club`: `data` = `{name, code, owner, maxMembers, members: [{name, rating, online, me}]}`; klub yoxdursa `data` = "".
- `profile`: + `country`, `city`.
- `leaderboard` `data`: + `scope`, `label` (ölkə kodu, şəhər və ya klub adı); `myRank`, `players` bölmənin içindədir.
- `progress` (`ProgressDto`): + `daily` (yuxarıdakı kimi), `country`, `city`, `clubName`; `report.label` = "Sürətli kubok" / "Günün kuboku" (`kind` = `cup`).
