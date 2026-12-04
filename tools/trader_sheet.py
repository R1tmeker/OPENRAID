import json, os, urllib.request
from PIL import Image, ImageDraw

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = os.path.join(root, "data", "img", "traders")
os.makedirs(out, exist_ok=True)
api = "https://api.github.com/repos/sp-tarkov/server/contents/project/assets/images/trader/avatar"
req = urllib.request.Request(api, headers={"User-Agent": "OpenRaid-data/1.0"})
items = json.load(urllib.request.urlopen(req, timeout=60))
imgs = []
for it in items:
    name = it["name"]
    if not name.endswith(".png"):
        continue
    path = os.path.join(out, name)
    if not os.path.exists(path):
        url = "https://media.githubusercontent.com/media/sp-tarkov/server/master/project/assets/images/trader/avatar/" + name
        r = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(r, timeout=60) as resp, open(path, "wb") as f:
            f.write(resp.read())
    imgs.append((name, path))

sheet = Image.new("RGB", (160 * 4, 190 * 3), (20, 22, 16))
d = ImageDraw.Draw(sheet)
for i, (name, path) in enumerate(imgs[:12]):
    im = Image.open(path).convert("RGB").resize((140, 140))
    x = (i % 4) * 160 + 10
    y = (i // 4) * 190 + 10
    sheet.paste(im, (x, y))
    d.text((x, y + 145), name[:22], fill=(200, 200, 200))
sheet.save(os.path.join(root, "sheet.png"))
print("ok", len(imgs))
