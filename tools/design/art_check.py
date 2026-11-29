#!/usr/bin/env python3
"""
Does each store item look in the game the way its designer/store picture shows it? (make art-check)

Unity draws every item's in-game look first (tools/unity.sh art → Tests/PlayMode/ArtShots.cs → logs/art/unity/):
the match table wearing the felt, the 3D cue and the balls of a set under the scene's lamp, the store's framed
avatar. Each is laid next to its picture from the handoff (Resources|RemoteArt/DesignArt: card-table_x, cue_x,
balls_x, card-frame_x), brought to the same frame (the table card unwarped from its perspective, cue and balls cut
to their outline, the frame's ring found on its card), and measured with what survives two different renderers:

  dE     colour: CIEDE2000 (lightness weighted down, kL = 2, as for textiles) between the item's mean Lab colours,
         in ΔE units (2 ≈ just visible, 10 = clearly another shade)
  dE_zone  the worst zone (felt and rail, each ball, ten pieces along the cue, the ring and the avatar) after the
         whole item's difference is taken out: one part whose colour is wrong against the rest
  hist   colour spread: 1 − intersection of the item's Lab histograms (0 same palette, 1 nothing shared)
  ssim   structure: SSIM of the lightness on the aligned, downscaled pictures (1 identical, 0 unrelated);
         a ring too large, a missing emblem, a number in the wrong place pull it down

An item fails when a value passes its type's threshold (THRESHOLDS, calibrated on the catalog as it is). Output:
logs/art/compare/<id>.png (designer | game | ΔE map), logs/art/summary.json and .md (worst first), exit 1 on a fail.

  python3 tools/design/art_check.py [ids…]
"""
import json
import math
import os
import sys

from PIL import Image, ImageChops, ImageCms, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PROJECT = os.path.join(ROOT, "client", "Assets", "_Project")
UNITY = os.path.join(ROOT, "logs", "art", "unity")
OUT = os.path.join(ROOT, "logs", "art")
SHEETS = os.path.join(OUT, "compare")
CATALOG = os.path.join(ROOT, "shared", "config", "catalog.json")

# a value past its limit fails the item: dE / dE_zone are maxima (ΔE2000, kL 2), hist a maximum, ssim a minimum.
# Calibrated on the catalog of 5b14a50, every sheet looked at by eye: each limit sits above the worst item that
# looks right (in brackets) and below the ones that do not, so a wrong shade or a ring of the wrong size shows,
# the two renderers' lighting does not.
# Planted mistakes it then catches: a frame 6 % too large (ssim .58, ring zone 8.9), a teal felt on the bordo
# table (dE 40), a marble rail on the Xəzər table, the Gecə Bənövşəsi skin on the Nar cue, a walnut cue wearing the
# Xəzər Gecəsi butt (zone 14.8), Noir balls for Xəzər (zone 20), Klassik balls for Pastel (hist .66). It does not
# tell two blues of the same family apart (Gecə mavisi vs Turnir mavisi, dE 4.9).
THRESHOLDS = {
    # right: turnir_mavisi dE 9.2, benovseyi_mexmer zone 10.5 (rail), mermer_saray hist .65, xalca_sarayi ssim .46
    "table": {"dE": 11.0, "dE_zone": 13.0, "hist": 0.75, "ssim": 0.30},
    # right: neon_baki dE 11.8, xezer_gecesi zone 10.3, qizil_dovr hist .75, karbon_pro ssim .19 (weave vs drawn weave)
    "cue": {"dE": 13.0, "dE_zone": 12.5, "hist": 0.85, "ssim": 0.15},
    # right: kosmos dE 9.8, qizil_saray zone 10.5, kosmos hist .57, nar ssim .21 (seed dots vs printed dots)
    "ball_set": {"dE": 13.0, "dE_zone": 13.0, "hist": 0.62, "ssim": 0.15},
    # right: alov_taci dE 5.4, gumus zone 4.4, gumus hist .44, yaqut ssim .78 (the same picture: tight limits)
    "avatar_frame": {"dE": 7.0, "dE_zone": 7.0, "hist": 0.60, "ssim": 0.70},
}
HIGHER_IS_BETTER = {"ssim"}

