# Kiy — dizayn təhvili (Claude Code üçün)

Bu paket "Kiy" mobil bilyard oyununun UI dizaynını kodlaşdırmaq üçündür. Oyun planı: `docs/GAME_PLAN.md` (Unity 6 URP, şaquli ekran, Android + iOS).

## 0. Paketin tərkibi

| Yol | Nədir |
|---|---|
| `HANDOFF.md` | Bu sənəd: qaydalar, komponentlər, ekran-ekran spesifikasiya, qəbul meyarları |
| `tokens.json` | Rənglər, qradiyentlər, şrift, ölçülər, radiuslar, nadirlik və liqa rəngləri — **tək mənbə** |
| `reference/png/*.png` | Hər ekranın 2x skrinşotu (780×1688). Piksel müqayisəsi üçün etalon |
| `reference/html/*.html` | Hər ekranın canlı HTML versiyası. Brauzerdə açılır, DevTools ilə hər ölçünü dəqiq oxumaq olar |
| `reference/html/kiy.css` | Bütün vizual qaydaların CSS mənbəyi (sinif adları aşağıda komponentlərə bağlanıb) |
| `assets/noise.png` | Fon dəni teksturası (160×160, təkrarlanan) |

**Qızıl qayda:** ölçü, rəng və ya məsafə şübhəlidirsə — `reference/html/<Ekran>.html` faylını aç, elementi DevTools ilə ölç. PNG vizual etalondur, HTML isə rəqəmlərin mənbəyidir.

## 1. Claude Code üçün hazır tapşırıq (kopyala-yapışdır)

```
Sən Kiy bilyard oyununun Unity 6 klientində UI qatını qurursan.
Dizayn paketi: docs/design/kiy-design-handoff/ (HANDOFF.md, tokens.json, reference/).

1. Əvvəl HANDOFF.md-ni tam oxu, sonra tokens.json-u.
2. UI Toolkit (UXML + USS) istifadə et. Kodda sabit rəng/ölçü yazma: hamısı
   tokens.json-dan generasiya olunan USS dəyişənlərindən (Theme.uss) gəlsin.
3. Komponentləri §5-dəki sıra ilə qur, hər biri üçün ayrıca UXML şablon + USS.
4. Ekranları §6-dakı sıra ilə qur. Hər ekran bitəndə 390×844 Game view-da
   skrinşot çək və reference/png/ ilə yan-yana müqayisə et; fərqləri düzəlt.
5. Qradiyent, parıltı və kölgələr üçün §3.3-dəki "bake" yanaşmasını izlə.
6. Bütün mətnlər lokallaşdırma cədvəlindən gəlsin (AZ əsas, TR/RU/EN sonra).
7. Hər mərhələ sonunda §9-dakı yoxlama siyahısını keç.
Unity Editor açılmır: səhnələr koddan qurulur (tools/unity.sh üsulu).
```

## 2. Dizayn ideyası (bir cümlə)

**Gecə bilyard klubu:** tünd qara zal, isti pirinç/qızılı işıq, yaşıl mahud və qoz ağacı. Lüks hissi bahalı materialdan gəlir (metal kənarlar, dən, yumşaq işıq), rəng çoxluğundan yox. Qızılı rəng yalnız vacib olana verilir: əsas düymə, aktiv vəziyyət, status.

Prinsiplər:
- Hər ekranda **bir** qızılı əsas hərəkət (CTA).
- Satılan əşyalar yalnız kosmetikdir; bu, UI-da açıq yazılır ("Yalnız görünüş · zərbəyə təsir etmir").
- İnsan fiquru çəkilmir; avatarlar baş hərfli dairələrdir (sonra oyunçu şəkli ilə əvəz olunur).
- Emoji yoxdur; ikonlar xətti (stroke 1.8), 24×24 grid.

## 3. Texniki çərçivə

