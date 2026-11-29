# scene3d — 3D istinad səhnələri (three.js 0.170.0)

Bu qovluq dizayndakı bütün 3D şəkilləri (stol kartları, kolleksiya heroları, matç ekranı, günün zərbəsi) yaradan **istinad renderer**-dir.
Unity-də eyni görünüşü qurmaq üçün material dəyərlərini buradan götür; kodu Unity-yə köçürmə.

## İşə salma
```bash
cd scene3d
npm install            # three@0.170.0, playwright
python3 -m http.server 8765 &
node shoottables.js    # 12 stol kartı → out/table_*.jpg (720×400)
node shootmodes.js '[["b=novruz&mode=hero",1000,428,"out/hero_novruz.jpg"]]'
node shoot.js "exp=0.95&spot=10" render.png   # portret matç səhnəsi
```
Headless Chromium bayraqları: `--use-gl=angle --use-angle=swiftshader --enable-unsafe-swiftshader --ignore-gpu-blocklist`.

## Fayllar
| Fayl | Nə edir |
|---|---|
| `table.html` | Stol rendereri. `CFG` = 13 stolun materialları (mahud rəngi, bort ağacı, luza metalı, nişanlar, naxış, emblem). `BUN` = 6 kolleksiya + lobbi səhnəsi (stol, fon, kiy, daşlar). Parametrlər: `id`, `b`, `mode=card|hero|puzzle|detail`, `w`, `h` |
| `scene.html` | Portret matç səhnəsi (klub otağı: xalça, lampa, kreslo, bitki; nişan xətti, ghost-ball, kiy) |
| `tex/` | Prosedur teksturalar: `felt_a/n/g` (boz, rənglənir), `wood_*` (qoz, palıd, ağ palıd, qırmızı ağac, abanoz), `marble_*`, `leather_a/n`, `carpet_a` |

## Unity URP xəritəsi
| three.js | Unity URP |
|---|---|
| MeshPhysicalMaterial clearcoat (bort laku) | Lit + Clear Coat (Complex Lit) və ya 2-ci spekulyar qat |
| iridescence (sədəf nişanlar) | Shader Graph: fresnel ilə hue sürüşməsi |
| felt_g × rəng (mahud) | Lit, Smoothness 0.05–0.1, normal map `felt_n`, BaseColor = `CFG[id].felt` |
| emissive felt (Neon Gecə) | Emission + Bloom (post-process) |
| RoomEnvironment PMREM | Reflection Probe / HDRI, intensivlik ~0.25–0.35 |
| ACES, exposure ~0.95 | Volume → Tonemapping ACES, Post Exposure ≈ −0.1 |
| VSM kölgə | Soft shadows, spot lampa üstdən |
