#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Extract locally installed Raid OS artwork for personal use.

The extracted files are game / third-party artwork: they are written into
data/ (gitignored) and are NOT part of the MIT-licensed source tree.
Only the extraction logic in this file is MIT.

Usage:
    python tools/extract_raidos.py [path-to-app.asar]
"""
import io
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from asar import Asar

try:
    from PIL import Image
except Exception:
    Image = None

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "data")
RAIDOS = os.path.join(DATA, "raidos")
DEFAULT_ASAR = r"C:\Program Files\RaidOS\resources\app.asar"

BOSS_SLUGS = [
    "black-div", "black-div-boss", "black-div-raider", "cultist-priest",
    "glukhar", "goons", "kaban", "killa", "kollontay", "partisan",
    "raider", "reshala", "rogue", "sanitar", "sentry", "shadow-of-tagilla",
    "shturman", "tagilla", "the-wedge", "the-wedge-labs", "vengeful-killa",
    "zryachiy", "big-pipe", "birdeye", "knight",
]

MARKERS = [
    "01_pmc_extraction", "03_coop_extraction", "04_transition", "08_boss",
    "09_spawn", "10_danger", "11_landmark",
]

TEXTURES = [
    "background", "glass-bg", "glass-frost", "grain-256-B",
    "blackmc-2048", "blackmc-4096", "alcantara-2048", "alcantara-1024",
    "blood-drips", "crimson", "dark-knight", "bloodmoon",
]


def strip_hash(name):
    """Vite emits name-<hash>.<ext>; return (logical_name, ext)."""
    stem, ext = os.path.splitext(name)
    m = re.match(r"^(.*)-[A-Za-z0-9_\-]{8}$", stem)
    logical = m.group(1) if m else stem
    return logical, ext.lower()


def save_image(raw, dest, max_size=640, quality=88):
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    if Image is None:
        with open(dest, "wb") as f:
            f.write(raw)
        return
    im = Image.open(io.BytesIO(raw))
    if im.mode not in ("RGB", "RGBA"):
        im = im.convert("RGBA")
    im.thumbnail((max_size, max_size), Image.LANCZOS)
    if dest.lower().endswith((".jpg", ".jpeg")):
        bg = Image.new("RGB", im.size, (14, 16, 12))
        if im.mode == "RGBA":
            bg.paste(im, mask=im.split()[-1])
        else:
            bg.paste(im)
        bg.save(dest, "JPEG", quality=quality, optimize=True)
    else:
        im.save(dest, "PNG", optimize=True)


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_ASAR
    if not os.path.exists(path):
        print("Raid OS not found:", path)
        return 1
    if Image is None:
        print("Pillow is required: pip install pillow")
        return 1

    a = Asar(path)
    files = list(a.walk())
    by_logical = {}
    for p, e in files:
        if not p.startswith("dist/assets/"):
            continue
        logical, ext = strip_hash(os.path.basename(p))
        by_logical.setdefault((logical, ext), (p, e))

    counts = {"boss": 0, "marker": 0, "texture": 0}

    boss_dir = os.path.join(RAIDOS, "bosses")
    for slug in BOSS_SLUGS:
        hit = by_logical.get((slug, ".png"))
        if not hit:
            continue
        p, e = hit
        save_image(a.read(e), os.path.join(boss_dir, slug + ".png"), 512)
        counts["boss"] += 1
        # mirror into the runtime icon folder used by the app
        save_image(a.read(e), os.path.join(DATA, "img", "bosses", slug + ".jpg"), 512)
    print("boss portraits:", counts["boss"])

    marker_dir = os.path.join(RAIDOS, "markers")
    for name in MARKERS:
        hit = by_logical.get((name, ".png"))
        if not hit:
            continue
        p, e = hit
        save_image(a.read(e), os.path.join(marker_dir, name + ".png"), 128)
        counts["marker"] += 1
    print("map markers:", counts["marker"])

    tex_dir = os.path.join(RAIDOS, "textures")
    for name in TEXTURES:
        hit = by_logical.get((name, ".webp")) or by_logical.get((name, ".png"))
        if not hit:
            continue
        p, e = hit
        save_image(a.read(e), os.path.join(tex_dir, name + ".jpg"), 1024)
        counts["texture"] += 1
    print("textures:", counts["texture"])
    print("extracted into", RAIDOS)
    return 0


if __name__ == "__main__":
    sys.exit(main())
