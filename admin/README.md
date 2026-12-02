# Kiy Admin

Kiy bilyard oyununun idarə paneli: Laravel 12 + Filament 5.

## Əsas qayda

Panel oyunun PostgreSQL bazasına **heç vaxt** qoşulmur. Bütün oxu və yazı oyun serverinin Admin API-si ilə HTTP üzərindən gedir
(`server/Kiy.Server/AdminApi.cs`, `Authorization: Bearer <token>`). Valyuta verilməsi də serverdə `Wallet.Post` ilə, ledger-ə yazılaraq olur.
Panelin öz SQLite bazasında (`database/database.sqlite`) yalnız admin istifadəçiləri (Filament girişi) saxlanılır.

## Quraşdırma

```bash
cd admin
composer install
cp .env.example .env
php artisan key:generate
touch database/database.sqlite
php artisan migrate
php artisan make:filament-user      # ad, e-poçt, parol soruşur
npm ci && npm run build             # bildirişlər (Sonner) üçün React adası → public/build
```

**Deploy addımı:** `public/build` git-də yoxdur (`.gitignore`), ona görə hər deploy-da `admin/` qovluğunda `npm ci && npm run build`
işə salınmalıdır. Build olmadan panel açılmır (Vite manifesti tapılmır). Testlər build tələb etmir (`withoutVite()`).

### Production

`deploy/release.sh` (serverdə, `admin/` içində, kod yeniləndikdən sonra): `composer install --no-dev`, `npm ci && npm run build`,
`public/hot`-u silir, `migrate --force`, `php artisan optimize` (config, route, event, view keşi) və `php artisan filament:optimize`
(Filament komponentləri və Blade ikonları). `.env`-də `APP_ENV=production` və `APP_DEBUG=false` olmalıdır, yoxsa skript dayanır.
Sonra php-fpm yenidən yüklənir. OPcache açıq olmalıdır. `.env` dəyişəndə `php artisan optimize` yenidən işə salınır, çünki config keşdədir.

Veb-server nümunəsi `deploy/nginx.conf.example`-dadır:
- gzip;
- `/build`, `/css`, `/js` üçün bir illik `immutable` keş: panel bu faylları `?v=<fayl vaxtı>` ilə yükləyir, Vite faylları hash-lidir;
- şriftlər üçün 30 günlük keş.

Lokal qeyd: Herd-də hər PHP sorğusu ~120 ms əlavə vaxt aparır (SPX, dump-loader, `pcre.jit=0`). Boş PHP faylı da bu qədər çəkir,
ona görə panelin sürətini lokalda yox, production ayarları ilə ölçün.

### Görünüş: Beautiful UI komponentləri

