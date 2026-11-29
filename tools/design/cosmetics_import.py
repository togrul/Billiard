#!/usr/bin/env python3
"""The cosmetics handoff (docs/design/kiy-cosmetics-handoff/catalog.json) → the game's own config:

  shared/config/catalog.json   every item and bundle, flat (Unity's JsonUtility and the server read the same file)
  shared/config/economy.json   "prices", "bundlePrices", "events": every price lives here, the catalog only names items

Rerun after the designer changes the handoff (make cosmetics). The prices already in economy.json are kept, so a
balance change made there survives a new handoff; new items get the handoff's starting price."""
import json
import os

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "docs/design/kiy-cosmetics-handoff/catalog.json")
# the game's own animated avatars and frames (docs/design/kiy-animated), in the same format
EXTRA = os.path.join(ROOT, "docs/design/kiy-animated/catalog.json")
CATALOG = os.path.join(ROOT, "shared/config/catalog.json")
ECONOMY = os.path.join(ROOT, "shared/config/economy.json")

# the slot an item is worn in (room decor: the slot its tag names; emotes: any of four emote slots)
SLOT = {"cue": "cue", "table": "table", "ball_set": "balls", "pocket_effect": "pocket", "break_trail": "trail",
        "aim_line_style": "aim", "victory_effect": "victory", "avatar_frame": "frame", "nameplate": "nameplate",
        "emote": "emote", "collection_aura": "aura", "emote_pack": "", "room_decor": "room", "avatar_pic": "avatar"}

# worn by a new player. The handoff has no free cue, so its plainest cue (Klassik Qoz) is everyone's first one,
# the way the plainest table (Klassik Zümrüd) is everyone's first table.
DEFAULTS = {"cue_klassik_qoz", "table_klassik_zumrud", "balls_klassik_pro", "aim_klassik", "frame_gumus", "name_standart", "decor_divar_qoz", "avatar_monoqram"}
DEFAULT_EMOTES = ["emote_ela_zerbe", "emote_gg", "emote_salam", "emote_dusunurem"]

# the week of Novruz (the bundle is sold only then)
EVENTS = {"novruz_week": {"from": "2027-03-17T00:00:00Z", "to": "2027-03-24T00:00:00Z"}}


def tag_value(tags, key):
    for t in tags or []:
        if t.startswith(key + ":"):
            return t[len(key) + 1:]
    return ""


def flat(i):
    tags = i.get("tags") or []
    t = i["type"]
    slot = SLOT[t]
    if t == "room_decor":
        slot = "room_" + tag_value(tags, "slot")
    acq = i.get("acquisition", "shop")
    lim = i.get("limited") or {}
    colors = i.get("colors") or {}
    spec = i.get("spec") or {}
    e = {
        "id": i["id"], "type": t, "slot": slot,
        "name": i["name"]["az"], "nameEn": i["name"].get("en", ""),
        "rarity": i.get("rarity", "common"), "acquisition": acq,
        "isDefault": i["id"] in DEFAULTS,
        "free": acq == "free" or i["id"] in DEFAULTS,
        "earnOnly": acq == "earned",
        "bundleOnly": acq == "bundle_only" or acq == "collection_complete",
        "pack": acq.split(":", 1)[1] if acq.startswith("pack:") else "",
        "limited": int(lim.get("total") or 0), "numbered": bool(lim.get("numbered")),
        "tags": [x for x in tags if x != "default"],
        "requires": i.get("requires") or [],
    }
    if t == "cue":
        e.update(forearm=colors.get("forearm", ""), wrap=colors.get("wrap", ""), butt=colors.get("butt", ""),
                 accent=colors.get("accent", ""), shaft=spec.get("shaft", "maple"), joint=spec.get("joint", "gold"),
                 pattern=spec.get("forearmPattern", ""), glow=tag_value(tags, "glow"))
    elif t == "table":
        e.update(felt=colors.get("felt", ""), rail=colors.get("rail", ""), pocketRing=colors.get("pocketRing", ""),
                 diamonds=colors.get("diamonds", "pearl"), feltPattern=spec.get("feltPattern") or "",
                 emblem=spec.get("centerEmblem") or "", glow=tag_value(tags, "emissive"))
    elif t == "ball_set":
        pal = colors.get("palette", {})
        e.update(palette=[pal.get(str(n), "") for n in range(1, 8)] + [pal.get("cue", "#F3ECDE")],
                 eight=colors.get("eight", "#121212"), finish=spec.get("finish", "gloss"),
                 eightNumber=tag_value(tags, "eight_number"), body=tag_value(tags, "body"))
    elif colors.get("primary"):
        e["primary"] = colors["primary"]
    return e