# the table card's outer rail corners (far left, far right, near right, near left) on the designer's 720×400 render
# (table.html's camera, the same for every table); a bundle's new table is a flat CSS drawing seen from above
TABLE_QUAD = [(81, 37.5), (638, 37.5), (671, 352), (48, 352)]
TABLE_QUADS = {"table_semeni": [(35, 32), (675, 32), (675, 360), (35, 360)]}
HANDOFF = os.path.join(ROOT, "docs", "design", "kiy-cosmetics-handoff")

_LAB = ImageCms.buildTransformFromOpenProfiles(ImageCms.createProfile("sRGB"), ImageCms.createProfile("LAB"), "RGB", "LAB")


# ------------------------------------------------------------------ pictures

def design_art(name):
    for folder in ("Resources", "RemoteArt"):
        for ext in (".png", ".jpg"):
            p = os.path.join(PROJECT, folder, "DesignArt", name + ext)
            if os.path.exists(p):
                return p
    return None


def unity_pair(name):
    """The game's render on grey (what we compare) and its coverage 0..255 from the black and grey renders."""
    b = Image.open(os.path.join(UNITY, name + ".b.png")).convert("RGB")
    g = Image.open(os.path.join(UNITY, name + ".g.png")).convert("RGB")
    diff = ImageChops.subtract(g, b).convert("L")
    bg = max(1, diff.getpixel((0, 0)))
    alpha = diff.point(lambda v: max(0, min(255, round(255 * (1 - v / bg)))))
    return g, alpha, g.getpixel((0, 0))


def over(rgba, colour):
    base = Image.new("RGBA", rgba.size, tuple(colour) + (255,))
    base.alpha_composite(rgba.convert("RGBA"))
    return base.convert("RGB")


def solve(a, b):
    """Gaussian elimination for the 8 perspective coefficients."""
    n = len(b)
    m = [row[:] + [b[i]] for i, row in enumerate(a)]
    for c in range(n):
        p = max(range(c, n), key=lambda r: abs(m[r][c]))
        m[c], m[p] = m[p], m[c]
        for r in range(n):
            if r != c:
                f = m[r][c] / m[c][c]
                for k in range(c, n + 1):
                    m[r][k] -= f * m[c][k]
    return [m[i][n] / m[i][i] for i in range(n)]


def unwarp(img, quad, w, h):
    """The quadrilateral (tl, tr, br, bl) of img as a w×h rectangle."""
    dst = [(0, 0), (w, 0), (w, h), (0, h)]
    a, b = [], []
    for (x, y), (u, v) in zip(dst, quad):
        a.append([x, y, 1, 0, 0, 0, -u * x, -u * y]); b.append(u)
        a.append([0, 0, 0, x, y, 1, -v * x, -v * y]); b.append(v)
    return img.transform((w, h), Image.PERSPECTIVE, solve(a, b), Image.BICUBIC)


def bbox(mask, level=128):
    return mask.point(lambda v: 255 if v >= level else 0).getbbox()


# ------------------------------------------------------------------ measures

def lab(img):
    # raw LAB bytes: L 0..255, a and b signed (getpixel shows them + 128)
    t = ImageCms.applyTransform(img.convert("RGB"), _LAB).tobytes()
    s = lambda v: v - 256 if v > 127 else v
    return [(t[i] / 2.55, s(t[i + 1]), s(t[i + 2])) for i in range(0, len(t), 3)]


def mean_lab(px, mask):
    s = [0.0, 0.0, 0.0]; n = 0
    for p, m in zip(px, mask):
        if m:
            s[0] += p[0]; s[1] += p[1]; s[2] += p[2]; n += 1
    return [v / n for v in s] if n else None


def de(a, b):
    """CIE76, per pixel (the ΔE map)."""
    return math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b))) if a and b else 0.0


KL = 2.0   # CIEDE2000's lightness weight for textiles: a scene lit more dimly than the card is not another colour


