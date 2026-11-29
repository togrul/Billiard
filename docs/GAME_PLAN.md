# Bilyard oyunu: tam məhsul və texniki plan (Android + iOS)

İşçi ad: **"Kiy"** (dəyişdirilə bilər). Qovluq: `Desktop/projects/bilyard` (ayrıca git reposu).

## 1. Kontekst

Məqsəd: şaquli ekranlı, çox estetik, real vaxtlı multiplayer bilyard oyunu. Gəlir mənbəyi oyunçuların rəqabəti və özünü göstərmə istəyidir: kiy, stol, daş dəstləri və digər premium əşyalar. Qumar olmamalıdır. Duellər, turnirlər, reytinqlər, yerlərə görə premium hədiyyələr olmalıdır.

Planın üç dayağı:
1. **Görünüş güc vermir.** Bütün satılan əşyalar yalnız kosmetikdir; qalibi bacarıq müəyyən edir. Bu həm ədalətli rəqabəti, həm də uzunmüddətli gəliri qoruyur (pay-to-win oyunçunu qovur).
2. **Qumar mexanikası yoxdur.** Coin mərci, pullu təsadüfi qutu, nağdlaşdırma və oyunçular arası ticarət yoxdur.
3. **Server həqiqətin sahibidir.** Hər zərbəni server hesablayır; müştəri nəticə göndərə bilmir.

## 2. Oyun dizaynı

### 2.1 Rejimlər
| Rejim | Buraxılış | Qeyd |
|---|---|---|
| 8-top (pool) | Start | Əsas rəqabət rejimi, hamının bildiyi qayda |
| Məşq (bota qarşı, oflayn) | Start | İnternetsiz də işləyir |
| Günün zərbəsi (tapmaca) | Start | Gündəlik tək oyunçu tapşırığı, gündəlik qayıdış üçün |
| 9-top (sürətli) | v1.1 | 3-4 dəqiqəlik matçlar |
| Rus bilyardı (sərbəst piramida) | v1.2 | AZ/MDB bazarında fərqləndirici; fizika konfiqlə dəyişir (68 mm daş, dar luza) |

### 2.2 İdarəetmə (şaquli, tək əllə)
- Stol ekranda uzununa durur (şaquli ekrana təbii oturur).
- Ekranda sürüşdürmə: nişan alma. Kənardakı incə çarx: dəqiq tənzimləmə.
- Kənar güc zolağı: aşağı çək, burax, zərbə.
- Ağ daş düyməsi: fırlanma (yan, üst, alt vint).
- Nişan xətti hər rejimdə hamı üçün eyni uzunluqdadır və **satılmır**; yalnız rəngi/üslubu kosmetikdir.
- Zərbə taymeri: 25 san (turnirdə 20 san). Rəqibin nişan alması canlı görünür.

### 2.3 Rəqabət sistemi
- **Reytinqli duel (1v1):** gizli MMR (Glicko-2) + görünən liqa: Bürünc, Gümüş, Qızıl, Platin, Almaz, Usta, Qrossmeyster. Aylıq mövsüm, yumşaq sıfırlama.
- **Dost dueli:** kod/link ilə dəvət, revanş, reytinqə təsirsiz.
- **Turnirlər:**
  - Sürətli kubok: 8 nəfər, pley-off, tələb üzrə (~15 dəq).
  - Günün kuboku: cədvəl üzrə, 64 nəfər.
  - Həftəsonu Qran-prisi: 48 saat seçmə (ən yaxşı 10 oyunun xalı), sonra ilk 16 canlı final; tamaşaçı rejimi.
  - Giriş pulsuzdur (liqa və ya seçmə ilə). **Pullu giriş + mükafat yoxdur** (qumar riski).
