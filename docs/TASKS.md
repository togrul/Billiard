# Mərhələlər və vəziyyət

Tam plan: [GAME_PLAN.md](GAME_PLAN.md). Bu fayl yalnız "nə bitib, nə qalıb" üçündür.

## M0: Hiss prototipi
- [x] Repo skeleti, `make` hədəfləri, başsız Unity skripti (`tools/unity.sh`)
- [x] `Kiy.Core`: Q31.32 fixed-point (`Fx`), vektor, bucaq (`FxTrig`)
- [x] Fizika: sürüşmə/diyirlənmə, 3 oxlu vint, daş-daş (eyni anda toxunan cütlər birgə həll olunur), bort, luza çənələri
- [x] 8-top düzülüşü, zərbə hash-i, 24 etalon zərbə (`shared/golden/shots.txt`)
- [x] Testlər: .NET (xUnit) və Unity EditMode eyni hash-ləri verir
- [x] Unity: stol fizika cədvəlindən qurulur, 16 top, kiy, nişan xətti, güc/vint/incə nişan, səs
- [ ] Real Android cihazında sınaq (APK: `make android`)
- [x] Fizika sazlaması (29.11.2026): luza ağızları 7 futluq stolun ölçüsünə gətirildi (künc ~116 mm = 2 top, yan ~124 mm), tam güc 9 → 10.5 m/s (güclü həvəskar qırışı); qırışda orta düşən top 0.52 → 0.89, quru qırış 57% → 38%. Ağ topun düşməsi mərkəzdən 15%, yandan (30 sm) 12%: ağ top sıx düzülüşdən geri qayıdır (fiziki); 5 fərqli toqquşma həlli sınandı (`make sim`), heç biri bunu düzəltmədən qırışı pozmadı. Araşdırma (29.11): toqquşma fizikası düzgündür (Hertz modeli ilə yoxlandı); səbəb ideal, həmişə eyni düzülüş və nişan xətası idi. İndi 8 və 9-topda masa serverin toxumu ilə bir az boş düzülür (`Rack.Loosen`, replay v5): oyunçunun qırışında ağ top 0.4% (yandan 5.7%), düşən 0.92, quru 37%. 9-top qırışı sazlandı (29.11): romb 8-topun aralığı ilə ~1.8 top salırdı (quru 14%); indi rombun öz aralığı var (`Rack.LoosenNineBall`: qonşular 65 mkm, sürüşmə ±20 mkm; replay v6, köhnə v5 9-top təkrarları köhnə düzülüşlə açılır). Oyunçunun qırışında mərkəzdən düşən 1.12, quru 34%, ağ top 2.6%; yandan (30 sm) 1.46, quru 20%, ağ top 4.6%; 9 qırışda düşür ~3-6%. Hədəf: peşəkar turnirlərdə (AZBilliards "Break Stats", US Open 2025/2026) orta 1.1-1.2 top, quru 14%, faul 5%, 9 qırışda 0.5-1.5% (şablonla düzülmüş masa, 9 nişanda); orta səviyyəli onlayn oyun üçün ~1.1 top və 25-35% quru seçildi. 8-top dəyişmədi, piramida/snooker boş düzülmür. Qalıq: nişan səpələnməsi ±0.25-0.5° olanda ağ top 8 və 9-topda 10-16% düşür (ümumi fizika, toxunulmadı).
- [ ] 5-10 nəfərlə "zərbə hissi" sınağı, davam qərarı

## M1: Core tam
- [x] Oyun stolu `TableSpec.Game()`: 0.92 x 1.84 m, toplar stola nisbətən iri, künc luzası ~1.85 top, yan luza ~2 top enində
- [x] 8-top qaydaları (`EightBallRules`): açıq stol, qrup seçimi, 4 növ faul, əldə top, 8-in qırışda yerinə qaytarılması, qələbə/məğlubiyyət
- [x] Bot (`Bot`, 3 səviyyə): xəyali top nişanı, öz simulyasiyasında yoxlama, səviyyəyə görə nişan xətası
- [x] `BotMatch` və `make sim`: bot-bot statistikası (orta ~20 zərbə, güclü bot zəifi ~68% udur)
- [x] Müştəri: oyunçu vs bot matçı, oyunçu kartları, qrup topları, faul bildirişləri, əldə top, nəticə pəncərəsi
- [x] Təkrar (replay): `Kiy.Core.Replay` (mətn formatı `kiy-replay 1`, zərbə/vaxt/təslim), oxuyub yenidən oynayır və dəyişdirilmiş zərbəni hash ilə tapır; server hər matçı `matches` cədvəlinə yazır, `replay` mesajı ilə verir
- [x] Fiziki sabitlər `shared/config/physics.json`-da; `PhysicsParams.Pool()` onun kompilyasiya olunmuş surətidir (telefon və server fərqli fayl yükləyə bilməsin), test ikisinin eyni olduğunu yoxlayır
- [x] 8-top qaydaları tamamlandı (29.11): qırış baş xəttin arxasından (ağ topu sürüşdürmək, 9-top da), qırışda heç nə düşməyibsə ən azı 4 top borta çatmalıdır (`Foul.BadBreak` → rəqibə top əldə), 8 üçün luza elan edilir (nişan aldığın luza özü seçilir, başqasına toxunmaq olar; server elansız zərbəni `call_pocket` ilə qaytarır; başqa luzaya düşən 8 = məğlubiyyət, `eight_pocket`); `Shot.Call`, replay v3 (köhnə v1/v2 oxunur)
- [x] Əldə top zonaları rəsmi qaydalarla (29.11): 8-top qırış faulundan sonra yalnız baş xəttin arxası (xəttin arxasındakı topa birbaşa vurmaq faul, `Foul.Kitchen`), digər faullarda hər yer; 9-top hər yer; piramida qırışı evdən (sonra əldə top yoxdur); snuker D; server yoxlayır (`bad_cue_position`), replay v4/v5 (v1–v3 köhnə qaydalarla oxunur); test HandZoneTests, HandZoneServerTests

