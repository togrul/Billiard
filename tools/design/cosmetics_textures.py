#!/usr/bin/env python3
"""Game textures for the cosmetics, after cosmetics.mjs has cut the designer's pictures (make cosmetics). Needs Pillow.

  Resources/CueSkins/<id>.png      the cue as the designer drew it, unrolled for the cue's lathe mesh (u round the cue,
                                   v along it): bottom row = tip, top row = butt; across = once round (the drawn front
                                   half, mirrored), so the 3D cue wears exactly the drawn zones
  Resources/Felts/<id>.png         a patterned or emblemed felt in the style of the designer's 3D renders, turned
                                   along the table; DesignArt/(card-)<table>.jpg = the render itself
  Resources/BallSets/<id>/ball_NN  16 equirectangular ball textures per set, by the set's palette and finish
                                   (Klassik Pro is the scene's own set in Art/Balls)

Only looks: nothing here changes how a ball or a cue behaves."""
import json
import math
import os
import shutil
import sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
RES = os.path.join(ROOT, "client/Assets/_Project/Resources")
ART = os.path.join(RES, "DesignArt")
FONT = os.path.join(ROOT, "client/Assets/_Project/Art/Fonts/Rubik-Bold.ttf")
catalog = json.load(open(os.path.join(ROOT, "shared/config/catalog.json"), encoding="utf-8"))["items"]


def hexrgb(h, fallback=(240, 236, 226)):
    if not h or not h.startswith("#"):
        return fallback
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