### 3.1 Ekran və miqyas
- Etalon kadr: **390×844** (iPhone 14/15). Bütün rəqəmlər bu kadrda verilib.
- `PanelSettings`: Scale Mode = *Scale With Screen Size*, Reference Resolution = 390×844, Screen Match = 0.5 (eni və hündürlüyü balanslaşdır). Planşetdə məzmun maks. 480 px enində mərkəzlənir.
- **Safe Area:** yuxarı məzmun `safeTop = 58` dəyərindən başlayır — bu, status bar + "notch" üçündür. Real cihazda `Screen.safeArea` ilə hesabla, 58-i sabit yazma. Saxta status bar çəkmə.
- Aşağı naviqasiya `bottom: 22` — home indicator üçün boşluq. Safe Area-ya bağla.
- Toxunma hədəfi minimum **44×44**.

### 3.2 Qatlar
1. **3D qat (URP):** stol, daşlar, kiy, işıq — yalnız Matç, Günün zərbəsi, Lobbi kartındakı mini stol və Profil otağı. Bu paketdəki 2D stol/daş/kiy rəsmləri **material və rəng istiqaməti** üçündür (ağac damarı, pirinç haşiyə, mahud dokusu, daşın parlaq nöqtəsi), 3D modelin özü üçün yox.
2. **UI qatı (UI Toolkit):** bütün HUD, menyu, kartlar, düymələr.
3. **Fon qatı:** ekran fonu qradiyenti + `noise.png` dəni (opacity 0.055, overlay).

### 3.3 USS məhdudiyyətləri və "bake" yanaşması
`kiy.css`-dəki bəzi effektlərin USS-də birbaşa qarşılığı olmaya bilər (radial/konik qradiyent, çoxqatlı box-shadow, mask, backdrop blur). Qayda:

| CSS effekti | Unity-də |
|---|---|
| Kart fonu + qızılı qradiyent kənar (`.card`, `.card.gold`) | 9-slice sprite (radius 18, 1px qradiyent kənar), 3 variant: neytral, gold, rarity |
| Qızılı düymə (`.btn-gold`) | 9-slice sprite (radius 16) + ayrıca "parıltı zolağı" sprite-ı, maska daxilində sağa sürüşən animasiya |
| Konik qızılı halqa (avatar, emblem, vint düyməsi) | Halqa sprite-ı (ölçüyə görə 2–3 variant) |
| Liqa daşı (`.lg`) | Hər liqa üçün hazır PNG/SVG (7 ədəd, @1x/@2x/@3x) |
| Valyuta: sikkə, təbaşir | İkon sprite-ları |
| Fon qradiyentləri (`.ph`, `felt-bg`, `ruby-bg`, `night-bg`) | Ekran ölçüsündə fon sprite-ı və ya sadə shader |
| Glow / drop shadow | Yumşaq kölgə sprite-ı (9-slice) elementin arxasında |
| Proqres halqaları (taymer, axtarış) | `Painter2D` ilə qövs (Arc) — dinamik dəyər |
| Şüşə panel (`.nav`, `.glass`) | Yarımşəffaf qaranlıq fon (rgba 14,14,17,0.92) — blur məcburi deyil, performansa görə |

Bake olunan bütün sprite-lar `Assets/UI/Sprites/` altında, @2x və @3x.

### 3.4 Şriftlər
- **Playfair Display** (600, 700, italik) — başlıqlar. **Inter** (400–800) — qalan hər şey. İkisi də OFL lisenziyalıdır.
- TextCore Font Asset yaradanda simvol dəsti: Latın + Latın Extended (**ə ğ ı İ ö ş ç ü**), Kiril, `№ · ± × —`.
- Rəqəmlər üçün tabular rəqəm (`tnum`) — xal, taymer, qiymət sütunları titrəməsin.
- Qızılı başlıq mətni (`.gt`) — TextCore qradiyent (vertex color gradient) ilə: yuxarı #FFF4D6 → aşağı #8E6125.

## 4. Tokenlər

Tam siyahı: `tokens.json`. Ən çox işlənənlər:

