#!/usr/bin/env python3
"""The match table's materials from the designer's 3D source (docs/design/kiy-cosmetics-handoff/scene3d).

The designer's three.js scenes render every 3D picture of the kit; their textures and shapes are the target
for the game's table. This copies the textures into the game and redraws the corner ornament exactly as
scene3d/table.html draws it on its canvas.

    python3 tools/design/table3d.py      → client/Assets/_Project/Resources/Table3D/*
Needs Pillow."""
import os
from PIL import Image, ImageChops, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "docs/design/kiy-cosmetics-handoff/scene3d/tex")
OUT = os.path.join(ROOT, "client/Assets/_Project/Resources/Table3D")

# rail woods: the designer's grain runs along the picture's width; the game's rails take grain along V,
# so each is turned a quarter
WOODS = ["walnut", "oak", "whiteoak", "mahogany", "ebony"]


def ornament():
    """table.html: a 512 canvas — a triangle in the corner, six hollow diamonds along each side and a thin line
    inside them. White on transparent; the game tints it with the inlay's metal. Drawn at 2× and reduced for
    smooth edges."""
    S = 2
    a = Image.new("L", (512 * S, 512 * S), 0)
    g = ImageDraw.Draw(a)

    def dmd(x, y, s, fill):
        g.polygon([(x * S, (y - s) * S), ((x + s) * S, y * S), (x * S, (y + s) * S), ((x - s) * S, y * S)], fill=fill)

    g.polygon([(14 * S, 14 * S), (120 * S, 14 * S), (14 * S, 120 * S)], fill=255)
    for i in range(6):
        dmd(170 + i * 58, 40, 16, 255)
        dmd(40, 170 + i * 58, 16, 255)
    for i in range(6):
        dmd(170 + i * 58, 40, 7, 0)
        dmd(40, 170 + i * 58, 7, 0)
    g.rectangle((150 * S, 74 * S, 512 * S, 79 * S), fill=255)
    g.rectangle((74 * S, 150 * S, 79 * S, 512 * S), fill=255)
    a = a.resize((512, 512), Image.LANCZOS)
    im = Image.new("RGBA", (512, 512), (255, 255, 255, 0))
    im.putalpha(a)
    return im


def main():
    os.makedirs(OUT, exist_ok=True)
    for w in WOODS:
        im = Image.open(os.path.join(SRC, "wood_%s.png" % w)).convert("RGB").transpose(Image.ROTATE_90)
        im.save(os.path.join(OUT, "wood_%s.png" % w), optimize=True)
    # (the house table's walnut rail is wood_walnut, as table.html draws it: the greyed match-scene wood_club it
    # wore came out near black beside its store picture, make art-check)
    # felt_a is the match scene's green cloth; felt_g is the grey one the cosmetic tables are tinted over (table.html)
    for f in ("felt_a", "felt_g", "felt_n"):
        Image.open(os.path.join(SRC, f + ".png")).convert("RGB").save(os.path.join(OUT, f + ".png"), optimize=True)
    Image.open(os.path.join(SRC, "marble_white.png")).convert("RGB").resize((1024, 1024), Image.LANCZOS).save(os.path.join(OUT, "marble_white.png"), optimize=True)
    ornament().save(os.path.join(OUT, "ornament.png"), optimize=True)
    for f in sorted(os.listdir(OUT)):
        if f.endswith(".png"):
            print("table3d:", f, os.path.getsize(os.path.join(OUT, f)) // 1024, "KB")


if __name__ == "__main__":
    main()
