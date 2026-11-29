#!/usr/bin/env python3
"""Lays each screen the game draws (logs/ui/<Screen>.png, from the PlayMode test DesignShots) next to
the design (logs/design/<Screen>.ref.png, from convert.mjs) and a difference map, and measures how far
apart they are. Output: logs/ui/compare/<Screen>.png and one line per screen."""
import os, sys
from PIL import Image, ImageChops, ImageStat

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
UI, REF = os.path.join(ROOT, "logs/ui"), os.path.join(ROOT, "logs/design")
OUT = os.path.join(UI, "compare")
os.makedirs(OUT, exist_ok=True)
W, H = 780, 1688

screens = sys.argv[1:] or sorted(f[:-4] for f in os.listdir(UI) if f.endswith(".png"))
for s in screens:
    game = Image.open(os.path.join(UI, s + ".png")).convert("RGB").resize((W, H), Image.LANCZOS)
    ref = Image.open(os.path.join(REF, s + ".ref.png")).convert("RGB").resize((W, H), Image.LANCZOS)
    diff = ImageChops.difference(game, ref)
    gray = diff.convert("L")
    off = sum(1 for v in gray.get_flattened_data() if v > 40) if hasattr(gray, "get_flattened_data") else sum(1 for v in gray.getdata() if v > 40)
    sheet = Image.new("RGB", (W * 3 + 40, H), (40, 40, 40))
    sheet.paste(ref, (0, 0)); sheet.paste(game, (W + 20, 0))
    sheet.paste(gray.point(lambda v: min(255, v * 3)).convert("RGB"), (2 * W + 40, 0))
    sheet.save(os.path.join(OUT, s + ".png"))
    print(f"{s:13s} mean diff {sum(ImageStat.Stat(diff).mean) / 3:5.2f}   pixels off: {100 * off / (W * H):5.2f}%")
