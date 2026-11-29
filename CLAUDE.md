# Kiy: mobil multiplayer bilyard (Android + iOS)

Plan: `docs/GAME_PLAN.md`. Vəziyyət: `docs/TASKS.md`. Qərarlar: `docs/adr/`.

## Qaydalar
- `core/Kiy.Core`: float/double, `System.Random`, `DateTime`, UnityEngine yoxdur; C# 9, netstandard2.1. Hər şey `Fx` ilə.
- Fizikanı dəyişən hər düzəlişdən sonra `make core-test`; etalonlar bilərəkdən dəyişirsə `make golden`, sonra `make verify`.
- Unity Editor əl ilə açılmır. Səhnə, materiallar, teksturalar koddan yaranır (`client/Assets/_Project/Editor/Automation`); `Generated/` və `Scenes/` git-də yoxdur.
- Görünüşü yoxlamaq üçün `make shots` (logs/shots/*.png), oyunu yoxlamaq üçün `make ios-sim` və ya `make android`.
- Satılan əşyalar yalnız kosmetikdir; qumar mexanikası yoxdur (ADR 0003).
- Qiymət, mükafat, kosmetika: yalnız `shared/config/economy.json` və `catalog.json`. Valyuta yalnız `Wallet.Post` ilə (ledger, idempotentlik açarı, sətir kilidi).
- Server testləri Docker tələb edir (Testcontainers, hər test öz PostgreSQL bazası).
- Onlayn matçda nəticəni yalnız server hesablayır; müştəri zərbəni canlandırır, sonra serverin masasını qəbul edir (ADR 0002). Telefon üçün build-də server ünvanı: `KIY_SERVER_URL=ws://<ip>:8787/ws make android`.

## Dizayn (docs/design/kiy-design-handoff)
- Ekranlar dizaynın özündən çevrilir: `make design` (Chrome ilə 390×844 render → `Resources/Design/<Ekran>.json` + kəsilmiş şəkillər; kataloq əşyalarının rəsmi → `Resources/DesignArt`; `tokens.json` → `Tokens.g.cs`). Ekranları əl ilə yenidən çəkmə; dizayn dəyişəndə `make design`.
- Yoxlama: `make design-check` → `logs/ui/compare/<Ekran>.png` (sol dizayn, orta oyun, sağ fərq). Hədəf: fərqli piksellər ~1–1.5%.
- Canlı məlumat `Runtime/UI/App/Screens.cs`-də dizayndakı nümunə mətnlə tapılıb əvəz olunur; matç ekranı `MatchHud.cs`; linklər `MatchGame.OnLink`.
- Layihə gamma rəng fəzasındadır: brauzer kimi qarışdırma, parıltılar dizayndakı kimi çıxır.

## Əmrlər
`make help` hamısını göstərir: `design`, `design-check`, `art-check` (hər mağaza əşyasının oyundakı görünüşü Unity-də çəkilir və dizayner şəkli ilə Lab rəng + SSIM ilə tutuşdurulur → `logs/art/compare/<id>.png`, `logs/art/summary.md`; uyğunsuzluqda xəta), `db` (lokal "kiy" bazası), `server` (ws://0.0.0.0:8787/ws, saxta mağaza açıq), `server-test`, `core-test`, `sim`, `golden`, `balls`, `unity-all`, `unity-scene`, `unity-test`, `shots`, `android`, `ios`, `ios-sim`, `verify`.

## Quruluş
- `core/Kiy.Core` oyun nüvəsi (Math, Physics, Rules, Bots); `core/Kiy.Core.Tests` xUnit
- `client/` Unity 6 (URP): `Runtime/Table` (stol, mesh), `Runtime/Game` (`MatchGame`: oyunçu vs bot, kiy, nişan), `Runtime/UI`, `Runtime/Audio`
- `server/Kiy.Server` server: Accounts/Wallet/Shop (PostgreSQL, `Data/Db.cs` miqrasiyaları), Store/ (Apple, Google, saxta ödəniş yoxlaması), matç (Lobby: növbə/dost kodu, Room: bir oyun, Session: WebSocket); `server/Kiy.Server.Tests` real WebSocket testləri
- `tools/Kiy.Sim` fizika ölçməsi və etalon yazan; `tools/gen_ball_textures.py` top teksturaları; `tools/unity.sh`
- `shared/golden` etalon zərbələr