| Token | Dəyər | Harada |
|---|---|---|
| `ink` | #070708 | Əsas fon |
| `surface1/2/3` | #121215 / #18181D / #202027 | Kart, panel, aktiv seqment |
| `gold` / `goldHi` / `goldLo` | #E3BC6A / #FCE9B6 / #94672A | Aksent, CTA, aktiv |
| `goldText` | #F0CE83 | Qızılı kiçik mətn |
| `ivory` | #F5EDDE | Əsas mətn |
| `textMuted` / `textMuted2` | #9F988B / #6F695F | İkinci dərəcəli mətn |
| `felt` | #0B5C41 | Mahud, "felt" düymə |
| `emerald` | #56D3A4 | Uğur, onlayn, "Yeni" |
| `ruby` | #E2675E | Canlı, Mifik, taymer son 5 san, "Hesabı sil" |
| `sapphire` | #8DB3FA | Rəqib, dəvət |

Radius: 7 (tag) · 12 (kiçik) · 18 (kart) · 26 (böyük panel) · 24 (nav, stol).
Boşluqlar: ekran kənarı **20**, safeTop **58**, kart daxili 14–18, qruplar arası 8–14.

Kontrast: əsas mətn ivory/ink ≈ 17:1; muted #9F988B/ink ≈ 7:1. `textMuted2` yalnız 11 px+ köməkçi mətn üçün.

## 5. Komponentlər

Hər komponent üçün: CSS sinfi (etalon) → tövsiyə olunan Unity adı → spesifikasiya.

### 5.1 Düymələr — `.btn` → `KButton`
| Variant | Sinif | Hündürlük | Radius | Fon / mətn |
|---|---|---|---|---|
| Primary | `btn-gold` | 54 (hero 56) | 16 | qızılı metal qradiyent, mətn #241705, 700 15px |
| Felt | `btn-felt` | 54 | 16 | #17926A→#0B5A40, mətn ivory |
| Outline | `btn-line` | 54 / 48 | 16 | şəffaf, 1px qızılı (45%) kənar, mətn gold |
| Dark | `btn-dark` | 54 | 16 | #222228→#16161A, mətn ivory |
| Small | `+ btn-sm` | 40 | 12 | 13px |
| İkon | `.ib` | 44×44 | 14 | yarımşəffaf ağ, ikon 20 |

Vəziyyətlər: *pressed* — 0.97 miqyas + 6% qaraltma, 120 ms; *disabled* — opacity 0.4, parıltı yox; *loading* — mətnin yerində 18 px spinner. Primary düymədə parıltı zolağı hər 4 san-dən bir keçir (yalnız ekranda bir dənə CTA varsa).

### 5.2 Kart — `.card` / `.card.gold` → `KCard`
Radius 18, fon #17171B→#101013, 1px qradiyent kənar, kölgə e1. `gold` variantı: qızılı kənar + e2 + qızılı halo. Rarity kartları kənar rəngini `rarity.*.color`-dan alır.

### 5.3 Seqment, çip, tag
- **Seqment** `.seg` → `KSegment`: konteyner hündürlüyü 46, daxili düymələr 38, radius 15/11. Aktiv: #26262D fon, ivory mətn.
- **Çip** `.chip` → `KChip`: 34 hündürlük, pill. Seçilmiş: qızılı metal fon, tünd mətn. Üfüqi scroll siyahısında.
- **Tag** `.tag` → `KTag`: 22 hündürlük, radius 7, 9.5 px böyük hərf, aralıq 0.14em. Solunda 5 px fırlanmış romb (rəng = tag rəngi). Fon = rəngin 13%-i, kənar = 34%-i. Nadirlik: `r1..r5`, uğur: `rg`.

### 5.4 Valyuta — `.pill` + `.coin` / `.chalk` → `KCurrencyPill`
32 hündürlük, sol ikon 22 (Qızıl sikkə) / 18 (Təbaşir kubu), rəqəm 700 13px tabular. Toxunanda Mağazanın valyuta bölməsi açılır. Dəyər artanda rəqəm 400 ms ərzində sayaraq artır.

