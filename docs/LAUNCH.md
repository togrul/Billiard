# Buraxılış: qapalı beta → yumşaq buraxılış (AZ + TR) → qlobal

GAME_PLAN.md §5 M7. Kodda hazır olanlar və **sənin** etməli olduğun addımlar (hesablar, ödəniş, açarlar: bunları yalnız sən edə bilərsən).

## 1. Hesablar və şirkət (sən)
- [ ] Apple Developer Program (99 $/il; şirkət adına D-U-N-S nömrəsi lazımdır) → Team ID
- [ ] Google Play Console (25 $) → tərtibatçı hesabı
- [ ] Azərbaycandan ödəniş qəbulu: App Store Connect "Agreements, Tax, and Banking" və Play Console "Payments profile" (bank hesabı, vergi formaları)
- [ ] Domen (məs. `api.kiy.az`) və server (Hetzner / Coolify)

## 2. Mağaza məhsulları (sən; ID-lər koddadır)
`shared/config/economy.json`-dakı ID-lər hər iki mağazada **eyni** yaradılmalıdır:

| Məhsul ID | Növ | Qiymət |
|---|---|---|
| kiy.gold.80 | istehlak (consumable) | 0.99 $ |
| kiy.gold.450 | istehlak | 4.99 $ |
| kiy.gold.1000 | istehlak | 9.99 $ |
| kiy.gold.2200 | istehlak | 19.99 $ |
| kiy.gold.6000 | istehlak | 49.99 $ |
| kiy.gold.13000 | istehlak | 99.99 $ |
| kiy.starter.199 | istehlak olmayan (hesaba bir dəfə) | 1.99 $ |
| kiy.vip.monthly | avtomatik yenilənən abunə (1 ay) | 4.99 $ |

**VIP abunəsi** (`economy.json` → `vip`):
- App Store Connect: Subscriptions → yeni qrup "Kiy VIP" → məhsul `kiy.vip.monthly`, müddət 1 ay, 4.99 $. Billing Grace Period-u aç (16 gün tövsiyə). Abunə təsviri və ekran şəkli (VIP səhifəsi) tələb olunur. `economy.json` → `vip.termsUrl` (Apple standart EULA linki və ya öz şərtlərin) və `vip.privacyUrl` doldurulmalıdır: VIP səhifəsi onları alış düyməsinin altında göstərir (Apple 3.1.2 tələbi).
- Google Play Console: Monetize → Subscriptions → `kiy.vip.monthly`, base plan "monthly" (auto-renewing, 1 ay, 4.99 $), grace period + account hold açıq.
- Server bildirişləri: Apple üçün yuxarıdakı V2 URL (`/store/apple/notifications`) VIP-i də yeniləyir (DID_RENEW, DID_CHANGE_RENEWAL_STATUS, DID_FAIL_TO_RENEW, GRACE_PERIOD_EXPIRED, EXPIRED, REFUND, REVOKE). Google üçün: Play Console → Monetization setup → Real-time developer notifications → Pub/Sub topic; topic-ə **push** subscription: `https://<domen>/store/google/notifications?token=<KIY_GOOGLE_PUSH_TOKEN>`. Bundan əlavə server saatda bir bitməyə yaxın Google abunələrini Play API-dən yoxlayır.
- Açarlar repoda deyil: Google service account (`infra/secrets/google-play.json`, "View financial data" + "Manage orders and subscriptions" icazəsi), Apple `.p8`, `KIY_GOOGLE_PUSH_TOKEN` `infra/.env`-də.

İlk qızıl alışı ×2-dir (`firstPurchaseMultiplier`); mağaza təsvirində bunu yazmaq olar.