def price_of(i):
    p = i.get("price")
    if not p or i.get("acquisition") not in ("shop", "free") or i["id"] in DEFAULTS:
        return None
    return {p["currency"]: p["amount"]}


src = json.load(open(SRC, encoding="utf-8"))
extra = json.load(open(EXTRA, encoding="utf-8"))["items"] if os.path.exists(EXTRA) else []
items, prices = [], {}
for i in src["items"] + extra:
    items.append(flat(i))
    p = price_of(i)
    if p and i.get("acquisition") == "shop":
        prices[i["id"]] = p
# items that exist only inside a bundle (Səməni table of the Novruz bundle)
for b in src["bundles"]:
    for n in b.get("newItems", []):
        n = dict(n)
        n.setdefault("tags", [])
        items.append(flat(n))

bundles, bundle_prices = [], {}
for b in src["bundles"]:
    contents = [x for x in b["items"] if not x.startswith("currency:")]
    gold = sum(int(x.split(":")[2]) for x in b["items"] if x.startswith("currency:gold:"))
    avail = b.get("availability", "permanent")
    lim = b.get("limited") or {}
    bundles.append({
        "id": b["id"], "name": b["name"]["az"], "nameEn": b["name"].get("en", ""), "rarity": b.get("rarity", "epic"),
        "items": contents, "gold": gold,
        "availability": "event" if avail.startswith("event:") else avail,
        "event": avail.split(":", 1)[1] if avail.startswith("event:") else "",
        "limited": int(lim.get("total") or 0), "follows": lim.get("follows", ""),
        "product": (b.get("price") or {}).get("storeSku", ""),
    })
    p = b.get("price") or {}
    if p.get("currency") == "real":
        bundle_prices[b["id"]] = {"usd": float(p.get("tier", "0").split()[0])}
    else:
        bundle_prices[b["id"]] = {p["currency"]: p["amount"], "list": (b.get("listPrice") or {}).get("amount", 0)}

# the admin panel edits this file too: what it made (items, bundles, names, hidden flags, card styles) survives a re-import
STYLE = os.path.join(ROOT, "client/Assets/_Project/Resources/cosmetics-style.json")
before = json.load(open(CATALOG, encoding="utf-8")) if os.path.exists(CATALOG) else {}
old_items = {i["id"]: i for i in before.get("items", [])}
old_bundles = {b["id"]: b for b in before.get("bundles", [])}
KEEP = ("nameRu", "nameTr", "hidden")
for i in items:
    for k in KEEP:
        if k in old_items.get(i["id"], {}): i[k] = old_items[i["id"]][k]
for b in bundles:
    for k in KEEP:
        if k in old_bundles.get(b["id"], {}): b[k] = old_bundles[b["id"]][k]
handoff_ids = {i["id"] for i in items}
items += [i for i in before.get("items", []) if i["id"] not in handoff_ids]
handoff_bundles = {b["id"] for b in bundles}
bundles += [b for b in before.get("bundles", []) if b["id"] not in handoff_bundles]
styles = {s["id"]: s for s in before.get("styles", [])}
if os.path.exists(STYLE):
    for s in json.load(open(STYLE, encoding="utf-8")).get("entries", []):
        styles.setdefault(s["id"], s)
known = {i["id"] for i in items} | {b["id"] for b in bundles}

catalog = {
    "_comment": "Seeded by tools/design/cosmetics_import.py from the designers' handoff (make cosmetics), then edited from the admin panel "
                "(Kataloq). Prices are in economy.json. 'styles': card texts and CSS-only looks per item. Everything here is looks only (docs/adr/0003).",
    "defaultEmotes": DEFAULT_EMOTES,
    "items": items,
    "bundles": bundles,
    "styles": [s for k, s in styles.items() if k in known],
}
with open(CATALOG, "w", encoding="utf-8") as f:
    json.dump(catalog, f, ensure_ascii=False, indent=2)
    f.write("\n")

econ = json.load(open(ECONOMY, encoding="utf-8"))
old = econ.get("prices", {})
econ["prices"] = {k: old.get(k, v) for k, v in prices.items()}
econ["prices"].update({k: v for k, v in old.items() if k in known and k not in handoff_ids})   # admin-made items keep their price
old_b = econ.get("bundlePrices", {})
econ["bundlePrices"] = {k: old_b.get(k, v) for k, v in bundle_prices.items()}
econ["bundlePrices"].update({k: v for k, v in old_b.items() if k in known and k not in handoff_bundles})
econ["events"] = econ.get("events") or EVENTS
with open(ECONOMY, "w", encoding="utf-8") as f:
    json.dump(econ, f, ensure_ascii=False, indent=2)
    f.write("\n")
print(f"{len(items)} items, {len(bundles)} bundles, {len(prices)} prices → shared/config")