### 5.5 Avatar — `.av` → `KAvatar`
Ölçülər 30/40/46/68/84. Xarici 2 px konik halqa: qızılı (öz profil, lider), gümüşü/bürünc (2-ci/3-cü yer), sapfir (rəqib), `plain` (digərləri). Daxildə baş hərf, Playfair 700, ölçünün 42%-i. Onlayn nöqtəsi 12 px emerald, 2.5 px fon kənarı; "matçda" — gold.

### 5.6 Liqa daşı — `.lg` → `KLeagueGem`
Altıbucaq (en:hündürlük = 1:1.12), xarici metal kənar + daxili qiymətli daş + yuxarı parıltı. Roma rəqəmi Playfair. 7 liqa — `tokens.json → league`. Ölçülər: 13 (sətir daxili), 24, 36, 50, 62.

### 5.7 Proqres zolağı — `.bar` → `KProgress`
6 px (böyük 8), çökük yuva + qızılı qradiyent dolğu + ucunda 3×10 parlaq nöqtə. Variantlar: `em` (yaşıl), `ru` (qırmızı — tiraj).

### 5.8 Toggle — `.tg` → `KToggle`
46×28; açıq: yaşıl, düymə sağda ağ; bağlı: qaranlıq yuva, boz düymə. 220 ms spring.

### 5.9 Aşağı naviqasiya — `.nav` → `KBottomNav`
Üzən panel: sol/sağ 14, aşağı 22 (+safe area), hündürlük 70, radius 24. 5 bənd: **Lobbi · Rəqabət · Mağaza · Pass · Profil**. Bənd 64×56, ikon 23, yazı 10/600. Aktiv: goldHi rəng, yuxarıda 2 px parlayan xətt, altdan yumşaq qızılı işıq. Matç, VS, Nəticə, Əşya detalı, Günün zərbəsi, Dostlar, Ayarlar ekranlarında nav **gizlidir**.

### 5.10 Siyahı sətri — `.li`, `.lr`, `.fr` → `KListRow`
Hündürlük 50–60, sol avatar/ikon, mətn bloku (14/600 + 11.5 muted), sağda dəyər və ya düymə. Ayırıcı 1 px `hairline`.

### 5.11 Oyun primitivləri (2D istinad)
- **Daş** `.b`: ölçü `--d`, rəng `--c`; qatlar — parlaq nöqtə (33%,27%), mahuddan yaşıl əks-işıq (sağ-aşağı), kənar kölgəsi. Zolaqlı `.s`: kürəvi zolaq (bandın hündürlüyü 62%). Nömrə diski #F7F1E4. Ağ daş `.cb`.
- **Kiy** `.cue`: uc (mavi təbaşir 1.2%) → fil sümüyü həlqə (2.2%) → ağcaqayın val (45%) → pirinç birləşmə (2.6%) → naxışlı ön hissə (22%) → sarğı (14%) → dib. Ucdan dibə daralır. Rəng dəyişənləri: `--fa` ön hissə, `--ac` aksent, `--wr` sarğı, `--bt` dib. Bu bölgü 3D kiy modelinin material zonalarıdır.
- **Stol** `.tbl` + `.cloth`: qoz bort (damar + üst işıq), 1 px pirinç daxili haşiyə, mahud (toxunma dokusu + iki lampa işığı + kənar vinyet), pirinç halqalı luzalar, sədəf romb nişanlar.

## 6. Ekranlar

Hər ekran: `reference/png/NN_Ad.png` + `reference/html/Ad.html`. Koordinatlar 390×844 kadrdadır.

