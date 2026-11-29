# Kiy — kosmetik kolleksiya təhvili (Claude Code üçün)

Bu paket mağazada satılan və qazanılan bütün kosmetik əşyaları əhatə edir: **94 əşya** və **6 tematik paket**. Əsas UI paketi ayrıdır (`kiy-design-handoff/HANDOFF.md`); bu sənəd onun davamıdır və eyni tokenləri istifadə edir.

## 0. Paketin tərkibi

> Yeni: `renders/` (3D şəkillər) və `scene3d/` (3D mənbə) — bax §9.

| Yol | Nədir |
|---|---|
| `COSMETICS.md` | Bu sənəd: necə qurulur, hər növün texniki spesifikasiyası, qəbul meyarları |
| `catalog.json` | **Tək mənbə:** hər əşyanın `id`, növ, AZ/EN ad, nadirlik, qiymət, əldə olunma yolu, tiraj, rənglər, material parametrləri, PNG yolu |
| `reference/items/<id>.png` | Hər əşyanın ayrıca 2x etalon şəkli (mağaza kartı görünüşündə) — 100 fayl |
| `reference/sheets/*.png` | 6 kolleksiya lövhəsi tam görünüşdə (K1–K6) |
| `reference/html/*.html` | Eyni lövhələrin HTML versiyası — rəngləri və qradiyentləri DevTools ilə dəqiq oxumaq üçün |
| `assets/kiy.css`, `assets/noise.png` | Ortaq stil və dən teksturası |

| Növ (`type`) | Say | Lövhə |
|---|---|---|
| `cue` | 12 | K1 Kiylər |
| `table` | 12 (+1 paket daxilində) | K2 Stollar |
| `ball_set` | 12 | K3 Daş dəstləri |
| `pocket_effect` | 8 | K4 Effektlər |
| `break_trail` | 6 | K4 |
| `aim_line_style` | 6 | K4 |
| `victory_effect` | 4 | K4 |
| `avatar_frame` | 10 | K5 Profil |
| `emote` | 10 | K5 |
| `nameplate` | 6 | K5 |
| `room_decor` | 8 | K5 |
| paketlər | 6 | K6 Kolleksiyalar |

## 1. Claude Code üçün hazır tapşırıq (kopyala-yapışdır)

```
Kiy bilyard oyununda kosmetik sistemi qururuq. Paket: docs/design/kiy-cosmetics-handoff/.

1. COSMETICS.md-ni tam oxu, sonra catalog.json-u.
2. catalog.json → shared/config/catalog.json kimi götür (server Catalog modulu
   və Unity klienti eyni faylı oxusun). Qiymətləri economy.json-a köçür,
   catalog.json-da yalnız istinad qalsın.
3. Server: Catalog + Inventory + Store modullarını §4-ə görə yaz
   (sahiblik, geyindirmə slotları, tiraj sayğacı, paket alışı, "earned" qaydası).
4. Unity: hər növ üçün §3-dəki "renderer" komponentini yaz
   (CueSkin, TableSkin, BallSetSkin, PocketFx, BreakTrail, AimLineStyle,
   VictoryFx, AvatarFrame, Emote, Nameplate, RoomDecor).
   Bütün parametrlər catalog.json-dan oxunsun; kodda rəng yazma.
5. Əşyaları Addressables qruplarına böl (§5), mağaza ilkin yükləməyə girməsin.
6. Hər əşya üçün Unity-də önizləmə (thumbnail) render et və
   reference/items/<id>.png ilə yan-yana müqayisə et (§6).
7. Mağaza, Əşya detalı, VS və Matç ekranlarında geyindirilmiş əşyaların
   düzgün göründüyünü yoxla. §7-dəki siyahını keç.
Unity Editor açılmır: səhnələr və asset-lər koddan qurulur (tools/unity.sh).
```

## 2. Pozulmaz qaydalar

