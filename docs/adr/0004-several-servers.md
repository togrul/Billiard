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

## Niyə belə
- Yönləndirmə (redirect) müştəri dəyişikliyi və proxy-də instance ilə sticky routing tələb edirdi; hər iki tərəf eyni serverə keçənə
  qədər matç başlamır, uğursuz keçid üçün əlavə hallar yaranır. Relay ilə əlavə xərc bir Redis atlamasıdır (~1 ms), növbəli oyunda hiss olunmur.
- Room.cs-ə və oyun məntiqinə toxunulmur: relay sadəcə başqa çıxışı olan `Session`-dır.

## Hüdudlar (bilərəkdən)
- Tez kubok, gündəlik kubok, Qran-pri finalı **hər serverdə ayrıdır** (növbələri yerli). Bir neçə serverdə Qran-pri finalı hər
  serverdə öz onlayn finalçıları ilə başlayar və o biri serverdəki finalçını "gəlmədi" sayar: prod-da Qran-pri finalını bir serverə
  bağlamaq (və ya kubokları backplane-ə köçürmək) növbəti işdir.
- `/health`, admin "Canlı" (`/admin/live`, `/admin/live/{id}`) və onlayn sayı **bir serverin** göstəriciləridir.
- Host ölsə onun otaqları itir (bir serverdə də belədir); oyunçular yenidən qoşulub yeni matç axtarır.
- Redis əlçatmaz olanda klaster rejimində lobby əməliyyatları xəta verir (tik dayanmır, xəta loglanır). Redis-də saxlanan hər şey
  keçicidir; ehtiyat nüsxə lazım deyil. Redis Cluster deyil, tək Redis (skriptlər verilməyən açarları oxuyur).
- Admin panelin konfiqurasiya redaktəsi bütün replikalara çatmaq üçün `Economy:Dir` ortaq olmalıdır (compose-da `config` volume).

## Sınaq
`BackplaneTests`: eyni müqavilə hər iki tətbiqdə (yaddaşda iki üzvlü hub və Redis konteyneri), o cümlədən paralel cütləşdirmədə
təkrarsızlıq və heartbeat bitəndə ölü serverin izlərinin yox olması. `ClusterTests`: bir baza + bir Redis ilə iki real server
(`TestHost`): fərqli serverlərdəki oyunçular tam oyun oynayır, dost kodu, iki serverə növbə ilə yenidən qoşulma, tamaşaçı,
canlı siyahı, `replaced`, yayım, konfiqurasiya, admin `kick`.