- **Reytinq cədvəlləri:** qlobal, ölkə, şəhər (Bakı, Gəncə...), dostlar, klub; həftəlik və mövsümlük; qələbə seriyası cədvəli.
- **Klublar (v1.1):** 30 üzv, həftəlik klub liqası, klub emblemi və klub stol örtüyü.
- **Yerlərə görə mükafatlar:**
  - Mövsüm sonu: liqaya görə mövsüm kiyi (eyni model, liqa rəngində; Qrossmeyster variantı satılmır).
  - Turnir: 1-3-cü yerə **nömrələnmiş** kiy ("№ 003/100"), kubok (profil otağında və stolun yanında görünür), ilk N yerə Qızıl.
  - Mükafat əşyaları mağazada heç vaxt satılmır: status yalnız qazanılır.

### 2.4 Özünü göstərmə (gəlirin mühərriki)
Əşya o zaman alınır ki, başqaları onu görsün:
- Matçdan əvvəl "VS" ekranı: hər iki oyunçunun kiyi, daş dəsti, çərçivəsi nümayiş olunur.
- Matç ev sahibinin stolunda keçir (ev sahibi hər freymdə növbələşir); rəqibin növbəsində onun kiyi görünür.
- Qələbə animasiyası, luza effekti, qırış (break) izi, emosiyalar.
- **Profil otağı:** 3D vitrin (kiylər divarda, kuboklar rəfdə); qonaqlar bəyənə bilir; "ən dəbli oyunçu" cədvəli.
- **Kiy ustalığı:** hər kiy öz qələbə sayğacını daşıyır, qələbələrlə görünüşü inkişaf edir (həkk, parıltı). Pulsuzdur, əşyaya bağlılıq yaradır.
- Təkrarlar (replay): zərbə siyahısı olduğundan çox kiçikdir; paylaşmaq olur, "həftənin zərbəsi" seçilir.

### 2.5 Botlar
İlk aylarda növbə boş qalmasın deyə 15 san-dən sonra bot. Yalnız aşağı liqalarda, "Məşq rəqibi" kimi işarələnir; yuxarı liqa və turnirlərdə bot yoxdur.

## 3. İqtisadiyyat və gəlir

### 3.1 Valyutalar
- **Təbaşir** (qazanılan): matç, tapşırıq, giriş seriyası. Adi və nadir əşyalara xərclənir.
- **Qızıl** (premium): real pulla alınır, az miqdarda mükafat kimi də gəlir. Epik/əfsanəvi əşyalar, mövsüm bileti.
- Heç biri nağdlaşdırılmır, oyunçular arası köçürülmür, matça mərc qoyulmur.

### 3.2 Əşya növləri və nadirlik
Kiy, stol (çuxa + çərçivə), daş dəsti, luza effekti, qırış izi, nişan xətti üslubu, avatar və çərçivə, emosiya, qələbə animasiyası, profil otağı dekoru.
Nadirlik: Adi, Nadir, Epik, Əfsanəvi, Mifik (məhdud tirajlı, nömrəli).
Start məzmunu (hədəf): 40 kiy, 15 stol, 12 daş dəsti, 25 avatar/çərçivə, 15 emosiya, 8 luza effekti.

### 3.3 Gəlir mənbələri (prioritet sırası ilə)
1. **Mövsüm bileti (Klub Pass):** 30 gün, pulsuz + premium cığır (~4.99 $), premium+ (~9.99 $). Bu janrda ən sabit gəlir.
2. **Qızıl paketləri:** 6 pillə (0.99 - 99.99 $), ilk alışda ikiqat bonus.
3. **Birbaşa mağaza:** gündəlik təkliflər, həftəlik vitrin, tematik kolleksiyalar (dəst tam yığılanda xüsusi aura).
4. **Başlanğıc paketi** (~1.99 $) və liqa yüksəlişi təklifləri.
5. **Məhdud tirajlı Mifik əşyalar:** nömrəli, birbaşa qiymətlə, tiraj bitəndə bitir.
6. **VIP abunə** (~4.99 $/ay): gündəlik Qızıl, ad rəngi, əlavə vitrin yeri. Yalnız kosmetik/rahatlıq.
7. **Mükafatlı reklam** (yalnız könüllü, Təbaşir üçün). Məcburi reklam yoxdur: premium hiss pozulmasın.

