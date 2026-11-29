#!/usr/bin/env python3
"""
Which pictures ship inside the app and which come from the server (docs/TASKS.md "Addressables/CDN").

  python3 tools/content.py measure          what the art costs on disk and, estimated, inside an iOS/Android build
  python3 tools/content.py split            move "remote" art out of Resources into client/Assets/_Project/RemoteArt
                                            (git mv when tracked; run after `make design` / `make cosmetics`)
  python3 tools/content.py sync [--dest D]  split, then copy RemoteArt into the server's content folder (default
                                            shared/content, or $KIY_CONTENT_DIR), write manifest.json there, and
                                            write Resources/remote-art.txt (the list the app knows before it has
                                            ever reached the server)

Core art stays in Resources and is in every build: the designed screens, the kit and league pictures, everything
free or default (catalog.json "free" / "isDefault" / "defaultEmotes"), the pyramid and snooker ball sets and the
house table's textures. Everything else (store items' pictures, cue skins, drawn felts, other ball sets and rail
woods, animated avatars) lives in RemoteArt: Unity imports it for the Editor, but nothing references it, so the
build leaves it out; the phone downloads it from /content when a screen first needs it (RemoteArt.cs, ArtLoader.cs).

The server serves the content folder as it is (Content.cs); a file the admin panel uploaded over one of ours is
kept (sync remembers what it wrote in .kiy-sync.json and never overwrites a file someone else changed).
"""
import hashlib
import json
import math
import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PROJECT = os.path.join(ROOT, "client", "Assets", "_Project")
RES = os.path.join(PROJECT, "Resources")
REMOTE = os.path.join(PROJECT, "RemoteArt")
INDEX = os.path.join(RES, "remote-art.txt")
CATALOG = os.path.join(ROOT, "shared", "config", "catalog.json")

# folders whose pictures may come from the server (Content.cs PathRule)
ART = ("DesignArt", "CueSkins", "Felts", "Table3D", "AnimatedArt", "BallSets")
# every folder with pictures in Resources, for the measurement
MEASURED = ("Design",) + ART + ("Room", "Fonts")
IMAGE = (".png", ".jpg")

# the house table (Looks.Table, TableBuilder): the scene's green felt (the fallback), the grey felt every table is
# tinted over, the normal map, its walnut rail and the corner ornament
CORE_TABLE3D = {"felt_a", "felt_g", "felt_n", "wood_walnut", "ornament"}
# game modes played with their own set whatever is worn
CORE_BALLSETS = {"pyramid", "snooker"}


def core_items():
    with open(CATALOG, encoding="utf-8") as f:
        c = json.load(f)
    ids = set(c.get("defaultEmotes") or [])
    for i in c["items"]:
        if i.get("free") or i.get("isDefault"):
            ids.add(i["id"])
    return ids, {i["id"] for i in c["items"]} | {b["id"] for b in c.get("bundles", [])}


def item_of(name):
    """DesignArt file name → catalog id: "card-cue_x" → cue_x, "balls_x-mini0" → balls_x, "league-gold-small" → league."""
    if name.startswith("card-"):
        name = name[5:]
    return name.split("-")[0]


def is_core(rel, core, known):
    """rel: "DesignArt/card-cue_x.png". True: the picture ships inside the app."""
    parts = rel.split("/")
    folder, stem = parts[0], os.path.splitext(parts[-1])[0]
    if folder not in ART:
        return True
    if folder == "DesignArt":
        if stem.startswith("kit-") or stem.startswith("league-"):
            return True
        item = item_of(stem)
        return item in core or item not in known   # a picture of no catalog item: keep (safe)
    if folder == "Table3D":
        return stem in CORE_TABLE3D
    if folder == "BallSets":
        return parts[1] in CORE_BALLSETS or parts[1] in core
    return stem in core   # CueSkins, Felts, AnimatedArt: by item id


def files(base):
    out = []
    for d, _, names in os.walk(base):
        for n in names:
            if n.lower().endswith(IMAGE):
                out.append(os.path.relpath(os.path.join(d, n), base).replace(os.sep, "/"))
    return sorted(out)


# ---------------------------------------------------------------- measure

