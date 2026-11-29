#!/usr/bin/env python3
"""The club room round the match table (design 05b "Matç — klub atmosferi").

The designer drew the screen as one picture taken from above: the floor, a plant, a lamp's glow, a carpet,
and the table in the middle. The game draws its own 3D table, so this keeps only the room: the table and the
cue lying past it are painted over with the floor, and the picture is set on a wider dark floor so angled
camera views never see its edge. The game lays it under the table at the same scale as the design
(TableBuilder.Room).

    python3 tools/design/room.py        → client/Assets/_Project/Resources/Room/club.jpg
Needs Pillow."""
import os
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "docs/design/kiy-design-handoff/reference/html/club-05b.jpg")
OUT = os.path.join(ROOT, "client/Assets/_Project/Resources/Room/club.jpg")

# where the table sits in the picture (780 × 1688): its rails, a little wider for the drop shadow
TABLE = (8, 272, 692, 1424)
# the cue that lies past the table towards the bottom left corner: from its tip to the picture's edge
CUE = ((213, 1197), (-10, 1660))
PAD = 1.5          # the floor canvas is this many times the picture
# outside the rails' outer edge (x ≈ 660) but inside TABLE: where the plant's leaf tips lie (top right)
LEAF = (656, 272, 700, 470)
FLOOR = (20, 20, 19)


def main():
    im = Image.open(SRC).convert("RGB")
    w, h = im.size

    # the cue: each pixel of its band takes the floor a little to the side of it
    (x0, y0), (x1, y1) = CUE
    dx, dy = x1 - x0, y1 - y0
    length = (dx * dx + dy * dy) ** 0.5
    nx, ny = -dy / length, dx / length          # perpendicular, pointing right and down
    band = Image.new("L", im.size, 0)
    ImageDraw.Draw(band).line([CUE[0], CUE[1]], fill=255, width=16)
    src = im.copy()
    px, bp, sp = im.load(), band.load(), src.load()
    for y in range(TABLE[3], h):
        for x in range(0, min(w, 200)):
            if bp[x, y]:
                for off in (14, 18, 22, -14, -18):
                    sx, sy = int(x + nx * off), int(y + ny * off)
                    if 0 <= sx < w and 0 <= sy < h and not bp[sx, sy]:
                        px[x, y] = sp[sx, sy]
                        break
    # soften the seam
    seam = band.filter(ImageFilter.MaxFilter(7))
    im.paste(im.filter(ImageFilter.GaussianBlur(2)), mask=seam)

    # the plant's leaves that reach past the rail (top right) must survive the shade below: keep their pixels
    before = im.copy()
    leaf = Image.new("L", im.size, 0)
    lp, bp2 = leaf.load(), before.load()
    for y in range(LEAF[1], LEAF[3]):
        for x in range(LEAF[0], LEAF[2]):
            r, g, b = bp2[x, y]
            if g > 32 and g > r + 10 and g > b + 4:
                lp[x, y] = 255
    leaf = leaf.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(1))

    # the table: dark floor in its shadow (the 3D table covers it)
    shade = Image.new("L", im.size, 0)
    ImageDraw.Draw(shade).rounded_rectangle(TABLE, radius=20, fill=255)
    shade = shade.filter(ImageFilter.GaussianBlur(14))
    im.paste(Image.new("RGB", im.size, (12, 12, 11)), mask=shade)
    im.paste(before, mask=leaf)

    # a wider floor round the picture, fading into it
    W, H = int(w * PAD), int(h * PAD)
    # past the picture the floor carries on in the colour of its nearest edge (stretched, then blurred)
    canvas = Image.new("RGB", (W, H), FLOOR)
    ox, oy = (W - w) // 2, (H - h) // 2
    canvas.paste(im.crop((0, 0, w, 1)).resize((w, oy)), (ox, 0))
    canvas.paste(im.crop((0, h - 1, w, h)).resize((w, H - oy - h)), (ox, oy + h))
    canvas.paste(im, (ox, oy))
    canvas.paste(canvas.crop((ox, 0, ox + 1, H)).resize((ox, H)), (0, 0))
    canvas.paste(canvas.crop((ox + w - 1, 0, ox + w, H)).resize((W - ox - w, H)), (ox + w, 0))
    canvas = canvas.filter(ImageFilter.GaussianBlur(60))
    canvas = Image.blend(canvas, Image.new("RGB", (W, H), FLOOR), 0.7)
    fade = Image.new("L", im.size, 0)
    m = 24
    ImageDraw.Draw(fade).rectangle((m, m, w - m, h - m), fill=255)
    fade = fade.filter(ImageFilter.GaussianBlur(m / 2))
    canvas.paste(im, ((W - w) // 2, (H - h) // 2), fade)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    canvas.save(OUT, quality=88)
    print("room:", OUT, canvas.size)


if __name__ == "__main__":
    main()

