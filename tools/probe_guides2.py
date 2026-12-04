import io
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(__file__)))
from asar import Asar

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8")

a = Asar(r"C:\Program Files\RaidOS\resources\app.asar")
ents = {p: e for p, e in a.walk()}

for name in [
    "dist/assets/questGuidePhotos-Dw4Yl6Ce.js",
    "dist/assets/questPhotoPlaces-DkIbemq9.js",
    "dist/assets/documentGuidePhotos-BC1XS63E.js",
]:
    data = a.read(ents[name]).decode("utf-8", "replace")
    print("===", name)
    print(data[:700])
    print("...")
    print("data:image count", data.count("data:image"))
    print("webp refs", len(re.findall(r"[A-Za-z0-9_\-]+\.webp", data)))
    print("jpg refs", len(re.findall(r"[A-Za-z0-9_\-]+\.jpg", data)))
    print("png refs", len(re.findall(r"[A-Za-z0-9_\-]+\.png", data)))
    print()
