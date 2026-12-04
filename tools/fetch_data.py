#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
OpenRaid data builder.

Downloads open data (SPT server database + tarkov.dev map/boss data) and
converts it into small TSV files that the C# application reads at startup.

Usage:
    python tools/fetch_data.py            # download (cached) and build
    python tools/fetch_data.py --offline  # build from data/raw only
    python tools/fetch_data.py --refresh  # update cached source data

The generated data/ directory is intentionally not committed to git:
game content belongs to Battlestate Games.  Only this script and the code
are distributed under the MIT license.
"""
import datetime
import json
import os
import re
import shutil
import sys
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "data")
RAW = os.path.join(DATA, "raw")
MAP_SRC = os.path.join(os.path.dirname(ROOT), "TarkovMap", "bin", "data")

SPT = "https://raw.githubusercontent.com/sp-tarkov/server/master/project/assets/database"
SOURCES = {
    "quests.json": SPT + "/templates/quests.json",
    "prices.json": SPT + "/templates/prices.json",
    "ru.json": SPT + "/locales/global/ru.json",
}

MAP_KEYS = {
    "56f40101d2720b2a4d8b45d6": "customs",
    "55f2d3fd4bdc2d5f408b4567": "factory",
    "59fc81d786f774390775787e": "factory",
    "5714dbc024597771384a510d": "interchange",
    "5b0fc42d86f7744a585f9105": "lab",
    "5704e4dad2720bb55b8b4567": "lighthouse",
    "5704e5fad2720bc05b8b4567": "reserve",
    "653e6760052c01c1c805532f": "ground-zero",
    "65b8d6f5cdde2479cb2a3125": "ground-zero",
    "5704e554d2720bac5b8b456e": "shoreline",
    "5714dc342459777137212e0b": "suburbs",
    "5714dc692459777137212e12": "streets-of-tarkov",
    "5704e5a4d2720bb45b8b4567": "terminal",
    "5704e47ed2720bb35b8b4568": "town",
    "5704e3c2d2720bac5b8b4567": "woods",
    "5704e64ad2720bb55b8b456e": "privatearea",
}

MAP_NAMES = {
    "customs": "Таможня",
    "woods": "Лес",
    "interchange": "Развязка",
    "shoreline": "Берег",
    "lighthouse": "Маяк",
    "reserve": "Резерв",
    "ground-zero": "Эпицентр",
    "streets-of-tarkov": "Улицы Таркова",
    "factory": "Завод",
    "lab": "Лаборатория",
    "terminal": "Терминал",
    "suburbs": "Пригород",
    "town": "Город",
    "privatearea": "Частный сектор",
    "event": "Событие",
    "any": "Любая",
}

COLLECTOR_ID = "5c51aac186f77432ea65c552"


def log(msg):
    print(msg, flush=True)


def download(url, path, offline=False, refresh=False):
    if offline:
        if not os.path.exists(path):
            raise FileNotFoundError("Offline: missing cached file " + path)
        return
    if not refresh and os.path.exists(path) and os.path.getsize(path) > 1024:
        log("  cached  " + os.path.basename(path))
        return
    log("  get     " + url)
    req = urllib.request.Request(url, headers={"User-Agent": "OpenRaid-data/1.0"})
    tmp = path + ".part"
    with urllib.request.urlopen(req, timeout=180) as r, open(tmp, "wb") as f:
        shutil.copyfileobj(r, f)
    os.replace(tmp, path)


def load_json(path):
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def clean(s):
    if s is None:
        return ""
    s = str(s).replace("\t", " ").replace("\r", " ").replace("\n", " ")
    return re.sub(r"\s+", " ", s).strip()


def collect_handover(node, out):
    if isinstance(node, dict):
        if node.get("conditionType") == "HandoverItem":
            try:
                value = int(node.get("value", 1))
            except Exception:
                value = 1
            for target in node.get("target", []) or []:
                if isinstance(target, str):
                    out[target] = max(out.get(target, 0), value)
        for value in node.values():
            collect_handover(value, out)
    elif isinstance(node, list):
        for value in node:
            collect_handover(value, out)


def quest_level(quest):
    level = 0
    for cond in quest.get("conditions", {}).get("AvailableForStart", []) or []:
        if cond.get("conditionType") == "Level":
            try:
                level = max(level, int(cond.get("value", 0)))
            except Exception:
                pass
    return level


def build_objectives(quests, locale, output):
    """Export localized completion objectives; omit unavailable descriptions."""
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for quest_id, quest in quests.items():
            for condition in quest.get("conditions", {}).get("AvailableForFinish", []) or []:
                text = clean(locale.get(condition.get("id", "")) or "")
                if not text:
                    continue
                value = condition.get("value")
                amount = value if (condition.get("conditionType") in ("FindItem", "HandoverItem", "CounterCreator")
                                   and isinstance(value, int) and not isinstance(value, bool) and value > 1) else 0
                f.write("\t".join([clean(quest_id), text, str(amount), clean(condition.get("id", ""))]) + "\n")
                count += 1
    return count


WEAPON_STATS = ("durability", "effectiveDistance", "ergonomics", "magazineCapacity",
                "recoil", "weight", "height", "width", "baseAccuracy", "muzzleVelocity", "emptyTacticalSlot")


def build_weapon_specs(quests, locale, output):
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for quest_id, quest in quests.items():
            for condition in quest.get("conditions", {}).get("AvailableForFinish", []) or []:
                if condition.get("conditionType") != "WeaponAssembly":
                    continue
                targets = condition.get("target") or []
                if not targets:
                    continue
                stats = []
                for key in WEAPON_STATS:
                    value = condition.get(key)
                    if not isinstance(value, dict):
                        continue
                    number, op = value.get("value"), value.get("compareMethod")
                    if not isinstance(number, (int, float)) or isinstance(number, bool) or op not in (">=", "<=", ">", "<", "="):
                        continue
                    if number == 0 and op in (">=", "="):
                        continue
                    stats.append("%s|%s|%s" % (key, op, number))
                row = [quest_id, targets[0], clean(locale.get(condition.get("id", "")) or ""),
                       ";".join(stats), ",".join(condition.get("containsItems") or []),
                       ",".join(condition.get("hasItemFromCategory") or [])]
                f.write("\t".join(row) + "\n")
                count += 1
    return count


def build_weapon_slots(items, output):
    """Export explicit slot filters; cross-slot conflicts require separate validation."""
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for item_id, item in items.items():
            for slot in (item.get("_props") or {}).get("Slots") or []:
                filters = (slot.get("_props") or {}).get("filters") or []
                allowed, excluded = set(), set()
                for rule in filters:
                    allowed.update(rule.get("Filter") or [])
                    excluded.update(rule.get("ExcludedFilter") or [])
                allowed.difference_update(excluded)
                allowed = {x for x in allowed if x in items and items[x].get("_type") == "Item"}
                name = clean(slot.get("_name") or "")
                if not name or (not allowed and not slot.get("_required")):
                    continue
                f.write("\t".join([clean(item_id), name, "1" if slot.get("_required") else "0", ",".join(sorted(allowed))]) + "\n")
                count += 1
    return count


def build_weapon_conflicts(items, output):
    """Export explicit conflicts, expanding category references to descendants."""
    children = {}
    for item_id, item in items.items():
        children.setdefault(item.get("_parent"), []).append(item_id)
    def expand(target):
        pending, seen, found = [target], set(), set()
        while pending:
            current = pending.pop()
            if current in seen:
                continue
            seen.add(current)
            item = items.get(current)
            if item and item.get("_type") == "Item":
                found.add(current)
            pending.extend(children.get(current, []))
        return found
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for item_id, item in items.items():
            conflicts = set()
            for target in (item.get("_props") or {}).get("ConflictingItems") or []:
                conflicts.update(expand(target))
            conflicts.discard(item_id)
            if conflicts:
                f.write(clean(item_id) + "\t" + ",".join(sorted(conflicts)) + "\n")
                count += 1
    return count


def build_item_parents(items, output):
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for item_id, item in items.items():
            f.write(clean(item_id) + "\t" + clean(item.get("_parent") or "") + "\n")
    return len(items)


def build_item_weights(items, output):
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for item_id, item in items.items():
            value = (item.get("_props") or {}).get("Weight")
            if isinstance(value, (int, float)) and not isinstance(value, bool) and value >= 0:
                f.write(clean(item_id) + "\t" + str(value) + "\n")
                count += 1
    return count


def _effective_armor_class(items, item):
    props = item.get("_props") or {}
    ac = int(props.get("armorClass") or 0)
    for slot in props.get("Slots") or []:
        for flt in (slot.get("_props") or {}).get("filters") or []:
            plate = flt.get("Plate")
            if plate and plate in items:
                pac = int(((items[plate].get("_props") or {}).get("armorClass")) or 0)
                if pac > ac:
                    ac = pac
    return ac


def build_item_props(items, output):
    """Export verified item dimensions, grid capacity, armor class, usage, caliber and consumables."""
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for item_id, item in items.items():
            if item.get("_type") != "Item":
                continue
            props = item.get("_props") or {}
            w = int(props.get("Width") or 1)
            h = int(props.get("Height") or 1)
            cells = 0
            for grid in props.get("Grids") or []:
                gp = grid.get("_props") or {}
                cells += int(gp.get("cellsH") or 0) * int(gp.get("cellsV") or 0)
            ac = _effective_armor_class(items, item)
            max_use = int(props.get("MaximumNumberOfUsage") or 0)
            caliber = clean(props.get("Caliber") or "")
            pen = int(props.get("PenetrationPower") or 0)
            dmg = int(props.get("Damage") or 0)
            hp_res = int(props.get("MaxHpResource") or props.get("MaxResource") or 0)
            eh = props.get("effects_health") or {}
            energy = 0
            hydration = 0
            if isinstance(eh, dict):
                if isinstance(eh.get("Energy"), dict):
                    energy = int(round(float(eh["Energy"].get("value") or 0)))
                if isinstance(eh.get("Hydration"), dict):
                    hydration = int(round(float(eh["Hydration"].get("value") or 0)))
            f.write("\t".join([
                clean(item_id), str(w), str(h), str(cells), str(ac),
                str(max_use), caliber, str(pen), str(dmg), str(hp_res),
                str(energy), str(hydration)
            ]) + "\n")
            count += 1
    return count


def build_quest_keys(output, offline=False, refresh=False):
    """Export per-objective and per-quest required keys from tarkov.dev tasks feed."""
    cache_path = os.path.join(RAW, "tarkovdev_tasks.json")
    try:
        download("https://json.tarkov.dev/regular/tasks", cache_path, offline, refresh)
        data = load_json(cache_path)
    except Exception as exc:
        log("  quest keys: skipped (%s)" % exc)
        return 0
    tasks = ((data.get("data") or {}).get("tasks")) or {}
    rows = []
    seen = set()
    for qid, task in tasks.items():
        # Per-objective requiredKeys: list of AND-groups (outer=OR alternatives, inner=AND keys)
        for obj in task.get("objectives") or []:
            oid = clean(obj.get("id") or "")
            rk = obj.get("requiredKeys") or []
            if not oid or not rk:
                continue
            maps = obj.get("maps") or []
            mkey = MAP_KEYS.get(maps[0], "") if maps else ""
            for alt_idx, group in enumerate(rk):
                if not isinstance(group, list):
                    continue
                for kid in group:
                    if not isinstance(kid, str) or not kid:
                        continue
                    row = (clean(qid), oid, mkey, str(alt_idx), clean(kid))
                    if row not in seen:
                        seen.add(row)
                        rows.append(row)
        # Task-level neededKeys fallback when objective id wasn't matched
        for nk in task.get("neededKeys") or []:
            mkey = MAP_KEYS.get(nk.get("map") or "", "")
            for kid in nk.get("keys") or []:
                if not isinstance(kid, str) or not kid:
                    continue
                row = (clean(qid), "", mkey, "0", clean(kid))
                if row not in seen:
                    seen.add(row)
                    rows.append(row)
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        f.write("# tarkov.dev requiredKeys/neededKeys; questId, objectiveId, mapKey, altGroup, keyItemId\n")
        for r in rows:
            f.write("\t".join(r) + "\n")
    return len(rows)


def build_weapon_presets(globals_data, output):
    """Export only unambiguous single presets with a complete parent/slot tree."""
    groups = {}
    for preset in (globals_data.get("ItemPresets") or {}).values():
        if preset.get("_encyclopedia"):
            groups.setdefault(preset["_encyclopedia"], []).append(preset)
    count = 0
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        for weapon, candidates in groups.items():
            if len(candidates) != 1:
                continue
            preset = candidates[0]
            nodes = {item.get("_id"): item for item in preset.get("_items", [])}
            root_id = preset.get("_parent")
            if root_id not in nodes or nodes[root_id].get("_tpl") != weapon:
                continue
            paths = {root_id: ""}
            pending = {key: value for key, value in nodes.items() if key != root_id}
            rows = []
            while pending:
                ready = [key for key, node in pending.items() if node.get("parentId") in paths]
                if not ready:
                    break
                for key in ready:
                    node = pending.pop(key); slot = node.get("slotId") or ""
                    if not slot or "/" in slot or not node.get("_tpl"):
                        break
                    parent = paths[node["parentId"]]
                    part_path = parent + "/" + slot if parent else slot
                    paths[key] = part_path
                    rows.append((part_path, node["_tpl"]))
                else:
                    continue
                break
            if pending or len(rows) != len(nodes) - 1 or len({p for p, _ in rows}) != len(rows):
                continue
            for part_path, item_id in rows:
                f.write("\t".join([clean(weapon), clean(preset.get("_name") or ""), clean(part_path), clean(item_id)]) + "\n")
            count += 1
    return count


def main():
    offline = "--offline" in sys.argv
    refresh = "--refresh" in sys.argv
    if offline and refresh:
        raise ValueError("--offline and --refresh cannot be used together")
    os.makedirs(DATA, exist_ok=True)
    os.makedirs(RAW, exist_ok=True)

    log("OpenRaid data builder")
    log("[1/5] downloading SPT database")
    for name, url in SOURCES.items():
        download(url, os.path.join(RAW, name), offline, refresh)

    quests = load_json(os.path.join(RAW, "quests.json"))
    prices = load_json(os.path.join(RAW, "prices.json"))
    ru = load_json(os.path.join(RAW, "ru.json"))
    log("  quests: %d, locale keys: %d, prices: %d" % (len(quests), len(ru), len(prices)))

    log("[2/5] building quests")
    quest_rows = []
    quest_items = {}
    for qid, quest in quests.items():
        name = ru.get(qid + " name") or quest.get("QuestName") or qid
        trader_id = quest.get("traderId") or ""
        trader = ru.get(trader_id + " Nickname") or ru.get(trader_id + " name") or ""
        loc = quest.get("location") or "any"
        map_key = MAP_KEYS.get(loc, loc)
        if loc == "marathon":
            map_key = "event"
        items = {}
        collect_handover(quest.get("conditions", {}).get("AvailableForFinish", []), items)
        quest_items[qid] = items
        quest_rows.append({
            "id": qid,
            "name": clean(name),
            "trader": clean(trader),
            "map": map_key,
            "map_name": MAP_NAMES.get(map_key, clean(loc)),
            "level": quest_level(quest),
            "type": clean(quest.get("type") or ""),
            "desc": clean(ru.get(qid + " description") or ""),
            "items": items,
        })
    quest_rows.sort(key=lambda q: (q["map_name"], q["level"], q["name"].casefold()))

    item_quests = {}
    for q in quest_rows:
        for item_id in q["items"]:
            item_quests.setdefault(item_id, []).append(q["id"])

    with open(os.path.join(DATA, "quests.tsv"), "w", encoding="utf-8", newline="\n") as f:
        for q in quest_rows:
            items = ",".join("%s:%d" % (k, v) for k, v in sorted(q["items"].items()))
            f.write("\t".join([
                q["id"], q["name"], q["trader"], q["map"], q["map_name"],
                str(q["level"]), q["type"], q["desc"], items,
            ]) + "\n")

    objectives_count = build_objectives(quests, ru, os.path.join(DATA, "objectives.tsv"))
    log("  objectives: %d" % objectives_count)
    weapon_specs_count = build_weapon_specs(quests, ru, os.path.join(DATA, "weapon_specs.tsv"))
    log("  weapon specs: %d" % weapon_specs_count)
    quest_keys_count = build_quest_keys(os.path.join(DATA, "quest_keys.tsv"), offline, refresh)
    log("  quest keys: %d" % quest_keys_count)
    items_source = os.path.join(RAW, "items.json")
    if os.path.exists(items_source):
        item_templates = load_json(items_source)
        log("  weapon slots: %d" % build_weapon_slots(item_templates, os.path.join(DATA, "weapon_slots.tsv")))
        log("  conflict sets: %d" % build_weapon_conflicts(item_templates, os.path.join(DATA, "weapon_conflicts.tsv")))
        log("  item parents: %d" % build_item_parents(item_templates, os.path.join(DATA, "item_parents.tsv")))
        log("  item weights: %d" % build_item_weights(item_templates, os.path.join(DATA, "item_weights.tsv")))
        log("  item props: %d" % build_item_props(item_templates, os.path.join(DATA, "item_props.tsv")))
        globals_source = os.path.join(RAW, "globals.json")
        if os.path.exists(globals_source):
            log("  weapon presets: %d" % build_weapon_presets(load_json(globals_source), os.path.join(DATA, "weapon_presets.tsv")))
    else:
        log("  weapon slots: skipped (data/raw/items.json not available)")

    log("[3/5] building items and Kappa list")
    collector = quests.get(COLLECTOR_ID, {})
    kappa_order = []
    kappa_seen = set()
    for cond in collector.get("conditions", {}).get("AvailableForFinish", []) or []:
        if cond.get("conditionType") != "HandoverItem":
            continue
        try:
            count = int(cond.get("value", 1))
        except Exception:
            count = 1
        for target in cond.get("target", []) or []:
            if target not in kappa_seen:
                kappa_seen.add(target)
                kappa_order.append((target, count))

    item_rows = []
    for key in ru:
        if not key.endswith(" ShortName"):
            continue
        item_id = key[:-len(" ShortName")]
        name = ru.get(item_id + " Name") or ""
        short = ru.get(key) or ""
        if not name or "DO NOT USE" in name.upper() or name.upper().startswith("SPT "):
            continue
        try:
            price = int(prices.get(item_id, 0))
        except Exception:
            price = 0
        item_rows.append({
            "id": item_id,
            "name": clean(name),
            "short": clean(short),
            "price": price,
            "kappa": 1 if item_id in kappa_seen else 0,
            "quests": item_quests.get(item_id, []),
        })
    item_rows.sort(key=lambda i: i["name"].casefold())

    with open(os.path.join(DATA, "items.tsv"), "w", encoding="utf-8", newline="\n") as f:
        for it in item_rows:
            f.write("\t".join([
                it["id"], it["name"], it["short"], str(it["price"]),
                str(it["kappa"]), ",".join(it["quests"]),
            ]) + "\n")

    with open(os.path.join(DATA, "kappa.tsv"), "w", encoding="utf-8", newline="\n") as f:
        for index, (item_id, count) in enumerate(kappa_order):
            name = clean(ru.get(item_id + " Name") or "")
            short = clean(ru.get(item_id + " ShortName") or "")
            f.write("\t".join([item_id, name, short, str(count), str(index)]) + "\n")

    log("[4/5] building bosses")
    boss_rows = build_bosses(ru, offline, refresh)
    with open(os.path.join(DATA, "bosses.tsv"), "w", encoding="utf-8", newline="\n") as f:
        for boss in boss_rows:
            f.write("\t".join([
                boss["name"], str(boss["hp"]), boss["maps"], str(boss["chance"]),
            ]) + "\n")

    log("[5/5] copying maps")
    copy_maps()

    meta = [
        "version=1",
        "built=" + datetime.datetime.now().strftime("%Y-%m-%d %H:%M"),
        "quests=%d" % len(quest_rows),
        "objectives=%d" % objectives_count,
        "weapon_specs=%d" % weapon_specs_count,
        "items=%d" % len(item_rows),
        "kappa=%d" % len(kappa_order),
        "bosses=%d" % len(boss_rows),
        "sources=SPT server database (quests, locale, prices), tarkov.dev maps, TarkovMap map data",
    ]
    with open(os.path.join(DATA, "meta.txt"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(meta) + "\n")
    log("done: %s" % DATA)


def build_bosses(ru, offline=False, refresh=False):
    """Read boss spawn markers from TarkovMap data and add HP from SPT bot types."""
    tmap = os.path.join(DATA, "tmap-data.txt")
    if not os.path.exists(tmap):
        tmap = os.path.join(MAP_SRC, "tmap-data.txt")
    names = {}
    map_names = {}
    if os.path.exists(tmap):
        with open(tmap, "r", encoding="utf-8") as f:
            for line in f:
                p = line.rstrip("\n").split("|")
                if p[0] == "MAPNAME" and len(p) >= 3:
                    map_names[p[1]] = p[2]
                elif p[0] == "BOSS" and len(p) >= 6:
                    try:
                        chance = int(round(float(p[5])))
                    except Exception:
                        chance = 0
                    for raw_name in p[4].split(","):
                        name = clean(raw_name)
                        if not name:
                            continue
                        entry = names.setdefault(name, {"name": name, "maps": [], "chance": 0})
                        label = map_names.get(p[1], p[1])
                        if label not in entry["maps"]:
                            entry["maps"].append(label)
                        entry["chance"] = max(entry["chance"], chance)

    # Health values from SPT bot configs (sum of body part max HP).
    hp = boss_health(ru, offline, refresh)
    result = []
    for name, entry in names.items():
        result.append({
            "name": name,
            "hp": hp.get(name, 0),
            "maps": ", ".join(entry["maps"]),
            "chance": entry["chance"],
        })
    result.sort(key=lambda b: (-b["chance"], b["name"]))
    return result


def boss_health(ru, offline=False, refresh=False):
    """Download boss bot configs and map localized boss name -> total HP."""
    folder = os.path.join(RAW, "bots")
    os.makedirs(folder, exist_ok=True)
    listing_url = "https://api.github.com/repos/sp-tarkov/server/contents/project/assets/database/bots/types"
    listing_path = os.path.join(RAW, "bot-types.json")
    try:
        download(listing_url, listing_path, offline, refresh)
        listing = load_json(listing_path)
    except Exception:
        return {}
    names = [x["name"] for x in listing
             if (x["name"].startswith("boss") and x["name"] != "bosstest.json")
             or x["name"] == "sectantpriest.json"]
    result = {}
    for filename in names:
        path = os.path.join(folder, filename)
        if refresh or not os.path.exists(path):
            url = SPT + "/bots/types/" + filename
            try:
                download(url, path, offline, refresh)
            except Exception as exc:
                log("  boss skip %s: %s" % (filename, exc))
                continue
        try:
            bot = load_json(path)
        except Exception:
            continue
        parts = (bot.get("health") or {}).get("BodyParts") or []
        total = 0
        if parts:
            total = sum(int(v.get("max", 0)) for v in parts[0].values())
        # firstName already contains the localized name (not a locale key).
        first = bot.get("firstName") or []
        if isinstance(first, list):
            label = first[0] if first else ""
        else:
            label = str(first)
        if label:
            result[clean(label)] = total
    # A few English names used on maps.
    for alias, filename in (("Knight", "bossknight.json"), ("Рыцарь", "bossknight.json"),
                            ("Колонтай", "bosskolontay.json"),
                            ("Культист-жрец", "sectantpriest.json"),
                            ("Big Pipe", "followerbigpipe.json"),
                            ("Birdeye", "followerbirdeye.json")):
        path = os.path.join(folder, filename)
        if os.path.exists(path):
            try:
                bot = load_json(path)
                parts = (bot.get("health") or {}).get("BodyParts") or []
                if parts:
                    result[alias] = sum(int(v.get("max", 0)) for v in parts[0].values())
            except Exception:
                pass
    return result


def copy_maps():
    if not os.path.exists(MAP_SRC):
        log("  map source not found: " + MAP_SRC)
        return
    src_data = os.path.join(MAP_SRC, "tmap-data.txt")
    if not os.path.exists(src_data):
        log("  tmap-data.txt not found")
        return
    shutil.copy2(src_data, os.path.join(DATA, "tmap-data.txt"))
    copied = 0
    with open(src_data, "r", encoding="utf-8") as f:
        for line in f:
            p = line.split("|")
            if p[0] == "FLOOR" and len(p) >= 4:
                png = p[3]
                src = os.path.join(MAP_SRC, png)
                dst = os.path.join(DATA, png)
                if os.path.exists(src):
                    shutil.copy2(src, dst)
                    copied += 1
    log("  maps copied: %d" % copied)


if __name__ == "__main__":
    main()
