#!/usr/bin/env python3
"""Draws the ball sets (16 equirectangular 512x256 textures each; snooker 22). The classic set goes to
client/Assets/_Project/Art/Balls (the default, referenced by the scene); every other set to
Resources/BallSets/<set>/ so the game can swap it in. Run through `make balls`. Needs Pillow.
The numbers use Rubik Bold (SIL Open Font License)."""
import math, os, sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ART = os.path.join(ROOT, "client/Assets/_Project/Art/Balls")
SETS_DIR = os.path.join(ROOT, "client/Assets/_Project/Resources/BallSets")
FONT = os.path.join(ROOT, "client/Assets/_Project/Art/Fonts/Rubik-Bold.ttf")
W, H = 1024, 512          # drawn at double size, then scaled down
# base: ivory of the ball, ink: numbers, disc: number disc, colors: 1-8, spot: cue ball dots, ring: line round the disc
SETS = {
    "classic": dict(base=(246, 241, 226), ink=(16, 16, 18), disc=(246, 241, 226), spot=(200, 30, 34), ring=None, cue=(246, 241, 226),
                    colors={1: (247, 190, 20), 2: (24, 76, 190), 3: (214, 36, 34), 4: (104, 44, 150), 5: (240, 112, 22),
                            6: (18, 128, 70), 7: (128, 30, 36), 8: (18, 18, 20)}),
    "pastel": dict(base=(251, 247, 238), ink=(58, 51, 64), disc=(251, 247, 238), spot=(242, 167, 184), ring=None, cue=(251, 247, 238),
                   colors={1: (250, 214, 120), 2: (143, 179, 232), 3: (240, 140, 140), 4: (186, 160, 222), 5: (247, 178, 128),
                           6: (136, 206, 170), 7: (210, 140, 150), 8: (64, 58, 72)}),
    "royal": dict(base=(244, 239, 228), ink=(27, 20, 16), disc=(244, 239, 228), spot=(183, 138, 46), ring=(183, 138, 46), cue=(244, 239, 228),
                  colors={1: (212, 160, 23), 2: (15, 61, 145), 3: (155, 17, 30), 4: (91, 42, 134), 5: (200, 100, 30),
                          6: (4, 99, 7), 7: (92, 15, 26), 8: (10, 10, 10)}),
    "noir": dict(base=(22, 22, 26), ink=(233, 196, 106), disc=(22, 22, 26), spot=(233, 196, 106), ring=(233, 196, 106), cue=(238, 234, 224),
                 colors={1: (186, 140, 30), 2: (40, 70, 140), 3: (150, 30, 36), 4: (96, 52, 140), 5: (176, 90, 30),
                         6: (24, 110, 70), 7: (110, 28, 36), 8: (22, 22, 26)}),
    # Russian pyramid: fifteen ivory balls numbered in black and an amber striker
    "pyramid": dict(base=(247, 242, 230), ink=(28, 24, 20), disc=(247, 242, 230), spot=(176, 96, 24), ring=None, cue=(236, 170, 64),
                    colors={}),
    # snooker: 22 plain balls, no numbers; the cue ball carries small red dots so its spin shows (a TV-match ball)
    "snooker": dict(base=(248, 246, 240), ink=None, disc=None, spot=(196, 30, 36), ring=None, cue=(248, 246, 240),
                    colors={}, count=22,
                    solid={1: (186, 20, 28), 16: (244, 204, 34), 17: (18, 112, 62), 18: (112, 62, 30), 19: (26, 72, 176),
                           20: (238, 128, 160), 21: (18, 18, 20)}),
}
DISC = 0.56               # angular radius of the number disc, radians
BAND = 0.62               # half height of the stripe, radians
DOT = 0.13                # cue ball spots


def decal(number, st):
    size = 256
    img = Image.new("RGB", (size, size), st["disc"])
    d = ImageDraw.Draw(img)
    if st["ring"]:
        d.ellipse((6, 6, size - 6, size - 6), outline=st["ring"], width=12)
    text = str(number)
    font = ImageFont.truetype(FONT, 168 if len(text) == 1 else 132)
    box = d.textbbox((0, 0), text, font=font)
    d.text(((size - (box[2] - box[0])) / 2 - box[0], (size - (box[3] - box[1])) / 2 - box[1]), text, font=font, fill=st["ink"])
    return img.load(), size


def render(n, st):
    img = Image.new("RGB", (W, H))
    px = img.load()
    solid = st.get("solid")
    if solid is not None and n:
        colour = solid.get(n, solid[1])   # 1..15 are the reds
        striped, dec, dsize = False, None, 0
    else:
        colour = st["colors"].get(n if n <= 8 else n - 8, st["base"])
        striped = n > 8
        dec, dsize = decal(n, st) if n else (None, 0)
    cos_disc, sin_disc = math.cos(DISC), math.sin(DISC)
    spots = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
    for y in range(H):
        lat = (0.5 - (y + 0.5) / H) * math.pi
        cl, sl = math.cos(lat), math.sin(lat)
        for x in range(W):
            lon = ((x + 0.5) / W - 0.5) * 2 * math.pi
            dx, dy, dz = cl * math.cos(lon), sl, cl * math.sin(lon)
            if n == 0:
                c = st["cue"]
                for s in spots:
                    if dx * s[0] + dy * s[1] + dz * s[2] > math.cos(DOT):
                        c = st["spot"]
                px[x, y] = c
                continue
            c = colour if (not striped or abs(lat) < BAND) else st["base"]
            for side in ((1, -1) if dec else ()):
                if dx * side > cos_disc:
                    u = (dz * side / sin_disc + 1) / 2
                    v = (1 - dy / sin_disc) / 2
                    c = dec[min(dsize - 1, int(u * dsize)), min(dsize - 1, int(v * dsize))]
            px[x, y] = c
    return img.resize((W // 2, H // 2), Image.LANCZOS)


only = sys.argv[1:] or list(SETS)
for name in only:
    out = ART if name == "classic" else os.path.join(SETS_DIR, name)
    os.makedirs(out, exist_ok=True)
    for n in range(SETS[name].get("count", 16)):
        render(n, SETS[name]).save(os.path.join(out, f"ball_{n:02d}.png"))
    print(f"wrote set {name} to {out}")
