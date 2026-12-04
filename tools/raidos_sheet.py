import os
import sys

from PIL import Image, ImageDraw

root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data", "raidos")
boss_dir = os.path.join(root, "bosses")
marker_dir = os.path.join(root, "markers")
tex_dir = os.path.join(root, "textures")

bosses = sorted(os.listdir(boss_dir))
cols = 6
cell = 190
rows = (len(bosses) + cols - 1) // cols
sheet = Image.new("RGB", (cols * cell, rows * cell), (16, 18, 13))
d = ImageDraw.Draw(sheet)
for i, name in enumerate(bosses):
    im = Image.open(os.path.join(boss_dir, name)).convert("RGBA")
    im.thumbnail((160, 160), Image.LANCZOS)
    x = (i % cols) * cell + 15
    y = (i // cols) * cell + 10
    sheet.paste(im, (x, y), im)
    d.text((x, y + 164), name[:24], fill=(210, 210, 200))
sheet.save(os.path.join(os.path.dirname(root), "raidos_bosses.png"))

markers = sorted(os.listdir(marker_dir))
m = Image.new("RGB", (len(markers) * 110, 130), (16, 18, 13))
d = ImageDraw.Draw(m)
for i, name in enumerate(markers):
    im = Image.open(os.path.join(marker_dir, name)).convert("RGBA")
    im.thumbnail((80, 80), Image.LANCZOS)
    m.paste(im, (i * 110 + 15, 15), im)
    d.text((i * 110 + 6, 104), name[:14], fill=(210, 210, 200))
m.save(os.path.join(os.path.dirname(root), "raidos_markers.png"))

textures = sorted(os.listdir(tex_dir))
t = Image.new("RGB", (len(textures) * 160, 120), (16, 18, 13))
for i, name in enumerate(textures):
    im = Image.open(os.path.join(tex_dir, name)).convert("RGB")
    im.thumbnail((150, 90), Image.LANCZOS)
    t.paste(im, (i * 160 + 5, 15))
t.save(os.path.join(os.path.dirname(root), "raidos_textures.png"))
print("ok")