## 3. Server (kod hazırdır: `infra/`)
1. Serverdə: `infra/.env.example` → `infra/.env` (domen, DB parolu, `KIY_ADMIN_TOKEN` = 32+ təsadüfi simvol).
2. `infra/secrets/` qovluğu (git-də yoxdur): `google-play.json` (Play Console → API access → service account), `appstore.p8` (App Store Connect → Keys, In-App Purchase), push üçün `apns.p8` və `firebase.json` (aşağıda).
3. `docker compose -f infra/docker-compose.yml up -d --build` → Caddy `https://<domen>` üçün sertifikatı özü alır; telefon `wss://<domen>/ws`-ə qoşulur. Miqrasiyalar server açılanda özü işləyir.
4. Apple bildirişləri (geri qaytarma): App Store Connect → App → App Store Server Notifications V2 → `https://<domen>/store/apple/notifications`.
5. Yoxla: `curl https://<domen>/health`.
6. Ehtiyat nüsxə: `backup` xidməti 6 saatdan bir `pg_dump` edir (`backups` volume, 14 gün + 12 həftə). Kənar nüsxə üçün (tövsiyə): Hetzner Storage Box və ya başqa SSH hədəfi, `KIY_BACKUP_RSYNC` + açar `infra/secrets/backup-ssh/id_ed25519`. Bərpa: `docker compose -f infra/docker-compose.yml stop server`, sonra `docker compose -f infra/docker-compose.yml run --rm backup /backup/restore.sh /backups/<fayl>.dump`. Ayda bir dəfə bərpanı sınaq bazasında yoxlayın.
7. Şəkillər (`content` volume): admin paneldə "Məzmun" səhifəsindən yüklənir, telefonlar növbəti açılışda alır. Çökmələr: admin "Sistem → Çökmələr".
8. Bir neçə oyun serveri (lazım olanda; standart: bir server, Redis yoxdur). `docs/adr/0004-several-servers.md`:
   - `infra/.env`-ə `KIY_REDIS=redis:6379`; `docker-compose.yml`-də `server` altında `- config:/app/config` sətrini aç (admin konfiq redaktəsi bütün replikalara çatsın).
   - `infra/Caddyfile`-da şərhdəki `dynamic a` blokunu aç (bütün replikalara paylanma; sticky session lazım deyil).
   - `docker compose -f infra/docker-compose.yml --profile cluster up -d --build --scale server=2`.
   - Bilinən hüdudlar: kuboklar və Qran-pri finalı hər serverdə ayrıdır, `/health` və admin "Canlı" bir serverin göstəricisidir (ADR-də).

## 4. Admin panel (`admin/`)
`admin/README.md`: `KIY_API_URL=https://<domen>`, `KIY_API_TOKEN=<KIY_ADMIN_TOKEN>`. Panel öz kompüterində işləyir (`make admin`) və yalnız serverin Admin API-si ilə danışır (`docs/ADMIN_API.md`): göstəricilər, matçlar və təkrar (stolda zərbə-zərbə), canlı otaqlar, oyunçular (valyuta/əşya vermə, ad, reytinq, ban, çıxarma), anti-çit, kataloq və qiymətlər, tədbir pəncərələri, konfiq redaktoru (tarixçə ilə), reytinq/Qran-pri/mövsüm, klublar, push seqmentləri, audit jurnalı. Serverdə `/admin/*` yolunu Caddy-də yalnız öz IP-nə açmaq tövsiyə olunur.

## 5. Push bildirişləri
- iOS: Apple Developer → Keys → APNs key (.p8) → `infra/secrets/apns.p8`, `KIY_APNS_KEY_ID`, `KIY_APPLE_TEAM`. Xcode layihəsinə Push imkanı build zamanı özü əlavə olunur (`Editor/Automation/IosPush.cs`).
- Android: uzaq push üçün Firebase SDK lazımdır (layihədə hələ yoxdur). Server tərəfi hazırdır (FCM HTTP v1); Firebase əlavə olunanda `firebase.json` + `KIY_FIREBASE_PROJECT` kifayətdir. O vaxta qədər Android lokal xatırlatma göstərir (Günün zərbəsi, 19:00).

