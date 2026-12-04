#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
OpenRaid enriched data builder.

Combines local SPT database (quests.json, items.json, ru.json) with tarkov.dev
maps, tasks, locks, hazards, transits, floor extents, and navigation passages.

Outputs in data/:
  - tmap-data.txt        (deduplicated + includes lab)
  - map_overlays.tsv     (SCENE, FLOOREXT, EXTRACT, TRANSIT, LOCK, SWITCH, HAZARD)
  - objectives.tsv       (extended with kind, fir, optional, maps, keys, items, plantTime, modes)
  - quest_locations.tsv  (per-objective exact zones and alternative spawn points)
  - quest_objective_points.tsv (kept in sync)
  - quest_requirements.tsv (level, faction, modes, prereqs+delays, trader reqs, exclusions, wiki)
  - nav_graph.tsv        (verified passages/bridges + hazard-avoiding route graph)
"""
import json
import math
import os
import re
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "data"
RAW = DATA / "raw"

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fetch_data import MAP_KEYS, MAP_NAMES

URLS = {
    "td_maps.json": "https://json.tarkov.dev/regular/maps",
    "td_maps_ru.json": "https://json.tarkov.dev/regular/maps_ru",
    "td_tasks.json": "https://json.tarkov.dev/regular/tasks",
    "td_tasks_ru.json": "https://json.tarkov.dev/regular/tasks_ru",
    "td_pve_tasks.json": "https://json.tarkov.dev/pve/tasks",
    "td_maps_meta.json": "https://raw.githubusercontent.com/the-hideout/tarkov-dev/main/src/data/maps.json",
}

TRADERS = {
    "54cb50c76803fa8b248b4571": "Прапор",
    "54cb57776803fa99248b456e": "Терапевт",
    "579dc571d53a0658a154fbec": "Скупщик",
    "58330581ace78e27b8b10cee": "Лыжник",
    "5935c25fb3acc3127c3d8cd9": "Миротворец",
    "5a7c2eca46aef81a7ca2145d": "Механик",
    "5ac3b934156ae10c4430e83c": "Барахольщик",
    "5c0647fdd443bc2504c2d371": "Егерь",
    "638f541a29ffd1183d187f57": "Смотритель",
    "656f0f98d80a697f855d34b1": "БТР",
    "6617beeaa9cfa777ca915b7c": "Реф",
}

LAB_MAP_LINE = "MAP|lab|Lab.svg|420|420|0.575|281.2|0.575|193.7|270|-80|-477|-287|-193"
LAB_FLOORS = [
    "FLOOR|lab|f2|lab__f2.png|2 этаж",
    "FLOOR|lab|u|lab__u.png|Тех. уровень",
]

# River / water barriers: segments [(x1,z1),(x2,z2)] that cannot be crossed directly,
# paired with curated bridge/crossing waypoints [(x, z, label)].
MAP_BARRIERS = {
    "customs": {
        "barriers": [
            ((-72.0, 102.0), (-67.0, 56.0)),
            ((-68.0, 36.0), (-71.0, 18.0)),
            ((-71.0, 0.0), (-82.0, -96.0)),
            ((-85.0, -125.0), (-92.0, -240.0)),
        ],
        "passages": [
            (-56.0, 120.0, "Переход у лодки контрабандиста"),
            (-66.0, 46.0, "Технический мост"),
            (-69.0, 9.0, "Главный мост"),
            (-82.0, -110.0, "Южный переход через реку"),
        ],
    },
    "shoreline": {
        "barriers": [
            ((-245.0, -165.0), (-220.0, 160.0)),
            ((-215.0, 195.0), (-200.0, 405.0)),
            ((-190.0, 435.0), (-180.0, 560.0)),
        ],
        "passages": [
            (-252.0, -146.0, "Мост у санатория"),
            (-215.8, 178.4, "Мост у ГЭС"),
            (-189.3, 420.0, "Мост у заправки"),
        ],
    },
    "lighthouse": {
        "barriers": [
            ((-25.0, 460.0), (140.0, 460.0)),
        ],
        "passages": [
            (72.0, 460.0, "Мост на маяк"),
        ],
    },
}


def clean(s):
    if s is None:
        return ""
    s = str(s).replace("\t", " ").replace("\r", " ").replace("\n", " ")
    return re.sub(r"\s+", " ", s).strip()


def fetch_or_load(name, url, refresh=False):
    path = RAW / name
    if not refresh and path.exists() and path.stat().st_size > 256:
        with path.open("r", encoding="utf-8") as f:
            return json.load(f)
    print("  downloading", url, flush=True)
    req = urllib.request.Request(url, headers={"User-Agent": "OpenRaid/1.0"})
    raw_bytes = None
    for attempt in range(4):
        try:
            with urllib.request.urlopen(req, timeout=45) as resp:
                raw_bytes = resp.read()
            break
        except Exception as exc:
            if attempt == 3:
                raise
            print("  retry", attempt + 1, name, exc, flush=True)
            time.sleep(1.5 * (attempt + 1))
    tmp = path.with_suffix(".part")
    tmp.write_bytes(raw_bytes)
    os.replace(tmp, path)
    return json.loads(raw_bytes.decode("utf-8"))


def map_layer_view_id(map_key, raw_name):
    n = (raw_name or "").lower()
    if "underground" in n or "tunnel" in n or "bunker" in n or "garage" in n or "tech" in n:
        return "u"
    if "2nd" in n or "second" in n:
        return "f2"
    if "3rd" in n:
        return "f3"
    if "4th" in n:
        return "f4"
    if "5th" in n:
        return "f5"
    return "g"


def patch_tmap_data(td_maps, td_maps_ru):
    tmap_path = DATA / "tmap-data.txt"
    lines = tmap_path.read_text(encoding="utf-8").splitlines()
    out = []
    seen_zones = set()
    has_lab_map = False
    has_lab_name = False
    existing_lab_floors = set()
    existing_ex_keys = set()

    for line in lines:
        s = line.strip()
        if not s:
            continue
        p = s.split("|")
        if p[0] == "MAPNAME" and len(p) >= 2 and p[1] == "lab":
            has_lab_name = True
        elif p[0] == "MAP" and len(p) >= 2 and p[1] == "lab":
            has_lab_map = True
        elif p[0] == "FLOOR" and len(p) >= 3 and p[1] == "lab":
            existing_lab_floors.add(p[2])
        elif p[0] == "EX" and len(p) >= 6:
            existing_ex_keys.add((p[1], round(float(p[3]), 1), round(float(p[4]), 1)))
        elif p[0] == "ZONE" and len(p) >= 4:
            # Deduplicate 4x repeated ZONE lines in tmap-data.txt
            zkey = (p[1], p[2], p[3])
            if zkey in seen_zones:
                continue
            seen_zones.add(zkey)
        out.append(s)

    if not has_lab_name:
        out.append("MAPNAME|lab|Лаборатория")
    if not has_lab_map:
        out.append(LAB_MAP_LINE)
    for fl in LAB_FLOORS:
        vid = fl.split("|")[2]
        if vid not in existing_lab_floors:
            out.append(fl)

    # Add lab extracts to tmap-data.txt too so baseline MapData stays complete
    lab_data = td_maps.get("5b0fc42d86f7744a585f9105") or {}
    for ex in lab_data.get("extracts") or []:
        pos = ex.get("position") or {}
        if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
            continue
        x, z = float(pos["x"]), float(pos["z"])
        if ("lab", round(x, 1), round(z, 1)) in existing_ex_keys:
            continue
        name = clean(td_maps_ru.get(ex.get("name", "")) or ex.get("name", ""))
        faction = ex.get("faction") or "pmc"
        req = ""
        if ex.get("switch"):
            req = "Требуется подача питания / активация"
        out.append("EX|lab|%s|%.1f|%.1f|%s|%s" % (faction, x, z, name, req))

    tmp = tmap_path.with_suffix(".txt.part")
    tmp.write_text("\n".join(out) + "\n", encoding="utf-8")
    os.replace(tmp, tmap_path)
    return out


def build_overlays(tmap_lines, td_maps, td_maps_ru, td_maps_meta, ru_locale):
    # Index curated tmap extracts for preserving rich Russian requirements/names
    tmap_extracts = {}
    for line in tmap_lines:
        p = line.split("|")
        if p[0] == "EX" and len(p) >= 6:
            mk = p[1]
            tmap_extracts.setdefault(mk, []).append({
                "faction": p[2],
                "x": float(p[3]),
                "z": float(p[4]),
                "name": p[5],
                "req": p[6] if len(p) > 6 else "",
            })

    rows = ["# map_overlays v1: SCENE / FLOOREXT / EXTRACT / TRANSIT / LOCK / SWITCH / HAZARD"]

    # 1. Floor extents from tarkov-dev maps.json
    for m in td_maps_meta:
        nname = m.get("normalizedName")
        mk = "lab" if nname == "the-lab" else nname
        if mk not in MAP_NAMES:
            continue
        inter = next((x for x in m.get("maps", []) if x.get("projection") == "interactive"), None)
        if not inter:
            continue
        hr = inter.get("heightRange") or inter.get("_heightRange")
        if isinstance(hr, list) and len(hr) == 2:
            rows.append("\t".join(["FLOOREXT", mk, "g", str(hr[0]), str(hr[1]), "", "", "", "", ""]))
        for layer in inter.get("layers") or []:
            vid = map_layer_view_id(mk, layer.get("name"))
            for ext in layer.get("extents") or []:
                h = ext.get("height") or [-10000, 10000]
                bnds = ext.get("bounds") or [None]
                for b in bnds:
                    if b is None:
                        rows.append("\t".join(["FLOOREXT", mk, vid, str(h[0]), str(h[1]), "", "", "", "", clean(layer.get("name"))]))
                    elif isinstance(b, list) and len(b) >= 2:
                        p0, p1 = b[0], b[1]
                        hint = clean(b[2]) if len(b) > 2 else clean(layer.get("name"))
                        minx, maxx = min(p0[0], p1[0]), max(p0[0], p1[0])
                        minz, maxz = min(p0[1], p1[1]), max(p0[1], p1[1])
                        rows.append("\t".join([
                            "FLOOREXT", mk, vid, str(h[0]), str(h[1]),
                            str(minx), str(minz), str(maxx), str(maxz), hint
                        ]))

    # 2. Scene IDs, Extracts, Transits, Locks, Switches, Hazards from td_maps
    seen_extracts = set()
    seen_transits = set()
    seen_locks = set()
    seen_switches = set()

    for mid, mv in td_maps.items():
        # Skip night-factory / ground-zero-21 duplicates for overlays except unique extracts
        nname = mv.get("normalizedName") or ""
        mk = MAP_KEYS.get(mid)
        if not mk:
            continue
        is_primary_variant = nname in (
            "factory", "customs", "woods", "lighthouse", "shoreline",
            "reserve", "interchange", "streets-of-tarkov", "the-lab", "ground-zero"
        )
        name_id = clean(mv.get("nameId"))
        scene_path = clean(mv.get("scenePath"))
        if name_id or scene_path:
            rows.append("\t".join(["SCENE", mk, name_id, scene_path]))

        # Extracts
        for ex in mv.get("extracts") or []:
            pos = ex.get("position") or {}
            if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                continue
            x, y, z = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
            faction = ex.get("faction") or "pmc"
            raw_name = ex.get("name") or ""
            ru_name = clean(td_maps_ru.get(raw_name) or raw_name)
            # Match closest curated tmap extract within 18m with same faction for cleaner Russian name/requirement
            best_curated = None
            best_d = 18.0
            for ce in tmap_extracts.get(mk, []):
                if ce["faction"] != faction:
                    continue
                d = math.hypot(ce["x"] - x, ce["z"] - z)
                if d < best_d:
                    best_d = d
                    best_curated = ce
            req = ""
            if best_curated:
                ru_name = best_curated["name"]
                req = best_curated["req"]
            elif ex.get("switch") or (ex.get("switches") or []):
                req = "Требуется активация рубильника"
            ekey = (mk, faction, round(x, 0), round(z, 0))
            if ekey in seen_extracts:
                continue
            seen_extracts.add(ekey)
            rows.append("\t".join([
                "EXTRACT", mk, clean(ex.get("id")), faction,
                "%.2f" % x, "%.2f" % y, "%.2f" % z, ru_name, clean(req)
            ]))

        if not is_primary_variant:
            continue

        # Transits
        for tr in mv.get("transits") or []:
            pos = tr.get("position") or {}
            if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                continue
            x, y, z = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
            target_mk = MAP_KEYS.get(tr.get("map") or "", "")
            desc = clean(td_maps_ru.get(tr.get("description") or "") or ("Переход → " + MAP_NAMES.get(target_mk, target_mk)))
            cond = clean(td_maps_ru.get(tr.get("conditions") or "") or "")
            tkey = (mk, target_mk, round(x, 0), round(z, 0))
            if tkey in seen_transits:
                continue
            seen_transits.add(tkey)
            rows.append("\t".join([
                "TRANSIT", mk, target_mk, "%.2f" % x, "%.2f" % y, "%.2f" % z, desc, cond
            ]))

        # Locks (keys)
        for lk in mv.get("locks") or []:
            pos = lk.get("position") or {}
            if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                continue
            x, y, z = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
            key_id = clean(lk.get("key"))
            if not key_id:
                continue
            key_name = clean(ru_locale.get(key_id + " Name") or key_id)
            key_short = clean(ru_locale.get(key_id + " ShortName") or "")
            ltype = clean(lk.get("lockType") or "door")
            needs_power = "1" if lk.get("needsPower") else "0"
            lkey = (mk, key_id, round(x, 1), round(z, 1))
            if lkey in seen_locks:
                continue
            seen_locks.add(lkey)
            rows.append("\t".join([
                "LOCK", mk, ltype, key_id, key_name, key_short, needs_power,
                "%.2f" % x, "%.2f" % y, "%.2f" % z
            ]))

        # Switches
        for sw in mv.get("switches") or []:
            pos = sw.get("position") or {}
            if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                continue
            x, y, z = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
            sw_name = clean(td_maps_ru.get(sw.get("name") or "") or sw.get("name") or "Рубильник")
            skey = (mk, round(x, 1), round(z, 1))
            if skey in seen_switches:
                continue
            seen_switches.add(skey)
            rows.append("\t".join([
                "SWITCH", mk, clean(sw.get("id")), "%.2f" % x, "%.2f" % y, "%.2f" % z, sw_name
            ]))

        # Hazards
        for hz in mv.get("hazards") or []:
            pos = hz.get("position") or {}
            if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                continue
            x, y, z = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
            htype = clean(hz.get("hazardType") or "hazard")
            hname = "Минное поле" if "mine" in htype.lower() else ("Снайперская граница" if "sniper" in htype.lower() else clean(hz.get("name") or htype))
            outline = []
            for pt in hz.get("outline") or []:
                if isinstance(pt.get("x"), (int, float)) and isinstance(pt.get("z"), (int, float)):
                    outline.append("%.2f,%.2f" % (pt["x"], pt["z"]))
            rows.append("\t".join([
                "HAZARD", mk, htype, "%.2f" % x, "%.2f" % y, "%.2f" % z, hname, " ".join(outline)
            ]))

    out_path = DATA / "map_overlays.tsv"
    tmp = out_path.with_suffix(".tsv.part")
    tmp.write_text("\n".join(rows) + "\n", encoding="utf-8")
    os.replace(tmp, out_path)
    print("map_overlays.tsv:", len(rows) - 1, "entries")


def classify_spt_condition(cond):
    ctype = cond.get("conditionType") or ""
    if ctype == "PlaceBeacon":
        return "mark"
    if ctype == "LeaveItemAtLocation":
        return "plant"
    if ctype == "HandoverItem":
        return "handover"
    if ctype == "FindItem":
        return "collect"
    if ctype == "WeaponAssembly":
        return "weapon"
    if ctype == "CounterCreator":
        inner_types = [c.get("conditionType") for c in (cond.get("counter") or {}).get("conditions") or []]
        if "Kills" in inner_types:
            return "eliminate"
        if "ExitStatus" in inner_types or "ExitName" in inner_types:
            return "extract"
        if "VisitPlace" in inner_types or "InZone" in inner_types:
            return "locate"
    return "other"


def classify_td_objective(otype):
    if otype == "visit":
        return "locate"
    if otype in ("findItem", "findQuestItem"):
        return "collect"
    if otype in ("giveItem", "giveQuestItem", "sellItem"):
        return "handover"
    if otype in ("plantItem", "plantQuestItem"):
        return "plant"
    if otype == "mark":
        return "mark"
    if otype == "shoot":
        return "eliminate"
    if otype == "extract":
        return "extract"
    if otype == "buildWeapon":
        return "weapon"
    return "other"


def spt_condition_zone_ids(cond):
    zids = []
    if cond.get("zoneId"):
        zids.append(cond["zoneId"])
    for cc in (cond.get("counter") or {}).get("conditions") or []:
        if cc.get("conditionType") in ("VisitPlace", "InZone"):
            t = cc.get("target")
            if isinstance(t, str) and t:
                zids.append(t)
            elif isinstance(t, list):
                for x in t:
                    if isinstance(x, str) and x:
                        zids.append(x)
    return zids


def build_quests_and_objectives(spt_quests, ru_locale, td_tasks, td_tasks_ru, td_pve_tasks):
    # Index all tarkov.dev zones by zone_id across both regular and pve tasks
    td_zones_by_id = {}
    td_all_tasks = {}
    for qid, tv in td_tasks.items():
        td_all_tasks[qid] = tv
    for qid, tv in td_pve_tasks.items():
        if qid not in td_all_tasks:
            td_all_tasks[qid] = tv

    for qid, tv in td_all_tasks.items():
        for obj in tv.get("objectives") or []:
            for z in obj.get("zones") or []:
                zid = z.get("id")
                if zid:
                    td_zones_by_id.setdefault(zid, []).append((qid, obj, z))

    pvp_ids = set(td_tasks.keys())
    pve_ids = set(td_pve_tasks.keys())

    # Build enriched objectives.tsv + quest_locations.tsv + legacy quest_objective_points.tsv
    obj_rows = []
    loc_rows = ["# questId\tobjectiveId\tmapKey\tzoneId\tpointKind\tisAlternative\tx\ty\tz\ttop\tbottom\toutlinePts"]
    legacy_pt_rows = ["# tarkov.dev objective zone positions; x,z in game coordinates"]
    seen_locs = set()
    seen_legacy = set()

    for qid, quest in spt_quests.items():
        td_task = td_all_tasks.get(qid) or {}
        td_objs_by_id = {o.get("id"): o for o in (td_task.get("objectives") or []) if o.get("id")}
        # Map task neededKeys by mapKey
        task_keys_by_map = {}
        for nk in td_task.get("neededKeys") or []:
            mk = MAP_KEYS.get(nk.get("map") or "", "")
            if mk:
                task_keys_by_map.setdefault(mk, []).extend(nk.get("keys") or [])

        if qid in pvp_ids and qid not in pve_ids:
            q_modes = "pvp"
        elif qid in pve_ids and qid not in pvp_ids:
            q_modes = "pve"
        else:
            q_modes = "all"

        quest_map = MAP_KEYS.get(quest.get("location") or "any", quest.get("location") or "any")

        for cond in quest.get("conditions", {}).get("AvailableForFinish") or []:
            cid = clean(cond.get("id") or "")
            text = clean(ru_locale.get(cid) or "")
            if not text:
                continue
            value = cond.get("value")
            amount = value if (isinstance(value, int) and not isinstance(value, bool) and value > 1) else 0
            kind = classify_spt_condition(cond)
            fir = "1" if cond.get("onlyFoundInRaid") else "0"
            plant_time = int(cond.get("plantTime") or 0)

            td_obj = td_objs_by_id.get(cid)
            optional = "1" if (td_obj and td_obj.get("optional")) else "0"
            if td_obj and td_obj.get("foundInRaid"):
                fir = "1"

            # Action items (markerItem, planted target, handover target)
            action_items = []
            if td_obj and isinstance(td_obj.get("markerItem"), str):
                action_items.append(td_obj["markerItem"])
            t = cond.get("target")
            if isinstance(t, str) and len(t) == 24:
                action_items.append(t)
            elif isinstance(t, list):
                for x in t:
                    if isinstance(x, str) and len(x) == 24:
                        action_items.append(x)
            action_items = list(dict.fromkeys(action_items))

            # Required keys from tarkov.dev objective, falling back to quest-level neededKeys only for matching map
            req_keys = []
            if td_obj:
                for rk in td_obj.get("requiredKeys") or []:
                    if isinstance(rk, list):
                        for k in rk:
                            if isinstance(k, str):
                                req_keys.append(k)
                    elif isinstance(rk, str):
                        req_keys.append(rk)
            req_keys = list(dict.fromkeys(req_keys))

            # Spatial matching: 1) exact SPT zoneId -> tarkov.dev zone, 2) td_obj zones, 3) td_obj possibleLocations
            cond_zids = spt_condition_zone_ids(cond)
            matched_zones = []
            for zid in cond_zids:
                for zqid, zobj, z in td_zones_by_id.get(zid, []):
                    if zqid == qid or len(matched_zones) == 0:
                        matched_zones.append((z, zobj))
                        break

            if not matched_zones and td_obj:
                for z in td_obj.get("zones") or []:
                    matched_zones.append((z, td_obj))

            # Check if td_obj has multiple zones on same map and is an alternative choice
            obj_maps = set()
            is_multi_zone_alt = False
            if td_obj and not cond_zids:
                if td_obj.get("useAny") or (len(td_obj.get("zones") or []) > 1 and max(1, amount) <= 1 and kind in ("collect", "locate", "plant")):
                    is_multi_zone_alt = True

            for z, zobj in matched_zones:
                mk = MAP_KEYS.get(z.get("map") or "", "")
                pos = z.get("position") or {}
                if not mk or not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                    continue
                x, y, zz = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
                if not (math.isfinite(x) and math.isfinite(zz)):
                    continue
                obj_maps.add(mk)
                top = float(z.get("top") if z.get("top") is not None else y + 2.0)
                bottom = float(z.get("bottom") if z.get("bottom") is not None else y - 1.0)
                outline = []
                for pt in z.get("outline") or []:
                    if isinstance(pt.get("x"), (int, float)) and isinstance(pt.get("z"), (int, float)):
                        outline.append("%.2f,%.2f" % (pt["x"], pt["z"]))
                lkey = (qid, cid, mk, "zone", round(x, 1), round(zz, 1))
                if lkey not in seen_locs:
                    seen_locs.add(lkey)
                    loc_rows.append("\t".join([
                        qid, cid, mk, clean(z.get("id")), "zone",
                        "1" if is_multi_zone_alt else "0",
                        "%.3f" % x, "%.3f" % y, "%.3f" % zz,
                        "%.2f" % top, "%.2f" % bottom, " ".join(outline)
                    ]))
                leg_key = (qid, cid, mk, round(x, 1), round(zz, 1))
                if leg_key not in seen_legacy:
                    seen_legacy.add(leg_key)
                    legacy_pt_rows.append("\t".join([
                        qid, mk, cid, "%.3f" % x, "%.3f" % zz, optional, kind, text
                    ]))

            # Possible item spawn locations (always marked as alternative spawns!)
            if td_obj and kind in ("collect", "locate", "plant", "mark"):
                for pl in td_obj.get("possibleLocations") or []:
                    mk = MAP_KEYS.get(pl.get("map") or "", "")
                    if not mk:
                        continue
                    for pos in pl.get("positions") or []:
                        if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                            continue
                        x, y, zz = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
                        if not (math.isfinite(x) and math.isfinite(zz)):
                            continue
                        obj_maps.add(mk)
                        lkey = (qid, cid, mk, "spawn", round(x, 1), round(zz, 1))
                        if lkey not in seen_locs:
                            seen_locs.add(lkey)
                            loc_rows.append("\t".join([
                                qid, cid, mk, "", "spawn", "1",
                                "%.3f" % x, "%.3f" % y, "%.3f" % zz,
                                "%.2f" % (y + 1.5), "%.2f" % (y - 0.5), ""
                            ]))

            if not obj_maps and quest_map not in ("any", "event", ""):
                obj_maps.add(quest_map)

            # For objectives with zones on a map and no explicit objective requiredKeys, attach task-level keys if text mentions key/комнат/кабинет/ключ
            if not req_keys and obj_maps:
                low_txt = text.lower()
                if any(w in low_txt for w in ("ключ", "комнат", "кабинет", "сейф", "заперт", "номер", "склад", "общежит")):
                    for mk in obj_maps:
                        req_keys.extend(task_keys_by_map.get(mk, []))
                    req_keys = list(dict.fromkeys(req_keys))

            obj_rows.append("\t".join([
                qid, text, str(amount), cid,
                kind, fir, optional,
                ",".join(sorted(obj_maps)),
                ",".join(req_keys),
                ",".join(action_items),
                str(plant_time),
                q_modes,
            ]))

    # Also export tarkov.dev-only objectives for quests not in SPT quests.json? No, quests.tsv is from quests.json;
    # let's make sure quest_requirements.tsv covers every quest in quests.json accurately.
    obj_path = DATA / "objectives.tsv"
    tmp = obj_path.with_suffix(".tsv.part")
    tmp.write_text("\n".join(obj_rows) + "\n", encoding="utf-8")
    os.replace(tmp, obj_path)

    loc_path = DATA / "quest_locations.tsv"
    tmp = loc_path.with_suffix(".tsv.part")
    tmp.write_text("\n".join(loc_rows) + "\n", encoding="utf-8")
    os.replace(tmp, loc_path)

    leg_path = DATA / "quest_objective_points.tsv"
    tmp = leg_path.with_suffix(".tsv.part")
    tmp.write_text("\n".join(legacy_pt_rows) + "\n", encoding="utf-8")
    os.replace(tmp, leg_path)

    print("objectives.tsv:", len(obj_rows), "quest_locations.tsv:", len(loc_rows) - 1)


def build_quest_requirements(spt_quests, td_tasks, td_pve_tasks):
    td_all = {}
    td_all.update(td_pve_tasks)
    td_all.update(td_tasks)
    pvp_ids = set(td_tasks.keys())
    pve_ids = set(td_pve_tasks.keys())

    # Load quest_wiki.tsv
    wiki_map = {}
    wiki_path = DATA / "quest_wiki.tsv"
    if wiki_path.exists():
        for line in wiki_path.read_text(encoding="utf-8").splitlines():
            p = line.split("\t")
            if len(p) >= 2:
                wiki_map[p[0]] = p[1]

    rows = ["# questId\tminLevel\tfaction\tmodes\tkappaReq\tlightkeeperReq\tprereqQuests\ttraderReqs\tfailQuests\totherUncertain\twikiUrl"]
    for qid, quest in spt_quests.items():
        td = td_all.get(qid) or {}
        if qid in pvp_ids and qid not in pve_ids:
            modes = "pvp"
        elif qid in pve_ids and qid not in pvp_ids:
            modes = "pve"
        else:
            modes = "all"

        min_level = 0
        prereqs = []
        trader_reqs = []
        uncertain = []

        for cond in quest.get("conditions", {}).get("AvailableForStart") or []:
            ctype = cond.get("conditionType") or ""
            if ctype == "Level":
                try:
                    min_level = max(min_level, int(cond.get("value") or 0))
                except Exception:
                    pass
            elif ctype == "Quest":
                target = clean(cond.get("target"))
                if target:
                    statuses = ",".join(str(s) for s in (cond.get("status") or [4]))
                    delay = int(cond.get("availableAfter") or 0)
                    prereqs.append("%s:%s:%d" % (target, statuses, delay))
                    if delay > 0:
                        uncertain.append("Задержка после предыдущего задания (%d ч)" % max(1, delay // 3600))
            elif ctype in ("TraderLoyalty", "TraderStanding"):
                tid = clean(cond.get("target"))
                tname = TRADERS.get(tid, tid)
                op = clean(cond.get("compareMethod") or ">=")
                val = clean(cond.get("value"))
                kind = "LL" if ctype == "TraderLoyalty" else "REP"
                trader_reqs.append("%s:%s:%s:%s" % (tname, kind, op, val))
            else:
                uncertain.append("Особое условие: " + ctype)

        if td.get("minPlayerLevel"):
            try:
                min_level = max(min_level, int(td["minPlayerLevel"]))
            except Exception:
                pass
        if td.get("otherRequirements"):
            uncertain.append("Особые игровые условия")
        if td.get("lightkeeperRequired") or quest.get("traderId") == "638f541a29ffd1183d187f57":
            uncertain.append("Цепочка Смотрителя — проверьте доступ к Маяку")

        faction = clean(td.get("factionName") or "Any")
        if faction not in ("USEC", "BEAR"):
            faction = "Any"

        fail_quests = []
        for cond in quest.get("conditions", {}).get("Fail") or []:
            if cond.get("conditionType") == "Quest":
                target = clean(cond.get("target"))
                if target:
                    fail_quests.append(target)
        fail_quests = list(dict.fromkeys(fail_quests))

        kappa_req = "1" if td.get("kappaRequired") else "0"
        lk_req = "1" if td.get("lightkeeperRequired") else "0"
        wiki = clean(td.get("wikiLink") or wiki_map.get(qid) or "")

        rows.append("\t".join([
            qid,
            str(min_level),
            faction,
            modes,
            kappa_req,
            lk_req,
            ";".join(prereqs),
            ";".join(trader_reqs),
            ";".join(fail_quests),
            clean(" · ".join(dict.fromkeys(uncertain))),
            wiki,
        ]))

    out_path = DATA / "quest_requirements.tsv"
    tmp = out_path.with_suffix(".tsv.part")
    tmp.write_text("\n".join(rows) + "\n", encoding="utf-8")
    os.replace(tmp, out_path)
    print("quest_requirements.tsv:", len(rows) - 1)


def ccw(ax, az, bx, bz, cx, cz):
    return (cz - az) * (bx - ax) > (bz - az) * (cx - ax)


def segments_intersect(a, b, c, d):
    return ccw(a[0], a[1], c[0], c[1], d[0], d[1]) != ccw(b[0], b[1], c[0], c[1], d[0], d[1]) and \
           ccw(a[0], a[1], b[0], b[1], c[0], c[1]) != ccw(a[0], a[1], b[0], b[1], d[0], d[1])


def point_in_poly(x, z, poly):
    inside = False
    n = len(poly)
    if n < 3:
        return False
    j = n - 1
    for i in range(n):
        xi, zi = poly[i]
        xj, zj = poly[j]
        if ((zi > z) != (zj > z)) and (x < (xj - xi) * (z - zi) / ((zj - zi) or 1e-9) + xi):
            inside = not inside
        j = i
    return inside


def segment_hits_poly(a, b, poly):
    if len(poly) < 3:
        return False
    # Sample midpoint & quarters as well as edge intersections
    for t in (0.15, 0.35, 0.5, 0.65, 0.85):
        mx = a[0] + (b[0] - a[0]) * t
        mz = a[1] + (b[1] - a[1]) * t
        if point_in_poly(mx, mz, poly):
            return True
    for i in range(len(poly)):
        c = poly[i]
        d = poly[(i + 1) % len(poly)]
        if segments_intersect(a, b, c, d):
            return True
    return False


def inflate_poly(poly, margin):
    if len(poly) < 3:
        return poly
    cx = sum(p[0] for p in poly) / len(poly)
    cz = sum(p[1] for p in poly) / len(poly)
    out = []
    for x, z in poly:
        dx, dz = x - cx, z - cz
        d = math.hypot(dx, dz) or 1.0
        out.append((x + dx / d * margin, z + dz / d * margin))
    return out


def build_nav_graph():
    # Parse map_overlays.tsv & tmap-data.txt to construct a clean passage & hazard-avoidance graph per map
    overlay_lines = (DATA / "map_overlays.tsv").read_text(encoding="utf-8").splitlines()
    tmap_lines = (DATA / "tmap-data.txt").read_text(encoding="utf-8").splitlines()
    loc_lines = (DATA / "quest_locations.tsv").read_text(encoding="utf-8").splitlines()

    hazards = {}
    nodes_by_map = {}

    def add_node(mk, ntype, x, y, z, label, key_id="", needs_power="0"):
        nodes = nodes_by_map.setdefault(mk, [])
        # Merge nearly identical nodes of compatible type
        for idx, existing in enumerate(nodes):
            if existing["type"] == ntype and math.hypot(existing["x"] - x, existing["z"] - z) < 5.0 and abs(existing["y"] - y) < 3.0:
                return idx
        idx = len(nodes)
        nodes.append({
            "id": "%s_%d" % (mk, idx),
            "type": ntype,
            "x": x, "y": y, "z": z,
            "label": label,
            "key_id": key_id,
            "needs_power": needs_power,
        })
        return idx

    for line in overlay_lines:
        if not line or line.startswith("#"):
            continue
        p = line.split("\t")
        if p[0] == "HAZARD" and len(p) >= 8 and p[7]:
            mk = p[1]
            pts = []
            for tok in p[7].split(" "):
                if "," in tok:
                    xs, zs = tok.split(",", 1)
                    pts.append((float(xs), float(zs)))
            if len(pts) >= 3:
                hazards.setdefault(mk, []).append(inflate_poly(pts, 4.0))
        elif p[0] == "EXTRACT" and len(p) >= 8:
            add_node(p[1], "extract", float(p[4]), float(p[5]), float(p[6]), p[7])
        elif p[0] == "TRANSIT" and len(p) >= 7:
            add_node(p[1], "transit", float(p[3]), float(p[4]), float(p[5]), p[6])
        elif p[0] == "SWITCH" and len(p) >= 7:
            add_node(p[1], "switch", float(p[3]), float(p[4]), float(p[5]), p[6])
        elif p[0] == "LOCK" and len(p) >= 10:
            add_node(p[1], "lock", float(p[7]), float(p[8]), float(p[9]), p[4], p[3], p[6])

    for line in tmap_lines:
        p = line.split("|")
        if p[0] == "LBL" and len(p) >= 5:
            add_node(p[1], "landmark", float(p[2]), 0.0, float(p[3]), clean(p[4]))

    for line in loc_lines:
        if not line or line.startswith("#"):
            continue
        p = line.split("\t")
        if len(p) >= 10:
            add_node(p[2], "quest", float(p[6]), float(p[7]), float(p[8]), p[1])

    for mk, cfg in MAP_BARRIERS.items():
        for px, pz, plabel in cfg.get("passages", []):
            add_node(mk, "passage", px, 0.0, pz, plabel)

    rows = ["# nav_graph v1: NODE\\tmapKey\\tid\\ttype\\tx\\ty\\tz\\tlabel\\tkeyId\\tneedsPower  |  EDGE\\tmapKey\\tidA\\tidB\\tdist\\tverified\\tkeyId\\tneedsPower"]
    edge_count = 0
    for mk, nodes in sorted(nodes_by_map.items()):
        for n in nodes:
            rows.append("\t".join([
                "NODE", mk, n["id"], n["type"],
                "%.2f" % n["x"], "%.2f" % n["y"], "%.2f" % n["z"],
                clean(n["label"]), n["key_id"], n["needs_power"]
            ]))
        barriers = MAP_BARRIERS.get(mk, {}).get("barriers", [])
        map_hazards = hazards.get(mk, [])

        # Connect each node to its K nearest safe neighbors + all passage nodes (so bridge paths always exist)
        n_count = len(nodes)
        edges_seen = set()
        for i in range(n_count):
            ni = nodes[i]
            pa = (ni["x"], ni["z"])
            if any(point_in_poly(pa[0], pa[1], hz) for hz in map_hazards):
                continue
            candidates = []
            for j in range(n_count):
                if i == j:
                    continue
                nj = nodes[j]
                pb = (nj["x"], nj["z"])
                if any(point_in_poly(pb[0], pb[1], hz) for hz in map_hazards):
                    continue
                if any(segments_intersect(pa, pb, b0, b1) for b0, b1 in barriers):
                    continue
                if any(segment_hits_poly(pa, pb, hz) for hz in map_hazards):
                    continue
                dist = math.hypot(pa[0] - pb[0], pa[1] - pb[1])
                candidates.append((dist, j))
            candidates.sort()
            # Keep 8 closest + up to 4 nearest passages
            chosen = [j for _, j in candidates[:8]]
            for dist, j in candidates:
                if nodes[j]["type"] == "passage" and j not in chosen:
                    chosen.append(j)
                    if len(chosen) >= 14:
                        break
            for j in chosen:
                a_idx, b_idx = min(i, j), max(i, j)
                if (a_idx, b_idx) in edges_seen:
                    continue
                edges_seen.add((a_idx, b_idx))
                na, nb = nodes[a_idx], nodes[b_idx]
                dist = math.hypot(na["x"] - nb["x"], na["z"] - nb["z"])
                key_id = na["key_id"] or nb["key_id"]
                needs_p = "1" if (na["needs_power"] == "1" or nb["needs_power"] == "1") else "0"
                # Mark as verified passage if connecting curated passage/landmark or short unobstructed hop without locks
                verified = "1" if (na["type"] == "passage" or nb["type"] == "passage") else "0"
                rows.append("\t".join([
                    "EDGE", mk, na["id"], nb["id"], "%.2f" % dist, verified, key_id, needs_p
                ]))
                edge_count += 1

    out_path = DATA / "nav_graph.tsv"
    tmp = out_path.with_suffix(".tsv.part")
    tmp.write_text("\n".join(rows) + "\n", encoding="utf-8")
    os.replace(tmp, out_path)
    print("nav_graph.tsv:", edge_count, "edges across", len(nodes_by_map), "maps")


def main():
    refresh = "--refresh" in sys.argv
    DATA.mkdir(parents=True, exist_ok=True)
    RAW.mkdir(parents=True, exist_ok=True)

    print("OpenRaid enriched data builder")
    td_maps = fetch_or_load("td_maps.json", URLS["td_maps.json"], refresh)["data"]["maps"]
    td_maps_ru = fetch_or_load("td_maps_ru.json", URLS["td_maps_ru.json"], refresh)["data"]
    td_tasks = fetch_or_load("td_tasks.json", URLS["td_tasks.json"], refresh)["data"]["tasks"]
    td_tasks_ru = fetch_or_load("td_tasks_ru.json", URLS["td_tasks_ru.json"], refresh)["data"]
    td_pve_tasks = fetch_or_load("td_pve_tasks.json", URLS["td_pve_tasks.json"], refresh)["data"]["tasks"]
    td_maps_meta = fetch_or_load("td_maps_meta.json", URLS["td_maps_meta.json"], refresh)

    spt_quests = json.loads((RAW / "quests.json").read_text(encoding="utf-8"))
    ru_locale = json.loads((RAW / "ru.json").read_text(encoding="utf-8"))

    tmap_lines = patch_tmap_data(td_maps, td_maps_ru)
    build_overlays(tmap_lines, td_maps, td_maps_ru, td_maps_meta, ru_locale)
    build_quests_and_objectives(spt_quests, ru_locale, td_tasks, td_tasks_ru, td_pve_tasks)
    build_quest_requirements(spt_quests, td_tasks, td_pve_tasks)
    build_nav_graph()
    print("Enriched data build complete.")


if __name__ == "__main__":
    main()