def de2000(c1, c2, kl=KL):
    """CIEDE2000 between two Lab colours (Sharma, Wu, Dalal 2005)."""
    if not c1 or not c2:
        return 0.0
    L1, a1, b1 = c1; L2, a2, b2 = c2
    C = (math.hypot(a1, b1) + math.hypot(a2, b2)) / 2
    G = 0.5 * (1 - math.sqrt(C ** 7 / (C ** 7 + 25 ** 7)))
    a1p, a2p = a1 * (1 + G), a2 * (1 + G)
    C1p, C2p = math.hypot(a1p, b1), math.hypot(a2p, b2)
    h1p = math.degrees(math.atan2(b1, a1p)) % 360 if C1p else 0.0
    h2p = math.degrees(math.atan2(b2, a2p)) % 360 if C2p else 0.0
    dLp, dCp = L2 - L1, C2p - C1p
    dh = h2p - h1p
    if C1p * C2p == 0:
        dh = 0.0
    elif dh > 180:
        dh -= 360
    elif dh < -180:
        dh += 360
    dHp = 2 * math.sqrt(C1p * C2p) * math.sin(math.radians(dh / 2))
    Lp, Cp = (L1 + L2) / 2, (C1p + C2p) / 2
    if C1p * C2p == 0:
        hp = h1p + h2p
    elif abs(h1p - h2p) <= 180:
        hp = (h1p + h2p) / 2
    else:
        hp = (h1p + h2p + 360) / 2 if h1p + h2p < 360 else (h1p + h2p - 360) / 2
    T = 1 - 0.17 * math.cos(math.radians(hp - 30)) + 0.24 * math.cos(math.radians(2 * hp)) \
        + 0.32 * math.cos(math.radians(3 * hp + 6)) - 0.20 * math.cos(math.radians(4 * hp - 63))
    SL = 1 + 0.015 * (Lp - 50) ** 2 / math.sqrt(20 + (Lp - 50) ** 2)
    SC, SH = 1 + 0.045 * Cp, 1 + 0.015 * Cp * T
    RT = -2 * math.sqrt(Cp ** 7 / (Cp ** 7 + 25 ** 7)) * math.sin(math.radians(60 * math.exp(-((hp - 275) / 25) ** 2)))
    return math.sqrt((dLp / (kl * SL)) ** 2 + (dCp / SC) ** 2 + (dHp / SH) ** 2 + RT * (dCp / SC) * (dHp / SH))


def hist(px, mask):
    h = {}; n = 0
    for p, m in zip(px, mask):
        if m:
            k = (min(4, int(p[0] / 20)), max(0, min(7, int((p[1] + 64) / 16))), max(0, min(7, int((p[2] + 64) / 16))))
            h[k] = h.get(k, 0) + 1; n += 1
    return {k: v / n for k, v in h.items()} if n else {}


def hist_dist(p, q):
    return 1 - sum(min(v, q.get(k, 0)) for k, v in p.items()) if p and q else 1.0


def ssim(x, y, mask, w, h, win=7):
    """Mean SSIM of two lightness planes (lists, 0..100) over windows mostly inside the mask (summed-area tables)."""
    c1, c2 = (0.01 * 100) ** 2, (0.03 * 100) ** 2

    def table(vals):
        t = [[0.0] * (w + 1) for _ in range(h + 1)]
        for j in range(h):
            row, acc, prev = t[j + 1], 0.0, t[j]
            for i in range(w):
                acc += vals[j * w + i]
                row[i + 1] = prev[i + 1] + acc
        return t

    sx, sy = table(x), table(y)
    sxx, syy, sxy = table([v * v for v in x]), table([v * v for v in y]), table([a * b for a, b in zip(x, y)])
    sm = table([1.0 if m else 0.0 for m in mask])
    r = win // 2
    total, n = 0.0, 0
    for j in range(r, h - r, 2):
        for i in range(r, w - r, 2):
            x0, y0, x1, y1 = i - r, j - r, i + r + 1, j + r + 1
            s = lambda t: t[y1][x1] - t[y0][x1] - t[y1][x0] + t[y0][x0]
            if s(sm) < 0.5 * win * win:
                continue
            k = win * win
            mx, my = s(sx) / k, s(sy) / k
            vx, vy, cxy = s(sxx) / k - mx * mx, s(syy) / k - my * my, s(sxy) / k - mx * my
            total += ((2 * mx * my + c1) * (2 * cxy + c2)) / ((mx * mx + my * my + c1) * (vx + vy + c2)); n += 1
    return total / n if n else 0.0