### 01 Açılış və giriş — `Splash`
- Fon `felt-bg`. Yuxarıda asılı pirinç lampa + işıq konusu; altında taxta üçbucaqda 15 daş (klassik düzülüş, 8 mərkəzdə).
- "Kiy" — hero (64, qızılı mətn), altında "BİLYARD KLUBU" etiketi iki tərəfdən solan xətlərlə, sonra italik şüar.
- Aşağı: **Qonaq kimi başla** (primary 56) → Lobbi; **Apple ilə davam et**, **Google ilə davam et** (dark). iOS-da Apple düyməsi Google-dan yuxarıda olmalıdır.
- Ən aşağı: dil seçimi (sol) və Şərtlər · Məxfilik linkləri (sağ).
- Animasiya: lampa işığı 600 ms-də yanır, daşlar yuxarıdan 40 ms fərqlə düşür, sonra mətn.

### 02 Lobbi — `Lobbi`
- Yuxarı: avatar 46 + ad + liqa daşı/xal → Profil; sağda Təbaşir və Qızıl pill-ləri → Mağaza.
- Əsas kart (gold, 282 h): sağda perspektivdə mini 3D stol, solda "Mövsüm 3 · 12 gün", "Reytinqli **duel**", "8-top · 1 qarşı 1", növbəti liqaya proqres, **OYNA** (primary, aralıq 0.18em) → Rejimlər.
- 3 kafel: Günün zərbəsi (emerald "Yeni · 6 gün"), Sürətli kubok (5/8), Məşq (Oflayn).
- Klub Pass zolağı: liqa daşı formalı səviyyə nişanı, proqres, ox.
- Gündəlik tapşırıqlar: bitmiş (yaşıl işarə, üstündən xətt), gedən (dairəvi proqres), sağda mükafat.
- Nav: Lobbi aktiv.

### 03 Oyna — `Rejimler`
- Başlıq: geri + "Masa seç" etiketi + "Oyna".
- Reytinqli duel kartı (mahud fonu, qızılı kənar, ±24 tag) → VS (əvvəl axtarış).
- Dost dueli → Dostlar; Turnirlər (qırmızı canlı nöqtə) → Turnirlər.
- Məşq kartı: Asan / Orta / Çətin seqmenti + **Başla** → Matç (bot).
- 9-top və Rus bilyardı: kilidli, "Tezliklə".
- Axtarış paneli (aşağıda üzən): fırlanan qövs + mərkəzdə 8 daşı, "Rəqib axtarılır", taymer, MMR pəncərəsi, **Ləğv et**. 15 san sonra mətn "Məşq rəqibi tapılır…" (bot qaydası, plan §2.5).

### 04 VS — `VS`
- Ekran diaqonal bölünür: yuxarı isti kəhrəba (sən), aşağı sapfir (rəqib); sərhəddə parlayan qızılı xətt.
- Hər oyunçu: avatar 84 (qızılı/sapfir halqa), ad Playfair 28, liqa + şəhər; "Ev sahibi stolu" tag-ı.
- Hər birinin vitrin kartı: kiy adı + nadirlik, kiyin özü, ustalıq sayı, daş dəsti (4 nümunə).
- Mərkəzdə VS medalyonu (128, konik halqa, arxada şüalar).
- Aşağı: stol adı + freym, geri sayım 3→1 → Matç.
- Animasiya: iki yarı kənarlardan sürüşür (300 ms), medalyon "zərbə" ilə böyüyür, haptic.

### 05 Matç — `Oyun`
- HUD (yuxarı, 52): iki oyunçu kartı. Növbəsi olan **gold** kart + avatar ətrafında taymer qövsü (25 san; son 5 san ruby). Altında öz qrupunun 7 mini daşı (salınmışlar 16% opacity, boz). Ortada 8 daşı + hesab "0 : 0".
- Stol (3D): ekranda x 46–344, y 150–690. Üstündə: nişan xətti (ağ, parlayan), xəyali daş (ghost), hədəf daşın yolu (qırıq xətt), ağ daşın sonrakı yolu (qızılı nöqtəli). Nişan xəttinin uzunluğu hamı üçün eynidir (plan §2.2).
- Sol: güc zolağı (28×430), aşağı çəkib buraxanda zərbə; tutacaq fil sümüyü; altında "62%".
- Sağ: dəqiq tənzimləmə çarxı (28×430), sürüşdürəndə nişan 0.1° addımla dönür, ortada qızılı göstərici.
- Aşağı: vint düyməsi (72, qızılı halqalı ağ daş, qırmızı nöqtə = vint nöqtəsi) → toxunanda vint paneli; mərkəzdə "Sənin növbən" + "Freym 1 · zərbə 3"; sağda emosiya düyməsi.
- Rəqibin növbəsində: HUD kartları yer dəyişir, mərkəz mətni "Nigar.k nişan alır", nişan xətti rəqibin rəngində (sapfir) canlı görünür, idarəetmə gizlənir.
- Tweak: mahud rəngi stol kosmetikasından gəlir (`#0B5C41`, `#1A4C8A`, `#6E1C27`, `#26262C`).