### 3.4 Qumar olmaması üçün qaydalar (pozulmaz)
- Coin mərci ilə matç yoxdur; risk hissini reytinq xalı və liqa verir.
- Pullu təsadüfi qutu yoxdur. Qutu yalnız pulsuz qazanılır, ehtimallar açıq yazılır.
- Pullu girişli mükafatlı turnir yoxdur.
- Əşya və valyuta ticarəti, hədiyyə kimi valyuta köçürməsi yoxdur (qara bazarın qarşısı).
- Bütün rəqəmlər `shared/config/economy.json`-da; kodda sabit rəqəm yoxdur. Balans simulyatorla yoxlanır.

### 3.5 Hədəf göstəricilər (yumşaq buraxılışda ölçüləcək)
D1 ≥ 40%, D7 ≥ 15%, D30 ≥ 6%; ödəyən payı 2-4%; ARPDAU 0.05-0.15 $. Bunlar hədəfdir, zəmanət deyil: əsas risk istifadəçi cəlbinin qiymətidir.

## 4. Texniki arxitektura

### 4.1 Seçimlər və səbəbləri
| Sahə | Seçim | Niyə |
|---|---|---|
| Mühərrik | Unity 6 (URP), C#, IL2CPP | Mobil 3D keyfiyyəti, bir koddan Android + iOS, IAP/reklam hazır |
| Oyun məntiqi | `Kiy.Core` (netstandard2.1), tam ədədli (fixed-point) | Eyni kod serverdə və telefonda eyni nəticəni verir |
| Server | .NET 8, ASP.NET Core, modul monolit | Core-u birbaşa işlədir; Nakama/Photon-da fizikanı ikinci dəfə yazmaq və ya müştəriyə etibar etmək lazım olardı |
| Real vaxt | WebSocket + MessagePack | Oyun növbəlidir, UDP lazım deyil |
| Verilənlər | PostgreSQL 16 + Redis 7 | Ledger/inventar üçün tranzaksiya; növbə, cədvəl, otaq vəziyyəti üçün Redis |
| Məzmun | Unity Addressables + CDN | Yeni əşyalar tətbiq yenilənmədən çıxır |
| Admin | Filament panel, yalnız serverin Admin API-si ilə | Sizin güclü stekiniz; ledger qaydaları pozulmur |
| Hostinq | Coolify (Hetzner), Docker | Ucuz başlanğıc; bir 4 vCPU server minlərlə paralel matçı daşıyır |

Qeyd: `paxlava-duel`-də sınanmış Wallet ledger (`server/src/Paxlava.Modules.Wallet/Ledger.cs`) və mağaza qəbzi yoxlayıcıları (`Iap/StoreVerifiers.cs`) var. Məcburi deyil, amma M3-də vaxt qazandırırsa oradan götürülə bilər.

### 4.2 Fizika (yeni yazılır, ən vacib hissə)
- 64-bit fixed-point (Q31.32), öz `sqrt`, `sin/cos` cədvəli; float, `System.Random`, `DateTime` yoxdur.
- Sabit addım (1/500 san) + süpürmə (swept) toqquşma: daş daşdan və bortdan keçə bilmir.
- Model: sürüşmə və diyirlənmə sürtünməsi, 3 oxlu fırlanma (yan/üst/alt vint), daş-daş toqquşması (throw effekti ilə), bort əksi (fırlanma təsiri ilə), luza çənələri.
- Bütün fiziki sabitlər `shared/config/physics.json`-da (rejimə görə: pool, piramida).
- Hər zərbənin sonunda vəziyyət hash-i.

