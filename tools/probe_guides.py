import io
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(__file__)))
from asar import Asar

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8")

a = Asar(r"C:\Program Files\RaidOS\resources\app.asar")
ents = {p: e for p, e in a.walk()}

targets = [
    "dist/assets/questGuidePhotos-Dw4Yl6Ce.js",
    "dist/assets/questPhotoPlaces-DkIbemq9.js",
    "dist/assets/documentGuidePhotos-BC1XS63E.js",
    "dist/assets/eventGuidePhotos-BnlvTIaC.js",
]
for name in targets:
    if name not in ents:
        print("missing", name)
        continue
    data = a.read(ents[name]).decode("utf-8", "replace")
    print("===", name, len(data))
    urls = sorted(set(re.findall(r"https?://[^\"'\\s\\\\)]+", data)))
    print("urls", len(urls))
    for u in urls[:15]:
        print("  ", u[:170])
    for kw in ("quest", "guide", "photo", "cdn", "image", "jpg", "webp"):
        m = [x for x in urls if kw in x.lower()]
        if m:
            print("  kw", kw, len(m), m[:3])
    # look for relative asset paths too
    rel = sorted(set(re.findall(r"[\"'](/[^\"']+\.(?:jpg|jpeg|png|webp))[\"']", data)))
    print("  relative", len(rel), rel[:5])