def measure(ref, game, mask_img, zones=None, win=7):
    """ref, game: RGB of one size; mask_img: L (item = 255). zones: name → L mask. Returns metrics and the ΔE map."""
    w, h = ref.size
    a, b = lab(ref), lab(game)
    mask = [v >= 128 for v in mask_img.tobytes()]
    ma, mb = mean_lab(a, mask), mean_lab(b, mask)
    # zones are compared after taking out the whole item's difference (one scene lit warmer or dimmer than the
    # other moves every zone alike): what is left is a zone whose colour is wrong against the rest of the item
    shift = [x - y for x, y in zip(ma, mb)] if ma and mb else [0, 0, 0]
    m = {
        "dE": de2000(ma, mb),
        "hist": hist_dist(hist(a, mask), hist(b, mask)),
        "ssim": ssim([p[0] for p in a], [p[0] for p in b], mask, w, h, win),
    }
    zone = {}
    for name, z in (zones or {}).items():
        zm = [v >= 128 and k for v, k in zip(z.tobytes(), mask)]
        if sum(zm) >= 8:
            gz = mean_lab(b, zm)
            zone[name] = round(de2000(mean_lab(a, zm), [g + s for g, s in zip(gz, shift)]), 2)
    m["dE_zone"] = max(zone.values()) if zone else m["dE"]
    m["zones"] = zone
    heat = Image.new("L", (w, h))
    heat.putdata([min(255, int(de(p, q) * 4)) if k else 0 for p, q, k in zip(a, b, mask)])
    return m, heat


# ------------------------------------------------------------------ per type: bring both to the same frame

def circle(size, cx, cy, r):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).ellipse((cx - r, cy - r, cx + r, cy + r), fill=255)
    return m


def check_table(item, meta):
    src = design_art("card-" + item["id"]) or design_art(item["id"])
    if not src or item["id"] not in meta:
        return None
    ref = Image.open(src).convert("RGB")
    if item["id"] in TABLE_QUADS:
        quad = TABLE_QUADS[item["id"]]
    else:
        sx, sy = ref.width / 720, ref.height / 400
        quad = [(x * sx, y * sy) for x, y in TABLE_QUAD]
    W, H = 160, 284   # portrait, Unity's outer rail rectangle (0.5636) at the size we measure
    # the card lies along the picture, the game's table stands up (its +z at the top): turn the card a quarter
    ref = unwarp(ref, quad, H * 4, W * 4).transpose(Image.Transpose.ROTATE_90).resize((W, H), Image.LANCZOS)
    game = Image.open(os.path.join(UNITY, item["id"] + ".png")).convert("RGB")
    c = meta[item["id"]]["corners"]
    game = game.crop((min(p[0] for p in c), min(p[1] for p in c), max(p[0] for p in c), max(p[1] for p in c))).resize((W, H), Image.LANCZOS)
    mask = Image.new("L", (W, H), 255)
    felt = Image.new("L", (W, H), 0)
    ImageDraw.Draw(felt).rectangle((W * 0.18, H * 0.10, W * 0.82, H * 0.90), fill=255)
    rail = Image.new("L", (W, H), 255)
    ImageDraw.Draw(rail).rectangle((W * 0.075, H * 0.042, W * 0.925, H * 0.958), fill=0)
    for x in (0, W):   # not the corner pockets
        for y in (0, H):
            ImageDraw.Draw(rail).ellipse((x - W * 0.12, y - W * 0.12, x + W * 0.12, y + W * 0.12), fill=0)
    m, heat = measure(ref, game, mask, {"felt": felt, "rail": rail})
    return ref, game, mask, m, heat


def check_cue(item, meta):
    src = design_art(item["id"])
    if not src or not os.path.exists(os.path.join(UNITY, item["id"] + ".b.png")):
        return None
    pic = Image.open(src).convert("RGBA")
    game, alpha, grey = unity_pair(item["id"])
    W, H = 600, 16
    ref_box, game_box = bbox(pic.getchannel("A")), bbox(alpha)
    if not ref_box or not game_box:
        return None
    ref_a = pic.getchannel("A").crop(ref_box).resize((W, H), Image.LANCZOS)
    ref = over(pic.crop(ref_box).resize((W, H), Image.LANCZOS), grey)
    game = game.crop(game_box).resize((W, H), Image.LANCZOS)
    game_a = alpha.crop(game_box).resize((W, H), Image.LANCZOS)
    mask = ImageChops.lighter(ref_a, game_a).point(lambda v: 255 if v >= 128 else 0)
    zones = {}
    for k in range(10):   # ten pieces from the tip: a wrong butt or joint colour shows in its piece
        z = Image.new("L", (W, H), 0)
        ImageDraw.Draw(z).rectangle((W * k / 10, 0, W * (k + 1) / 10 - 1, H), fill=255)
        zones[f"piece{k + 1}"] = z
    m, heat = measure(ref, game, mask, zones, win=5)
    return ref, game, mask, m, heat


_card_balls = None


