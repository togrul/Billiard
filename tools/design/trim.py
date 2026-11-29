#!/usr/bin/env python3
"""Second step of the design converter (after convert.mjs): cuts the empty margins off every baked
picture, moves its rectangle to match, and merges identical pictures (a card style used five times
is stored once). Needs Pillow."""
import hashlib, json, os, sys
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "client/Assets/_Project/Resources/Design")


def trim(screen):
    path = os.path.join(OUT, screen + ".json")
    tree = json.load(open(path))
    scale = tree["scale"]
    folder = os.path.join(OUT, screen)
    seen = {}
    kept = set()
    for n in tree["nodes"]:
        if not n.get("img"):
            continue
        file = os.path.join(folder, n["img"])
        im = Image.open(file).convert("RGBA")
        box = im.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
        if box is None:                      # drew nothing (a fully transparent helper)
            os.remove(file)
            n.pop("img"); n.pop("imgRect"); n["bake"] = None
            continue
        im = im.crop(box)
        r = n["imgRect"]
        n["imgRect"] = {"x": round(r["x"] + box[0] / scale, 2), "y": round(r["y"] + box[1] / scale, 2),
                        "w": round((box[2] - box[0]) / scale, 2), "h": round((box[3] - box[1]) / scale, 2)}
        digest = hashlib.sha1(im.tobytes() + bytes(str(im.size), "ascii")).hexdigest()[:16]
        name = digest + ".png"
        if digest not in seen:
            im.save(os.path.join(folder, name), optimize=True)
            seen[digest] = name
        kept.add(name)
        if n["img"] != name and os.path.exists(file):
            os.remove(file)
        n["img"] = name
    for f in os.listdir(folder):
        if f.endswith(".png") and f not in kept:
            os.remove(os.path.join(folder, f))
    json.dump(tree, open(path, "w"), ensure_ascii=False)
    size = sum(os.path.getsize(os.path.join(folder, f)) for f in kept)
    print(f"{screen}: {len(kept)} pictures, {size // 1024} KB")


for s in sys.argv[1:] or sorted(f[:-5] for f in os.listdir(OUT) if f.endswith(".json")):
    trim(s)
