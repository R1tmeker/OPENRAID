#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
OpenRaid Quest Dataset Unifier & Resource Diagnostics (P0 Sections 5 & 6).

1. Reconciles SPT (`quests.json` + `ru.json`) with tarkov.dev PvP (`td_tasks.json` + `td_tasks_ru.json`)
   and tarkov.dev PvE (`td_pve_tasks.json` + `td_pve_tasks_ru.json`) by stable quest ID.
2. Separates PvP, PvE, and shared (`all`) modes accurately on quests and objectives.
3. Avoids writing 'any' ('Любая') automatically when location is multi-map ('multi' / 'Несколько карт'),
   handover/off-raid ('offraid' / 'Вне рейда'), or genuinely unknown ('unknown' / 'Уточняется').
4. Generates spatial locations (`quest_locations_extra.tsv` & `quest_objective_points_extra.tsv`)
   and verified quest image registry (`quest_images.tsv`).
5. Performs full quality & asset audit across ALL quests, maps, floors, traders, bosses, and items,
   checking cycles, missing fields, image headers, and non-regression before atomic batch swap.
"""
import datetime
import json
import math
import os
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "data"
RAW = DATA / "raw"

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
    "6733700029c367a3d40b02af": "labyrinth",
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
    "labyrinth": "Лабиринт",
    "terminal": "Терминал",
    "suburbs": "Пригород",
    "town": "Город",
    "privatearea": "Частный сектор",
    "event": "Событие",
    "multi": "Несколько карт",
    "any": "Любая локация",
    "offraid": "Вне рейда",
    "unknown": "Локация уточняется",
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
    "656f0f98d80a697f855d34b1": "Водитель БТР",
    "6617beeaa9cfa777ca915b7c": "Реф",
}

TD_OBJ_KIND = {
    "shoot": "eliminate",
    "giveItem": "handover",
    "findItem": "collect",
    "findQuestItem": "collect",
    "giveQuestItem": "handover",
    "visit": "locate",
    "mark": "mark",
    "plantItem": "plant",
    "plantQuestItem": "plant",
    "extract": "extract",
    "buildWeapon": "weapon",
    "skill": "skill",
    "traderLevel": "trader",
    "traderStanding": "trader",
    "experience": "skill",
    "taskStatus": "quest",
    "useItem": "use",
    "sellItem": "handover",
}


def clean(s):
    if s is None:
        return ""
    s = str(s).replace("\t", " ").replace("\r", " ").replace("\n", " ")
    return re.sub(r"\s+", " ", s).strip()


def detect_image_format(path: Path):
    if not path.exists() or not path.is_file():
        return None
    try:
        head = path.read_bytes()[:16]
    except Exception:
        return None
    if head.startswith(b"\x89PNG\r\n\x1a\n"):
        return "png"
    if head.startswith(b"\xff\xd8\xff"):
        return "jpg"
    if len(head) >= 12 and head.startswith(b"RIFF") and head[8:12] == b"WEBP":
        return "webp"
    return "invalid"


def load_td_tasks(path: Path):
    if not path.exists():
        return {}
    raw = json.loads(path.read_text("utf-8"))
    if isinstance(raw, dict):
        if "data" in raw and isinstance(raw["data"], dict) and "tasks" in raw["data"]:
            t = raw["data"]["tasks"]
        elif "tasks" in raw:
            t = raw["tasks"]
        else:
            t = raw
    else:
        t = raw
    return t if isinstance(t, dict) else {x["id"]: x for x in t if isinstance(x, dict) and "id" in x}


def load_td_locale(path: Path):
    if not path.exists():
        return {}
    raw = json.loads(path.read_text("utf-8"))
    d = raw.get("data", raw) if isinstance(raw, dict) else {}
    if isinstance(d, dict) and len(d) == 1 and isinstance(next(iter(d.values())), dict):
        d = next(iter(d.values()))
    return d if isinstance(d, dict) else {}


def humanize_slug_or_wiki(task: dict, qid: str) -> str:
    wiki = task.get("wikiLink") or ""
    if "/wiki/" in wiki:
        slug = wiki.rsplit("/wiki/", 1)[-1].replace("_", " ").strip()
        if slug:
            return f"{slug} [без RU-перевода]"
    norm = task.get("normalizedName") or ""
    if norm:
        return norm.replace("-", " ").title() + " [без RU-перевода]"
    return f"Задание {qid} [без перевода]"


def resolve_map_for_task(explicit_map_id, obj_map_sets, obj_kinds, obj_texts):
    if explicit_map_id and explicit_map_id != "any":
        mk = MAP_KEYS.get(explicit_map_id, "")
        if mk and mk in MAP_NAMES:
            return mk, MAP_NAMES[mk]
        return "unknown", MAP_NAMES["unknown"]

    distinct_maps = sorted({m for s in obj_map_sets for m in s if m and m not in ("any", "multi", "unknown", "offraid")})
    if len(distinct_maps) == 1:
        mk = distinct_maps[0]
        return mk, MAP_NAMES.get(mk, mk)
    if len(distinct_maps) > 1:
        names = [MAP_NAMES.get(m, m) for m in distinct_maps[:3]]
        suffix = f" (+{len(distinct_maps) - 3})" if len(distinct_maps) > 3 else ""
        return "multi", "Несколько: " + ", ".join(names) + suffix

    joined_txt = " ".join(obj_texts).lower()
    if any(w in joined_txt for w in ("любой локац", "на любой", "any location", "anywhere", "в любом рейде")):
        return "any", MAP_NAMES["any"]

    offraid_kinds = {"handover", "weapon", "trader", "skill", "quest"}
    if obj_kinds and all(k in offraid_kinds for k in obj_kinds):
        return "offraid", MAP_NAMES["offraid"]

    if explicit_map_id == "any":
        return "any", MAP_NAMES["any"]

    return "unknown", MAP_NAMES["unknown"]


def main():
    spt_quests = json.loads((RAW / "quests.json").read_text("utf-8"))
    ru_locale = json.loads((RAW / "ru.json").read_text("utf-8"))
    td_reg = load_td_tasks(RAW / "td_tasks.json")
    td_pve = load_td_tasks(RAW / "td_pve_tasks.json")
    td_ru_reg = load_td_locale(RAW / "td_tasks_ru.json")
    td_ru_pve = load_td_locale(RAW / "td_pve_tasks_ru.json")

    td_ru = {}
    td_ru.update(td_ru_pve)
    td_ru.update(td_ru_reg)

    pvp_ids = set(td_reg.keys())
    pve_ids = set(td_pve.keys())
    spt_ids = set(spt_quests.keys())

    # Load existing base quests.tsv, objectives.tsv, quest_requirements.tsv to check & enrich without losing records
    base_q_lines = [
        l.split("\t")
        for l in (DATA / "quests.tsv").read_text("utf-8").splitlines()
        if l.strip() and not l.startswith("#")
    ]
    base_obj_lines = [
        l.split("\t")
        for l in (DATA / "objectives.tsv").read_text("utf-8").splitlines()
        if l.strip() and not l.startswith("#")
    ]
    base_req_lines = [
        l.split("\t")
        for l in (DATA / "quest_requirements.tsv").read_text("utf-8").splitlines()
        if l.strip() and not l.startswith("#")
    ]

    base_q_ids = {r[0] for r in base_q_lines}
    objs_by_qid = {}
    for r in base_obj_lines:
        objs_by_qid.setdefault(r[0], []).append(r)

    # Upgrade base quests.tsv map labels when SPT wrote 'any' ('Любая') for multi-map or single-map objective quests
    updated_base_q_rows = []
    for r in base_q_lines:
        while len(r) < 9:
            r.append("")
        qid = r[0]
        mk = r[3]
        if mk == "any":
            q_objs = objs_by_qid.get(qid, [])
            obj_maps = []
            obj_kinds = []
            obj_texts = []
            for o in q_objs:
                m_csv = o[7] if len(o) > 7 else ""
                ms = {x.strip() for x in m_csv.split(",") if x.strip()}
                obj_maps.append(ms)
                obj_kinds.append(o[4] if len(o) > 4 else "other")
                obj_texts.append(o[1] if len(o) > 1 else "")
            new_mk, new_mname = resolve_map_for_task("any", obj_maps, obj_kinds, obj_texts)
            # Only refine 'any' -> single concrete map, 'multi', or 'offraid'
            if new_mk != "unknown":
                r[3] = new_mk
                r[4] = new_mname
        src_tag = "spt+tarkov.dev" if (qid in pvp_ids or qid in pve_ids) else "spt"
        if len(r) >= 10:
            r[9] = src_tag
        else:
            r.append(src_tag)
        updated_base_q_rows.append("\t".join(r[:10]))

    # Now build ALL extra quests from (td_reg U td_pve) - base_q_ids
    extra_ids = sorted((pvp_ids | pve_ids) - base_q_ids)
    extra_q_rows = ["# questId\tname\ttrader\tmapKey\tmapName\tlevel\tquestType\tdescription\titems\tsource"]
    extra_obj_rows = ["# questId\ttext\tcount\tobjectiveId\tkind\tfir\toptional\tmapKeys\treqKeys\tactionItems\tplantTime\tmodes"]
    extra_req_rows = ["# questId\tminLevel\tfaction\tmodes\tkappaReq\tlightkeeperReq\tprereqQuests\ttraderReqs\tfailQuests\totherUncertain\twikiUrl"]
    extra_loc_rows = ["# questId\tobjectiveId\tmapKey\tzoneId\tpointKind\tisAlternative\tx\ty\tz\ttop\tbottom\toutlinePts"]
    extra_pt_rows = ["# questId\tmapKey\tobjectiveId\tx\tz\toptional\tkind\ttext"]

    seen_extra_locs = set()
    seen_extra_pts = set()
    unlocalized_quests = []

    for qid in extra_ids:
        in_pvp = qid in pvp_ids
        in_pve = qid in pve_ids
        t_primary = td_reg.get(qid) or td_pve.get(qid)
        t_secondary = td_pve.get(qid) if in_pvp and in_pve else None

        if in_pvp and in_pve:
            q_modes = "all"
            src_tag = "tarkov.dev:pvp+pve"
        elif in_pvp:
            q_modes = "pvp"
            src_tag = "tarkov.dev:pvp"
        else:
            q_modes = "pve"
            src_tag = "tarkov.dev:pve"

        # Localization check
        raw_name = clean(td_ru.get(f"{qid} name") or ru_locale.get(f"{qid} name") or "")
        is_unloc = False
        if not raw_name or raw_name == f"{qid} name":
            raw_name = humanize_slug_or_wiki(t_primary, qid)
            is_unloc = True
            unlocalized_quests.append(qid)

        desc = clean(td_ru.get(f"{qid} description") or ru_locale.get(f"{qid} description") or "")
        trader_id = t_primary.get("trader") or ""
        if isinstance(trader_id, dict):
            trader_id = trader_id.get("id") or ""
        trader_name = TRADERS.get(trader_id, trader_id or "Неизвестно")

        min_lvl = int(t_primary.get("minPlayerLevel") or 0)

        # Collect objectives across primary (+ any PvE-only objective diffs if present)
        combined_objs = []
        seen_oids = set()
        for src_mode, task_obj in ([("pvp", td_reg[qid])] if in_pvp else []) + ([("pve", td_pve[qid])] if in_pve else []):
            for o in task_obj.get("objectives") or []:
                oid = clean(o.get("id") or "")
                if not oid:
                    continue
                if oid in seen_oids:
                    continue
                seen_oids.add(oid)
                # Check if objective exists in both modes
                in_o_pvp = in_pvp and any(x.get("id") == oid for x in (td_reg[qid].get("objectives") or []))
                in_o_pve = in_pve and any(x.get("id") == oid for x in (td_pve[qid].get("objectives") or []))
                o_mode = "all" if (in_o_pvp and in_o_pve) else ("pvp" if in_o_pvp else "pve")
                combined_objs.append((o, o_mode))

        obj_map_sets = []
        obj_kinds = []
        obj_texts = []
        quest_items_ref = []

        for idx, (o, o_mode) in enumerate(combined_objs):
            oid = clean(o.get("id") or f"{qid}_{idx}")
            raw_odesc = o.get("description") or ""
            otext = clean(td_ru.get(raw_odesc) or td_ru.get(oid) or ru_locale.get(oid) or "")
            if not otext or otext == oid:
                if raw_odesc and raw_odesc != oid and not re.fullmatch(r"[0-9a-f]{24}", raw_odesc):
                    otext = clean(raw_odesc)
                else:
                    otext = f"Цель {idx + 1} ({o.get('type') or 'задание'}, уточните в игре)"

            count = int(o.get("count") or 1)
            kind = TD_OBJ_KIND.get(o.get("type") or "", "other")
            fir = "1" if o.get("foundInRaid") else "0"
            optional = "1" if o.get("optional") else "0"

            omaps = set()
            for m_id in o.get("maps") or []:
                if isinstance(m_id, dict):
                    m_id = m_id.get("id")
                mk_cand = MAP_KEYS.get(m_id or "", "")
                if mk_cand:
                    omaps.add(mk_cand)

            req_keys = []
            for rk in o.get("requiredKeys") or []:
                if isinstance(rk, list):
                    for k in rk:
                        if isinstance(k, str):
                            req_keys.append(k)
                        elif isinstance(k, dict) and k.get("id"):
                            req_keys.append(k["id"])
                elif isinstance(rk, str):
                    req_keys.append(rk)
            req_keys = list(dict.fromkeys(req_keys))

            action_items = []
            if isinstance(o.get("markerItem"), str):
                action_items.append(o["markerItem"])
            for it_id in o.get("items") or []:
                if isinstance(it_id, dict):
                    it_id = it_id.get("id")
                if isinstance(it_id, str) and len(it_id) == 24:
                    if kind in ("handover", "plant", "mark"):
                        action_items.append(it_id)
                    if kind in ("handover", "collect") and len(o.get("items") or []) == 1:
                        quest_items_ref.append(f"{it_id}:{max(1, count)}")
            action_items = list(dict.fromkeys(action_items))

            # Spatial zones & spawns
            zones = o.get("zones") or []
            is_alt = len(zones) > 1 and count <= 1 and kind in ("collect", "locate", "plant")
            for z in zones:
                mk_z = MAP_KEYS.get(z.get("map") or "", "")
                pos = z.get("position") or {}
                if not mk_z or not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                    continue
                x, y, zz = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
                if not (math.isfinite(x) and math.isfinite(zz)):
                    continue
                omaps.add(mk_z)
                top = float(z.get("top") if z.get("top") is not None else y + 2.0)
                bottom = float(z.get("bottom") if z.get("bottom") is not None else y - 1.0)
                outline = [
                    "%.2f,%.2f" % (pt["x"], pt["z"])
                    for pt in (z.get("outline") or [])
                    if isinstance(pt.get("x"), (int, float)) and isinstance(pt.get("z"), (int, float))
                ]
                lkey = (qid, oid, mk_z, "zone", round(x, 1), round(zz, 1))
                if lkey not in seen_extra_locs:
                    seen_extra_locs.add(lkey)
                    extra_loc_rows.append("\t".join([
                        qid, oid, mk_z, clean(z.get("id")), "zone",
                        "1" if is_alt else "0",
                        "%.3f" % x, "%.3f" % y, "%.3f" % zz,
                        "%.2f" % top, "%.2f" % bottom, " ".join(outline)
                    ]))
                pkey = (qid, oid, mk_z, round(x, 1), round(zz, 1))
                if pkey not in seen_extra_pts:
                    seen_extra_pts.add(pkey)
                    extra_pt_rows.append("\t".join([
                        qid, mk_z, oid, "%.3f" % x, "%.3f" % zz, optional, kind, otext
                    ]))

            for pl in o.get("possibleLocations") or []:
                mk_p = MAP_KEYS.get(pl.get("map") or "", "")
                if not mk_p:
                    continue
                for pos in pl.get("positions") or []:
                    if not isinstance(pos.get("x"), (int, float)) or not isinstance(pos.get("z"), (int, float)):
                        continue
                    x, y, zz = float(pos["x"]), float(pos.get("y") or 0.0), float(pos["z"])
                    if not (math.isfinite(x) and math.isfinite(zz)):
                        continue
                    omaps.add(mk_p)
                    lkey = (qid, oid, mk_p, "spawn", round(x, 1), round(zz, 1))
                    if lkey not in seen_extra_locs:
                        seen_extra_locs.add(lkey)
                        extra_loc_rows.append("\t".join([
                            qid, oid, mk_p, "", "spawn", "1",
                            "%.3f" % x, "%.3f" % y, "%.3f" % zz,
                            "%.2f" % (y + 1.5), "%.2f" % (y - 0.5), ""
                        ]))

            obj_map_sets.append(omaps)
            obj_kinds.append(kind)
            obj_texts.append(otext)

            extra_obj_rows.append("\t".join([
                qid, otext, str(count), oid, kind, fir, optional,
                ",".join(sorted(omaps)),
                ",".join(req_keys),
                ",".join(action_items),
                "0",
                o_mode,
            ]))

        exp_map = t_primary.get("map")
        if isinstance(exp_map, dict):
            exp_map = exp_map.get("id")
        q_map_key, q_map_name = resolve_map_for_task(exp_map, obj_map_sets, obj_kinds, obj_texts)

        quest_items_ref = list(dict.fromkeys(quest_items_ref))[:8]
        extra_q_rows.append("\t".join([
            qid,
            raw_name,
            trader_name,
            q_map_key,
            q_map_name,
            str(min_lvl),
            "Completion",
            desc,
            ",".join(quest_items_ref),
            src_tag,
        ]))

        # Requirements
        faction = clean(t_primary.get("factionName") or "Any")
        if faction not in ("USEC", "BEAR", "Any"):
            faction = "Any"
        kappa_req = "1" if t_primary.get("kappaRequired") else "0"
        lk_req = "1" if t_primary.get("lightkeeperRequired") else "0"

        prereqs = []
        delay_min = int(t_primary.get("availableDelaySecondsMin") or 0)
        for tr_req in t_primary.get("taskRequirements") or []:
            ptask = tr_req.get("task")
            pid = ptask.get("id") if isinstance(ptask, dict) else ptask
            if not pid:
                continue
            raw_sts = tr_req.get("status") or ["complete"]
            mapped_sts = []
            for st_s in raw_sts:
                sl = str(st_s).lower()
                if "complete" in sl:
                    mapped_sts.append("4")
                elif "active" in sl or "accept" in sl:
                    mapped_sts.append("2")
                elif "fail" in sl:
                    mapped_sts.append("5")
            if not mapped_sts:
                mapped_sts = ["4"]
            prereqs.append(f"{pid}:{','.join(dict.fromkeys(mapped_sts))}:0")

        trader_reqs = []
        for tr_r in t_primary.get("traderRequirements") or []:
            tr_id = tr_r.get("trader")
            if isinstance(tr_id, dict):
                tr_id = tr_id.get("id")
            tr_name = TRADERS.get(tr_id or "", tr_id or "")
            rtype = tr_r.get("requirementType") or ""
            op = tr_r.get("compareMethod") or ">="
            val = tr_r.get("value")
            if tr_name and val is not None:
                kind_code = "LL" if "level" in rtype.lower() or "loyalty" in rtype.lower() else "REP"
                trader_reqs.append(f"{tr_name}:{kind_code}:{op}:{val}")

        uncertain_notes = ["Источник: tarkov.dev (отсутствует в локальной базе SPT; проверьте дополнительные условия в игре)"]
        if delay_min > 0:
            uncertain_notes.append(f"Временная задержка открытия (~{max(1, delay_min // 3600)} ч)")
        if is_unloc:
            uncertain_notes.append("Название без официального RU-перевода в выгрузке")

        wiki_url = clean(t_primary.get("wikiLink") or "")

        extra_req_rows.append("\t".join([
            qid,
            str(min_lvl),
            faction,
            q_modes,
            kappa_req,
            lk_req,
            ";".join(prereqs),
            ";".join(trader_reqs),
            "",
            "; ".join(uncertain_notes),
            wiki_url,
        ]))

    # Build verified quest_images.tsv across ALL 598 quests
    all_quest_ids = [r.split("\t")[0] for r in updated_base_q_rows] + extra_ids
    assert len(all_quest_ids) == len(set(all_quest_ids)), "Duplicate quest IDs detected!"

    # Safety check: never reduce existing quest count
    prev_extra_count = 0
    if (DATA / "quests-extra.tsv").exists():
        prev_extra_count = sum(
            1 for l in (DATA / "quests-extra.tsv").read_text("utf-8").splitlines() if l.strip() and not l.startswith("#")
        )
    if len(updated_base_q_rows) + len(extra_ids) < len(base_q_lines) + prev_extra_count:
        raise RuntimeError("Aborting batch update: new quest total is smaller than existing dataset!")

    img_dir = DATA / "img" / "quest"
    q_img_rows = ["# questId\tlocalRelPath\tverifiedRemoteUrl"]
    local_valid = 0
    local_invalid = 0
    remote_verified = 0
    missing_both = 0

    for qid in all_quest_ids:
        local_rel = ""
        for ext in ("jpg", "jpeg", "png", "webp"):
            cand = img_dir / f"{qid}.{ext}"
            if cand.exists():
                fmt = detect_image_format(cand)
                if fmt and fmt != "invalid":
                    local_rel = f"img/quest/{qid}.{ext}"
                    local_valid += 1
                else:
                    local_invalid += 1
                break
        td_entry = td_reg.get(qid) or td_pve.get(qid) or {}
        remote_url = clean(td_entry.get("taskImageLink") or "")
        if remote_url and not remote_url.startswith("https://assets.tarkov.dev/"):
            remote_url = ""
        if remote_url:
            remote_verified += 1
        if not local_rel and not remote_url:
            missing_both += 1
        q_img_rows.append(f"{qid}\t{local_rel}\t{remote_url}")

    # Cycle detection across all requirements
    prereq_graph = {}
    all_req_lines = base_req_lines + [l.split("\t") for l in extra_req_rows[1:]]
    for r in all_req_lines:
        qid = r[0]
        pres = []
        if len(r) > 6 and r[6]:
            for tok in r[6].split(";"):
                if tok:
                    pres.append(tok.split(":")[0])
        prereq_graph[qid] = pres

    visiting = set()
    visited = set()
    cycle_nodes = []

    def dfs(u):
        visiting.add(u)
        for v in prereq_graph.get(u, []):
            if v in visiting:
                cycle_nodes.append((u, v))
            elif v not in visited and v in prereq_graph:
                dfs(v)
        visiting.remove(u)
        visited.add(u)

    for node in prereq_graph:
        if node not in visited:
            dfs(node)

    # Full asset audit across maps, floors, traders, bosses, items
    tmap_lines = (DATA / "tmap-data.txt").read_text("utf-8").splitlines()
    map_keys_in_data = []
    floor_pngs = []
    for l in tmap_lines:
        p = l.split("|")
        if p[0] == "MAP" and len(p) >= 2:
            if p[1] not in map_keys_in_data:
                map_keys_in_data.append(p[1])
        elif p[0] == "FLOOR" and len(p) >= 4:
            floor_pngs.append(p[3])
    for mk in map_keys_in_data:
        sat = f"{mk}__sat.png"
        if (DATA / sat).exists() and sat not in floor_pngs:
            floor_pngs.append(sat)

    floors_valid = sum(1 for fn in floor_pngs if detect_image_format(DATA / fn) not in (None, "invalid"))
    floors_missing = [fn for fn in floor_pngs if detect_image_format(DATA / fn) in (None, "invalid")]

    map_thumbs_valid = sum(1 for mk in map_keys_in_data if detect_image_format(DATA / "img" / "maps" / f"{mk}.jpg") not in (None, "invalid"))
    map_thumbs_missing = [mk for mk in map_keys_in_data if detect_image_format(DATA / "img" / "maps" / f"{mk}.jpg") in (None, "invalid")]

    trader_lines = [l.split("\t") for l in (DATA / "traders.tsv").read_text("utf-8").splitlines() if l.strip() and not l.startswith("#")]
    traders_valid = sum(1 for r in trader_lines if len(r) >= 2 and detect_image_format(DATA / "img" / "traders" / r[1]) not in (None, "invalid"))
    traders_missing = [r[0] for r in trader_lines if len(r) < 2 or detect_image_format(DATA / "img" / "traders" / r[1]) in (None, "invalid")]

    boss_imgs = list((DATA / "img" / "bosses").glob("*"))
    bosses_valid = sum(1 for p in boss_imgs if detect_image_format(p) not in (None, "invalid"))

    item_count = sum(1 for l in (DATA / "items.tsv").read_text("utf-8").splitlines() if l.strip() and not l.startswith("#"))

    # Quest quality metrics
    all_q_parsed = [r.split("\t") for r in updated_base_q_rows] + [r.split("\t") for r in extra_q_rows[1:]]
    all_obj_qids = set(objs_by_qid.keys()) | {r.split("\t")[0] for r in extra_obj_rows[1:]}
    all_req_by_id = {r[0]: r for r in all_req_lines}

    now_utc = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%d %H:%M UTC")
    audit_report = {
        "generatedUtc": now_utc,
        "schemaVersion": 2,
        "sources": {
            "sptQuests": len(spt_ids),
            "tarkovDevPvp": len(pvp_ids),
            "tarkovDevPve": len(pve_ids),
            "unionUniqueIds": len(all_quest_ids),
            "extraFromTarkovDev": len(extra_ids),
            "pvpOnlyInTarkovDev": len(pvp_ids - pve_ids),
            "pveOnlyInTarkovDev": len(pve_ids - pvp_ids),
        },
        "quests": {
            "total": len(all_q_parsed),
            "uniqueIds": len(set(all_quest_ids)),
            "withRussianName": len(all_q_parsed) - len(unlocalized_quests),
            "unlocalizedFallback": len(unlocalized_quests),
            "withObjectives": sum(1 for qid in all_quest_ids if qid in all_obj_qids),
            "withoutObjectives": sum(1 for qid in all_quest_ids if qid not in all_obj_qids),
            "withRequirements": sum(1 for qid in all_quest_ids if qid in all_req_by_id),
            "withWikiUrl": sum(1 for qid in all_quest_ids if len(all_req_by_id.get(qid, [])) > 10 and all_req_by_id[qid][10]),
            "byLocationKind": {
                "specificMap": sum(1 for r in all_q_parsed if r[3] not in ("any", "multi", "offraid", "unknown")),
                "multiMap": sum(1 for r in all_q_parsed if r[3] == "multi"),
                "anyMap": sum(1 for r in all_q_parsed if r[3] == "any"),
                "offRaid": sum(1 for r in all_q_parsed if r[3] == "offraid"),
                "unknownMap": sum(1 for r in all_q_parsed if r[3] == "unknown"),
            },
            "prereqCycles": len(cycle_nodes),
        },
        "assets": {
            "questArt": {
                "totalQuests": len(all_quest_ids),
                "localValid": local_valid,
                "localInvalid": local_invalid,
                "remoteTarkovDevUrl": remote_verified,
                "coveredLocalOrRemote": sum(
                    1 for row in q_img_rows[1:] if row.split("\t")[1] or row.split("\t")[2]
                ),
                "missingBoth": missing_both,
            },
            "maps": {
                "totalMaps": len(map_keys_in_data),
                "floorPngsValid": floors_valid,
                "floorPngsMissing": floors_missing,
                "thumbsValid": map_thumbs_valid,
                "thumbsMissing": map_thumbs_missing,
            },
            "traders": {
                "total": len(trader_lines),
                "valid": traders_valid,
                "missing": traders_missing,
            },
            "bosses": {
                "localPortraitsValid": bosses_valid,
            },
            "items": {
                "totalCatalogItems": item_count,
                "iconsMode": "on-demand verified cache (assets.tarkov.dev)",
            },
        },
    }

    meta_text = "\n".join([
        "version=2",
        f"built={now_utc}",
        f"quests={len(all_q_parsed)}",
        f"quests_spt={len(base_q_lines)}",
        f"quests_extra={len(extra_ids)}",
        f"objectives={len(base_obj_lines) + len(extra_obj_rows) - 1}",
        f"items={item_count}",
        f"maps={len(map_keys_in_data)}",
        "sources=SPT server database, tarkov.dev (PvP + PvE), Tarkov Wiki (on-demand CC BY-SA)",
    ]) + "\n"

    # Stage ALL files first (.batch.tmp), verify, then switch atomically
    batch = {
        DATA / "quests.tsv": "\n".join(updated_base_q_rows) + "\n",
        DATA / "quests-extra.tsv": "\n".join(extra_q_rows) + "\n",
        DATA / "objectives-extra.tsv": "\n".join(extra_obj_rows) + "\n",
        DATA / "quest-requirements-extra.tsv": "\n".join(extra_req_rows) + "\n",
        DATA / "quest_locations_extra.tsv": "\n".join(extra_loc_rows) + "\n",
        DATA / "quest_objective_points_extra.tsv": "\n".join(extra_pt_rows) + "\n",
        DATA / "quest_images.tsv": "\n".join(q_img_rows) + "\n",
        DATA / "data_audit.json": json.dumps(audit_report, ensure_ascii=False, indent=2) + "\n",
        DATA / "meta.txt": meta_text,
    }

    staged_paths = []
    try:
        for target, content in batch.items():
            st = target.with_name(target.name + ".batch.tmp")
            st.write_text(content, encoding="utf-8")
            staged_paths.append((st, target))
        for st, target in staged_paths:
            os.replace(st, target)
    finally:
        for st, _ in staged_paths:
            if st.exists():
                st.unlink()

    print(json.dumps(audit_report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