def card_balls(set_id):
    """The balls on the set's card, as the designer drew them (Daslar.html, cards in the handoff catalog's order):
    the big 8, the cue ball, then the 3 × 2 grid row by row (1, 2, 3 and two of the set's own choosing)."""
    global _card_balls
    if _card_balls is None:
        import re
        _card_balls = {}
        try:
            with open(os.path.join(HANDOFF, "catalog.json"), encoding="utf-8") as f:
                order = [i["id"] for i in json.load(f)["items"] if i["type"] == "ball_set"]
            with open(os.path.join(HANDOFF, "reference", "html", "Daslar.html"), encoding="utf-8") as f:
                cards = f.read().split('class="card dc')[1:]
            for sid, card in zip(order, cards):
                stage = card.split('class="stg', 1)[1][:4000]
                nums = [int(n) for n in re.findall(r">(\d{1,2})<", stage)]
                if len(nums) == 6:
                    _card_balls[sid] = [nums[0], 0] + nums[1:]
        except (OSError, IndexError, KeyError):
            pass
    return _card_balls.get(set_id, [8, 0, 1, 2, 3, 4, 6])


def ball_circles(pic):
    """(cx, cy, r) of the card's balls: the big one, then the grid row by row. The balls are the solid shapes of the
    picture's coverage; how solid depends on the set (a glass ball is half see-through, a neon one's glow joins its
    neighbours), so the first level that gives seven separate, round shapes is taken."""
    found = None
    for level in (100, 180, 250):
        boxes = ball_boxes(pic, level)
        if found is None:
            found = boxes
        if len(boxes) == 7 and all(0.85 < b[3] / b[2] < 1.25 for b in boxes):
            found = boxes
            break
    boxes = sorted(found, key=lambda b: -min(b[2], b[3]))
    big = boxes[0]
    # top, left and right edges are the ball's (its shadow falls below)
    bx, by, br = big[0] + big[2] / 2, big[1] + big[2] / 2, big[2] / 2
    small = sorted(boxes[1:], key=lambda b: (round(b[1] / 20), b[0]))
    if len(small) == 6:
        grid = [(b[0] + b[2] / 2, b[1] + b[2] / 2, b[2] / 2) for b in small]
    else:   # no level separated them: the card's layout, measured from the big ball (cosmetics card .stg)
        k = br / 79.5
        grid = [(bx + dx * k, by + dy * k, 31.5 * k) for dy in (-38, 38) for dx in (144, 220, 296)]
    return [(bx, by, br)] + grid


def ball_boxes(pic, level):
    """Bounding boxes (x, y, w, h) of the shapes covered more than level."""
    a = pic.getchannel("A").point(lambda v: 255 if v > level else 0)
    W, H = a.size
    px = a.load()
    seen = bytearray(W * H)
    boxes = []
    for y in range(H):
        for x in range(W):
            if px[x, y] and not seen[y * W + x]:
                stack, xs, ys = [(x, y)], [], []
                seen[y * W + x] = 1
                while stack:
                    cx, cy = stack.pop(); xs.append(cx); ys.append(cy)
                    for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                        if 0 <= nx < W and 0 <= ny < H and px[nx, ny] and not seen[ny * W + nx]:
                            seen[ny * W + nx] = 1; stack.append((nx, ny))
                if len(xs) > 200:
                    boxes.append((min(xs), min(ys), max(xs) - min(xs) + 1, max(ys) - min(ys) + 1))
    return boxes


def check_balls(item, meta):
    src = design_art(item["id"])
    if not src or not os.path.exists(os.path.join(UNITY, f"{item['id']}-08.b.png")):
        return None
    pic = Image.open(src).convert("RGBA")
    S = 56
    refs, games = [], []
    grey = None
    numbers = card_balls(item["id"])
    for n, (cx, cy, r) in zip(numbers, ball_circles(pic)):
        game, _, grey = unity_pair(f"{item['id']}-{n:02d}")
        r -= 2   # the shadow's blur on the edge
        refs.append(over(pic.crop((round(cx - r), round(cy - r), round(cx + r), round(cy + r))).resize((S, S), Image.LANCZOS), grey))
        games.append(game.resize((S, S), Image.LANCZOS))
    # one strip of balls each, the masks the discs
    ref = Image.new("RGB", (S * len(refs), S)); game = Image.new("RGB", ref.size); mask = Image.new("L", ref.size, 0)
    zones = {}
    for i, (r_, g_) in enumerate(zip(refs, games)):
        ref.paste(r_, (i * S, 0)); game.paste(g_, (i * S, 0))
        disc = circle(ref.size, i * S + S / 2, S / 2, S * 0.45)
        mask = ImageChops.lighter(mask, disc)
        zones[f"ball{numbers[i]}"] = disc
    m, heat = measure(ref, game, mask, zones, win=7)
    return ref, game, mask, m, heat