1. **Yalnız görünüş.** Heç bir əşya fizikaya, nişan xəttinin uzunluğuna, taymerə və ya xala təsir etmir. `aim_line_style` yalnız rəng və naxışı dəyişir.
2. **Pullu təsadüfi qutu yoxdur.** Hər alışda oyunçu nə alacağını əvvəlcədən görür.
3. **Ticarət yoxdur.** Əşyalar oyunçular arasında köçürülmür, satılmır, hədiyyə olunmur.
4. **`acquisition: "earned"`** olan əşyalar (Qızıl Dövr kiyi və stolu, Mövsüm ustası titulu) mağazada **heç vaxt** görünmür, paketə girmir.
5. **Tiraj** (`limited.total`): server atomik sayğacla nömrə verir (`№ 048 / 500`). Tiraj bitəndə əşya mağazadan çıxır və bir daha satılmır. Geri qaytarılan alışın nömrəsi təkrar verilmir.
6. Hər əşya ekranında "Yalnız görünüş · zərbəyə təsir etmir" yazısı olmalıdır (əsas paket, §6 / 10).

## 3. Növlərə görə texniki spesifikasiya

### 3.1 Kiy — `cue` → `CueSkin`
3D modeldə material zonaları (uc → dib), uzunluq faizi ilə. Etalon: `reference/html/kiy.css → .cue`.

| Zona | Uzunluq | Material |
|---|---|---|
| Uc (`tp`) | 1.2% | Mavi təbaşir, mat |
| Həlqə (`fr`) | 2.2% | Fil sümüyü, yarımparlaq |
| Val (`sh`) | 45% | `spec.shaft`: `maple` (ağcaqayın damarı) və ya `carbon` (karbon lif) |
| Birləşmə (`jt`) | 2.6% | `spec.joint`: `gold` / `silver` / `emerald_ring` — metal |
| Ön hissə (`fa`) | 22% | `colors.forearm` + `spec.forearmPattern` |
| Sarğı (`wr`) | 14% | `colors.wrap`, kətan dokusu |
| Dib (`bt`) | qalan | `colors.butt`, sonda qara rezin |

`forearmPattern` dəyərləri (hər biri üçün tekstur və ya shader variantı): `ivory_points`, `pinstripe`, `points`, `amber_resin_flakes`, `diagonal_waves`, `seed_dots`, `carpet_border_stripes`, `carbon_weave`, `white_marble_gold_veins`, `neon_lines_cyan_magenta`, `engraved_gold`.
`tags`: `glow:<hex>` — kiyin ətrafında yumşaq bloom; `emissive` — naxış xətləri işıq saçır; `trail:ruby` — zərbədə yaqut iz.

### 3.2 Stol — `table` → `TableSkin`
Material slotları: `felt` (mahud rəngi), `rail` (bort materialı), `pocketRing` (luza halqası), `diamonds` (bort nişanları).
- `rail`: `walnut`, `black_lacquer`, `ebony`, `mahogany`, `light_oak`, `white_oak`, `matte_black`, `white_marble`, `black_neon_edge`, `walnut_brass`, `engraved_gold` — hər biri PBR material dəsti.
- `pocketRing`: `brass`, `chrome`, `black`, `rose_gold`, `neon`.
- `spec.feltPattern`: `soft_waves`, `neon_cushion_glow`, `carpet_border` — mahud üzərində ikinci tekstur qatı (detail map).
- `spec.centerEmblem`: `K_monogram_faint`, `carpet_medallion`, `gold_K_emblem` — mahudun mərkəzində decal.
- **Oxunaqlıq:** bütün mahud rəngləri üzərində 16 daşın hamısı və nişan xətti aydın görünməlidir. Açıq mahudlarda (Qum Səhrası) nişan xəttinə nazik tünd kontur əlavə et.

### 3.3 Daş dəsti — `ball_set` → `BallSetSkin`
`colors.palette` 1–7 düzlər; zolaqlılar (9–15) eyni rəngləri ağ fonda zolaq kimi istifadə edir; `eight` — 8-ci daş. Bir shader, `spec.finish` ilə variant:

| `finish` | Shader davranışı |
|---|---|
| `gloss` | Standart lak, güclü specular |
| `satin` | Yumşaq specular (Pastel) |
| `marble_veins` | Damarlı tekstur, ağ mərmər zolaq fonu |
| `emissive_ring` | Qara gövdə, rəngli emissive halqa/zolaq |
| `seed_texture` | Kiçik nöqtə dokusu (nar) |
| `black_lacquer_gold` | Qara lak, qızılı metal nömrə və zolaq, qızıl ağ daş |
| `carpet_stripes` | Zolaq daxilində xalça haşiyəsi teksturu |
| `glass_core` | Şəffaf gövdə, rəngli nüvə, sınma (refraction) — zəif cihazda sadə şəffaflığa düş |
| `galaxy` | Tünd gövdə, ulduz nöqtələri, dumanlıq |
| `metallic` | Metal PBR; hər daş fərqli metal (`tags.materials`) |