### 06 Nəticə — `Netice`
- Qələbə: kəhrəba fon, şüalar, dəfnə budaqları içində 8 emblemi, "Qələbə" (hero), alt mətn italik.
- Liqa kartı (gold): +24 (qızılı), proqres köhnə hissə tünd, yeni qazanılan hissə parlaq.
- Mükafat sətirləri: Təbaşir, Kiy ustalığı, Klub Pass XP.
- Statistika: Dəqiqlik · Seriya · Müddət (yuxarı/aşağı qızılı solan xətlər).
- **Revanş** (primary) + paylaş ikonu; **Lobbiyə qayıt** (outline).
- Məğlubiyyət variantı (çəkilməyib, eyni şablon): fon neytral `ink`, başlıq "Məğlubiyyət" ivory rəngdə, xal mənfi (ruby), şüa/dəfnə yox.

### 07 Rəqabət · Liqa — `Liqalar`
- Başlıq + "Mövsüm 3"; seqment Liqa | Turnirlər.
- Liqa kartı: daş 62, ad, xal, proqres, qalan gün, növbəti liqaya xal.
- Filtr çipləri: Qlobal · Azərbaycan · Bakı · Dostlar · Klub (üfüqi scroll).
- Kürsü (top 3): ortada 1-ci (tac, qızılı halqa, ən hündür postament), solda 2-ci (gümüşü), sağda 3-cü (bürünc).
- Siyahı 4-cü yerdən; "Sən" sətri aşağıda yapışqan (gold kart), həftəlik dəyişiklik yaşıl.
- Həftəlik/mövsümlük keçid: siyahının sağ üstündə kiçik seqment (dizaynda yox, əlavə et).

### 08 Rəqabət · Turnirlər — `Turnirler`
- Qran-pri kartı (gold, şüalar, qızılı kubok): "Seçmə gedir" + geri sayım, başlıq, izah, yer/xal/oyun bloku, mükafat (nömrəli kiy + kubok), **Seçmə oyna**.
- Sürətli kubok: 8 yer (dolu avatarlar + boş dairələr), "Qoşuldun".
- Günün kuboku: vaxt + **Xatırlat** (bildiriş icazəsi).
- Canlı final: qırmızı nöqtə, izləyici sayı, göz ikonu → tamaşa rejimi.
- "Giriş pulsuz" başlıqda — pullu giriş yoxdur (plan §3.4).

### 09 Mağaza — `Magaza`
- Başlıq + valyutalar; kateqoriya çipləri: Vitrin · Kiylər · Stollar · Daşlar · Effektlər.
- Vitrin kartı (Mifik): yaqut fon + şüalar, böyük kiy, "Mifik · məhdud", ad, "Nömrəli kiy · tiraj 500", qalan tiraj zolağı (ruby), qiymət → Əşya detalı.
- Gündəlik təkliflər (3 sütun, yenilənmə taymeri): şəkil (rarity rəngində işıq), tag, ad, qiymət.
- Başlanğıc paketi zolağı (mahud fonu) + **1.99 $** ağ düymə (mağaza qiyməti `StoreKit/Play Billing`-dən gəlir, sabit yazılmır).

