import urllib.request

names = ["glukhar", "zryachiy", "kaban", "boar", "priest", "sectantpriest", "reshala",
         "knight", "tagilla", "shturman", "kolontay", "sanitar", "killa", "bigpipe",
         "birdeye", "kojaniy", "bully", "partisan"]
for n in names:
    url = f"https://assets.tarkov.dev/{n}.jpg"
    req = urllib.request.Request(url, method="HEAD", headers={"User-Agent": "Mozilla/5.0"})
    try:
        with urllib.request.urlopen(req, timeout=15) as r:
            data = r.read(16)
            print(f"{r.status} {n}.jpg len={r.headers.get('Content-Length')} type={r.headers.get('Content-Type')} magic={data[:4].hex()}")
    except Exception as e:
        print(f"ERR {n}.jpg {e}")