def check_frame(item, meta):
    src, ring_src = design_art("card-" + item["id"]), design_art(item["id"])
    if not src or not ring_src or item["id"] not in meta:
        return None
    card = Image.open(src).convert("RGB")
    ring = Image.open(ring_src).convert("RGBA")
    fw, fh = ring.size
    ring_rgb, ring_a = ring.convert("RGB"), ring.getchannel("A")
    solid = ring_a.point(lambda v: 255 if v > 200 else 0)
    # where the ring sits on its card: the offset with the least difference over the ring's solid pixels

    def cost(ox, oy):
        d = ImageChops.difference(card.crop((ox, oy, ox + fw, oy + fh)), ring_rgb).convert("L")
        return sum(i * c for i, c in enumerate(d.histogram(solid)))

    cx0, cy0 = (card.width - fw) // 2, (card.height - fh) // 2
    best = min(((cost(cx0 + dx, cy0 + dy), cx0 + dx, cy0 + dy) for dx in range(-40, 41, 4) for dy in range(-40, 41, 4)))
    best = min(((cost(best[1] + dx, best[2] + dy), best[1] + dx, best[2] + dy) for dx in range(-3, 4) for dy in range(-3, 4)))
    ox, oy = best[1], best[2]
    ref = card.crop((ox, oy, ox + fw, oy + fh))
    b, alpha, _ = unity_pair(item["id"])
    gx, gy = meta[item["id"]]["centre"]
    blk = Image.open(os.path.join(UNITY, item["id"] + ".b.png")).convert("RGB")
    box = (round(gx - fw / 2), round(gy - fh / 2), round(gx - fw / 2) + fw, round(gy - fh / 2) + fh)
    blk, alpha = blk.crop(box), alpha.crop(box)
    # the game's frame over the card's own background: premultiplied on black + (1 − coverage) × card
    inv = alpha.point(lambda v: 255 - v)
    game = ImageChops.add(blk, ImageChops.multiply(ref, Image.merge("RGB", (inv, inv, inv))))
    inner = meta[item["id"]]["inner"]
    disc = circle(ref.size, fw / 2, fh / 2, inner / 2)
    mask = ImageChops.lighter(ImageChops.lighter(ring_a.point(lambda v: 255 if v > 40 else 0), disc), alpha.point(lambda v: 255 if v >= 128 else 0))
    band = ImageChops.subtract(mask, circle(ref.size, fw / 2, fh / 2, inner / 2 + 2))
    S = 124
    sm = lambda im: im.resize((S, S), Image.LANCZOS)
    m, heat = measure(sm(ref), sm(game), sm(mask), {"ring": sm(band), "avatar": sm(disc)})
    return sm(ref), sm(game), sm(mask), m, heat


CHECKS = {"table": check_table, "cue": check_cue, "ball_set": check_balls, "avatar_frame": check_frame}


# ------------------------------------------------------------------ report

def verdict(kind, m):
    t = THRESHOLDS[kind]
    bad, worst = [], 0.0
    for k, limit in t.items():
        v = m[k]
        # ssim: how far below 1, against how far the limit is (0 → 1/(1 − limit), not infinity)
        r = (1 - v) / (1 - limit) if k in HIGHER_IS_BETTER else v / limit
        worst = max(worst, r)
        if r > 1:
            bad.append(f"{k} {v:.2f} {'<' if k in HIGHER_IS_BETTER else '>'} {limit}")
    return bad, worst


