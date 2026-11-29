# ADR 0004: Bir neçə oyun serveri (Redis backplane, otaq bir serverdə, oturum relay ilə)

**Vəziyyət.** Qəbul edildi. Standart rejim dəyişmir: `Redis:Connection` boşdursa bir server, hər şey yaddaşda (əvvəlki kimi).

## Problem
Lobby növbəni, dost kodlarını, kim onlayndır və hansı otağın harada olduğunu proses yaddaşında saxlayırdı. İki server olanda
fərqli serverlərə qoşulmuş iki oyunçu bir-birini tapmır, dost kodu o biri serverdə tanınmır, admin dəyişikliyi yalnız bir serverə çatır.

## Qərar
1. **`IBackplane`** (`server/Kiy.Server/Cluster/`) serverlərin razılaşmalı olduğu hər şeyi saxlayır: oyun növünə görə reytinq növbəsi,
   dost kodları, onlayn olma (oyunçu → server + oturum açarı), otaq kataloqu (oyunçu/otaq → server), canlı otaq siyahısı,
   serverlər arası mesajlar. İki tətbiqi var:
   - `MemoryBackplane`: bir server (standart). `Shared = false`; Lobby heç bir klaster yoluna girmir, davranış əvvəlki kimidir.
   - `RedisBackplane` (StackExchange.Redis 2.13.17): `Redis:Connection` dolu olanda.
2. **Otaq bir serverdə yaşayır (host).** Reytinqdə növbəyə əvvəl girənin serveri, dost duelində kodu yaradanın serveri.
   O biri oyunçunun WebSocket-i öz serverində qalır; hostda onun oturağı **relay `Session`**-dır: göndərilən hər mesaj Redis pub/sub ilə
   soket olan serverə gedir, oyunçunun `shot`/`aim`/`emote`/`leave` mesajları eyni yolla hosta qayıdır. Room.cs dəyişmədi.
3. **Telefon və proxy dəyişmir.** "Get X serverinə qoşul" yönləndirməsi və ya sticky routing lazım deyil: WebSocket açıldığı serverdə qalır.
   Caddy replikalar arasında sadə balans edir (`infra/Caddyfile`-da şərh kimi `dynamic a`).
4. **Atomiklik.** Növbəyə yazma, cütləşdirmə, dost kodunu götürmə Lua skriptləridir: iki server eyni anda cütləşdirsə də bir oyunçu iki dəfə verilmir.
   Cütləşdirmə bir serverdəki ilə eyni taramadır (növbə sırası, pəncərə = 100 + 40 × gözlənilən saniyə, ikisinin kiçiyi).
   Botu yalnız oyunçunun öz serveri verir (8 san sonra).
5. **Ölü server.** Hər server `inst:<ad>` açarını 10 san TTL ilə hər ~3 san yeniləyir. Ölmüş serverin növbə yazıları, kodları, onlayn
   qeydi, otaqları və canlı sətirləri dərhal nəzərə alınmır, rast gəlinəndə silinir. Təmiz dayananda açar dərhal silinir.
6. **Yenidən qoşulma.** Oyunçu istənilən serverə qayıda bilər: o server kataloqdan hostu tapır, hosta `attach` göndərir, host oturağı
   yeni relay ilə bərpa edir (`match_start resume`). Hostun özünə qoşulsa, adi yerli bərpa.
7. **Nəticə.** Reytinq, qələbə/məğlubiyyət, mükafatı host hesablayır və bazaya yazır; oyunçunun öz serveri `match_end`-dən öz
   `Player` nüsxəsini yeniləyir. Hesab başqa serverdə oynamış ola bildiyi üçün klaster rejimində girişdə `Player` bazadan yenilənir
   (oyun sayı azalmırsa: hələ yazılmamış nəticə geri qaytarılmır).
