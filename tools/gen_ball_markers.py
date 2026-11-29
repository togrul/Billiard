#!/usr/bin/env python3
"""Draws the colour-blind ball markers (Ayarlar -> Əlçatanlıq): one atlas, 8 x 4 cells of 128 px, cell k = ball k.
Pool 1-15: a high-contrast number disc; solids a plain ring, stripes a double ring (a stripe is never told by colour
alone), the 8 inverted (black disc, white number). Snooker colours 16-21 (SnookerRules indices): Y, G, Br, Bl, P, Bk.
The game lays the cell over each ball as a camera-facing decal (BallMarkers.cs), so every ball set keeps its look.
Output: client/Assets/_Project/Resources/A11y/ball-markers.png. Needs Pillow. Run: python3 tools/gen_ball_markers.py"""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "client/Assets/_Project/Resources/A11y/ball-markers.png")
FONT = os.path.join(ROOT, "client/Assets/_Project/Resources/Fonts/Inter-ExtraBold.ttf")
COLS, ROWS, CELL, SS = 8, 4, 128, 4          # drawn at SS x size, then scaled down
IVORY, INK = (252, 250, 244, 255), (14, 14, 16, 255)
SNOOKER = {16: "Y", 17: "G", 18: "Br", 19: "Bl", 20: "P", 21: "Bk"}


def cell(k):
    s = CELL * SS
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    c = s / 2
    r = s * 0.46
    inverse = k in (8, 21)
    disc, ink = (INK, IVORY) if inverse else (IVORY, INK)
    # a dark halo first, so a light disc stands out on a light ball too
    halo = r + s * 0.035
    d.ellipse([c - halo, c - halo, c + halo, c + halo], fill=(0, 0, 0, 150))
    d.ellipse([c - r, c - r, c + r, c + r], fill=disc)
    stripe = 9 <= k <= 15
    if stripe:
        # stripes: a thick outer ring and a thin inner one with ivory between
        w1, gap, w2 = s * 0.075, s * 0.03, s * 0.025
        d.ellipse([c - r, c - r, c + r, c + r], outline=ink, width=int(w1))
        ri = r - w1 - gap
        d.ellipse([c - ri, c - ri, c + ri, c + ri], outline=ink, width=int(w2))
        text_r = ri - w2
    else:
        w = s * 0.03
        d.ellipse([c - r, c - r, c + r, c + r], outline=ink if not inverse else (230, 230, 230, 255), width=int(w))
        text_r = r - w
    text = SNOOKER.get(k, str(k))
    size = text_r * (1.15 if len(text) == 1 else 0.95)
    font = ImageFont.truetype(FONT, int(size))
    box = d.textbbox((0, 0), text, font=font, anchor="ls")
    tw, th = box[2] - box[0], -box[1]
    d.text((c - tw / 2 - box[0], c + th / 2), text, font=font, fill=ink, anchor="ls")
    return img.resize((CELL, CELL), Image.LANCZOS)


def main():
    atlas = Image.new("RGBA", (COLS * CELL, ROWS * CELL), (0, 0, 0, 0))
    for k in list(range(1, 16)) + list(SNOOKER):
        atlas.paste(cell(k), ((k % COLS) * CELL, (k // COLS) * CELL))
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    atlas.save(OUT, optimize=True)
    print("wrote", os.path.relpath(OUT, ROOT))


if __name__ == "__main__":
    main()