def mix(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


# ------------------------------------------------------------------ cues

def cue_skin(item):
    src = os.path.join(ART, item["id"] + ".png")
    if not os.path.exists(src):
        return False
    im = Image.open(src).convert("RGBA")
    w, h = im.size
    px = im.load()
    cols = []
    for x in range(w):
        rows = [y for y in range(h) if px[x, y][3] > 200]
        if len(rows) >= 2:
            cols.append((x, rows[0], rows[-1]))
    if not cols:
        return False
    W, N = 1024, 32
    out = Image.new("RGB", (N, W))
    op = out.load()
    for u in range(W):
        x, top, bot = cols[min(len(cols) - 1, int(u / W * len(cols)))]
        for v in range(N):
            # once round the cue: the drawn band top → bottom → top, so the seam is invisible
            t = 1 - abs(v / (N - 1) * 2 - 1)
            y = top + t * (bot - top)
            r, g, b, _ = px[x, min(h - 1, int(round(y)))]
            op[v, W - 1 - u] = (r, g, b)
    out_dir = os.path.join(RES, "CueSkins")
    os.makedirs(out_dir, exist_ok=True)
    out.save(os.path.join(out_dir, item["id"] + ".png"))
    return True


# ------------------------------------------------------------------ balls

W, H = 512, 256
DISC, BAND, DOT = 0.56, 0.62, 0.13
IVORY, INK = (246, 241, 226), (16, 16, 18)
GOLD = (227, 188, 106)
METALS = {"gold": (227, 188, 106), "titanium": (141, 166, 200), "copper": (200, 120, 80), "bronze": (176, 140, 100), "chrome": (220, 226, 232)}


def hash3(x, y, z):
    v = math.sin(x * 127.1 + y * 311.7 + z * 74.7) * 43758.5453
    return v - math.floor(v)


def decal(number, disc, ink, ring, text_scale=1.0, ring_width=12):
    """The number's disc, seen face on. disc None: see-through (the ball's own colours show, RGBA)."""
    size = 128
    img = Image.new("RGBA", (size * 2, size * 2), (disc or (0, 0, 0)) + ((255,) if disc else (0,)))
    d = ImageDraw.Draw(img)
    if ring and disc is None:
        # a neon ring's glow on the inside, fading towards the middle (the card's inset glow)
        reach = int(size * 2 * 0.2)
        for k in range(reach, 0, -2):
            a = int(110 * (1 - k / reach) ** 2)
            d.ellipse((6 + ring_width + k, 6 + ring_width + k, size * 2 - 6 - ring_width - k, size * 2 - 6 - ring_width - k), outline=ring + (a,), width=3)
    if ring:
        d.ellipse((6, 6, size * 2 - 6, size * 2 - 6), outline=ring, width=ring_width)
    if number is not None:
        text = str(number)
        font = ImageFont.truetype(FONT, int((168 if len(text) == 1 else 132) * text_scale))
        box = d.textbbox((0, 0), text, font=font)
        d.text(((size * 2 - (box[2] - box[0])) / 2 - box[0], (size * 2 - (box[3] - box[1])) / 2 - box[1]), text, font=font, fill=ink)
    img = img.resize((size, size), Image.LANCZOS)
    return img.load(), size


def ball_style(item):
    f = item.get("finish", "gloss")
    pal = [hexrgb(c, None) for c in item["palette"]]
    st = dict(base=IVORY, disc=IVORY, ink=INK, ring=None, eight=hexrgb(item["eight"], (18, 18, 18)),
              eight_ink=hexrgb(item.get("eightNumber"), None), colors=pal[:7], cue=pal[7] or IVORY, finish=f)
    body = hexrgb(item.get("body"), None)
    if f == "emissive_ring":
        st.update(base=body or (11, 11, 18), disc=body or (11, 11, 18), ink=(240, 244, 255))
    elif f == "black_lacquer_gold":
        st.update(base=(14, 14, 16), disc=(14, 14, 16), ink=GOLD, ring=GOLD, colors=[(14, 14, 16)] * 7, cue=(236, 206, 140))
    elif f == "galaxy":
        st.update(base=(26, 20, 60), disc=(236, 232, 248))
    elif f == "glass_core":
        st.update(base=(226, 236, 246), disc=(250, 252, 255))
    elif f == "metallic":
        names = (tag[len("materials:"):] for tag in item.get("tags", []) if tag.startswith("materials:"))
        mats = next(names, "").split(",")
        st["metals"] = [METALS.get(m.strip(), (200, 200, 205)) for m in mats if m.strip()]
    return st


def render_ball(n, st):
    img = Image.new("RGB", (W, H))
    px = img.load()
    f = st["finish"]
    if n == 8:
        colour = st["eight"]
    elif n == 0:
        colour = st["cue"]
    else:
        colour = st["colors"][(n if n < 8 else n - 8) - 1] or IVORY
    if f == "metallic" and 0 < n != 8:
        # each ball its own metal from the palette, as the designer drew them (Daslar: 6 is a green patina); the
        # five named metals only for a set without one (cycling them gave 6 the 1's gold)
        own = st["colors"][(n if n < 8 else n - 8) - 1]
        metals = st["metals"] or [GOLD]
        base = own or metals[(n - 1 if n < 8 else n - 9) % len(metals)]
        colour = base if n < 8 else mix(base, (255, 255, 255), 0.1)
    striped = n > 8
    ink = st["eight_ink"] if n == 8 and st["eight_ink"] else st["ink"]
    disc_angle = DISC
    if f == "emissive_ring":
        # the designer's neon ball (Daslar, K3): a dark glossy ball with a glowing ring in the ball's colour round
        # its outline, the number in that colour (white on the 8 and on a stripe's band), the stripe a band across;
        # the cue ball dark with a pale ring. The ring sits at the edge of a see-through disc that covers almost the
        # whole face, so seen number-on it rings the outline as drawn (and lies round the ball from any other side)
        disc_angle = 1.5
        ink = colour if 0 < n < 8 else (240, 244, 255)
        # the drawn number is small (about a fifth of the ball), the ring a thin line on the outline
        dec, dsize = decal(n or None, None, ink, colour, 0.75 * math.sin(DISC) / math.sin(disc_angle), 16)
    else:
        ring = st["ring"]
        dec, dsize = decal(n, st["disc"] if not (f == "black_lacquer_gold") else (14, 14, 16), ink, ring) if n else (None, 0)
    cos_disc, sin_disc = math.cos(disc_angle), math.sin(disc_angle)
    spots = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
    for y in range(H):
        lat = (0.5 - (y + 0.5) / H) * math.pi
        cl, sl = math.cos(lat), math.sin(lat)
        for x in range(W):
            lon = ((x + 0.5) / W - 0.5) * 2 * math.pi
            dx, dy, dz = cl * math.cos(lon), sl, cl * math.sin(lon)
            if n == 0 and f == "emissive_ring":
                c = st["base"]
            elif n == 0:
                c = st["cue"]
                for s in spots:
                    if dx * s[0] + dy * s[1] + dz * s[2] > math.cos(DOT):
                        c = (200, 30, 34) if f not in ("black_lacquer_gold", "galaxy") else GOLD
            else:
                band = abs(lat) < BAND
                if f == "emissive_ring":
                    # dark body; a stripe is a narrow band of its colour across (the ring is the decal's); the
                    # texture is also the glow map (Looks.Balls)
                    c = colour if striped and abs(lat) < 0.13 else st["base"]
                elif f == "black_lacquer_gold":
                    c = GOLD if striped and band and abs(lat) > BAND * 0.6 else st["base"]
                else:
                    c = colour if (not striped or band) else st["base"]
                if f == "carpet_stripes" and striped and band and abs(lat) > BAND * 0.62:
                    # the carpet border: a zigzag of saffron and indigo along the stripe's edges
                    k = (lon * 24 / math.pi) % 2
                    c = (217, 166, 50) if (k < 1) == ((abs(lat) - BAND * 0.62) / (BAND * 0.38) < abs(k - 1)) else (30, 42, 90)
                if f == "marble_veins":
                    v = math.sin(7 * dx + 3 * math.sin(5 * dy + 2 * dz) + 5 * dz)
                    if abs(v) < 0.07:
                        c = mix(c, (110, 110, 120) if sum(c) > 380 else (230, 226, 220), 0.55)
                elif f == "seed_texture":
                    k = 9.0
                    if math.sin(k * dx * 3) * math.sin(k * dy * 3) * math.sin(k * dz * 3) > 0.55:
                        c = mix(c, (255, 190, 186), 0.6)
                elif f == "galaxy":
                    if hash3(round(dx * 60), round(dy * 60), round(dz * 60)) > 0.985:
                        c = (255, 255, 255)
                    else:
                        neb = 0.5 + 0.5 * math.sin(4 * dx + 3 * math.sin(3 * dy) - 2 * dz)
                        c = mix(c, mix(st["base"], (120, 70, 200), 0.6), 0.25 * neb)
                elif f == "glass_core":
                    # a clear shell round a coloured core: a touch lighter towards the poles only, so the colour
                    # still reads on the table (at 35-60 % white the set looked washed out under the game's lights)
                    c = mix(c, (236, 244, 255), 0.06 + 0.12 * abs(dy) ** 2)
            for side in (1, -1):
                if dec and dx * side > cos_disc:
                    u = (dz * side / sin_disc + 1) / 2
                    v = (1 - dy / sin_disc) / 2
                    d = dec[min(dsize - 1, int(u * dsize)), min(dsize - 1, int(v * dsize))]
                    c = mix(c, d[:3], d[3] / 255)
            px[x, y] = c
    return img


def ball_set(item):
    st = ball_style(item)
    out = os.path.join(RES, "BallSets", item["id"])
    os.makedirs(out, exist_ok=True)
    for n in range(16):
        render_ball(n, st).save(os.path.join(out, f"ball_{n:02d}.png"))


# ------------------------------------------------------------------ felts and table pictures

RENDERS = os.path.join(ROOT, "docs/design/kiy-cosmetics-handoff/reference/renders")
SERIF = os.path.join(RES, "Fonts/PlayfairDisplay-Bold.ttf")
# the cloth of the game table (TableSpec.Game: 0.92 x 1.84 playing area plus the cushions), long side across
FW, FH = 1916, 1000


def table_pictures(item):
    """The designer's 3D render of the table (K2, kit 3) is its picture everywhere in the store: card and item."""
    src = os.path.join(RENDERS, item["id"] + ".jpg")
    if not os.path.exists(src):
        return False
    for name in ("card-" + item["id"], item["id"]):
        for ext in (".png", ".png.meta"):
            p = os.path.join(ART, name + ext)
            if os.path.exists(p):
                os.remove(p)   # one picture per name: Resources.Load would not know which to take
        shutil.copy(src, os.path.join(ART, name + ".jpg"))
    return True


def cloth(colour):
    """Felt in one colour with a fine woven grain and a soft light pool in the middle, as in the renders."""
    base = Image.new("RGB", (FW, FH), colour)
    grain = Image.effect_noise((FW, FH), 22).convert("RGB")
    base = Image.blend(base, Image.composite(grain, base, Image.new("L", (FW, FH), 40)), 0.5)
    light = Image.radial_gradient("L").resize((FW, FH))
    lit = Image.blend(base, Image.new("RGB", (FW, FH), tuple(min(255, int(c * 1.22)) for c in colour)), 0.55)
    return Image.composite(base, lit, light)


def emblem(img, colour, alpha, size):
    """The K monogram in a ring, upright as the player sees the table (the felt is turned along the table later)."""
    d = int(size)
    mark = Image.new("RGBA", (d, d), (0, 0, 0, 0))
    g = ImageDraw.Draw(mark)
    w = max(3, d // 28)
    g.ellipse((w, w, d - w, d - w), outline=colour + (alpha,), width=w)
    font = ImageFont.truetype(SERIF, int(d * 0.5))
    box = g.textbbox((0, 0), "K", font=font)
    g.text(((d - (box[2] - box[0])) / 2 - box[0], (d - (box[3] - box[1])) / 2 - box[1]), "K", font=font, fill=colour + (alpha,))
    mark = mark.rotate(-90, expand=True)   # undone by the quarter turn that lays the felt along the table
    img.alpha_composite(mark, ((FW - mark.width) // 2, (FH - mark.height) // 2))


def layer():
    """A transparent sheet to draw on (ImageDraw replaces pixels, so patterns are drawn apart and laid over the felt)."""
    return Image.new("RGBA", (FW, FH), (0, 0, 0, 0))


def carpet(img):
    """Xalça Sarayı: an ivory dashed border inside the cushions and a diamond medallion in the middle."""
    over = layer()
    g = ImageDraw.Draw(over)
    ivory = (238, 214, 196, 135)
    inset_x, inset_y, dash, gap = FW * 0.055, FH * 0.085, 26, 22
    x0, y0, x1, y1 = inset_x, inset_y, FW - inset_x, FH - inset_y
    t = 16
    x = x0
    while x < x1:
        g.rectangle((x, y0, min(x + dash, x1), y0 + t), fill=ivory); g.rectangle((x, y1 - t, min(x + dash, x1), y1), fill=ivory)
        x += dash + gap
    y = y0
    while y < y1:
        g.rectangle((x0, y, x0 + t, min(y + dash, y1)), fill=ivory); g.rectangle((x1 - t, y, x1, min(y + dash, y1)), fill=ivory)
        y += dash + gap
    cx, cy = FW / 2, FH / 2
    for r, fill in ((FH * 0.21, (240, 190, 180, 70)), (FH * 0.15, (190, 60, 60, 90)), (FH * 0.09, (240, 190, 180, 90)), (FH * 0.04, (170, 40, 45, 120))):
        g.polygon([(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)], fill=fill, outline=(245, 205, 195, 160), width=5)
    img.alpha_composite(over)


def waves(img):
    """Xəzər: faint wave lines across the felt."""
    over = layer()
    g = ImageDraw.Draw(over)
    for row in range(0, FH + 60, 46):
        pts = [(x, row + 10 * math.sin(x / 70.0 + row * 0.13)) for x in range(0, FW + 20, 12)]
        g.line(pts, fill=(255, 255, 255, 20), width=3)
    img.alpha_composite(over)


def felt(item):
    """The 3D table's felt for tables with a pattern or an emblem, in the style of the renders."""
    colour = hexrgb(item.get("felt"), (11, 92, 65))
    pattern, mark = item.get("feltPattern") or "", item.get("emblem") or ""
    if not (pattern in ("soft_waves", "carpet_border") or mark):
        return False
    img = cloth(colour).convert("RGBA")
    if pattern == "soft_waves":
        waves(img)
    if pattern == "carpet_border":
        carpet(img)
    if mark == "K_monogram_faint":
        emblem(img, tuple(min(255, c + 70) for c in colour), 95, FH * 0.2)
    elif mark == "gold_K_emblem":
        emblem(img, (240, 216, 150), 245, FH * 0.2)
    out_dir = os.path.join(RES, "Felts")
    os.makedirs(out_dir, exist_ok=True)
    img.convert("RGB").transpose(Image.Transpose.ROTATE_90).save(os.path.join(out_dir, item["id"] + ".png"))
    return True


only = set(sys.argv[1:])
tables = [i for i in catalog if i["type"] == "table" and (not only or i["id"] in only)]
# felts of an earlier style (cut from the CSS sheet) go; the neon table's felt is plain in the renders
for f in os.listdir(os.path.join(RES, "Felts")) if os.path.isdir(os.path.join(RES, "Felts")) else []:
    if f.endswith(".png") and not only:
        os.remove(os.path.join(RES, "Felts", f))
print(f"felts: {sum(felt(i) for i in tables)}, table pictures from renders: {sum(table_pictures(i) for i in tables)}")
cues = [i for i in catalog if i["type"] == "cue" and (not only or i["id"] in only)]
print(f"cue skins: {sum(cue_skin(i) for i in cues)} of {len(cues)}")
# the old sets (pastel, royal, noir) belonged to the previous catalog
for old in ("pastel", "royal", "noir"):
    for p in (os.path.join(RES, "BallSets", old), os.path.join(RES, "BallSets", old + ".meta")):
        if os.path.isdir(p):
            shutil.rmtree(p)
        elif os.path.exists(p):
            os.remove(p)
for i in catalog:
    if i["type"] == "ball_set" and not i["isDefault"] and (not only or i["id"] in only):
        ball_set(i)
        print("ball set", i["id"], flush=True)