## 6. Store build-ləri
```bash
# Android (.aab, imzalı): yükləmə açarı repoda deyil
export KIY_SERVER_URL=wss://api.kiy.az/ws KIY_VERSION=1.0.0 KIY_BUILD=1
export KIY_KEYSTORE=~/keys/kiy-upload.keystore KIY_KEYSTORE_PASS=… KIY_KEY_ALIAS=upload KIY_KEY_PASS=…
make android-release        # → builds/android-release/kiy.aab

# iOS (TestFlight)
export KIY_SERVER_URL=wss://api.kiy.az/ws KIY_VERSION=1.0.0 KIY_BUILD=1 KIY_APPLE_TEAM=XXXXXXXXXX
make ios-release            # → builds/ios-release (Xcode: Product → Archive → Distribute → TestFlight)
```
Yükləmə açarı (sən, bir dəfə): `keytool -genkeypair -v -keystore kiy-upload.keystore -alias upload -keyalg RSA -keysize 2048 -validity 10000`; Play App Signing-i aktiv et.

## 7. Mağaza səhifəsi və hüquqi (sən; mətnlər aşağıda hazırdır)
- [ ] Məxfilik siyasəti səhifəsi (URL hər iki mağazada məcburidir): toplanan məlumat = qonaq id, ad, matç nəticələri, alışlar, anonim hadisələr (analitika), push tokeni; satılmır, reklam izlənməsi yoxdur.
- [ ] Hesab silmə: oyunda var (Ayarlar → Hesabı sil) — mağaza formasında göstər.
- [ ] Yaş reytinqi: qumar yoxdur, istifadəçi chat-ı yoxdur (yalnız hazır emosiyalar), alış var → adətən 4+/PEGI 3 ("In-app purchases" qeydi ilə).
- [ ] Apple: "Sign in with Apple" yalnız Google girişi əlavə olunanda məcburidir (hələ yalnız qonaq hesabı var).

Mağaza mətni (AZ): **Kiy — Bilyard Duelləri**. "Real fizika ilə 8-top bilyard. Reytinqli duellər, Günün kuboku, həftəsonu Qran-prisi və hər gün yeni tapmaca. Kiylər, stollar, daş dəstləri və animasiyalı avatarlarla öz stilini qur — hamısı yalnız görünüşdür, qalibi bacarıq müəyyən edir."

Mağaza mətni (TR): **Kiy — Bilardo Düelloları**. "Gerçek fizikli 8 top bilardo. Dereceli düellolar, Günün kupası, hafta sonu Grand Prix ve her gün yeni bir bulmaca. Istakalar, masalar, top setleri ve animasyonlu avatarlarla tarzını oluştur — hepsi yalnızca görünüş, kazananı yetenek belirler."

## 8. Qapalı beta (50–100 nəfər)
1. TestFlight (internal → external test qrupu) və Play Console "Closed testing" trekinə build yüklə.
2. Testçilər üçün: ilk girişdə təlim avtomatik açılır; problemi ekran şəkli ilə göndərsinlər.
3. Admin paneldə hər gün bax: anti-çit növbəsi, alışlar, D1.
4. Real cihazlarda ölç (TASKS.md-də açıqdır): FPS (orta Android-də 60), yaddaş, mobil şəbəkədə gecikmə.

## 9. Yumşaq buraxılış (Azərbaycan + Türkiyə)
- Hər iki mağazada ölkə məhdudiyyəti: yalnız AZ və TR.
- Hədəflər (GAME_PLAN §3.5): D1 ≥ 40%, D7 ≥ 15%, D30 ≥ 6%, ödəyən payı 2–4%, ARPDAU 0.05–0.15 $. Admin panelin göstəriciləri bunları göstərir.
- 2–4 həftə ölç, balansı `economy.json` / `progression.json`-da düzəlt (serveri yenidən başlatmaq kifayətdir), sonra qlobal.

## Kodda hələ olmayanlar (buraxılışdan əvvəl qərar)
- Cihaz attestasiyası (Play Integrity / App Attest): hər iki mağaza hesabı və SDK lazımdır; indiki qoruma serverin özü hesablamasına və statistik anti-çitə əsaslanır.
- Google / Apple ilə hesab bağlama (qonaq hesabı telefon dəyişəndə itir).
- Firebase (Android uzaq push).
