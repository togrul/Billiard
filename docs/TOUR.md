# Bakı turu

Tək oyunçu karyerası: botlara (adlı "ustalara") qarşı, internetsiz işləyir. Rejimlər ekranında yuxarı sağda "◆ Bakı turu" düyməsi xəritəni açır.

## Necə işləyir
- Məkanlar və ustalar: `core/Kiy.Core/Bots/TourCatalog.cs` (6 məkan, 19 usta). Hər ustanın öz `BotStyle`-ı var: nişan xətası (1.5° → 0.111°), sınaqda yoxlanan fikir sayı (0 → 12), qırış gücü, müdafiə vərdişi (faiz) və müdafiə gücü. Bakı, Gəncə, Naxçıvan piramida, Şəki və Lənkəran pul (8/9-top), İstanbul finalı 8/9-top.
- Mükafat və açılma: `shared/config/progression.json` → `tour.venues` (`unlockStars` bütün turdakı ulduz cəmi; `chalk` ustanı ilk dəfə udanda; `threeStarChalk` ilk dəfə 3 ulduzla; `item` məkanın bütün ustalarını udanda bir dəfə).
- Ulduzlar: qələbə 1, faulsuz qələbə +1, `ParVisits` gedişə qədər qələbə +1 (gediş = masaya bir çıxış, qırış birincidir).
- Matç telefonda oynanır; yanında eyni toxumla `TourMatch` (kölgə matç) gedir: ustanın zərbələrini o seçir, oyunçunun zərbələrini saxlayır, hər zərbədən sonra telefonun masası ilə hash tutuşdurulur.
- Qələbə növbəyə düşür (`kiy.tour`, PlayerPrefs). İnternet olanda telefon `tour_claim` göndərir (code = usta, key = toxum hex, data = oyunçunun zərbələri base36, winner, s0 = ulduz). Server matçı toxumdan yenidən oynayır (`TourMatch.Verify`), nəticə telefonunku ilə eyni deyilsə heç nə vermir. Hər (usta, toxum) bir dəfə cavablanır (`tour_runs`, miqrasiya 17): təkrar "dup". Valyuta `Wallet.Post` ilə (`tour:<oyunçu>:<usta>`, `tour3:...`), əşya `Inventory.GrantOne` ilə.
- Server məkan açılmasını öz təsdiqlənmiş ulduzları ilə yoxlayır ("locked").

## Məkan kartlarının rəsm tapşırığı (dizayner üçün)
Kartın ölçüsü: 350 × (məkan başlığı 72 pt + ustalar), 3× PNG, künclər 18 pt. Fon şəkli kartın yuxarı 120 pt-sinə, aşağıya doğru `Surface1` (#121215) rənginə əriyən; mətn üçün sol tərəf qaranlıq qalsın. Hər məkan üçün öz çaları (kodda `TourPage.LookOf`), bir "qəhrəman" obyekt və işıq:

| Məkan | Çalar | Nə çəkilsin | İşıq / əhval |
|---|---|---|---|
| Bakı · İçərişəhər klubu | kəhrəba #F2B45A | Qız qalasının siluetı, köhnə daş tağ, içəridə yaşıl abajurlu piramida stolu | axşam, isti lampa, daş divarda kölgələr |
| Gəncə · Cavad xan klubu | zümrüd #56D3A4 | Cümə məscidinin qübbəsi pəncərədən, divarda Gəncə xalçası, taxta stol | gündüz sonu, yaşılımtıl kölgə |
| Şəki · Karvansaray zalı | sapfir #8DB3FA | Xan sarayının şəbəkə pəncərəsi (rəngli şüşə) arxadan işıq salır, karvansaray tağları | rəngli şüşə ləkələri stolun üstündə |
| Lənkəran · Çay evi klubu | firuzə #8ED9CF | Çay plantasiyası pillələri, armudu stəkan, samovar, yağışlı şüşə | yumşaq, nəm, dumanlı yaşıl |
| Naxçıvan · Duzdağ salonu | qum #E0B98A | Duzdağın duz mağarası divarları, Möminə xatun türbəsinin naxışı | duz kristallarından əks olunan isti ağ işıq |
| İstanbul · Boğaziçi finalı | fil sümüyü #FCE9B6, tünd şərab fon | Boğaz körpüsü gecə işıqları, Galata qülləsi, final stolu üstündə kubok | gecə, qızılı vurğu, "FİNAL" lövhəsi |

Əlavə: hər usta üçün 76×76 portret (avatar dairəsi), xasiyyəti üzündən oxunsun (TourCatalog-dakı bir sətirlik təsvirlə); kilidli məkan üçün eyni şəklin boz, 40% şəffaf variantı; ulduz ikonları (dolu/boş) dizayn kitindən.

Şəkillər gələnə qədər kart koddan çəkilir: çalar qradiyenti, şəhər adı serif şriftlə, ustalar sətirlərdə.