### 10 Əşya detalı — `KiyDetal`
- Yaqut fon, iki nazik halqa, şüalar, diaqonal böyük kiy (altında kölgə). Yuxarıda: bağla, 360° bax, stolda bax.
- Tag-lar, ad (Playfair 40), təsvir; şüşə spesifikasiya bloku (Material · Uc · Effekt).
- "Yalnız görünüş · zərbəyə təsir etmir" — qalxan ikonu, emerald. **Hər əşya ekranında məcburidir.**
- Ustalıq yolu: Baza · Həkk (50) · Parıltı (150) · Aura (300).
- Aşağı: "Nömrən № 348" + **2 400 · Al** (primary). Alışdan əvvəl təsdiq paneli; alışdan sonra kiy "geyindirilsin?" sualı.

### 11 Klub Pass — `KlubPass`
- Başlıq "Klub *Pass*", mövsüm adı, qalan gün; səviyyə daşı + XP proqresi.
- İki sütun: Pulsuz | Premium, ortada səviyyə dairələri və qızılı xətt (keçilmiş hissə parlaq).
- Vəziyyətlər: alınıb (50% opacity + yaşıl işarə), alına bilər (emerald kənar, "AL" etiketi), kilidli (pirinç kilid), böyük mükafat (yaqut kart, mövsüm kiyi).
- Aşağı: **Premium aç 4.99 $** (primary) və **Premium+ 9.99 $ · +10 səv.** (outline). Qiymətlər mağazadan.

### 12 Profil otağı — `ProfilOtagi`
- Yuxarı 400 px: 3D otaq — qoz panelli divar, iki pirinç şəkil lampası, pirinç asılqanlarda 4 kiy, şüşə rəfdə kuboklar, nömrəli lövhə "№ 003 / 100", aşağıda süpürgəlik.
- Üzərində: bəyənmə sayı (şüşə pill), Ayarlar ikonu.
- Profil: avatar 68, ad, liqa/şəhər, VIP tag, **Vitrini düzəlt**.
- Statistika: Matç · Qələbə · Seriya · Kubok.
- Kolleksiya: Kiy 9/40, Stol 4/15, Daş dəsti 3/12 (mini proqres).
- Başqasının otağına baxanda: "Vitrini düzəlt" əvəzinə **Bəyən** (ürək) düyməsi.

### 13 Günün zərbəsi — `GununZerbesi`
- Fon yaşıl-qara. Başlıq + nömrə/tarix + seriya tag-ı (ruby, "6 gün").
- Tapşırıq kartı (gold): hədəf ikonu + mətn (daş nömrələri goldText).
- Stol: hədəf luzalar qızılı halqalarla parlayır; nişan və gözlənilən yol qırıq xətlə.
- Cəhdlər (3 zolaq), mükafat "+150 ×1.6"; **Zərbəni qur**.

### 14 Dostlar — `Dostlar`
- Fon `night-bg`. Gələn çağırış kartı (sapfir): avatar, "… duelə çağırır", qalan vaxt, rədd et (X) + **Qəbul**.
- Dost dueli kodu: `KIY · 48X2` (qızılı, geniş aralıq), kopyala, paylaş; "Reytinqə təsir etmir".
- Axtarış sahəsi (label + input).
- Siyahı: Onlayn (yaşıl nöqtə, **Duel**), Matçda (qızılı nöqtə, **İzlə**), Oflayn (50% opacity, son görülmə).

### 15 Ayarlar — `Ayarlar`
- Qruplar: **Oyun** (zərbədə yaxınlaşma, vibrasiya, nişan xəttinin rəngi — 3 rəng), **Səs** (musiqi, effektlər — slayder), **Hesab** (dil, Apple bağlıdır, Google bağla, bildirişlər, alışları bərpa et), məxfilik, **Hesabı sil** (ruby, təsdiq pəncərəsi ilə — mağaza tələbi).
- Hər sətrin solunda 28 px qızılı ikon medalyonu.
- Ən aşağı: versiya və oyunçu ID.

## 7. Naviqasiya xəritəsi