## M2: Onlayn duel
- [x] Server `server/Kiy.Server` (.NET 8, ASP.NET Core, WebSocket `/ws`, `/health`); mesaj formatı `Kiy.Core.Msg` (JSON)
- [x] Qonaq hesabı: cihaz id + gizli açar (SHA-256 ilə saxlanır), ilk mesaj `login`
- [x] Uyğunlaşdırma: reytinq pəncərəsi 100-dən başlayır, saniyədə 40 genişlənir; 8 san-dən sonra məşq rəqibi (bot, reytinqsiz)
- [x] Matç otağı: zərbəni server hesablayır, hər iki tərəfə zərbə + masa + hash göndərir; telefon canlandırıb hash-i yoxlayır
- [x] Növbə taymeri 30 san (canlandırma vaxtı əlavə), vaxt bitəndə rəqibə əldə top
- [x] Qopma: 30 san qayıtma haqqı, qayıdanda matç bərpa olunur; qayıtmasa rəqib qalib
- [x] Canlı nişan ötürülməsi (saniyədə ~10), təslim olma (iki toxunuş), Elo (K=32)
- [x] Dost dueli: 5 simvollu kod, reytinqsiz
- [x] Müştəri: ana ekran (onlayn duel, dostla oyna, məşq), axtarış, kod pəncərəsi, onlayn matç, taymer halqası, nəticə + reytinq dəyişikliyi
- [x] Testlər: 8 server testi real WebSocket müştəriləri ilə (tam oyun, növbə, vaxt, qopma, bot, dost kodu, reytinq pəncərəsi)
- [x] Hesablar və reytinq PostgreSQL-də (M3-də edildi)
- [x] Bir neçə server (ADR 0004): `IBackplane` (yaddaşda standart, `Redis:Connection` verilsə Redis), Lua ilə atomik cütləşdirmə, otaq bir serverdə + oturum relay, yayım/konfiq/admin bütün serverlərə, ürək döyüntüsü ilə ölü server təmizlənir; test BackplaneTests, ClusterTests. [x] Turnirlərin bir sahibi (29.11, ADR 0004 §9): tez kubok yığılması, oynanan kubok, gündəlik kubok qeydiyyatı və Qran-pri finalı bir serverdə (otaqla eyni ürək döyüntüsü icarəsi), başqa serverdəki oyunçular relay ilə qoşulub oynayır, sahib ölsə başqa server vəziyyəti götürüb davam edir, yerlər ödəniş açarları ilə bir dəfə ödənir; test ClusterTests (iki serverdən kubok, bölünmüş Qran-pri finalı, sahibin çökməsi), BackplaneTests. [ ] Real çox-hostlu quraşdırma sınanmayıb
- [x] Sorğu limiti (29.11, `Limits.cs`): ünvan başına dəqiqədə 30 qoşulma, 600 admin, 120 mağaza bildirişi (Caddy arxasında X-Forwarded-For); hər bağlantıda saniyədə 20 mesaj (60 partlayış), bazaya yazan mesajlar dəqiqədə 30; davam edən daşqın bağlantını bağlayır; test RateLimitTests
- [ ] Google/Apple ilə hesab bağlama, hesab silmə (M3)
- [ ] Real telefonda iki cihazla sınaq; mobil şəbəkədə gecikmə ölçülməyib
- [x] TLS (wss://): Caddy sertifikatı özü alır (infra/docker-compose.yml); domen sənin addımındır

## M3: İqtisadiyyat və mağaza
- [x] `shared/config/economy.json` (başlanğıc balans, matç mükafatları, qızıl paketləri) və `catalog.json` (17 kosmetik əşya: 8 kiy, 5 stol, 4 top dəsti)
- [x] PostgreSQL sxemi (`server/Kiy.Server/Data/Db.cs`): players, wallets, ledger (idempotent), inventory, equipped, editions, purchases
- [x] Cüzdan: Təbaşir (qazanılan) və Qızıl (alınan); hər dəyişiklik ledger sətri + sətir kilidi; mənfiyə düşmür (geri qaytarma istisna)
- [x] Mağaza: alış (iki toxunuşla təsdiq), taxmaq, nömrəli məhdud əşyalar (№ 001/500), satılmayan turnir əşyaları (kilidli görünür)
- [x] Ödəniş yoxlaması serverdə: Apple (JWS zənciri → Apple Root CA G3), Google Play (Android Publisher API + acknowledge), inkişaf üçün saxta mağaza (`Store:AllowFake`)
- [x] Bir ödəniş bir dəfə və bir hesaba; geri qaytarma: Apple bildirişləri (`/store/apple/notifications`), Google ləğv edilmiş alışlar (saatlıq sorğu)
- [x] Matç mükafatı: reytinqli 40/10, məşq 15/5, dost 0; təslim/qaçan uduzan 0; günün ilk qələbəsi +60
- [x] Hesab silmə (server tərəfi, `delete_account`)
- [x] Müştəri: cüzdan ana ekranda, mağaza (4 rəf), kosmetika matçda görünür (kiy növbəyə görə, stol və toplar qıran oyunçunun), VS ekranı
- [x] Testlər: 21 server testi (13-ü yeni: cüzdan, eyni anda alış, nömrələr, ödəniş, geri qaytarma, mükafat, yenidən başlama, silmə, Apple zənciri)
- [x] Unity IAP 5.6.0-a keçirildi (`IapStore`: StoreController, FetchProducts, PendingOrder → server yoxlaması → ConfirmPurchase; Apple üçün StoreKit 2 JWS; "Alışları bərpa et" işləyir)
- [ ] Real mağaza alışı heç sınanmayıb (Play Console / App Store Connect məhsulları yoxdur); Android build-i IAP 5 ilə yığılmayıb
- [x] Hesab silmə düyməsi (Ayarlar, iki toxunuş) və ad dəyişmə (profildə ada toxun; server `rename`, `bad_name`)
- [ ] Google/Apple ilə hesab bağlama
- [x] Profil otağı və kiy ustalığı (M4, sonra 29.11 ustalıq səviyyələri)
- [x] Kosmetika sənəti dizaynerin kolleksiya paketindən (`docs/design/kiy-cosmetics-handoff`) götürülür; 3D kiy və stol üçün ayrıca rəssam modeli hələ yoxdur (bir model + dəri)

## Dizayn təhvili (docs/design/kiy-design-handoff) — 28.11.2026
- [x] Şriftlər: Inter 400–800 (kitdən), Playfair Display 600/700 + italik (Google Fonts reposundan, OFL)
- [x] Çevirici `tools/design/convert.mjs` + `trim.py`: 15 ekran → UI Toolkit ağacı + kəsilmiş şəkillər; `art.mjs`: kataloqdakı 17 əşya + 7 liqa daşı dizayn CSS-i ilə
- [x] UI Toolkit qatı (`Runtime/UI/Design`), tokenlər, panel 390×844 (ScaleWithScreenSize, match 0.5)
- [x] Dizaynla tutuşdurma `make design-check`: 15 ekranın hamısı ~1–1.6% fərqli piksel (Chrome render-inin özü dizaynerin PNG-sindən 1–2.6% fərqlənir)
- [x] Əşya görünüşünün yoxlanması `make art-check` (29.11): Unity hər mağaza əşyasının oyundakı görünüşünü çəkir (PlayMode `ArtShots`: masa matç kamerası ilə, 3D kiy və 16 top səhnənin lampası altında, mağazadakı çərçivəli avatar), `tools/design/art_check.py` onu dizayner şəkli ilə eyni kadra gətirir (stol kartı perspektivdən açılır, kiy/top konturla kəsilir, çərçivənin halqası kartda tapılır) və ölçür: orta rəng CIEDE2000 (kL 2), hissələr üzrə rəng (filc/bort, hər top, kiyin 10 parçası, halqa), Lab histoqramı, işıqlıqda SSIM. Nəticə `logs/art/compare/<id>.png` (dizayn | oyun | ΔE xəritəsi), `logs/art/summary.md` (ən pisi əvvəl); hədd keçiləndə xəta. Hədlər bugünkü kataloqa görə qoyulub; ilk qaçışda 4 əşya fərqli çıxdı və düzəldildi, indi 47/47 keçir:
  - `table_klassik_zumrud`: ev stolu artıq yaşıl olan `felt_a`-nı yenə yaşılla rəngləyirdi (iki dəfə yaşıl → qara-yaşıl), bort isə matç səhnəsinin boz `wood_club`-u idi; indi bütün stollar kimi `felt_g` × rəng və `wood_walnut` (table.html). Filc oyunda ~(43, 99, 73), matç ekranının dizaynı (44, 111, 82): həm karta, həm matç dizaynına yaxınlaşdı; `wood_walnut` əsas sənətə keçdi, `wood_club` silindi
  - `table_qum_sehrasi`: `FeltGrey` 0.62 hər filci kartından ~1.5× tünd edirdi, açıq qum palçıqlı qəhvəyi çıxırdı; 0.74
  - `balls_metal_ustasi`: metallik 0.9 top demək olar yalnız qaranlıq otağı əks etdirirdi (qara); metallik 0.45, hamarlıq 0.7. Generator 6-cı topa palitranın yaşıl patinası yerinə 5 metalın dövrəsindən qızıl verirdi; indi palitra
  - `balls_neon_gece`: tekstur generatoru (`cosmetics_textures.py`, `emissive_ring`) dizayndakı kimi: qara top, kontur boyu topun rəngində nazik halqa + içəri parıltı, rəngli kiçik rəqəm, zolaqlıda dar rəngli zolaq; ağ kəmər xətləri yox. `Looks`: neon dəstdə işıqlanan rəng 0.3-ə endirilir, parıltı 0.8 (zolaq lampa + parıltıdan ağarmasın)
  - Animasiyalı 5 çərçivənin dizayner şəkli yoxdur, yoxlanmır. [ ] Neon dəstin kartında 12 #FF4FD8 (7-nin rəngi) çəkilib, spesifikasiya (COSMETICS.md: zolaqlı = düzün rəngi) 4-ün rəngini (#B48CFF) deyir; oyun spesifikasiyaya uyğundur
- [x] Köhnə uGUI menyular silindi; axın: Açılış → Lobbi → Rejimlər → (axtarış) → VS → Matç → Nəticə; Mağaza → Əşya; Dostlar (kod), Ayarlar (hesab silmə), Profil, Liqa
- [x] Matç: 3D stol dizayndakı stol yerinə RenderTexture ilə; güc zolağı, çarx, vint, taymer qövsü, mini daşlar dizayn elementləri üzərində
- [x] Simulyatorda yoxlanıb: açılış, lobbi (real ad/valyuta/liqa), rejimlər, məşq matçı və zərbə, mağaza (real əşyalar)
- [x] Simulyatorda yoxlanıb (28.11): onlayn duel (axtarış → VS → matç → təslim → nəticə), mağaza → əşya səhifəsi → "Qızıl çatmır", profil, ayarlar (keçidlər), dostlar (kod, köçür). Tapılıb düzəldilib: növbə keçəndə kartların pozulması, stolun ətrafında qara düzbucaqlı (URP alfa), boş liqa daşları, real faizi göstərməyən zolaqlar, nadirlik nişanlarının rəng/eni, mağaza kartının boş əşya səhifəsi açması, profildə nümunə kiy/kuboklar və səhv saylar, söndürülmüş keçidin görünüşü, dostlarda boşluq və işləməyən köçür düyməsi
- [ ] Simulyatorda yoxlanmayıb: uğurlu alış (balans yoxdur; server testləri əhatə edir), hesab silmə, liqa ekranı, dost kodu ilə qoşulma (iki cihaz lazımdır)
- [x] VS: kartlardakı kiçik daşlar hər oyunçunun öz daş dəstindən (`art.mjs` mini daşlar, `myBalls`/`oppBalls`), rəqibin liqa daşı və liqa adı onun reytinqindən
- [x] Tərəqqi sistemləri (`docs/PROGRESSION.md`, `shared/config/progression.json`): karyera yolu (60 səviyyə, 6 mərhələ), qələbə seriyası çarpanları, gündəlik tapşırıqlar, 11 nailiyyət, Klub Pass (20 səviyyə, Qızılla premium), Sürətli kubok (8 nəfər, botlarla dolur), Həftəsonu Qran-prisi (seçmə + ödəniş), reytinq cədvəli (həftəlik dəyişmə), gündəlik giriş bonusu (7 gün)
- [x] Ekranlar canlıdır: Lobbi (mövsüm, səviyyə nişanı, tapşırıqlar, Pass, kubok), Liqa, Turnirlər, Klub Pass, Profil (yol və nailiyyət kartları); yeni səhifələr: Karyera yolu, Nailiyyətlər, Gündəlik tapşırıqlar + seriya pilləkəni, Sürətli kubok
- [x] Mükafat anları: qələbədə konfetti və başlığın yaylanması, nəticədə sayılan Təbaşir/seriya/XP sətirləri, ardıcıl bannerlər (seriya pilləsi, səviyyə, nailiyyət, tapşırıq, kubok yeri), yeni mərhələ ekranı, giriş bonusu təqvimi
- [x] Günün kuboku (64 nəfər, hər gün cədvəllə; yazılma/geri çəkilmə, geri sayım, boş yerlərə botlar, yerə görə mükafat aralıqları "33–64-cü yer"), 64 nəfərlik setka səhifəsi; server `daily`, `daily_join/leave`, test DailyCupTests
- [x] Canlı izləmə: Turnirlərdə "Canlı" kartı, tamaşaçı rejimi (idarəetmə gizli, rəqibin nişanı görünür, sonda qalib); server `live`, `spectate`, `spectate_leave`, test SpectateTests
- [x] Liqa cədvəli bölmələri: Qlobal, Ölkə, Şəhər, Dostlar, Klub (çiplər uzun adlarda sıxılır); yer seçmə səhifəsi (ölkə + şəhər), Klublar (yarat, 6 simvollu kodla qoşul, üzvlər, çıx; 30 nəfər); server Social.cs, miqrasiya 5, test SocialTests
- [x] Karyera xəritəsi (`MapPage.cs`): 6 bölgə (Məhəllə klubu → Əfsanələr zalı) öz mənzərəsi ilə, işıqlanan yol, avatar-pin, səviyyə qalxanda pin yol boyu gedir; lobbidə avatar nişanına toxunanda açılır
- [x] Rəqəmlər dairə/altıbucaqlıların ortasında (Inter düz rəqəmləri, `Kit.Number`)
- [x] Günün zərbəsi: `Kiy.Core.DailyShot` hər gün üçün toxumdan düzülüş qurur, fizika ən azı 5 işləyən zərbə tapmasa rədd edir; server (`DailyShots.cs`, miqrasiya 7) gündə 3 cəhdi sayır, hər cəhdi özü oynayır, həll edənə Təbaşir × seriya çarpanı (`progression.json dailyShot`); ekran düzülüşü, hədəf luzanı, cəhdləri göstərir, "Zərbəni qur" 3D masada tək zərbə; testlər DailyShotTests, DailyShotServerTests
- [x] Profil otağının bəyənmələri: cədvəldə/klubda oyunçuya toxunanda onun otağı (avatar, çərçivə, ad lövhəsi, divar, kiy/stol/daş), ♥ bəyən / geri al; öz profilində say; açıq handle (md5 başı), id çölə çıxmır; miqrasiya 8, test ProfileLikeTests
- [x] Həftəsonu Qran-prisinin canlı finalı: seçmə bağlananda ilk `finalSize` (16) oyunçu `finalDelayMinutes` sonra nokaut finalı oynayır; final yeri mükafatı verir (seçmə qalanları ödəyir; finalda olmayan finalçı sonuncu yer); canlı siyahıda birinci; Turnirlərdə finala geri sayım; test GrandPrixTests
- [x] Qızıl mağazası (6 paket, balansa toxunanda açılır, ilk alış ×2: `economy.json firstPurchaseMultiplier`, geri qaytarmada bonus da geri gedir), alış təsdiq paneli (əşya, paket, avatar, qızıl: şəkil, qiymət, sonra qalan); Kiylər/Stollar/Daşlar rəfləri artıq var
- [x] Keçidlər (HANDOFF §7): irəli sağdan 220 ms, VS/əşya aşağıdan, tab dəyişikliyi solma 120 ms; tokenlərdə `Motion*`
- [x] Haptic (HANDOFF §8): düymə light, zərbə gücə görə medium/heavy, luza və qələbə/liqa yüksəlişi success (iOS Taptic `KiyHaptics.mm`, Android vibrator); Ayarlar → Vibrasiya söndürür. Real cihazda hiss edilməyib
- [x] Dillər: AZ (mənbə), EN, RU, TR (`Runtime/UI/Loc.cs`, `Resources/Locale/*.json`, 577 açar); Ayarlar → Dil dövr edir, sistem dilindən başlayır
- [x] Şəklə bişirilmiş qızılı sözlər ("duel", "Qələbə", "Həftəsonu Qran-prisi") başqa dildə gizlənir, yerinə tərcümə yazılır (`Screens.BakedWords`)
- [ ] Tərcümələr doğma danışanla yoxlanmayıb
- [x] Tətbiqin ölçüsü: mağaza şəkilləri (DesignArt, AnimatedArt, Felts, digər daş dəstləri, Table3D ağacları, kiy dəriləri) `RemoteArt`-a köçdü, telefon lazım olanda serverdən yükləyir (`ArtLoader`: yer tutucu + solğun keçid, oflayn keş); ekran şəkilləri təkrarsız (`Design/_shared`); təxmini tekstura həcmi 174 → 46 MB; `make content`, `make content-size`; animasiyalı avatarlar da serverdən. Real build-də ölçüldü (29.11, `make android` development APK, release açarsız yığılmır): APK 69.8 MB (açılmış 208 MB): native kod (libil2cpp 21.1 + libunity 15.6 + digər) 37.4 MB, il2cpp metadata 5.0, dex 4.1, oyun datası 21.5 (o cümlədən teksturalar), digər 1.6 MB. Unity build hesabatı: teksturalar 56.7 MB (ASTC, oyunun içində), səslər 0, şeyderlər 1.5, digər 3.7. Qovluqlar təxminlə üst-üstə düşür: Design 36.0 (təxmin 35.5), BallSets 3.2 (2.9), Table3D 3.1 (3.2), DesignArt 2.8 (2.8), Room 1.3 (1.2) = 46.4 vs 45.5 MB; təxmində olmayanlar: Unity splash loqosu 2.7, şriftlər 1.8, `Generated/` 2.2, `Art/Balls` 1.3, paketlər 5.4 MB. iOS simulyator app (Debug) 302 MB: UnityFramework 227 MB (debug, simulyator), Data 74 MB (resources.assets.resS 46 MB). Açıq qalan iri udum yoxdur: ən böyüyü Design ekran şəkilləridir (36 MB, hər biri ≤1 MB). [ ] Release AAB ölçüsü (açar lazımdır), real cihazda yaddaş/FPS ölçülməyib
- [x] Server kosmetika (97 əşya, 6 paket; COSMETICS.md §4): 18 slotlu `loadout` (profil, `match_start`/`spectate_start` `oppLoadout`), `equip` + `slot` (emote1..4, boşaltma), paket alışı mütənasib qiymətlə (atomik, tiraj, `follows`, tədbir pəncərəsi, `Game:OpenEvents`), emosiya paketi, kolleksiya aurası, matçda `emote` (10 san), başlanğıc paketi IAP (hesaba bir dəfə), miqrasiya 6 (köhnə id-lər), Qran-pri "Qızıl Dövr" nömrəli; `Inventory.cs`, test CosmeticsTests. Mövsüm sonu prosesi yoxdur: `name_mevsum_ustasi` hələ verilmir

## M2-M7
GAME_PLAN.md, bölmə 5.

## Kosmetik kolleksiya (docs/design/kiy-cosmetics-handoff) — 28.11.2026
- [x] `make cosmetics`: `cosmetics_import.py` (handoff catalog.json → `shared/config/catalog.json`, qiymətlər `economy.json` "prices"/"bundlePrices"/"events"), `cosmetics.mjs` (6 lövhədən hər əşyanın şəkli: kart görünüşü `card-<id>`, ayrıca əşya, çərçivə halqası avatar yeri ilə, mahud; `cosmetics-style.json`: ad lövhəsinin rəngi/parıltısı/titulu, emosiya rəngləri, dizaynerin təsvir sətirləri), `cosmetics_textures.py` (kiy dəriləri, naxışlı mahudlar, 11 daş dəsti finişləri ilə)
- [x] Mağaza: Vitrin (real nömrəli mifik kiy, gündəlik təkliflər, Başlanğıc Klubu 1.99 $), rəflər Kiylər/Stollar/Daşlar/Effektlər/Profil/Kolleksiyalar (`StorePages.cs`), paket səhifəsi (sahib olduğun əşyaların payı çıxılır), əşya səhifəsi bütün növlər üçün (dizaynerin faktları, real seriya nömrəsi, tax/çıxar), emosiya yerləri (4), "Kolleksiyam" (bütün slotlar, rəqibin daşlarını standart göstər seçimi)
- [x] Matçda: kiy dizaynerin rəsmi ilə (CueSkins), stol (mahud, bort materialı, luza halqası, nişanlar, naxış/emblem), daş dəstinin finişi (neon halqalar işıqlanır, metal, lak), nişan xəttinin üslubu (nöqtə/ip/seqment/parıltı; uzunluq dəyişmir), luza effektləri (8), qırış izi (6, güc ≥70%), emosiyalar (düymə + balon, 10 san), qələbə effekti (4; rəqibə qısa variant) — hamısı vuran oyunçunun öz loadout-u ilə
- [x] VS və lobbi/profil: avatar çərçivəsi (mifik fırlanır), ad lövhəsi (rəng, parıltı, titul), profil otağı dekoru (divar, işıq, döşəmə, rəf), kolleksiya aurası
- [x] Tərcümələr: 251 yeni açar (EN/RU/TR); əşya adları EN-də handoff-un `name.en`-i ilə
- [x] Addressables əvəzinə serverdən şəkillər (`ArtLoader` + `RemoteArt`, yuxarıya bax); simulyatorda mağaza, keçə və animasiyalı avatar serverdən yüklənir
- [ ] Unity-də render edilən önizləmələrin etalonla avtomatik tutuşdurulması (§6) yoxdur; mağaza şəkli dizaynerin öz rəsmidir
- [x] Mövsüm sonu prosesi (SeasonCloser, `name_mevsum_ustasi`). [ ] Novruz tədbirinin tarixləri `economy.json`-da təxminidir (2027-03-17…24)

## Kamera (28.11.2026)
- [x] Matçda 3 baxış (`CameraRig.cs`, stolun sağ yuxarı küncündəki düymə): Yuxarıdan, Bucaq (oyunçunun tərəfindən 56°), Kiy arxası (ağ daşın arxasından nişan xətti boyunca; barmağı yana çəkmək nişanı fırladır). Seçim yadda qalır (`kiy.view`)
- [x] İki barmaqla yaxınlaşdırma (1–3.2x, barmaqların arasındakı nöqtəyə) və sürüşdürmə; iki dəfə toxunmaq bütün stolu qaytarır; Editorda siçan çarxı
- [x] Zərbə vaxtı: "Kiy arxası" baxışı daşlar diyirlənəndə Bucaq baxışına keçir; Ayarlar → "Zərbədə yaxınlaşma" artıq işləyir (zərbə anında qısa yaxınlaşma)
- [x] Naxışlı mahudlar 2.5x dəqiqlikdə (yaxınlaşanda bulanmır)
- [ ] Real telefonda çimdik jesti hiss edilməyib (simulyatorda iki barmaq yolu ilə sınanıb)

## Dizayn kiti 3 — stolların 3D render-ləri (28.11.2026)
- [x] Yeni kitdə (bundler səhifəsi) K2 Stollar lövhəsi 12 stolun 3D render-i ilə əvəz olunub; render-lər `docs/design/kiy-cosmetics-handoff/reference/renders/<id>.jpg`-də saxlanıb və mağazada stolun şəkli (kart, əşya səhifəsi, paket, Kolleksiyam) onlardır (`cosmetics_textures.py` → `DesignArt/(card-)<id>.jpg`). Səməninin render-i yoxdur, köhnə rəsmi qalır
- [x] 3D stolun mahudu render-lərin üslubunda yenidən çəkilir: Xalça Sarayı (fil sümüyü qırıq haşiyə + romb medalyon), Qrafit (zəif K emblemi), Qızıl Dövr (qızılı K emblemi), Xəzər (zəif dalğalar); Neon Gecə mahudu sadədir
- [x] `DesignImport` artıq `Resources/DesignArt`-ı da əhatə edir: şəkillər öz ölçüsündə qalır (əvvəl 2-nin qüvvəsinə sıxılırdı: kartlar, kiylər azca əyilirdi)

## Matç ekranı 05b — klub atmosferi (28.11.2026)
- [x] Kitin "05b Matç — klub atmosferi" lövhəsi yeni matç ekranıdır: `reference/html/OyunKlub.html` → `Resources/Design/OyunKlub` (`MatchHud.Screen`). Köhnə "Oyun" ekranı faylda qalır, oyunda işlənmir
- [x] Otaq (döşəmə, bitki, lampanın işığı, xalça) dizaynerin şəklindən: `tools/design/room.py` stolu və kiyi silir → `Resources/Room/club.jpg`; `TableBuilder.Room` onu stolun altına dizayndakı miqyasda qoyur. 3D şəkil indi bütün ekranı tutur
- [x] Yuxarı görünüş dizayndakı kimi: stol solda (sağda güc zolağı), oyunçu tərəfindən 10° maili
- [x] Bort kvadrat künclü, top kölgələri sağa-aşağı
- [x] HUD: monoqram + ad, 7 kiçik top (qalanlar/boş halqalar), kartın altında vaxt xətti, hesab (toxunanda menyu: çıxış/təslim), sağda güc zolağı, aşağıda növbə sətri (saniyələr qızılı), emosiya düyməsi, vint topu
- [x] Dəqiq nişan: dizaynda çarx yoxdur, stolun kənarındakı döşəmədə barmağı sürüşdürmək kiyi yavaş döndürür
- [x] Bitki yarpağının ucu (29.11: room.py LEAF)

## Kosmetika paketi 3D (kiy-cosmetics-handoff3d, 28.11.2026)
- [x] Paketin yeni hissələri (`renders/`, `scene3d/`, COSMETICS.md §9) `docs/design/kiy-cosmetics-handoff`-a qoyulub; kataloq dəyişməyib
- [x] Stolun materialları dizaynerin three.js mənbəyindən (`scene3d/table.html` CFG): `tools/design/table3d.py` teksturaları (qoz, palıd, ağ palıd, qırmızı ağac, abanoz, mərmər, mahud + normal) `Resources/Table3D`-yə gətirir, künc bəzəyini canvas-dakı kimi çəkir; `Looks.Table` mahudu CFG-nin 3D rəngi ilə, bortu öz ağacı ilə, luza halqasını, nişanları, qızılı xətti oradakı dəyərlərlə qurur
- [x] Nişan xətti `scene.html`-dəki kimi: nazik ağ xətt, nazik ghost halqa, hədəf topun yolu ağ qırıq xətt, ağ topun yolu qızılı nöqtələr
- [x] Xəta: matç şəkli ekranın ölçüsü bilinməmiş yaradılır və dartılırdı (stol dizayndakından ensiz görünürdü); indi ekran ölçüsündədir
- [x] Lampanın işıq ləkəsi (29.11: TableBuilder LampPool)

## Animasiyalı avatar və çərçivələr (28.11.2026)
- [x] Dizayn: `docs/design/kiy-animated/Animasiyali.html` (8 avatar şəkli, 5 çərçivə, studiya ekranı); hər animasiya 2 san-lik döngüdür
- [x] `tools/design/animated.mjs` (make cosmetics): Chrome hər əşyanı 32 anda dayandırıb sprite sheet çəkir → `Resources/AnimatedArt/<id>.png` + `animated.json`; oyunda `Animated.Make` 16 kadr/san oynadır
- [x] Kataloq: yeni slot `avatar` (`avatar_pic`, standart `avatar_monoqram`), 13 əşya Qızılla (240–2000), `docs/design/kiy-animated/catalog.json` → `cosmetics_import.py`; server testləri (alış, taxma, standart loadout)
- [x] Profil: avatara toxunanda "Avatar" studiyası (önizləmə, Şəkil | Çərçivə, seç → Al (iki toxunuş) → taxılır); mağazanın Profil rəfi və Kolleksiyam da göstərir; lobbi, profil, VS, matç kartı, cədvəl animasiyanı oynadır
- [x] Hər yerdə: server cədvəl, klub, dostlar, canlı matç və kubok siyahılarında hər oyunçunun avatar+çərçivəsini göndərir; oyun adla yadda saxlayır (`Faces`), hər avatar dairəsi göstərir
- [x] Sürətli kubok testinin qeyri-sabitliyi: botların cütləri insanların matçları başlayandan sonra hesablanır (testlər 57 → 11 san)

## M6–M7: əməliyyat və buraxılış hazırlığı (28.11.2026)
- [x] Təlim: ilk "Qonaq kimi başla"dan sonra (və məşqdən əvvəl, bitənə qədər) real masada məşqçi kartı: nişan → güc zolağı → vint → kamera, sadə düzülüşlərdə; "Keç"; bitirəndə bir dəfəlik 200 Təbaşir (server `tutorial_done`, `economy.json rewards.tutorial`)
- [x] Analitika: `events` cədvəli; server session_start, match_end yazır, telefon `track` ilə ekranları və təlim addımlarını (dəqiqədə ≤30, ad `[a-z0-9_]`); admin göstəriciləri DAU, yeni oyunçu, D1/D7, gəlir, ARPDAU
- [x] Anti-çit: hər matçın rəqəmləri (`match_stats`: zərbə, daş salan zərbə, qərar vaxtı); "aim_assist" (7 gündə ≥10 matç, zərbələrin ≥72%-i daş salır və orta qərar ≤2.5 san) və "boosting" (bir gündə eyni rəqiblə ≥6 reytinqli matç, ≥90% birtərəfli) bayraqları; ban (giriş bağlanır); test OpsTests
- [x] Push: `push_tokens`, APNs (token auth) və FCM HTTP v1 göndəricisi (açarlar olmadan yalnız log), iOS-da icazə + token (com.unity.mobile.notifications 2.4.3, Xcode Push imkanı), Qran-pri finalçılarına bildiriş, Günün zərbəsi üçün lokal xatırlatma (19:00)
- [x] Admin API (`/admin/*`, Bearer `Admin:Token`): göstəricilər, oyunçular (axtarış, detallar, qızıl/təbaşir vermə ledger ilə, ban/unban), anti-çit növbəsi, alışlar, hadisələr, push
- [x] Admin panel (`admin/`, Laravel 12 + Filament 5, `make admin`): göstəricilər + qrafiklər, oyunçular (baxış, vermə, ban), anti-çit növbəsi, alışlar, hadisələr, push; yalnız Admin API ilə danışır; 14 test (`php artisan test`)
- [x] Tam Admin API (`docs/ADMIN_API.md`): matçlar + təkrar (server matçı öz fizikası ilə yenidən hesablayır, 30 kadr/san, mm), canlı otaqlar və stol, kuboklar; oyunçuya əşya vermə/alma, ad, reytinq, çıxarma; ledger; kataloq + qiymət dəyişmə, tədbir pəncərələri, economy/catalog/progression redaktəsi (yoxlanır, `.history`-də köhnəsi qalır, server dərhal keçir, onlayn telefonlara `prices`); reytinq cədvəli, Qran-pri, mövsüm, kuboklar, Günün zərbəsi statistikası; klublar; push seqmentləri; audit jurnalı (miqrasiya 10, `X-Admin-User`); sistem; test AdminPanelApiTests
- [x] Telefon qiymətləri serverdən alır (`prices` girişdə və dəyişəndə): paneldə dəyişən qiymət mağazada dərhal görünür
- [x] Buraxılış: `make android-release` (imzalı .aab, açar env-dən), `make ios-release` (TestFlight), `infra/` (Dockerfile, docker-compose: PostgreSQL + server + Caddy TLS), `docs/LAUNCH.md` (sənin addımların: hesablar, məhsullar, açarlar, mağaza mətni AZ/TR, beta və yumşaq buraxılış)
- [x] Serverdə 9-ball və sərbəst piramida (rus bilyardı): hər oyun üçün ayrı növbə və bot, dost kodu yaradanın oyununu daşıyır (`queue`/`friend_create` `game`), zərbədə vurulan top (`ball`), `matches.game` (miqrasiya 11), admin təkrarı və canlı otaqlar oyuna görə; kuboklar, Qran-pri, Günün zərbəsi yalnız 8-ball; reytinq bütün oyunlar üçün ortaqdır; test GameModeTests
- [x] Nüvə + müştəridə 9-top və sərbəst piramida: `GameMode`/`Games`, ortaq `Rules` (`NineBallRules`, `PyramidRules`), `TableSpec.Pyramid()` (dar luzalar) + `PhysicsParams.Pyramid()` (68 mm, physics.json "pyramid"), 10-toplu romb və 15+1 piramida düzümü, istənilən daşla vurma (`Shot.Ball`, replay v2), bot hər üç oyunda; müştəridə Rejimlər kartları → seçim pərdəsi (reytinq / dost / bot), rejimə görə dünya yenidən qurulur, piramida daş dəsti (`BallSets/pyramid`), daşa toxunub vuran daşı seçmək, HUD-da hədəf/xal; test GameModesTests (core)
- [x] Snuker (15 qırmızı + 6 rəngli, 22 top): `SnookerRules` (qırmızı → rəngli növbəsi, rənglilər ardıcıl, faul = max(4, dəyər) rəqibə, rəngli faulda geri qayıdır, D-dən top əldə, qara ilə və ya rəqib çata bilməyəndə freym bitir, bərabərlikdə qara yenidən), `TableSpec.Snooker()` (dar dairəvi luzalar), `PhysicsParams.Snooker()` (48 mm, physics.json "snooker"), `Rules.Phase` + `Msg.phase`, `Foul.WrongPot`, bot D-də yer seçir və nazik qırış vurur; server "snooker" növbəsi/dost kodu, bitmə səbəbi `frame`; müştəridə Snuker kartı, 22 topluq dəst (`BallSets/snooker`), stolda baulk xətti + D + nöqtələr, HUD-da xal və "QIRMIZI · 147 QALIB", faulda "rəqibə +N"; admin təkrarında snuker rəngləri; test SnookerTests (core), GameModeTests (server)
- [x] "Oyna" ekranı oyun növünə görə: yuxarıda 4 plitə (8-top, 9-top, Piramida, Snuker; hər birində çəkilmiş kiçik stol və düzülüş, `MatchGame.Modes.cs`), seçim yadda qalır (`kiy.game`), altında qayda sətri; Reytinqli duel / Dost dueli / Məşq seçilən növü oynayır; köhnə 9-top/Rus/Snuker kartları götürülüb
- [x] Admin-də oyun növü: Matçlar cədvəlində "Oyun" sütunu + filtr, matç səhifəsində və başlığında, Canlı siyahıda və otaqda, oyunçunun matç tarixçəsində (server `match_stats` → `matches.game`), İcmal-da "Oyun növləri" diaqramı (`/admin/kpis` → `games`)
- [x] Dost dueli kartında kodun iki dəfə görünməsi: dizaynın nümunə kodu `display:none` ilə gizlənir (BakedWords onu yenidən göstərirdi)
- [ ] Cihaz attestasiyası (Play Integrity / App Attest), Google/Apple hesab bağlama, Firebase (Android uzaq push): mağaza hesabları lazımdır
- [ ] Mağazalarda məhsullar, hesablar, beta və yumşaq buraxılışın özü: sənin addımların (docs/LAUNCH.md)

## Analizdən sonrakı iş (29.11.2026)
- [x] Hər şey admindən: əşya redaktoru (Kataloq → "Yeni əşya" / "Redaktə": növə görə rəng və material sahələri, AZ/EN/RU/TR ad, kart mətni və CSS stili, qiymət, şəkillər, gizlət / sil), Paketlər səhifəsi; stillər (`cosmetics-style.json`) indi `catalog.json` "styles"-dadır və serverdən gəlir; dəyişiklik onlayn telefonlara dərhal gedir; importer admin dəyişikliklərini saxlayır; test CatalogEditTests, CatalogEditorTest
- [x] Əşya studiyası (admin → Kataloq → "Yeni əşya" / "Redaktə", `ItemStudio.php`): 4 addım (növ şəkilli düymələrlə → ad və nadirlik → görünüş → satış), sağda canlı mağaza kartı; görünüş Azərbaycanca sözlər, rəng seçiciləri və hazır rəng dəstləri ilə (kiy, stol, daş dəsti, çərçivə, ad lövhəsi, effektlər, emosiya; avatar və dekor üçün şəkil yükləmə); "Hansı əşyaya bənzəsin?" ilə mövcud əşyadan başlamaq; ID addan özü yaranır; qiymət üçün nadirliyə görə ipucu. Şəkilləri brauzer özü çəkir (`public/js/kiy/kiy-art.js`) və serverə göndərir: mağaza kartı, əşya şəkli, 3D kiy dərisi, 16 daş teksturası, çuxa, çərçivə halqası, emosiya ikonu. Kataloqda kiçik şəkillər (`/admin/kiy-art/…`: serverdəki, yoxdursa oyunun öz şəkli, `KIY_ART_DIR`). Simulyatorda yoxlanıb: studiyada yaradılan kiy mağazada və 3D-də görünür; test CatalogEditorTest
- [x] Matçdan çıxmaq məğlubiyyətdir: reytinqli növbədən başlayan bot matçında da "Təslim ol" və ya geri qayıtmamaq (30 san) uduzma sayılır və reytinq xalı aparır (botun gücünə görə Elo); bota qalib gəlmək isə xal vermir; test MatchTests
- [x] Liqa ekranında oyun seçimi: Liqa / Turnirlər açarının altında topları ilə seqment idarəsi, seçilən oyunda sürüşən qızılı fon
- [x] Bazanın ehtiyat nüsxəsi: `infra/backup/backup.sh` (compose `backup` xidməti: 6 saatdan bir `pg_dump`, 14 gün + 12 həftəlik, `pg_restore --list` ilə yoxlanır, istəyə görə rsync ilə kənara), `restore.sh` (RESTORE yazmaqla); atılan bazada sınanıb (dump → cədvəl silindi → bərpa → sətirlər qayıtdı)
- [x] Çökmə hesabatı (xarici xidmətsiz): telefon istisnaları və ön planda gözlənilmədən bağlanmanı (native çökmə / yaddaş) `crash` ilə göndərir (`CrashReporter.cs`), server qruplaşdırır (`crashes`, miqrasiya 12, gündə oyunçu başına 20), admin "Sistem → Çökmələr" (qruplar + stack); test CrashTests
- [x] Serverdən şəkillər (CDN əvəzi): `/content/manifest.json` + `/content/<yol>` (`Content.cs`), telefon çatışmayan/dəyişən şəkilləri yükləyir və diskdə saxlayır (`RemoteArt.cs`), kataloq da serverdən gəlir (yalnız fərqlidirsə, `catalog` + hash); admin "LiveOps → Məzmun" (yüklə/sil); test ContentTests. Animasiyalı avatarlar hələ yalnız tətbiqin içindən
- [x] Hər oyunun öz reytinqi (`game_ratings`, miqrasiya 13): növbə, Elo, matç sonu, `hello/profile` `ratings`; Liqa ekranında oyun tabları (8-top / 9-top / Piramida / Snuker) və həmin oyunun cədvəli; Oyna ekranında "Snuker · reytinq 1016"; admin oyunçu səhifəsində hər oyunun reytinqi; test Each_game_has_its_own_rating_and_leaderboard
- [x] Turnirlər hər oyunda: sürətli kubok seçilən oyunda toplanır (hər oyuna ayrıca), Günün kuboku həftənin gününə görə növbələşir, Qran-pri həftəsonları növbə ilə (yalnız həmin oyunun matçları xal verir); `progression.json` `dailyCup.games`, `grandPrix.games`; test GrandPrixTests
- [x] Günün zərbəsi bütün stollarda: `DailyPuzzle` (9-top kombinasiya/karambol, piramida sifarişli luza/svoyak, snuker qırmızı/rəng/snukerdən çıxış), oyunun öz qaydaları ilə yoxlanır, həftə ərzində çətinlik artır; stol üzrə cəhd və Təbaşir (`progression.json dailyShot.games`), dörd stol bonusu, ortaq seriya (miqrasiya 16); admin-də bugünkü tapmacalar və stol üzrə ayarlar; ekranda stol seçimi (simulyatorda yoxlanıb)
- [x] Mövsüm sonu (`SeasonCloser`, miqrasiya 14): ayın 1-də ən azı 5 reytinqli 8-top matçı oynayanlara liqaya görə mükafat + kubok, Qrossmeysterə "Mövsüm ustası" lövhəsi, sonra bütün reytinqlər 1000-ə doğru yarıyadək; admin Mövsüm səhifəsində bağlanmış mövsümlər; test SeasonTests
- [x] Kiy ustalığı: qələbələr taxılan kiyə yazılır (`cue_mastery`), 5 səviyyə (10/30/75/150/300) hərəsi bir dəfə Təbaşir verir, kiyin dibində qızılı halqalar (4-dən parlayır) hər iki oyunçuya görünür, əşya səhifəsində "Səviyyə 2 · 37/75 qələbə"
- [x] Qayda təlimi: 9-top, Piramida, Snukerin ilk oyunundan əvvəl 3 kartlıq qaydalar səhifəsi (oyunun kiçik stolu ilə), Oyna ekranında qayda sətrinə toxunanda yenidən açılır
- [x] Zərbəni paylaşmaq: nəticə ekranında "Paylaş" (server matçın ən yaxşı zərbəni replay-dən özü tapır), link panoya köçür, `kiy://watch/<id>` oyunda zərbəni təkrar-təkrar göstərir, `/r/<id>` veb səhifəsi; "Həftənin zərbəsi" (7 gündə ən çox baxılan, admin sancağı öndə) Turnirlərdə canlı matç yoxdursa; admin "Rəqabət → Həftənin zərbəsi"; test ShareTests. "Paylaş" telefonun öz pəncərəsini açır (Android ACTION_SEND, iOS UIActivityViewController, plaginsiz `NativeShare`); xəta olanda link panoya köçür
- [x] Zərbə kartı şəkil kimi: "Paylaş" telefonda 1080×1350 PNG kart da göndərir (`ShareCard.cs`: matçın son stol görüntüsü + Qələbə/Məğlubiyyət, adlar, dəqiqlik, seriya, müddət; UI Toolkit paneli RenderTexture-ə çəkir, `temporaryCachePath/share/kiy-shot.png`). Android: `Plugins/Android/KiyShare.androidlib` (FileProvider `${applicationId}.kiyshare`, `provider_paths.xml`), ACTION_SEND `image/png` + EXTRA_STREAM + EXTRA_TEXT + oxuma icazəsi; iOS: `KiyShare_Image` UIImage + mətn + link (iPad popover). Şəkil alınmasa əvvəlki kimi yalnız mətn və link; editor dəyişməyib; test ShareCardTests. [ ] Real cihazda yoxlanmayıb (WhatsApp/Telegram/Instagram, iPad)
- [x] Tərcümələr: 43 yeni açar EN/RU/TR; bütün 1034 açar avtomatik yoxlandı (yer tutucular, qarışıq hərflər, tərcüməsiz sətirlər). Doğma danışanla yoxlama yenə sizdədir
- [x] Bitki yarpağının ucu bortun yanında qalır (`room.py`), lampanın isti işıq ləkəsi stolun sol yuxarısında (`TableBuilder` "LampPool")
- [x] Admin: İqtisadiyyat / İrəliləyiş və Pass / Turnir ayarları formalı səhifələri (mükafatlar, qızıl paketləri, liqalar, tapşırıqlar, Pass, kariyera, nailiyyətlər, günün zərbəsi stol üzrə, kuboklar; canlı önizləmə, əşya seçimi, dəyişiklik siyahısı ilə təsdiq); server hər yadda saxlamada konfiqi yoxlayır; xam JSON redaktoru qabaqcıl yol kimi qalır
- [x] Studiya əşyaları oyunda yoxlanıb (stol, daş dəsti, çərçivə, ad lövhəsi): çərçivə halqası düzəldildi (avatarın iki qatı boyda çıxırdı)
- [x] Qalan studiya növləri simulyatorda yoxlanıb (29.11, admin → test oyunçu → iPhone 17 Pro simulyatoru; şəkillər `logs/qa-studio/`): luza effekti (daş düşəndə rəngli halqa + qığılcım), emosiya (matçda balon), yüklənmiş avatar (lobbi, profil, VS, matç kartı), yüklənmiş divar dekoru (profil otağı). Tapılıb düzəldilib: (1) studiyada yaradılan luza effekti oyunda heç nə göstərmirdi: hərəkət əşyanın id-sindən seçilirdi (`pocket_alov`), studiya əşyası tanınmayanda indi öz rəngində halqa + qığılcım (`CosmeticFx.Pocket`); (2) yüklənmiş avatar şəkli heç yerdə görünmürdü (yalnız animasiyalı avatarlar), indi dairəvi şəkil kimi (`Kit.AvatarFace`, `Screens.AvatarPicture`); (3) admin: avatar/dekor şəkli serverə getmirdi: boş "kart şəkli" sahəsi `reset([]) = false` verirdi, `filled(false)` onu fayl sayırdı, boş fayl göndərib xəta ilə dayanırdı (`CatalogForms::uploadPictures`, `ItemStudio::finish`); satış addımındakı ikinci `ownArt` yükləyicisi bu növlərdə gizlədildi; test CatalogEditorTest. Qırış izi tanınmayan id-də öz rəngində kometa, qələbə effekti öz rəngində atəşfəşanlıq çıxarır (`CosmeticFx.Trail`, `Celebrate.Victory`). [ ] Bu ikisi simulyatorda gözlə yoxlanmayıb. [ ] Emosiya ikonu studiyada kvadrat çəkilir (künclər balon rəngində)
- [x] Admin: səhifələr arası SPA keçid (`->spa(hasPrefetching: true)`): üst yükləmə zolağı (yalnız ~90 ms-dən uzun keçiddə), kliklənən menyu bəndi dərhal aktiv, köhnə səhifə solğunlaşır, yenisi yumşaq girir, yavaş səhifədə "Yüklənir…"; `public/js/kiy/page-transition.js`, Livewire-ın öz zolağı söndürülüb (`config/livewire.php`); hərəkəti azaltma seçiləndə animasiya yoxdur
- [x] Android `kiy://` linkləri APK-ya düşmürdü: `make android` Unity-ni son platformada (iOS) açırdı, `#if UNITY_ANDROID` redaktor kodu (DeepLinkManifest; iOS-da IosPush) kompilyasiya olunmurdu. `tools/unity.sh` build-ləri `-buildTarget` ilə açır; APK manifestində `scheme=kiy` yoxlanıb. [ ] Real telefonda link açılışı yoxlanmayıb

## İlk sessiya təcrübəsi (29.11.2026)
- [x] Yeni oyunçunun ilk 3 onlayn matçı: reytinqli növbə onu yalnız digər yeni oyunçularla cütləşdirir, yoxdursa adi gözləmədən sonra ən zəif bot (səviyyə 0, standart kiy/stol/daşlar), yenə "Məşq rəqibi" kimi göstərilir; həddlər `progression.json newPlayers`; bota qələbə reytinq vermir (əvvəlki kimi); Redis növbəsində də (`QueueEntry.Newbie`); test NewPlayerTests
- [x] İlk açılışda yükləmə büdcəsi: `RemoteArt` yalnız ekranda olanı yükləyir; serverin yeni əşyaları və sahib olunanların ön-yükləməsi yalnız ilk matçdan sonra və Wi-Fi-da; hər yükləmə logda bayt və sessiya cəmi ilə (`[KIY] content +…`). Əvvəl: hər matçda təsadüfi mağaza botu orta ~413 KB / 13 fayl (ən pisi ~2.8 MB) + açılışda adminin bütün yeni şəkilləri; indi ilk 3 matç 0 bayt
- [x] Uzun nişan xətti yalnız oflayn məşqdə (bota qarşı): matçda "Uzun xətt" düyməsi, ağ topun toxunmadan sonrakı yolu və hədəf topun yolu bortlardan əks olunaraq; onlayn, reytinqli, kubok, Günün zərbəsi, təlim və təkrarda kodla bağlıdır (`LongAim.Allowed`); test LongAimTests
- [ ] İlk sessiyanın baytları real telefonda (təmiz quraşdırma, log) ölçülməyib; uzun xətt və düymə gözlə yoxlanmayıb
- [ ] Admin "İrəliləyiş" formasında `newPlayers` sahələri yoxdur (xam JSON redaktorundan dəyişilir)
