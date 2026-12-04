import io
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(__file__)))
from asar import Asar

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8")

a = Asar(r"C:\Program Files\RaidOS\resources\app.asar")
ents = {p: e for p, e in a.walk()}

data = a.read(ents["dist/assets/index-BfQibXQJ.js"]).decode("utf-8", "replace")
print("len", len(data))

for kw in ("quest-photo", "questPhoto", "guide-photo", "guidePhoto", "minio", "tarkov.help", "photos/", "photoBase", "cdn.", "raidos.app"):
    idx = 0
    hits = 0
    print("===", kw)
    while hits < 5:
        idx = data.find(kw, idx)
        if idx < 0:
            break
        print("  ...", data[max(0, idx - 160):idx + 200].replace("\n", " "))
        idx += len(kw)
        hits += 1