```
Splash ──► Lobbi ◄──────────── BottomNav (Lobbi · Rəqabət · Mağaza · Pass · Profil)
Lobbi ──OYNA──► Rejimler ──Reytinqli duel──► [axtarış] ──► VS ──► Oyun ──► Netice
                       ├─Dost dueli──► Dostlar ──Qəbul/Duel──► VS
                       ├─Turnirlər──► Turnirler
                       └─Məşq·Başla──► Oyun (bot)
Lobbi ──kafel──► GununZerbesi ──► Oyun (tapmaca)
Netice ──Revanş──► VS     Netice ──Lobbiyə──► Lobbi
Rəqabət: Liqalar ⇄ Turnirler (seqment)
Magaza ──kart──► KiyDetal ──Stolda bax──► Oyun (önizləmə)
Profil (ProfilOtagi) ──dişli──► Ayarlar
```
Keçidlər: irəli — sağdan sürüşmə 220 ms; modal (KiyDetal, VS) — aşağıdan/solğunlaşma; tab dəyişikliyi — çarpaz solma 120 ms.

## 8. Hərəkət, haptic, səs
- Vaxtlar: `fast 120` (basma), `base 220` (keçid), `slow 420` (mükafat). Easing: `easeOut`, mükafatlar üçün `easeSpring`.
- Haptic: düymə basışı — light; zərbə — gücə görə medium/heavy; luza — success; liqa yüksəlişi — success + 600 ms qızılı partlayış.
- Rəqəm artımı (xal, valyuta) — 400 ms sayma.
- Hər vizual siqnalın səsi və ya haptic qarşılığı olsun, amma yalnız rəngə güvənmə.

## 9. Qəbul meyarları (hər ekran üçün)
- [ ] 390×844-də `reference/png` ilə üst-üstə qoyulanda element yerləri ±2 px.
- [ ] Bütün rəng/ölçü `Theme.uss` dəyişənlərindən; kodda hex yoxdur.
- [ ] 360×780 (kiçik Android) və 430×932 (Pro Max) ölçülərində heç nə kəsilmir, üst-üstə düşmür.
- [ ] Safe Area: notch və home indicator altında məzmun yoxdur.
- [ ] Bütün toxunma hədəfləri ≥ 44×44.
- [ ] RU dilində mətnlər 30% uzananda sığır (ellipsis yalnız adlarda).
- [ ] ə, ğ, ı, İ, ö, ş, ç, ü və № düzgün görünür.
- [ ] Aşağı səviyyəli Android-də (3 GB RAM) menyular 60 FPS; şüa/parıltı animasiyaları dayandırıla bilir.
- [ ] Hər əşya ekranında "Yalnız görünüş" qeydi var; pullu təsadüfi qutu UI-ı yoxdur.

## 10. Tövsiyə olunan iş ardıcıllığı
1. `tokens.json` → `Theme.uss` generatoru (editor script) + şrift asset-ləri.
2. Bake sprite-lar (§3.3) və ikon atlası (24 px xətti ikonlar: `reference/html/Main.html`, "İkonlar" bölməsi).
3. Komponentlər §5 (hər biri üçün test səhnəsi — "UI Gallery").
4. Ekranlar: Splash → Lobbi → Rejimler → VS → Oyun HUD → Netice → Liqalar → Turnirler → Magaza → KiyDetal → KlubPass → ProfilOtagi → GununZerbesi → Dostlar → Ayarlar.
5. Naviqasiya və keçid animasiyaları (§7–8).
6. Real data bağlantısı (Wallet, Ranking, Store) — dizayndakı rəqəmlər **nümunədir**.

## 11. Nümunə məlumat haqqında
Ekranlardakı adlar (Toğrul, Nigar.k, Rauf_8ball…), xallar, qiymətlər, tiraj sayları və əşya adları (Şahdağ Kəhrəbası, Gecə Bənövşəsi, Xəzər Gecəsi, Saray daşları) yalnız nümunədir. Qiymətlər `shared/config/economy.json` və mağaza API-sindən gəlməlidir.