8. **Yayımlar və admin.** `Lobby.Broadcast` bütün serverlərə gedir. Konfiqurasiya dəyişəndə (`ConfigChanged`) o biri serverlər
   faylları yenidən oxuyur, sonra `catalog`/`prices` göndərir. Admin `grant`, `rename`, əşya dəyişikliyi, `kick`, `ban` oyunçunun soketi
   olan serverdə icra olunur (`PushElsewhere`). Dost siyahısında və admin paneldə "onlayn" bütün serverlərə baxır.

9. **Turnirlərin bir sahibi var** (`Lobby.Tournaments.cs`). Otaq hostu ilə eyni icarə: backplane-də açar → server, sahibin ürək
   döyüntüsü yaşadıqca keçərlidir (`Claim`/`Owner`/`Save`/`Load`/`Drop`/`Orphans`; Redis-də `own` və `tour` hash-ları, Lua ilə atomik).
   Açarlar: `q:<oyun>` (həmin oyunun tez kubok yığılması: kim ilk qoşulubsa onun serveri), `c:<kubok id>` (oynanan kubok: tez,
   gündəlik və ya Qran-pri finalı; onu başladan server), `daily` (gündəlik kubok qeydiyyatı), `gp:<həftəsonu>` (başlamağı gözləyən final).
   - Başqa serverdəki oyunçu sahibə `cup_join`/`cup_leave`/`daily` göndərir; sahib onu relay `Session` ilə oturdur (reytinq otağı kimi),
     cədvəl, `match_start`, `cup_end` və hesabat relay ilə gəlir. Sahib oyunçunu `Where` ilə hər dəfə tapır: oyunçu başqa serverə
     qayıtsa da çatır. Başqa serverdəki otaqda oynayan oyunçunun cütü (`RoomHostOf`) o matç bitənə qədər gözləyir.
   - Qran-pri: hər server `GrandPrixPayer` işlədir, həftəsonunu yalnız biri ödəyir (`gp_paid`) və finalın sahibi olur; finalçıların
     kartları (`Accounts.Cards`) planla saxlanır, ona görə başqa serverdə onlayn olan finalçı "gəlmədi" sayılmır. Başqa server
     `GrandPrixFinalIn` və gündəlik kubok vəziyyətini (`Daily`) saxlanmış vəziyyətdən oxuyur.
   - Həftənin zərbəsi (`WeeklyShots.cs`): canlı oyun yoxdur, ona görə icarə də yoxdur. Hər server `WeeklyShotCloser` işlədir,
     bitmiş həftəni `weekly_shot_paid` sətrini ilk yazan server eyni tranzaksiyada ödəyir (Qran-prinin `gp_paid`-i kimi);
     ödənişlərin açarları `wshot:<həftə>:<oyunçu>:chalk|gold|prize`, kubok və əşyadan əvvəl sıfır məbləğli `:prize` işarəsi.
     Həftənin tapmacası `weekly_shots`-da yazılır, ona görə bütün serverlər eyni tapmacanı verir.
   - Sahib hər dəyişiklikdən sonra (yeri ödəməzdən **əvvəl**) vəziyyəti saxlayır. Ürək döyüntüsü bitəndə başqa server açarı götürür
     (`Orphans` → `Claim`, saniyədə bir), vəziyyəti yükləyir və davam edir: oynanan matçlar yenidən başlayır, sahibi ilə birlikdə gedən
     oyunçu (soketi ölən serverdə idi) cütünü uduzur, artıq qərarlaşmış yerlər yenidən ödənir. Kubok id-si dəyişmir, ödəniş açarları
     (`cup:<id>:<oyunçu>`, `gp:<həftəsonu>:<oyunçu>:final`) eynidir, ona görə ikinci ödəniş heç nə etmir (exactly-once).
   - Açarı itirən server (məs. donub qalıb) növbəti `Save`-də `false` alır, turniri buraxır, heç nə ödəmir; iki server yarışsa da
     ledger-in unikal açarı ikinci ödənişi buraxmır. Qran-pri finalının yeri artıq üçün də: əşya və kubok qızıldan əvvəl verildiyi üçün
     `ApplyGrandPrixFinal`/`PayAbsentFinalist` əvvəlcə sıfır məbləğli `...:final` ledger işarəsi qoyur.
   - Bir serverdə (`Shared = false`) bunların heç biri işləmir: `Persist` heç nə etmir, `Reach` yerli oturumdur.