**Oxunaqlıq qaydası:** hər dəstdə düzlər və zolaqlılar ilk baxışdan seçilməlidir, 8-ci daş həmişə ən tünd və nömrəsi kontrastlı olmalıdır. Oyunçu ayarlarında "Rəqibin daş dəstini standart göstər" seçimi olsun.

### 3.4 Luza effekti — `pocket_effect` → `PocketFx`
Daş luzaya düşəndə 0.6–1.2 san oynayan hissəcik effekti, mərkəzi luzadadır. Rəng: `colors.primary`. Etalon şəkil effektin **pik kadrıdır**. Büdcə: maks. 60 hissəcik, 1 draw call, aşağı səviyyəli cihazda 50% azalır.

### 3.5 Qırış izi — `break_trail` → `BreakTrail`
Ağ daşın arxasında iz (Trail Renderer). Yalnız güc ≥ 70% olanda (`tags: trigger:power>=70%`), maks. 0.8 san.

### 3.6 Nişan xətti üslubu — `aim_line_style` → `AimLineStyle`
Yalnız rəng, naxış (bərk, nöqtəli, ip, seqmentli) və parıltı. **Uzunluq, qalınlıq və xəyali daşın ölçüsü sabitdir** (`tags: length:fixed_for_all`). Rəqibin canlı nişan alması onun üslubu ilə göstərilir.

### 3.7 Qələbə effekti — `victory_effect` → `VictoryFx`
Nəticə ekranında "Qələbə" başlığının ətrafında 1.5–2 san, rəqibin ekranında 1 san kiçik variant.

### 3.8 Profil əşyaları
- **`avatar_frame` → `AvatarFrame`:** avatar ətrafında halqa və bəzək (qiymətli daş, tac, dəfnə, alov). UI sprite, 3 ölçü (30/46/84). Mifik çərçivə yavaş fırlanan animasiyalıdır.
- **`emote` → `Emote`:** hazır ifadə + ikon, nitq balonu formasında. Matçda zərbələr arasında göndərilir, 2.5 san görünür, 10 san gözləmə. 5 adi pulsuz; qalanları `emote_pack_1` paketi ilə. `animated` teqli olanlar mikro-animasiyalıdır.
- **`nameplate` → `Nameplate`:** ad rəngi/şrifti + titul. Reytinq, VS və profildə.
- **`room_decor` → `RoomDecor`:** profil otağının slotları: `wall`, `light`, `floor`, `shelf` (`tags: slot:*`). Hər slotda bir əşya.

### 3.9 Kolleksiya aurası
`aura_xalca_collection` — `requires` siyahısındakı 4 əşyanın hamısı oyunçudadırsa avtomatik açılır: profil otağında və VS ekranında xalça naxışlı zəif aura.

## 4. Server: Catalog, Inventory, Store

```
Catalog     catalog.json-u yükləyir; mağaza vitrini = acquisition == "shop" və tiraj bitməyib
Inventory   player_items(player_id, item_id, serial_no NULL, acquired_at, source)
            player_loadout(player_id, slot, item_id)
            slotlar: cue, table, ball_set, pocket_effect, break_trail, aim_line_style,
                     victory_effect, avatar_frame, nameplate, room_wall, room_light,
                     room_floor, room_shelf, emotes[4]
Store       purchase(item_id | bundle_id, idempotency_key)
            → Wallet ledger-dən çıxar → Inventory-ə yaz → (tiraj varsa) serial_no ver
            bundle: artıq sahib olunan əşyalar üçün qiymət mütənasib azalır (və ya paket gizlənir)
LimitedStock  limited_counters(item_id, sold, total) — atomik artım (SELECT … FOR UPDATE / Redis INCR + DB təsdiq)
```
- Matça girəndə hər iki oyunçunun `loadout`-u otağa yazılır; VS və Matç ekranı bunu göstərir.
- Ev sahibi stolu: freymdə ev sahibinin `table` dəri istifadə olunur (oyun planı §2.4).
- Admin (Filament): tiraj, qiymət, vitrin rotasiyası, tədbir paketlərinin vaxtı — yalnız Admin API ilə.