### 4.3 Matç axını
1. Müştəri zərbə parametrlərini göndərir: bucaq, güc, vint (x, y).
2. Server Core ilə hesablayır, qaydaları tətbiq edir, nəticə + hash-i hər iki tərəfə göndərir.
3. Hər iki müştəri eyni zərbəni yerli Core ilə canlandırır (hamar animasiya, az trafik); hash uyğun gəlməsə server vəziyyətinə keçir.
4. Nişan alma ~10 Hz ilə rəqibə ötürülür (canlılıq üçün, nəticəyə təsirsiz).
5. Qoşulma itsə: 30 san qayıtma haqqı, sonra taymer qaydası.
6. Matç jurnalı = zərbə siyahısı: təkrar, tamaşa, mübahisə həlli, anti-çit üçün.

### 4.4 Server modulları
`Auth` (qonaq, sonra Google/Apple bağlama; hesab silmə), `Wallet` (yalnız əlavə olunan ledger, idempotentlik açarı), `Catalog` + `Inventory`, `Store` (IAP: Google Play Billing, StoreKit 2; server tərəfdə qəbz yoxlaması, geri qaytarma bildirişləri), `Matchmaking` (Redis, MMR pəncərəsi vaxtla genişlənir), `Match` (otaqlar, taymer, yenidən qoşulma), `Ranking` (liqalar, mövsüm, Redis sorted set cədvəlləri), `Tournament` (setka, cədvəl, mükafat paylama), `Social` (dostlar, klublar, profil otağı, bəyənmə), `LiveOps` (vitrin rotasiyası, tədbirlər, uzaqdan konfiq), `Push` (FCM/APNs), `Analytics`, `Admin`.
Qayda: modul başqa modulun cədvəlinə yazmır, interfeyslə çağırır.

### 4.5 Anti-çit
- Nəticə yalnız serverdə hesablanır.
- Play Integrity API (Android), App Attest (iOS).
- Avtomatik nişan alətlərinə qarşı statistik analiz: zərbə dəqiqliyi profili, qərar vaxtı; şübhəlilər ayrıca növbəyə, təkrarla əl ilə yoxlama.
- Qəsdən uduzma/reytinq ötürmə aşkarlaması (eyni cütlük, anomal nəticələr).

### 4.6 Repo quruluşu
```
bilyard/
  core/        Kiy.Core (FixedMath, Physics, Rules/EightBall, Bots, Replay) + testlər
  server/      .NET 8 API + modullar + testlər
  client/      Unity 6 URP (Runtime: Net, Game, Table, UI, Store, Cosmetics)
  admin/       Filament panel
  shared/      config/ (economy.json, catalog.json, physics.json), golden/ (etalon zərbələr)
  tools/       balans simulyatoru, yük testi botları, build skriptləri
  docs/        GDD, ECONOMY, API, ADR-lər, LAUNCH
  infra/       docker-compose, Coolify
```

### 4.7 Vizual və səs
- 3D stol, yuxarıdan yüngül perspektivli kamera; zərbə anında qısa kinematik yaxınlaşma (söndürülə bilir).
- PBR materiallar: çuxa toxuması, lak, metal, daşlarda əks; yumşaq kölgələr; 60 FPS orta səviyyəli Android-də.
- Menyular: tünd, premium "klub" üslubu, mikro-animasiyalar, haptik.
- Səs: real daş toqquşması (gücə görə), bort, luza, mühit; yüngül musiqi.
- **Sənət planın ən böyük xarici asılılığıdır:** start məzmunu üçün 3D rəssam (müqavilə ilə) və ya hazır aktiv + emal lazımdır. İlk prototip də boz qutu ilə yox, bir tam bitmiş stolla göstəriləcək.
- Dillər: AZ, TR, RU, EN.

## 5. Mərhələlər

