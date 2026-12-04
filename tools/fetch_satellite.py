#!/usr/bin/env python3
"""Download a satellite map matching the existing Customs coordinate bounds.

Imagery: https://tarkov.dev/map/customs, tiles served by assets.tarkov.dev.
Saved locally for personal use; check the source's rights before redistribution.
"""
import concurrent.futures
import io
import math
import os
import urllib.error
import urllib.request
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
URL = "https://assets.tarkov.dev/maps/customs_0.16/main/{z}/{x}/{y}.png"
ZOOM, TILE = 3, 256


def main():
    # Same transform, rotation and world bounds as data/tmap-data.txt (Customs).
    # Rotation is 180 degrees; image-space y is inverted by the map projection.
    a = (0.239 * -698 + 168.65, 0.239 * -307 + 136.35)
    b = (0.239 * 372 + 168.65, 0.239 * 237 + 136.35)
    scale = 2 ** ZOOM
    left, top = math.floor(min(a[0], b[0]) * scale), math.floor(min(a[1], b[1]) * scale)
    right, bottom = math.ceil(max(a[0], b[0]) * scale), math.ceil(max(a[1], b[1]) * scale)
    x0, x1 = max(0, left // TILE), min(2 ** ZOOM - 1, (right - 1) // TILE)
    y0, y1 = max(0, top // TILE), min(2 ** ZOOM - 1, (bottom - 1) // TILE)
    coords = [(x, y) for y in range(y0, y1 + 1) for x in range(x0, x1 + 1)]
    def fetch(xy):
        x, y = xy
        req = urllib.request.Request(URL.format(z=ZOOM, x=x, y=y), headers={"User-Agent": "OpenRaid/1.0"})
        with urllib.request.urlopen(req, timeout=30) as response:
            data = response.read()
        image = Image.open(io.BytesIO(data)).convert("RGBA")
        if image.size != (TILE, TILE):
            raise ValueError("Invalid tile dimensions: %s" % (xy,))
        return x, y, image
    canvas = Image.new("RGBA", (right - left, bottom - top), (14, 18, 14, 255))
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
        for x, y, tile in pool.map(fetch, coords):
            canvas.alpha_composite(tile, (x * TILE - left, y * TILE - top))
    dest = ROOT / "data" / "customs__sat.png"
    temp = dest.with_suffix(".png.part")
    canvas.convert("RGB").save(temp, format="PNG", optimize=True)
    os.replace(temp, dest)
    print("Customs satellite:", canvas.size, "tiles:", len(coords), "->", dest)


if __name__ == "__main__":
    main()
