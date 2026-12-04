#!/usr/bin/env python3
"""Build local detailed map layers from tarkov.dev tiles.

Metadata: https://github.com/the-hideout/tarkov-dev/blob/main/src/data/maps.json
Images remain on this computer; verify the source rights before redistribution.
The output is cropped to OpenRaid's map bounds so its existing projector applies.
"""
import concurrent.futures
import io
import json
import math
import os
import sys
import time
import urllib.request
import urllib.error
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
METADATA = 'https://raw.githubusercontent.com/the-hideout/tarkov-dev/main/src/data/maps.json'
SELECTED = ('ground-zero', 'woods', 'shoreline', 'reserve', 'interchange', 'factory', 'the-lab')
ZOOM = 3


def get(url):
    req = urllib.request.Request(url, headers={'User-Agent': 'OpenRaid/1.0'})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(req, timeout=15) as response:
                return response.read()
        except (OSError, urllib.error.URLError):
            if attempt == 2: raise
            time.sleep(0.5 * (attempt + 1))


def local_maps():
    maps = {}
    for line in (ROOT / 'data/tmap-data.txt').read_text(encoding='utf-8').splitlines():
        p = line.split('|')
        if p[0] == 'MAP' and len(p) >= 14:
            maps[p[1]] = tuple(float(v) for v in p[5:14])
    return maps


def crop_bounds(spec, zoom):
    t0,t1,t2,t3,rotation,x0,z0,x1,z1 = spec
    r = math.radians(rotation)
    def raw(x,z):
        lng = x*math.cos(r)-z*math.sin(r)
        lat = x*math.sin(r)+z*math.cos(r)
        return (t0*lng+t1, -t2*lat+t3)
    a,b = raw(x0,z0),raw(x1,z1)
    scale = 2 ** zoom
    return (math.floor(min(a[0],b[0])*scale), math.floor(min(a[1],b[1])*scale),
            math.ceil(max(a[0],b[0])*scale), math.ceil(max(a[1],b[1])*scale))


def build_layer(out_name, tile_path, tile_size, spec, zoom, thumb_path=None):
    left, top, right, bottom = crop_bounds(spec, zoom)
    if right <= left or bottom <= top or right-left > 4096 or bottom-top > 4096:
        raise ValueError('Invalid crop: %dx%d' % (right-left, bottom-top))
    limit = 2 ** zoom - 1
    xs = range(max(0,left//tile_size), min(limit,(right-1)//tile_size)+1)
    ys = range(max(0,top//tile_size), min(limit,(bottom-1)//tile_size)+1)
    coords = [(x,y) for y in ys for x in xs]
    if not coords: raise ValueError('No tiles in bounds')
    def fetch(xy):
        x,y = xy
        image = Image.open(io.BytesIO(get(tile_path.format(z=zoom,x=x,y=y)))).convert('RGBA')
        if image.size != (tile_size,tile_size):
            image = image.resize((tile_size, tile_size), Image.LANCZOS)
        return x,y,image
    canvas = Image.new('RGBA',(right-left,bottom-top),(14,18,14,255))
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:
        for x,y,tile in pool.map(fetch,coords):
            canvas.alpha_composite(tile,(x*tile_size-left,y*tile_size-top))
    dest = ROOT / 'data' / out_name
    temp = dest.with_suffix('.png.part')
    canvas.convert('RGB').save(temp,format='PNG',optimize=True)
    os.replace(temp,dest)
    print(out_name, canvas.size, len(coords), 'tiles', flush=True)
    if thumb_path is not None:
        thumb = canvas.convert('RGB')
        thumb.thumbnail((800, 450), Image.LANCZOS)
        thumb_path.parent.mkdir(parents=True, exist_ok=True)
        thumb.save(thumb_path, format='JPEG', quality=88, optimize=True)


def build(key, config, spec):
    local_key = 'lab' if key == 'the-lab' else key
    zoom = 4 if local_key == 'lab' else ZOOM
    tile_size = config.get('tileSize', 256)
    thumb = (ROOT / 'data/img/maps/lab.jpg') if local_key == 'lab' else None
    build_layer(local_key + '__sat.png', config['tilePath'], tile_size, spec, zoom, thumb)
    if local_key == 'lab':
        layer_map = {'Second Level': 'lab__f2.png', 'Technical': 'lab__u.png'}
        for layer in config.get('layers') or []:
            lname = layer.get('name')
            ltile = layer.get('tilePath')
            if lname in layer_map and ltile:
                build_layer(layer_map[lname], ltile, tile_size, spec, zoom)


def main():
    maps=local_maps()
    metadata=json.loads(get(METADATA))
    available={m['normalizedName']: next((x for x in m['maps'] if x.get('projection')=='interactive' and x.get('tilePath')), None) for m in metadata}
    requested=sys.argv[1:] or SELECTED
    failed=[]
    for key in requested:
        local_key = 'lab' if key == 'the-lab' else key
        try:
            if local_key not in maps or not available.get(key): raise ValueError('No matching source map')
            build(key,available[key],maps[local_key])
        except Exception as e:
            print(key, 'FAILED:', e, file=sys.stderr, flush=True)
            failed.append(key)
    return 1 if failed else 0

if __name__ == '__main__': sys.exit(main())
