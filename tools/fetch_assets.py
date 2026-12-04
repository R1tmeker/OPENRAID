#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
OpenRaid image asset builder.

Downloads the small set of real game imagery the UI uses:
  * trader portraits   (SPT server repository, MIT-licensed server assets)
  * quest illustrations (SPT server repository)
  * boss portraits      (tarkov.dev asset CDN)
  * map thumbnails      (generated from the local TarkovMap map images)

Generated files live in data/img and are not committed to git.
"""
import io
import json
import os
import sys
import urllib.request

try:
    from PIL import Image
except Exception:
    Image = None

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "data")
IMG = os.path.join(DATA, "img")
RAW = os.path.join(DATA, "raw")

MEDIA = "https://media.githubusercontent.com/media/sp-tarkov/server/master/project/assets/images"
CDN = "https://assets.tarkov.dev"
UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36"

TRADERS = [
    ("Прапор",        "59b91ca086f77469a81232e4"),
    ("Терапевт",      "59b91cab86f77469aa5343ca"),
    ("Скупщик",       "579dc571d53a0658a154fbec"),
    ("Лыжник",        "59b91cb486f77469a81232e5"),
    ("Миротворец",    "59b91cbd86f77469aa5343cb"),
    ("Механик",       "5a7c2ebb86f7746e324a06ab"),
    ("Барахольщик",   "5ac3b86a86f77461491d1ad8"),
    ("Егерь",         "5c06531a86f7746319710e1b"),
    ("Смотритель",    "638f541a29ffd1183d187f57"),
    ("Водитель БТР",  "656f0f98d80a697f855d34b1"),
    ("Реф",           "6617beeaa9cfa777ca915b7c"),
]

BOSS_IMAGES = {
    "Глухарь": "glukhar",
    "Зрячий": "zryachiy",
    "Кабан": "kaban",
    "Культист-жрец": "cultist-priest",
    "Решала": "reshala",
    "Рыцарь": "goons",
    "Тагилла": "tagilla",
    "Штурман": "shturman",
    "Колонтай": "kollontay",
    "Санитар": "sanitar",
    "Килла": "killa",
}


def log(msg):
    print(msg, flush=True)


def fetch(url, timeout=90):
    req = urllib.request.Request(url, headers={"User-Agent": UA, "Accept": "image/*,*/*"})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read()


def fetch_json(url, timeout=90):
    req = urllib.request.Request(url, headers={"User-Agent": "OpenRaid-data/1.0"})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return json.load(r)


def save_jpeg(data, path, max_size, quality=86):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if Image is None:
        # Without Pillow we can still store the original bytes; the C# side
        # understands JPEG and PNG but not WebP.
        with open(path, "wb") as f:
            f.write(data)
        return
    im = Image.open(io.BytesIO(data))
    if im.mode != "RGB":
        im = im.convert("RGB")
    im.thumbnail((max_size, max_size), Image.LANCZOS)
    im.save(path, "JPEG", quality=quality, optimize=True)


def build_traders(offline):
    log("[assets] trader portraits")
    out = os.path.join(IMG, "traders")
    os.makedirs(out, exist_ok=True)
    rows = []
    for name, avatar_id in TRADERS:
        filename = avatar_id + ".png"
        path = os.path.join(out, filename)
        if not (offline and os.path.exists(path)):
            if not os.path.exists(path):
                try:
                    data = fetch(MEDIA + "/trader/avatar/" + filename)
                    with open(path + ".part", "wb") as f:
                        f.write(data)
                    os.replace(path + ".part", path)
                except Exception as exc:
                    log("  skip %s: %s" % (name, exc))
                    continue
        if os.path.exists(path):
            rows.append((name, filename))
    with open(os.path.join(DATA, "traders.tsv"), "w", encoding="utf-8", newline="\n") as f:
        for name, filename in rows:
            f.write(name + "\t" + filename + "\n")
    log("  traders: %d" % len(rows))


def build_quests(offline):
    log("[assets] quest illustrations")
    out = os.path.join(IMG, "quest")
    os.makedirs(out, exist_ok=True)
    listing = os.path.join(RAW, "quest-icons.json")
    if not os.path.exists(listing):
        try:
            items = fetch_json("https://api.github.com/repos/sp-tarkov/server/contents/project/assets/images/quest/icon")
            with open(listing, "w", encoding="utf-8") as f:
                json.dump(items, f)
        except Exception as exc:
            log("  listing failed: %s" % exc)
            return
    try:
        with open(listing, "r", encoding="utf-8") as f:
            items = json.load(f)
    except Exception:
        return

    by_name = {}
    for item in items:
        by_name[item.get("name", "").lower()] = item.get("name", "")

    quests_path = os.path.join(RAW, "quests.json")
    if not os.path.exists(quests_path):
        log("  quests.json missing; run fetch_data.py first")
        return
    with open(quests_path, "r", encoding="utf-8") as f:
        quests = json.load(f)

    count = 0
    missing = 0
    for qid, quest in quests.items():
        image = quest.get("image") or ""
        if not image:
            missing += 1
            continue
        icon = image.rsplit("/", 1)[-1]
        source = by_name.get(icon.lower())
        if not source:
            # Some quests reference a .jpg while the repository stores .png.
            stem = os.path.splitext(icon)[0]
            source = by_name.get((stem + ".png").lower()) or by_name.get((stem + ".jpg").lower())
        if not source:
            missing += 1
            continue
        path = os.path.join(out, qid + ".jpg")
        if os.path.exists(path):
            count += 1
            continue
        try:
            data = fetch(MEDIA + "/quest/icon/" + source)
            save_jpeg(data, path, 640)
            count += 1
        except Exception as exc:
            log("  skip %s: %s" % (qid, exc))
            missing += 1
    log("  quest images: %d (no image: %d)" % (count, missing))


def build_bosses(offline):
    log("[assets] boss portraits")
    out = os.path.join(IMG, "bosses")
    os.makedirs(out, exist_ok=True)
    for name, slug in BOSS_IMAGES.items():
        path = os.path.join(out, slug + ".jpg")
        if os.path.exists(path):
            continue
        try:
            data = fetch(CDN + "/" + slug + ".jpg")
            save_jpeg(data, path, 480)
        except Exception as exc:
            log("  skip %s: %s" % (name, exc))
    # write the slug column into bosses.tsv (name, hp, maps, chance, image)
    path = os.path.join(DATA, "bosses.tsv")
    if not os.path.exists(path):
        return
    lines = []
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            p = line.rstrip("\n").split("\t")
            if len(p) >= 4:
                slug = BOSS_IMAGES.get(p[0], "")
                p = p[:4] + [slug]
                lines.append("\t".join(p))
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def build_maps(offline):
    log("[assets] map thumbnails")
    out = os.path.join(IMG, "maps")
    os.makedirs(out, exist_ok=True)
    tmap = os.path.join(DATA, "tmap-data.txt")
    if not os.path.exists(tmap):
        return
    best = {}
    order = []
    with open(tmap, "r", encoding="utf-8") as f:
        for line in f:
            p = line.rstrip("\n").split("|")
            if p[0] != "FLOOR" or len(p) < 4:
                continue
            key, floor, png = p[1], p[2], p[3]
            if key not in best:
                best[key] = (floor, png)
                order.append(key)
            elif best[key][0] != "g" and floor == "g":
                best[key] = (floor, png)
    made = 0
    for key in order:
        src = os.path.join(DATA, best[key][1])
        dst = os.path.join(out, key + ".jpg")
        if not os.path.exists(src):
            continue
        if os.path.exists(dst) and os.path.getmtime(dst) >= os.path.getmtime(src):
            made += 1
            continue
        try:
            if Image is None:
                continue
            im = Image.open(src)
            if im.mode != "RGB":
                im = im.convert("RGB")
            im.thumbnail((720, 720), Image.LANCZOS)
            im.save(dst, "JPEG", quality=84, optimize=True)
            made += 1
        except Exception as exc:
            log("  skip %s: %s" % (key, exc))
    log("  map thumbnails: %d" % made)


def main():
    offline = "--offline" in sys.argv
    os.makedirs(IMG, exist_ok=True)
    os.makedirs(RAW, exist_ok=True)
    if Image is None:
        log("WARNING: Pillow is not installed; WebP images will not be converted.")
        log("         pip install pillow")
    build_traders(offline)
    build_quests(offline)
    build_bosses(offline)
    build_maps(offline)


if __name__ == "__main__":
    main()