Panelin bəzi hissələri [Beautiful UI](https://www.beautifului.dev) komponentlərindən köçürülüb (MIT, © 2026 Shane Levine; lisenziya qeydi hər faylın başında):

- **Təsdiq pəncərələri** (`->requiresConfirmation()`) Recommendation Card kimi görünür: başlıq (`"Fel: Ad"` başlığında ad çip olur),
  izahda rəqəm / fayl / "geri qaytarılmır" dəyər həbləri, solda risk göstəricisi (təhlükəli əməliyyat qırmızı), sağda həb düymələr;
  təsdiqdən sonra kart bir anlıq "Təsdiqləndi" vəziyyətində qalıb sönür. Görünüş `resources/views/vendor/filament-actions/action-modal.blade.php`
  (Filament görünüşünün üzərindən yazılıb — Filament yenilənəndə müqayisə edin) və `app/Support/Bui.php`.
- **Sihirbaz addımları** (Əşya studiyası) Approval Card addımları kimi: fırlanan "2 / 4" sayğacı, addım yuxarı/aşağı sürüşür.
- **Menyu**: GlideMenu (üzərinə gələndə vurğu bəndlər arasında sürüşür), aktiv bənd, yığılan menyu (16rem ↔ 52px).
- **İcmal**: Insight Cards — səhifələnən kartlar, qrafik üzərində siçanı gəzdirəndə / sürüşdürəndə həmin günün dəyəri; ox düymələri ilə də.
- **Bildirişlər**: bütün Filament bildirişləri [Sonner](https://sonner.emilkowal.ski) ilə göstərilir (`resources/js/toasts.jsx`,
  `resources/views/vendor/filament-notifications/notifications.blade.php`).

Fayllar: `public/css/kiy-bui.css`, `public/js/kiy/bui.js` (hər ikisi `resources/views/filament/styles.blade.php`-dən yüklənir).
Hərəkətlər `prefers-reduced-motion` açıq olanda söndürülür.

`.env`-də:

| Dəyişən | Mənası |
|---|---|
| `KIY_API_URL` | oyun serverinin ünvanı, standart `http://localhost:8787` |
| `KIY_API_TOKEN` | serverin `Admin:Token` dəyəri ilə eyni, ən azı 16 simvol |
| `KIY_API_TIMEOUT` | sorğu vaxt limiti, saniyə (standart 8) |

Serveri tokenlə işə salmaq (repo kökündən):

```bash
dotnet run --project server/Kiy.Server -- --Admin:Token=<16+ simvol> --Store:AllowFake=true
```

Serverdə token yoxdursa, Admin API bağlıdır və panel "Admin API tokeni qəbul edilmədi" yazır.

## İşə salmaq

```bash
make admin                     # repo kökündən: php artisan serve --port=8000
# və ya
cd admin && php artisan serve
```

Sonra `http://localhost:8000/admin`. Herd ilə: `admin/` qovluğunu Herd-ə əlavə edin (`herd link kiy-admin`) və `http://kiy-admin.test/admin` açın.

## Səhifələr

Menyu qrupları: **Oyun**, **Oyunçular**, **İqtisadiyyat**, **LiveOps**, **Rəqabət**, **Sistem**. Hər səhifə yalnız Admin API ilə işləyir (`docs/ADMIN_API.md`).

- **İcmal** (`/admin`): KPI kartları və "Müşahidələr" kartları: DAU / yeni oyunçular, gəlir / alışlar, matçlar / sessiyalar (14 gün, qrafik üzərində gəzdirəndə günün dəyəri), oyun növləri (`/admin/kpis`); server sağlamlığı: versiya, iş vaxtı, yaddaş, baza ölçüsü, push və mağaza açarları (`/admin/system`); canlı saylar, hər 5 saniyə (`/admin/live`); son admin əməliyyatları (`/admin/audit`). Sağlamlıq, canlı və audit kartları səhifə açıldıqdan sonra ayrıca yüklənir.
- **Oyun → Matçlar**: matç ID, oyunçu ID, handle və ya ad üzrə axtarış, növ filtri, 50-lik səhifələr (`/admin/matches`). Matç səhifəsi: oyunçular, nəticə, oyunçu statistikası, xam replay mətni və **replay pleyeri**.
- **Replay pleyeri**: server matçı öz fizikası ilə yenidən hesablayır (`/admin/matches/{id}/replay`), panel masanı yuxarıdan çəkir: mahud, bortlar (serverin `cushions` seqmentləri ilə, cib ağızları daxil), ciblər, 8-top rəngləri (9–15 zolaqlı, 8 qara, ağ top), nömrələr. Oynat/pauza, əvvəlki/növbəti zərbə, bütün matç boyu sürüşdürmə, 0.5×/1×/2×/4× sürət, top izləri, masanı çevirmək (üfüqi/şaquli). Zərbədən əvvəlki kadrda nişan xətti və kiy; zərbə paneli: kim vurdu, bucaq, güc zolağı, fırlanma nöqtəsi, salınan toplar (0 = ağ top da düşdü), faul, növbə, qruplar, ilk toxunuş, əldə top. Sağda klikləyib keçilən zərbə siyahısı. Klaviatura: boşluq, ← →. `valid: false` olanda `mismatchAt` addımından etibarən xəbərdarlıq göstərilir.
- **Oyun → Canlı**: otaqlar və kuboklar, hər 3 saniyə yenilənir (`/admin/live`). Otağa basanda canlı masa: brauzer hər saniyə otağı soruşur (`/admin/live/{id}`) və eyni çəkici ilə göstərir; otaq bitəndə "Otaq tapılmadı".
- **Oyunçular**: axtarış, sıralama (yeni / reytinq), status filtri (aktiv / bloklanıb), onlayn nişanı. Profil tabları: Profil (irəliləyiş, klub, mövsüm keçidi, kuboklar, balanslar, taxılanlar), İnventar (silmək), Matçlar (replay-ə keçid), Alışlar, Anti-cheat, Ledger. Əməliyyatlar (hamısı təsdiq pəncərəsi ilə): valyuta ver/al, əşya ver (kataloqdan seçmə), əşya sil, adı dəyiş, reytinqi təyin et, oyundan çıxar, blokla / bloku aç.
- **Oyunçular → Anti-cheat**: şübhə növbəsi; hər sətirdə oyunçunun son matçları replay-ə keçid kimi.
- **Oyunçular → Klublar**: axtarış; klub səhifəsində üzvlər, üzvü çıxarmaq və klubu bağlamaq (təsdiqlə).
- **İqtisadiyyat → Kataloq**: slot / növ / nadirlik filtri, axtarış, sıralama; qiymət, sahib sayı, satılıb/limit; sətirdə "Qiymət" (təbaşir və ya qızıl, biri 0). Altında paketlər, qızıl paketləri və tədbir pəncərələri (yalnız baxış).
- **İqtisadiyyat → Ledger**: oyunçu ID və valyuta filtri, 100-lük səhifələr (`?player=<id>` ilə açmaq olar). **Alışlar**: mağaza alışları.
- **LiveOps → Tədbir pəncərələri**: ad, başlama, bitmə (UTC); əlavə et / sil, təsdiqlə saxla (`PUT /admin/liveops/events`). Server rədd edərsə səbəbi səhifədə görünür.
- **LiveOps → Konfiqurasiya**: economy / catalog / progression faylları böyük JSON redaktorunda. JSON sintaksisi brauzerdə hər düymədə yoxlanılır, səhv JSON göndərilmir; server yoxlaması (400) mətni olduğu kimi göstərilir. Tarixçə və "Bərpa et" (təsdiqlə). Ctrl/⌘+S saxlayır.
- **LiveOps → Push bildiriş**: başlıq, mətn, bir oyunçu və ya seqment (ölkə, reytinq aralığı, N gün gəlməyənlər). "Kimə gedəcək?" heç nə göndərmədən sayı göstərir (`/admin/push/preview`); "Göndər" bu sayla təsdiq soruşur.
- **Rəqabət**: reytinq cədvəli (ölkə filtri), Grand Prix (həftəsonu seçimi, sıralama, finalçılar, mükafat ödənib/ödənməyib), mövsüm və keçid xülasəsi + bütün kuboklar, günün zərbəsi (qrafik + cədvəl).
- **Sistem**: audit jurnalı (hər admin yazısı, kim etdi), analitika hadisələri (hadisə × gün).

Server əlçatan olmayanda, token səhv olanda və ya endpoint/qeyd tapılmayanda heç bir səhifə 500 vermir: səhifədə Azərbaycanca izah göstərilir.

## Təhlükəsizlik

- Token yalnız serverdə (`KiyApi`) istifadə olunur, brauzerə heç vaxt getmir. Replay pleyeri və canlı masa məlumatı panelin öz girişli ünvanlarından alır: `/admin/kiy/matches/{id}/replay` və `/admin/kiy/live/{id}` (`KiyProxyController`), bunlar API-yə tokenlə özləri müraciət edir. Girişsiz sorğu login-ə yönəlir (JSON sorğuda 401).
- Hər API sorğusunda `X-Admin-User: <daxil olmuş adminin e-poçtu>` göndərilir, server bunu audit jurnalına yazır.

## Testlər

```bash
php artisan test
```

Testlər `Http::fake()` ilə işləyir, real server lazım deyil (`tests/Concerns/FakesKiyApi.php` cavabları `docs/ADMIN_API.md` formasındadır). Hər səhifə, hər əməliyyat, token və `X-Admin-User` başlıqları, xəta halları (server yox, səhv token, 404, 500) və proksinin girişsiz bağlı olması yoxlanılır.
