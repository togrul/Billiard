#!/usr/bin/env python3
"""After art.mjs: cut the empty margins off every item picture in Resources/DesignArt, the same way trim.py
cuts the design's own baked pictures. The picture then fills the rectangle the design gave its sample
(a cue drawn into the design's cue box is as long and as thick as the sample was). Needs Pillow."""
import os
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ART = os.path.join(ROOT, "client/Assets/_Project/Resources/DesignArt")

count = 0
for name in sorted(os.listdir(ART)):
    if not name.endswith(".png") or name.startswith("kit-") or name.startswith("frame_"):
        continue   # kit pieces are cut at their edges already; frames keep their margin (the avatar sits at the centre)
    path = os.path.join(ART, name)
    im = Image.open(path).convert("RGBA")
    box = im.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
    if box and box != (0, 0, im.width, im.height):
        im.crop(box).save(path)
        count += 1
print(f"trimmed {count} pictures in {ART}")