| # | Mərhələ | Nəticə | Təxmini müddət |
|---|---|---|---|
| M0 | Hiss prototipi | Fizika nüvəsi + bir tam gözəl stol, kiy, daşlar; oflayn zərbə. Telefonda sınaq: "zərbə hissi yaxşıdırmı?" Davam qərarı burada verilir | 2 həftə |
| M1 | Core tam | 8-top qaydaları, bot (3 səviyyə), təkrar, etalon testlər, balans simulyatoru | 3 həftə |
| M2 | Onlayn duel | Server, qonaq hesabı, uyğunlaşdırma, real vaxt matç, yenidən qoşulma, dost dueli | 4 həftə |
| M3 | İqtisadiyyat | Wallet, kataloq, inventar, mağaza, IAP (hər iki mağaza), geyindirmə, VS ekranı, profil otağı | 4 həftə |
| M4 | Rəqabət | MMR, liqalar, cədvəllər, mövsüm, mövsüm bileti, tapşırıqlar, kiy ustalığı | 3 həftə |
| M5 | Turnirlər | Sürətli kubok, Günün kuboku, Qran-pri, tamaşa rejimi, mükafat paylama | 3 həftə |
| M6 | Cila | Təlim, səs, lokallaşdırma, admin panel, analitika, anti-çit, push, günün zərbəsi | 3 həftə |
| M7 | Buraxılış | Qapalı beta (50-100 nəfər), yumşaq buraxılış AZ + TR, ölçmə, sonra qlobal | 4+ həftə |
| v1.1+ | Canlı xidmət | Klublar, 9-top, Rus bilyardı, aylıq mövsüm məzmunu | davamlı |

Cəmi: yumşaq buraxılışa ~5-6 ay (sənət paralel gedərsə).

## 6. Buraxılış üçün hüquqi və mağaza tələbləri
- Rəqəmsal mallar yalnız mağaza ödənişi ilə (Google/Apple komissiyası 15-30%).
- Hesab silmə funksiyası (hər iki mağazada məcburi), məxfilik siyasəti, yaş reytinqi.
- iOS-da Google girişi varsa Apple girişi də məcburidir.
- Google Play developer hesabı (25 $), Apple Developer (99 $/il; təşkilat üçün D-U-N-S).
- Azərbaycandan ödəniş qəbulu (merchant) və vergi tərəfi buraxılışdan əvvəl yoxlanmalıdır.

## 7. Sizdən asılı açıq qərarlar (işi bloklamır)
1. Oyunun adı (işçi ad "Kiy").
2. Sənət büdcəsi: 3D rəssam tutulacaq, yoxsa hazır aktivlərlə başlanacaq.
3. Rus bilyardının v1.2-dən önə çəkilməsi (AZ bazarı üçün güclü ola bilər, amma startı ~3 həftə uzadır).

## 8. Yoxlama (verification)
- `make verify`: Core testləri (xUnit), server testləri (real Postgres + Redis, Testcontainers), Unity EditMode/PlayMode testləri.
- **Determinizm testi:** `shared/golden` etalon zərbələri server (x64), Android (ARM64) və iOS-da eyni hash verməlidir. Hər build-də işləyir.
- Balans simulyatoru: pulsuz oyunçunun 30 günlük qazancı hədəf aralığından çıxarsa test uğursuz olur.
- Yük testi: 2000 bot-müştəri paralel matç oynayır; gecikmə və yaddaş ölçülür.
- IAP: Google Play test lisenziyası və Apple sandbox ilə alış, geri qaytarma, təkrar qəbz ssenariləri.
- Hər mərhələnin sonunda real cihazda (aşağı və orta səviyyəli Android, iPhone) əl ilə sınaq və ekran yazısı.

## 9. Təsdiqdən sonra ilk addım
M0: repo skeleti, `Kiy.Core` fixed-point riyaziyyat + fizika, bir tam bitmiş stol səhnəsi, telefonda oflayn zərbə. Sənədlər (`docs/GDD.md`, `ECONOMY.md`, ADR-lər) bu plandan yaradılır.