## 5. Unity: asset quruluşu
- Addressables qrupları: `cosmetics/cues`, `cosmetics/tables`, `cosmetics/balls`, `cosmetics/fx`, `cosmetics/profile`. Hər əşya ayrıca ünvan: `id`.
- İlkin yükləmədə yalnız `free` əşyalar; qalanları alış və ya önizləmə zamanı CDN-dən.
- Bir kiy modeli + materiallar (zonalar UV ilə ayrılır); bir stol modeli + material dəstləri; bir daş modeli + `BallSet` shader. Yeni əşya = yeni material/konfiq, yeni model yox.
- Hər əşya üçün `ScriptableObject` catalog.json-dan avtomatik generasiya olunsun (editor script).

## 6. Önizləmə (thumbnail) və mağaza kartı
- Mağaza kartının görünüşü `reference/items/<id>.png`-dədir: nadirlik rəngində qradiyent kənar, mahud və ya qaranlıq səhnə, ad, nadirlik tag-ı, qiymət.
- Unity-də hər əşya üçün sabit kamera ilə render-to-texture önizləmə çək (kiy: üfüqi, stol: yuxarıdan, daşlar: mahud üzərində 8 + 6 daş, effektlər: pik kadr).
- Nadirlik rəngləri: `catalog.json → rarities`.

## 7. Qəbul meyarları
- [ ] `catalog.json`-dakı 94 əşyanın hamısı oyunda yüklənir, geyindirilir və mağaza kartında görünür.
- [ ] Hər əşyanın Unity önizləməsi `reference/items/<id>.png` ilə rəng və kompozisiya baxımından uyğun gəlir.
- [ ] 12 stolun hər birində 16 daş və nişan xətti aydın oxunur.
- [ ] 12 daş dəstinin hər birində düz/zolaqlı fərqi və 8-ci daş ilk baxışdan seçilir.
- [ ] `earned` əşyalar mağazada görünmür; tiraj bitəndə əşya vitrindən çıxır.
- [ ] Nömrəli tirajda iki oyunçuya eyni nömrə verilmir (paralel alış testi).
- [ ] Paket alışı atomikdir: ya hamısı, ya heç biri.
- [ ] Effektlər aşağı səviyyəli Android-də 60 FPS-i 55-dən aşağı salmır.
- [ ] Hər əşya ekranında "Yalnız görünüş" qeydi var.

## 8. Qeydlər
- Qiymətlər başlanğıc fərziyyədir; `economy.json`-da balans simulyatoru ilə yoxlanmalıdır.
- `table_semeni` (Səməni stolu) yalnız Novruz paketində var; ayrıca lövhədə çəkilməyib, rəngləri `bundles[novruz].newItems` daxilindədir.
- TR, RU adları sonra əlavə olunacaq (`name.tr`, `name.ru`).

## 9. 3D istinad (yeni)

Stollar və kolleksiya şəkilləri artıq **real 3D render**-dir (CSS çəkilişi deyil).

- `renders/tables/table_<id>.jpg` — 12 stolun mağaza kartı görünüşü (720×400). `catalog.json`-dakı `id` ilə eyni ad.
- `renders/bundles/<bundle_id>.jpg` — 6 kolleksiyanın hero şəkli (1000×428).
- `renders/screens/` — lobbi hero, günün zərbəsi stolu, stol küncü detalı, portret matç səhnəsi.
- `scene3d/` — bu şəkilləri yaradan three.js səhnələri, materiallar və teksturalar. Unity material dəyərləri üçün mənbə: `scene3d/table.html` → `CFG`. Bax: `scene3d/README.md`.

Claude Code üçün qayda: Unity-də `TableSkin` prefabını qurarkən hədəf görünüş `renders/tables/` şəkilləridir; mağaza thumbnail-ları isə Unity içində eyni kamera bucağı ilə avtomatik çəkilməlidir (bax §6).