def sheet(item, ref, game, mask, heat, m, bad, path):
    scale = max(1, round(360 / max(ref.width, ref.height * 0.4)))
    if item["type"] == "cue":
        scale = 2
    size = (ref.width * scale, ref.height * scale)
    big = lambda im: im.resize(size, Image.NEAREST if item["type"] == "cue" else Image.LANCZOS)
    hm = Image.merge("RGB", (heat, heat.point(lambda v: v // 3), Image.new("L", heat.size, 0)))
    hm = Image.composite(hm, Image.new("RGB", heat.size, (40, 40, 40)), mask)
    panels = [big(ref), big(game), big(hm)]
    vertical = item["type"] in ("cue", "ball_set")
    gap, head = 12, 46
    if vertical:
        W, H = size[0] + 2 * gap, head + 3 * size[1] + 4 * gap
    else:
        W, H = 3 * size[0] + 4 * gap, head + size[1] + 2 * gap
    out = Image.new("RGB", (max(W, 520), H), (28, 28, 30))
    d = ImageDraw.Draw(out)
    colour = (255, 110, 100) if bad else (130, 220, 150)
    d.text((gap, 6), f"{item['id']}  ({item['type']})  {'FAIL: ' + '; '.join(bad) if bad else 'ok'}", fill=colour)
    d.text((gap, 24), f"dE {m['dE']:.1f}  worst zone {m['dE_zone']:.1f}  hist {m['hist']:.2f}  ssim {m['ssim']:.2f}     design | game | dE map", fill=(200, 200, 200))
    for i, p in enumerate(panels):
        if vertical:
            out.paste(p, (gap, head + gap + i * (size[1] + gap)))
        else:
            out.paste(p, (gap + i * (size[0] + gap), head + gap))
    out.save(path)


def main(only):
    if not os.path.exists(os.path.join(UNITY, "meta.json")):
        print("no Unity renders in logs/art/unity: run ./tools/unity.sh art (make art-check does)")
        return 2
    with open(os.path.join(UNITY, "meta.json")) as f:
        meta = json.load(f)
    with open(CATALOG, encoding="utf-8") as f:
        items = [i for i in json.load(f)["items"] if i["type"] in CHECKS]
    if only:
        items = [i for i in items if i["id"] in only]
    os.makedirs(SHEETS, exist_ok=True)
    rows, skipped = [], []
    for item in items:
        r = CHECKS[item["type"]](item, meta)
        if r is None:
            skipped.append(item["id"])
            continue
        ref, game, mask, m, heat = r
        bad, worst = verdict(item["type"], m)
        path = os.path.join(SHEETS, item["id"] + ".png")
        sheet(item, ref, game, mask, heat, m, bad, path)
        rows.append({"id": item["id"], "type": item["type"], "pass": not bad, "score": round(worst, 3), "fails": bad,
                     "dE": round(m["dE"], 2), "dE_zone": round(m["dE_zone"], 2), "hist": round(m["hist"], 3),
                     "ssim": round(m["ssim"], 3), "zones": m["zones"], "sheet": os.path.relpath(path, ROOT)})
    rows.sort(key=lambda r: -r["score"])
    failed = [r for r in rows if not r["pass"]]
    with open(os.path.join(OUT, "summary.json"), "w") as f:
        json.dump({"thresholds": THRESHOLDS, "checked": len(rows), "failed": len(failed), "skipped": skipped, "items": rows}, f, indent=1, ensure_ascii=False)
    lines = ["# Art check: game look vs designer picture", "",
             f"{len(rows)} items checked, {len(failed)} failed, {len(skipped)} without a designer picture "
             f"({', '.join(skipped) or '-'}). Worst first; score = the worst value / its limit (> 1 fails).", "",
             "| item | type | score | dE | worst zone | hist | ssim | verdict | sheet |", "|---|---|---|---|---|---|---|---|---|"]
    for r in rows:
        zone = max(r["zones"], key=r["zones"].get) if r["zones"] else ""
        lines.append(f"| {r['id']} | {r['type']} | {r['score']:.2f} | {r['dE']:.1f} | {r['dE_zone']:.1f} {zone} | {r['hist']:.2f} | {r['ssim']:.2f} | "
                     f"{'FAIL ' + '; '.join(r['fails']) if r['fails'] else 'ok'} | {r['sheet']} |")
    with open(os.path.join(OUT, "summary.md"), "w") as f:
        f.write("\n".join(lines) + "\n")
    for r in rows:
        print(f"{'FAIL' if r['fails'] else 'ok  '} {r['id']:24s} {r['type']:12s} score {r['score']:4.2f}  dE {r['dE']:5.1f}  zone {r['dE_zone']:5.1f}  hist {r['hist']:4.2f}  ssim {r['ssim']:4.2f}")
    print(f"{len(rows)} checked, {len(failed)} failed, {len(skipped)} skipped (no designer picture) → logs/art/summary.md, logs/art/compare/")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(set(sys.argv[1:])))