## Niyə belə
- Yönləndirmə (redirect) müştəri dəyişikliyi və proxy-də instance ilə sticky routing tələb edirdi; hər iki tərəf eyni serverə keçənə
  qədər matç başlamır, uğursuz keçid üçün əlavə hallar yaranır. Relay ilə əlavə xərc bir Redis atlamasıdır (~1 ms), növbəli oyunda hiss olunmur.
- Room.cs-ə və oyun məntiqinə toxunulmur: relay sadəcə başqa çıxışı olan `Session`-dır.

## Hüdudlar (bilərəkdən)
- Turnir sahibi ölsə onun otaqlarındakı matçlar yenidən oynanır; soketi həmin serverdə olan oyunçu başqa serverə vaxtında
  qayıtmasa cütünü uduzur (bir serverdə oflayn oyunçu kimi). Turnirin götürülməsi ürək döyüntüsü müddəti + ~1 san çəkir.
- Başqa serverdə oynanan gündəlik kubokun iştirakçısına oyunçunun öz serveri `in_cup` deməz (yoxlama sahibdədir); sahib onun cütünü
  o biri matç bitənə qədər gözlədir. Yenidən qoşulan oyunçu kubok cədvəlini növbəti dəyişiklikdə alır.
- Sahib cədvəli yayanda hər uzaq oyunçu üçün bir Redis sorğusu edir (`Where`); 64 yerlik gündəlik kubokda bu hiss olunmur.
- Admin "Canlı"-da kuboklar yalnız sahib serverdə görünür.
- `/health`, admin "Canlı" (`/admin/live`, `/admin/live/{id}`) və onlayn sayı **bir serverin** göstəriciləridir.
- Host ölsə onun otaqları itir (bir serverdə də belədir); oyunçular yenidən qoşulub yeni matç axtarır.
- Redis əlçatmaz olanda klaster rejimində lobby əməliyyatları xəta verir (tik dayanmır, xəta loglanır). Redis-də saxlanan hər şey
  keçicidir; ehtiyat nüsxə lazım deyil. Redis Cluster deyil, tək Redis (skriptlər verilməyən açarları oxuyur).
- Admin panelin konfiqurasiya redaktəsi bütün replikalara çatmaq üçün `Economy:Dir` ortaq olmalıdır (compose-da `config` volume).

## Sınaq
`BackplaneTests`: eyni müqavilə hər iki tətbiqdə (yaddaşda iki üzvlü hub və Redis konteyneri), o cümlədən paralel cütləşdirmədə
təkrarsızlıq və heartbeat bitəndə ölü serverin izlərinin yox olması. `ClusterTests`: bir baza + bir Redis ilə iki real server
(`TestHost`): fərqli serverlərdəki oyunçular tam oyun oynayır, dost kodu, iki serverə növbə ilə yenidən qoşulma, tamaşaçı,
canlı siyahı, `replaced`, yayım, konfiqurasiya, admin `kick`; iki serverdən dolan tez kubok (hamısı sahibdə oynanır, hər yer bir dəfə
ödənir), finalçıları iki serverdə olan Qran-pri finalı (hər iki server ödəyicini eyni anda işlədir, finalçı "gəlmədi" sayılmır),
sahibin çökməsi (`RedisBackplane.Crash`, `Redis:HeartbeatMs` = 1500): o biri server kuboku eyni id ilə götürür, sona çatdırır, hər yer
bir dəfə ödənir. `BackplaneTests`: turnir icarəsi hər iki tətbiqdə, donmuş sahib `Save` edə bilmir.