def astc(w, h, block, mips):
    total = 0
    while True:
        total += math.ceil(w / block) * math.ceil(h / block) * 16
        if not mips or (w == 1 and h == 1):
            return total
        w, h = max(1, w // 2), max(1, h // 2)


def pot(n):
    lo = 1 << (n.bit_length() - 1)
    return lo if n - lo < lo * 2 - n else lo * 2


# DesignImport.BigPicture: a baked screen picture this large (pixels) is a soft panel, glow or backdrop: ASTC 6x6
BIG_PICTURE = 512 * 512


def settings(rel, proposed, size):
    """(max size, ASTC block, mip maps, power-of-two) as DesignImport/SceneBuilder import the picture."""
    folder = rel.split("/")[0]
    if folder in ("Design", "DesignArt", "AnimatedArt"):
        if proposed and folder == "Design" and size[0] * size[1] >= BIG_PICTURE:
            return 2048, 6, False, False
        return 2048, 4, False, False   # CompressedHQ: ASTC 4x4
    if folder == "Table3D":
        crisp = rel.endswith("_n.png") or rel.endswith("ornament.png")   # DesignImport.Table3D: these keep 4x4
        return 2048, 6 if proposed and not crisp else 4, True, False
    # Felts, BallSets, CueSkins, Room: Unity's defaults (Normal quality = ASTC 6x6, mip maps, nearest power of two)
    return 2048, 6, True, True


def build_bytes(path, rel, proposed):
    from PIL import Image
    with Image.open(path) as im:
        w, h = im.size
    mx, block, mips, npot = settings(rel, proposed, (w, h))
    if npot:
        w, h = pot(w), pot(h)
    if max(w, h) > mx:
        s = mx / max(w, h)
        w, h = max(1, round(w * s)), max(1, round(h * s))
    return astc(w, h, block, mips), (w, h)


def measure():
    core, known = core_items()
    rows = {}
    def add(key, disk, now, after):
        r = rows.setdefault(key, [0, 0, 0, 0, 0])
        r[0] += 1; r[1] += disk; r[2] += now; r[3] += after
    for base, where in ((RES, "Resources"), (REMOTE, "RemoteArt")):
        if not os.path.isdir(base):
            continue
        for rel in files(base):
            full = os.path.join(base, rel)
            folder = rel.split("/")[0]
            if folder not in MEASURED:
                continue
            disk = os.path.getsize(full)
            now, _ = build_bytes(full, rel, False)
            prop, _ = build_bytes(full, rel, True)
            core_now = is_core(rel, core, known)
            add((folder, "core" if core_now else "remote"), disk, now, prop if core_now else 0)
    mb = 1024 * 1024
    print("%-12s %-7s %6s %10s %16s %18s" % ("folder", "class", "files", "disk MB", "build now MB", "build after MB"))
    tot = [0, 0, 0, 0]
    for (folder, cls), r in sorted(rows.items()):
        print("%-12s %-7s %6d %10.1f %16.1f %18.1f" % (folder, cls, r[0], r[1] / mb, r[2] / mb, r[3] / mb))
        for i in range(4):
            tot[i] += r[i]
    print("%-12s %-7s %6d %10.1f %16.1f %18.1f" % ("total", "", tot[0], tot[1] / mb, tot[2] / mb, tot[3] / mb))
    print("\nbuild = estimated texture bytes in the player data (ASTC: 4x4 = 8 bpp, 6x6 = 3.56 bpp, mip maps +33%);")
    print("'now' = these files, all in the build, with the old import settings; 'after' = core only, new settings.")


# ---------------------------------------------------------------- split / sync

def tracked(path):
    r = subprocess.run(["git", "ls-files", "--error-unmatch", path], cwd=ROOT, capture_output=True)
    return r.returncode == 0


def move(src, dst):
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    if os.path.exists(dst):
        os.remove(dst)   # a newer render replaces the one moved before
        if tracked(dst):
            subprocess.run(["git", "rm", "-q", "--cached", dst], cwd=ROOT, check=True)
    if tracked(src):
        subprocess.run(["git", "mv", "-k", src, dst], cwd=ROOT, check=True)
        if os.path.exists(src):   # git mv -k skipped it (e.g. a conflicting index entry): move by hand
            shutil.move(src, dst)
    else:
        shutil.move(src, dst)


def meta_folder(path):
    """Unity wants a .meta for every folder under Assets; a fresh folder gets a stable one."""
    rel = os.path.relpath(path, os.path.join(ROOT, "client"))
    meta = path + ".meta"
    if os.path.exists(meta) or not rel.startswith("Assets"):
        return
    guid = hashlib.md5(rel.replace(os.sep, "/").encode()).hexdigest()
    with open(meta, "w") as f:
        f.write("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n"
                "  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % guid)


def remove(path):
    if not os.path.exists(path):
        return
    if tracked(path):
        subprocess.run(["git", "rm", "-q", "-f", path], cwd=ROOT, check=True)
    else:
        os.remove(path)


DESIGN = os.path.join(RES, "Design")
SHARED = os.path.join(DESIGN, "_shared")
SHRUNK = os.path.join(ROOT, "tools", "design", "shrunk.json")


def smooth_factor(path, tol_max=3, tol_mean=0.75):
    """The largest of 8, 4, 2 the picture can be made smaller by and still come back (bilinear, as the GPU draws
    it) within tol_max/255 of every premultiplied pixel: the soft backdrops, glows and shadows. 1: keep it."""
    from PIL import Image, ImageChops, ImageStat
    with Image.open(path) as src:
        im = src.convert("RGBA").convert("RGBa")
    w, h = im.size
    for k in (8, 4, 2):
        sw, sh = math.ceil(w / k), math.ceil(h / k)
        if sw < 8 or sh < 8:
            continue
        back = im.resize((sw, sh), Image.Resampling.BOX).resize((w, h), Image.Resampling.BILINEAR)
        d = ImageChops.difference(im, back)
        if max(e[1] for e in d.getextrema()) <= tol_max and max(ImageStat.Stat(d).mean) <= tol_mean:
            return k
    return 1


def design():
    """
    The baked screens (convert.mjs + trim.py) are the biggest part of the app. Two lossless-looking savings:
    a picture used by several screens (same name = same pixels, trim.py names them by content) is kept once in
    Design/_shared (DesignView looks there second); a soft picture is stored smaller (smooth_factor): the layout
    takes its size from the design's rectangle, never from the texture. tools/design/shrunk.json remembers each
    verdict, so a re-render is shrunk again without testing and nothing is shrunk twice.
    """
    from PIL import Image
    if not os.path.isdir(DESIGN):
        return
    screens = sorted(d for d in os.listdir(DESIGN) if os.path.isdir(os.path.join(DESIGN, d)) and d != "_shared")
    where = {}
    for s in screens:
        for f in sorted(os.listdir(os.path.join(DESIGN, s))):
            if f.endswith(".png"):
                where.setdefault(f, []).append(s)
    shared = set(f for f in os.listdir(SHARED) if f.endswith(".png")) if os.path.isdir(SHARED) else set()
    deduped = 0
    for name, ss in sorted(where.items()):
        if len(ss) < 2 and name not in shared:
            continue
        os.makedirs(SHARED, exist_ok=True)
        for i, s in enumerate(ss):
            src = os.path.join(DESIGN, s, name)
            if i == 0 and name not in shared:
                move(src, os.path.join(SHARED, name))
                if os.path.exists(src + ".meta"):
                    move(src + ".meta", os.path.join(SHARED, name + ".meta"))
                shared.add(name)
            else:
                remove(src); remove(src + ".meta")
                deduped += 1
    # a shared picture no screen uses any more
    used = set()
    for s in screens:
        p = os.path.join(DESIGN, s + ".json")
        if os.path.exists(p):
            with open(p, encoding="utf-8") as f:
                for n in json.load(f).get("nodes", []):
                    if n.get("img"):
                        used.add(n["img"])
    for name in sorted(shared - used):
        remove(os.path.join(SHARED, name)); remove(os.path.join(SHARED, name + ".meta"))
    if os.path.isdir(SHARED):
        meta_folder(SHARED)

    try:
        with open(SHRUNK) as f:
            verdicts = json.load(f)
    except (OSError, ValueError):
        verdicts = {}
    shrunk = 0
    for folder in [SHARED] + [os.path.join(DESIGN, s) for s in screens]:
        if not os.path.isdir(folder):
            continue
        for name in sorted(os.listdir(folder)):
            if not name.endswith(".png"):
                continue
            path = os.path.join(folder, name)
            with Image.open(path) as im:
                size = list(im.size)
            v = verdicts.get(name)
            if v is None:
                k = smooth_factor(path)
                v = verdicts[name] = {"k": k, "size": size}
            if v["k"] <= 1 or size != v["size"]:
                continue   # nothing to gain, or already the small one
            with Image.open(path) as im:
                small = im.convert("RGBA").convert("RGBa").resize((math.ceil(size[0] / v["k"]), math.ceil(size[1] / v["k"])), Image.Resampling.BOX).convert("RGBA")
            small.save(path, optimize=True)
            shrunk += 1
    with open(SHRUNK, "w") as f:
        json.dump(verdicts, f, indent=0, sort_keys=True)
        f.write("\n")
    print("design: %d duplicate pictures dropped (%d shared), %d soft pictures stored smaller" % (deduped, len(shared), shrunk))


def split():
    design()
    core, known = core_items()
    moved = 0
    for folder in ART:
        base = os.path.join(RES, folder)
        if not os.path.isdir(base):
            continue
        for rel in files(base):
            rel = folder + "/" + rel
            if is_core(rel, core, known):
                continue
            src, dst = os.path.join(RES, rel), os.path.join(REMOTE, rel)
            move(src, dst)
            if os.path.exists(src + ".meta"):
                move(src + ".meta", dst + ".meta")
            moved += 1
    # and back: a picture that became core (a new default) returns to Resources
    back = 0
    if os.path.isdir(REMOTE):
        for rel in files(REMOTE):
            if is_core(rel, core, known):
                src, dst = os.path.join(REMOTE, rel), os.path.join(RES, rel)
                move(src, dst)
                if os.path.exists(src + ".meta"):
                    move(src + ".meta", dst + ".meta")
                back += 1
    # a folder emptied in Resources goes with its .meta (Unity would warn); the meta moves along with the pictures
    # when the RemoteArt folder has none yet, so the folder keeps its GUID
    for d, subdirs, names in sorted(os.walk(RES), key=lambda t: -len(t[0])):
        if d != RES and not os.listdir(d):
            os.rmdir(d)
            twin = os.path.join(REMOTE, os.path.relpath(d, RES))
            if os.path.exists(d + ".meta"):
                if os.path.isdir(twin) and not os.path.exists(twin + ".meta"):
                    move(d + ".meta", twin + ".meta")
                else:
                    remove(d + ".meta")
    if os.path.isdir(REMOTE):
        for d, _, _ in sorted(os.walk(REMOTE), key=lambda t: -len(t[0])):
            meta_folder(d)
    print("split: %d pictures to RemoteArt, %d back to Resources" % (moved, back))


def sha16(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()[:16]


def manifest(dest):
    """The same JSON the server builds (Content.Manifest): path → first 16 hex of SHA-256, version over the files."""
    import re
    rule = re.compile(r"^(DesignArt|CueSkins|Felts|Table3D|AnimatedArt|BallSets/[a-z0-9_\-]+)/[a-z0-9_\-]+\.(png|jpg|json)$")
    entries = {}
    for d, _, names in os.walk(dest):
        for n in names:
            rel = os.path.relpath(os.path.join(d, n), dest).replace(os.sep, "/")
            if rule.match(rel):
                entries[rel] = sha16(os.path.join(dest, rel))
    entries = dict(sorted(entries.items()))
    files_json = json.dumps(entries, separators=(",", ":"))
    version = hashlib.sha256(files_json.encode()).hexdigest()[:16]
    return version, entries


def sync(dest):
    from PIL import Image
    split()
    os.makedirs(dest, exist_ok=True)
    state_path = os.path.join(dest, ".kiy-sync.json")
    try:
        with open(state_path) as f:
            state = json.load(f)
    except (OSError, ValueError):
        state = {}
    copied = kept = 0
    lines = []
    sources = files(REMOTE) if os.path.isdir(REMOTE) else []
    animated = os.path.join(RES, "animated.json")
    for rel in sources:
        src, dst = os.path.join(REMOTE, rel), os.path.join(dest, rel)
        h = sha16(src)
        with Image.open(src) as im:
            w, ht = im.size
        lines.append("%s %s %d %d" % (rel, h, w, ht))
        if os.path.exists(dst):
            now = sha16(dst)
            if now == h:
                state[rel] = h
                continue
            if rel in state and state[rel] != now:
                kept += 1   # changed by someone else (the admin panel's Məzmun page): theirs wins
                continue
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copyfile(src, dst + ".part")
        os.replace(dst + ".part", dst)
        state[rel] = h
        copied += 1
    # the animated pictures' frame layout, so a new animated avatar needs no app update (Animated.cs)
    if os.path.exists(animated):
        dst = os.path.join(dest, "AnimatedArt", "animated.json")
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copyfile(animated, dst)
    with open(state_path, "w") as f:
        json.dump(state, f, indent=0, sort_keys=True)
    version, entries = manifest(dest)
    with open(os.path.join(dest, "manifest.json"), "w") as f:
        f.write(json.dumps({"version": version, "files": entries}, separators=(",", ":")))
    with open(INDEX, "w") as f:
        f.write("# pictures that come from the server (tools/content.py sync): path hash width height\n")
        f.write("\n".join(lines) + "\n")
    if not os.path.exists(INDEX + ".meta"):
        guid = hashlib.md5(b"Assets/_Project/Resources/remote-art.txt").hexdigest()
        with open(INDEX + ".meta", "w") as f:
            f.write("fileFormatVersion: 2\nguid: %s\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n"
                    "  assetBundleName: \n  assetBundleVariant: \n" % guid)
    print("sync: %d copied, %d left as the admin changed them, %d in %s (manifest %s)" % (copied, kept, len(entries), dest, version))


def main():
    args = sys.argv[1:]
    cmd = args[0] if args else "measure"
    if cmd == "measure":
        measure()
    elif cmd == "split":
        split()
    elif cmd == "sync":
        dest = os.environ.get("KIY_CONTENT_DIR") or os.path.join(ROOT, "shared", "content")
        if "--dest" in args:
            dest = args[args.index("--dest") + 1]
        sync(os.path.abspath(dest))
    else:
        print(__doc__)
        sys.exit(2)


if __name__ == "__main__":
    main()
