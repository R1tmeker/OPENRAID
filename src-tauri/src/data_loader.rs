use crate::models::*;
use std::collections::{HashMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};

pub fn clean_windows_path(p: PathBuf) -> PathBuf {
    let s = p.to_string_lossy();
    if let Some(stripped) = s.strip_prefix(r"\\?\") {
        PathBuf::from(stripped)
    } else {
        p
    }
}

pub fn resolve_data_dir_from(
    env_override: Option<PathBuf>,
    exe_path: Option<PathBuf>,
    cwd_path: Option<PathBuf>,
) -> PathBuf {
    let mut candidates = Vec::new();
    if let Some(ov) = env_override {
        if !ov.as_os_str().is_empty() {
            candidates.push(ov);
        }
    }
    // Prioritize executable-relative paths so shortcuts and arbitrary CWDs always find the app's own data/
    if let Some(exe) = exe_path {
        let mut cur = exe.parent().map(|p| p.to_path_buf());
        for _ in 0..5 {
            if let Some(dir) = cur {
                candidates.push(dir.join("data"));
                cur = dir.parent().map(|p| p.to_path_buf());
            } else {
                break;
            }
        }
    }
    if let Some(cwd) = cwd_path {
        candidates.push(cwd.join("data"));
        if let Some(p) = cwd.parent() {
            candidates.push(p.join("data"));
        }
    }
    for c in candidates {
        if c.join("quests.tsv").exists() && c.join("tmap-data.txt").exists() {
            return fs::canonicalize(&c).map(clean_windows_path).unwrap_or(c);
        }
    }
    PathBuf::from("data")
}

pub fn find_data_dir() -> PathBuf {
    resolve_data_dir_from(
        std::env::var_os("OPENRAID_DATA_DIR").map(PathBuf::from),
        std::env::current_exe().ok(),
        std::env::current_dir().ok(),
    )
}

fn read_lines(path: &Path) -> Vec<String> {
    match fs::read_to_string(path) {
        Ok(s) => s
            .lines()
            .map(|l| l.trim_end_matches('\r').to_string())
            .collect(),
        Err(_) => Vec::new(),
    }
}

fn parse_points_space(s: &str) -> Vec<Point2D> {
    let mut pts = Vec::new();
    for tok in s.split_whitespace() {
        let parts: Vec<&str> = tok.split(',').collect();
        if parts.len() == 2 {
            if let (Ok(x), Ok(z)) = (parts[0].parse::<f32>(), parts[1].parse::<f32>()) {
                pts.push(Point2D { x, z });
            }
        }
    }
    pts
}

fn parse_csv(s: &str) -> Vec<String> {
    s.split(',')
        .map(|x| x.trim().to_string())
        .filter(|x| !x.is_empty())
        .collect()
}

pub fn load_data_store() -> DataStore {
    let dir = find_data_dir();
    let mut ds = DataStore::default();
    ds.data_dir = dir.to_string_lossy().to_string();

    // meta.txt
    for line in read_lines(&dir.join("meta.txt")) {
        if let Some((k, v)) = line.split_once('=') {
            ds.meta.insert(k.trim().to_string(), v.trim().to_string());
        }
    }

    // tmap-data.txt
    for line in read_lines(&dir.join("tmap-data.txt")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('|').collect();
        match p[0] {
            "MAP" if p.len() >= 14 => {
                let key = p[1].to_string();
                let info = MapInfo {
                    key: key.clone(),
                    svg: p[2].to_string(),
                    vb_w: p[3].parse().unwrap_or(0.0),
                    vb_h: p[4].parse().unwrap_or(0.0),
                    t0: p[5].parse().unwrap_or(0.0),
                    t1: p[6].parse().unwrap_or(0.0),
                    t2: p[7].parse().unwrap_or(0.0),
                    t3: p[8].parse().unwrap_or(0.0),
                    rotation: p[9].parse().unwrap_or(0.0),
                    b0_x: p[10].parse().unwrap_or(0.0),
                    b0_z: p[11].parse().unwrap_or(0.0),
                    b1_x: p[12].parse().unwrap_or(0.0),
                    b1_z: p[13].parse().unwrap_or(0.0),
                };
                if !ds.map_order.contains(&key) {
                    ds.map_order.push(key.clone());
                }
                ds.maps.insert(key, info);
            }
            "MAPNAME" if p.len() >= 3 => {
                ds.map_names.insert(p[1].to_string(), p[2].to_string());
            }
            "EX" if p.len() >= 6 => {
                let map_key = p[1].to_string();
                let pt = MapPoint {
                    id: String::new(),
                    map_key: map_key.clone(),
                    faction: p[2].to_string(),
                    x: p[3].parse().unwrap_or(0.0),
                    y: 0.0,
                    z: p[4].parse().unwrap_or(0.0),
                    name: p[5].to_string(),
                    requirement: p.get(6).unwrap_or(&"").to_string(),
                };
                ds.extracts.entry(map_key).or_default().push(pt);
            }
            "FLOOR" if p.len() >= 5 => {
                let map_key = p[1].to_string();
                let fl = FloorInfo {
                    map_key: map_key.clone(),
                    view_id: p[2].to_string(),
                    png: p[3].to_string(),
                    label: p[4].to_string(),
                };
                ds.floors.entry(map_key).or_default().push(fl);
            }
            "BOSS" if p.len() >= 6 => {
                let map_key = p[1].to_string();
                let bs = BossSpawn {
                    map_key: map_key.clone(),
                    x: p[2].parse().unwrap_or(0.0),
                    z: p[3].parse().unwrap_or(0.0),
                    names: p[4].to_string(),
                    chance: p[5].to_string(),
                };
                ds.bosses_on_map.entry(map_key).or_default().push(bs);
            }
            "ZONE" if p.len() >= 4 => {
                let map_key = p[1].to_string();
                let qz = QuestZone {
                    map_key: map_key.clone(),
                    name: p[2].to_string(),
                    points: parse_points_space(p[3]),
                };
                ds.zones.entry(map_key).or_default().push(qz);
            }
            "LBL" if p.len() >= 5 => {
                let map_key = p[1].to_string();
                let lbl = MapPoint {
                    id: String::new(),
                    map_key: map_key.clone(),
                    faction: "place".to_string(),
                    x: p[2].parse().unwrap_or(0.0),
                    y: 0.0,
                    z: p[3].parse().unwrap_or(0.0),
                    name: p[4].to_string(),
                    requirement: String::new(),
                };
                ds.places.entry(map_key).or_default().push(lbl);
            }
            _ => {}
        }
    }

    // Auto-detect satellite floors ({mapKey}__sat.png)
    for map_key in ds.map_order.clone() {
        let sat_name = format!("{map_key}__sat.png");
        if dir.join(&sat_name).exists() {
            let list = ds.floors.entry(map_key.clone()).or_default();
            if !list.iter().any(|f| f.view_id == "sat") {
                list.insert(
                    0,
                    FloorInfo {
                        map_key,
                        view_id: "sat".to_string(),
                        png: sat_name,
                        label: "Спутник".to_string(),
                    },
                );
            }
        }
    }

    // map_overlays.tsv
    let mut overlay_extracts: HashMap<String, Vec<MapPoint>> = HashMap::new();
    for line in read_lines(&dir.join("map_overlays.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        match p[0] {
            "SCENE" if p.len() >= 4 => {
                ds.scenes.push(SceneMapping {
                    map_key: p[1].to_string(),
                    name_id: p[2].to_string(),
                    scene_path: p[3].to_string(),
                });
            }
            "FLOOREXT" if p.len() >= 5 => {
                let map_key = p[1].to_string();
                let min_x = p.get(5).and_then(|s| s.parse::<f32>().ok());
                let min_z = p.get(6).and_then(|s| s.parse::<f32>().ok());
                let max_x = p.get(7).and_then(|s| s.parse::<f32>().ok());
                let max_z = p.get(8).and_then(|s| s.parse::<f32>().ok());
                let has_bounds = min_x.is_some() && min_z.is_some() && max_x.is_some() && max_z.is_some();
                let fe = FloorExtent {
                    map_key: map_key.clone(),
                    view_id: p[2].to_string(),
                    min_y: p[3].parse().unwrap_or(-999.0),
                    max_y: p[4].parse().unwrap_or(999.0),
                    has_bounds,
                    min_x: min_x.unwrap_or(0.0),
                    min_z: min_z.unwrap_or(0.0),
                    max_x: max_x.unwrap_or(0.0),
                    max_z: max_z.unwrap_or(0.0),
                    hint: p.get(9).unwrap_or(&"").to_string(),
                };
                ds.floor_extents.entry(map_key).or_default().push(fe);
            }
            "EXTRACT" if p.len() >= 8 => {
                let map_key = p[1].to_string();
                let pt = MapPoint {
                    id: p[2].to_string(),
                    map_key: map_key.clone(),
                    faction: p[3].to_string(),
                    x: p[4].parse().unwrap_or(0.0),
                    y: p[5].parse().unwrap_or(0.0),
                    z: p[6].parse().unwrap_or(0.0),
                    name: p[7].to_string(),
                    requirement: p.get(8).unwrap_or(&"").to_string(),
                };
                overlay_extracts.entry(map_key).or_default().push(pt);
            }
            "TRANSIT" if p.len() >= 7 => {
                let map_key = p[1].to_string();
                let tr = MapTransit {
                    map_key: map_key.clone(),
                    target_map_key: p[2].to_string(),
                    x: p[3].parse().unwrap_or(0.0),
                    y: p[4].parse().unwrap_or(0.0),
                    z: p[5].parse().unwrap_or(0.0),
                    name: p[6].to_string(),
                    conditions: p.get(7).unwrap_or(&"").to_string(),
                };
                ds.transits.entry(map_key).or_default().push(tr);
            }
            "LOCK" if p.len() >= 10 => {
                let map_key = p[1].to_string();
                let lk = MapLock {
                    map_key: map_key.clone(),
                    lock_type: p[2].to_string(),
                    key_id: p[3].to_string(),
                    key_name: p[4].to_string(),
                    key_short: p[5].to_string(),
                    needs_power: p[6] == "1",
                    x: p[7].parse().unwrap_or(0.0),
                    y: p[8].parse().unwrap_or(0.0),
                    z: p[9].parse().unwrap_or(0.0),
                };
                ds.locks.entry(map_key).or_default().push(lk);
            }
            "SWITCH" if p.len() >= 7 => {
                let map_key = p[1].to_string();
                let sw = MapSwitch {
                    map_key: map_key.clone(),
                    id: p[2].to_string(),
                    x: p[3].parse().unwrap_or(0.0),
                    y: p[4].parse().unwrap_or(0.0),
                    z: p[5].parse().unwrap_or(0.0),
                    name: p[6].to_string(),
                };
                ds.switches.entry(map_key).or_default().push(sw);
            }
            "HAZARD" if p.len() >= 7 => {
                let map_key = p[1].to_string();
                let hz = MapHazard {
                    map_key: map_key.clone(),
                    hazard_type: p[2].to_string(),
                    x: p[3].parse().unwrap_or(0.0),
                    y: p[4].parse().unwrap_or(0.0),
                    z: p[5].parse().unwrap_or(0.0),
                    name: p[6].to_string(),
                    outline: p.get(7).map(|s| parse_points_space(s)).unwrap_or_default(),
                };
                ds.hazards.entry(map_key).or_default().push(hz);
            }
            _ => {}
        }
    }
    for (mk, pts) in overlay_extracts {
        if !pts.is_empty() {
            ds.extracts.insert(mk, pts);
        }
    }

    // Only the independently reviewed map annotations may supply mapped
    // routes. Legacy generated proximity links set the same flag for any
    // neighbor of a 'passage' node; they are not checked links.
    for (line, annotated) in read_lines(&dir.join("nav_graph.tsv"))
        .into_iter()
        .map(|line| (line, false))
        .chain(
            read_lines(&dir.join("nav-pilot-customs.tsv"))
                .into_iter()
                .map(|line| (line, true)),
        )
    {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        match p[0] {
            "NODE" if p.len() >= 8 => {
                let map_key = p[1].to_string();
                let n = NavNode {
                    map_key: map_key.clone(),
                    id: p[2].to_string(),
                    node_type: p[3].to_string(),
                    x: p[4].parse().unwrap_or(0.0),
                    y: p[5].parse().unwrap_or(0.0),
                    z: p[6].parse().unwrap_or(0.0),
                    label: p[7].to_string(),
                    key_id: p.get(8).unwrap_or(&"").to_string(),
                    needs_power: p.get(9).map(|&v| v == "1").unwrap_or(false),
                };
                ds.nav_nodes.entry(map_key).or_default().push(n);
            }
            "EDGE" if p.len() >= 6 => {
                let map_key = p[1].to_string();
                let e = NavEdge {
                    map_key: map_key.clone(),
                    id_a: p[2].to_string(),
                    id_b: p[3].to_string(),
                    dist: p[4].parse().unwrap_or(0.0),
                    verified: annotated && p[5] == "1",
                    key_id: p.get(6).unwrap_or(&"").to_string(),
                    needs_power: p.get(7).map(|&v| v == "1").unwrap_or(false),
                };
                ds.nav_edges.entry(map_key).or_default().push(e);
            }
            _ => {}
        }
    }

    // quest_wiki.tsv
    let mut wiki_map: HashMap<String, String> = HashMap::new();
    for line in read_lines(&dir.join("quest_wiki.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 2 {
            wiki_map.insert(p[0].to_string(), p[1].to_string());
        }
    }

    // quest_requirements.tsv
    let mut req_map: HashMap<String, QuestRequirement> = HashMap::new();
    for line in read_lines(&dir.join("quest_requirements.tsv")).into_iter().chain(read_lines(&dir.join("quest-requirements-extra.tsv"))) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 10 {
            continue;
        }
        let qid = p[0].to_string();
        let mut prereqs = Vec::new();
        for tok in p[6].split(';').filter(|s| !s.is_empty()) {
            let parts: Vec<&str> = tok.split(':').collect();
            if !parts.is_empty() {
                let statuses = parts
                    .get(1)
                    .map(|s| {
                        s.split(',')
                            .filter_map(|n| n.trim().parse::<i32>().ok())
                            .collect()
                    })
                    .unwrap_or_else(|| vec![4]);
                let delay = parts.get(2).and_then(|s| s.parse::<i32>().ok()).unwrap_or(0);
                prereqs.push(QuestPrereq {
                    quest_id: parts[0].to_string(),
                    statuses,
                    delay_seconds: delay,
                });
            }
        }
        let mut trader_reqs = Vec::new();
        for tok in p[7].split(';').filter(|s| !s.is_empty()) {
            let parts: Vec<&str> = tok.split(':').collect();
            if parts.len() >= 4 {
                trader_reqs.push(TraderReq {
                    trader: parts[0].to_string(),
                    kind: parts[1].to_string(),
                    op: parts[2].to_string(),
                    value: parts[3].parse().unwrap_or(0.0),
                });
            }
        }
        let fail_quests: Vec<String> = p[8]
            .split(';')
            .map(|s| s.trim().to_string())
            .filter(|s| !s.is_empty())
            .collect();
        let wiki_url = p.get(10).unwrap_or(&"").to_string();
        if !wiki_url.is_empty() {
            wiki_map.entry(qid.clone()).or_insert_with(|| wiki_url.clone());
        }
        req_map.insert(
            qid.clone(),
            QuestRequirement {
                quest_id: qid,
                min_level: p[1].parse().unwrap_or(0),
                faction: p[2].to_string(),
                modes: p[3].to_string(),
                kappa_req: p[4] == "1",
                lightkeeper_req: p[5] == "1",
                prereqs,
                trader_reqs,
                fail_quests,
                other_uncertain: p[9].to_string(),
                wiki_url,
            },
        );
    }

    // quest_locations.tsv + quest_locations_extra.tsv
    let mut loc_map: HashMap<(String, String), Vec<QuestLocationPoint>> = HashMap::new();
    for line in read_lines(&dir.join("quest_locations.tsv"))
        .into_iter()
        .chain(read_lines(&dir.join("quest_locations_extra.tsv")))
    {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 11 {
            continue;
        }
        let lp = QuestLocationPoint {
            quest_id: p[0].to_string(),
            objective_id: p[1].to_string(),
            map_key: p[2].to_string(),
            zone_id: p[3].to_string(),
            point_kind: p[4].to_string(),
            is_alternative: p[5] == "1",
            x: p[6].parse().unwrap_or(0.0),
            y: p[7].parse().unwrap_or(0.0),
            z: p[8].parse().unwrap_or(0.0),
            top: p[9].parse().unwrap_or(0.0),
            bottom: p[10].parse().unwrap_or(0.0),
            outline: p.get(11).map(|s| parse_points_space(s)).unwrap_or_default(),
        };
        loc_map
            .entry((lp.quest_id.clone(), lp.objective_id.clone()))
            .or_default()
            .push(lp);
    }

    // objectives.tsv
    let mut obj_map: HashMap<String, Vec<QuestObjective>> = HashMap::new();
    for line in read_lines(&dir.join("objectives.tsv")).into_iter().chain(read_lines(&dir.join("objectives-extra.tsv"))) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 3 {
            continue;
        }
        let qid = p[0].to_string();
        let oid = p.get(3).unwrap_or(&"").to_string();
        let locs = loc_map.remove(&(qid.clone(), oid.clone())).unwrap_or_default();
        let obj = QuestObjective {
            id: oid,
            text: p[1].to_string(),
            count: p[2].parse().unwrap_or(1),
            kind: p.get(4).unwrap_or(&"other").to_string(),
            found_in_raid: p.get(5).map(|&v| v == "1").unwrap_or(false),
            optional: p.get(6).map(|&v| v == "1").unwrap_or(false),
            map_keys: p.get(7).map(|s| parse_csv(s)).unwrap_or_default(),
            required_key_ids: p.get(8).map(|s| parse_csv(s)).unwrap_or_default(),
            action_item_ids: p.get(9).map(|s| parse_csv(s)).unwrap_or_default(),
            plant_time: p.get(10).and_then(|s| s.parse().ok()).unwrap_or(0),
            modes: p.get(11).unwrap_or(&"all").to_string(),
            locations: locs,
        };
        obj_map.entry(qid).or_default().push(obj);
    }

    // quests.tsv + quests-extra.tsv
    let mut seen_quest_ids: HashSet<String> = HashSet::new();
    for line in read_lines(&dir.join("quests.tsv")).into_iter().chain(read_lines(&dir.join("quests-extra.tsv"))) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 8 {
            ds.warnings.push(format!("Пропущена неполная строка квеста: {}", p.first().unwrap_or(&"?")));
            continue;
        }
        let id = p[0].trim().to_string();
        if id.is_empty() {
            continue;
        }
        if !seen_quest_ids.insert(id.clone()) {
            ds.warnings.push(format!("Дублирующийся ID квеста пропущен: {id}"));
            continue;
        }
        let mut items = Vec::new();
        if let Some(raw_items) = p.get(8) {
            for tok in raw_items.split(',').filter(|s| !s.is_empty()) {
                if let Some((iid, cnt)) = tok.split_once(':') {
                    items.push(QuestItemRef {
                        item_id: iid.trim().to_string(),
                        count: cnt.trim().parse().unwrap_or(1),
                    });
                }
            }
        }
        let source = p.get(9).map(|s| s.trim().to_string()).filter(|s| !s.is_empty()).unwrap_or_else(|| "spt".to_string());
        let req = req_map.remove(&id);
        let is_kappa = req.as_ref().map(|r| r.kappa_req).unwrap_or(false);
        let is_partial = source.starts_with("tarkov.dev")
            || req
                .as_ref()
                .map(|r| !r.other_uncertain.is_empty())
                .unwrap_or(false);
        let wiki_url = wiki_map
            .get(&id)
            .cloned()
            .or_else(|| req.as_ref().map(|r| r.wiki_url.clone()))
            .unwrap_or_default();
        let objectives = obj_map.remove(&id).unwrap_or_default();
        let raw_name = p[1].trim();
        let safe_name = if raw_name.is_empty() || raw_name == format!("{id} name") {
            format!("Задание {id} [без перевода]")
        } else {
            raw_name.to_string()
        };
        let raw_trader = p[2].trim();
        let safe_trader = if raw_trader.is_empty() {
            "Неизвестно".to_string()
        } else {
            raw_trader.to_string()
        };
        let raw_map_key = p[3].trim();
        let safe_map_key = if raw_map_key.is_empty() { "unknown".to_string() } else { raw_map_key.to_string() };
        let raw_map_name = p[4].trim();
        let safe_map_name = if raw_map_name.is_empty() {
            "Локация уточняется".to_string()
        } else {
            raw_map_name.to_string()
        };
        ds.quests.push(Quest {
            id,
            name: safe_name,
            trader: safe_trader,
            map_key: safe_map_key,
            map_name: safe_map_name,
            level: p[5].parse().unwrap_or(0),
            quest_type: p[6].to_string(),
            description: p[7].to_string(),
            items,
            objectives,
            requirements: req,
            wiki_url,
            is_kappa,
            source,
            is_partial,
        });
    }

    // quest_objective_points.tsv + quest_objective_points_extra.tsv
    for line in read_lines(&dir.join("quest_objective_points.tsv"))
        .into_iter()
        .chain(read_lines(&dir.join("quest_objective_points_extra.tsv")))
    {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 8 {
            continue;
        }
        ds.objective_points.push(QuestObjectivePoint {
            quest_id: p[0].to_string(),
            map_key: p[1].to_string(),
            objective_id: p[2].to_string(),
            x: p[3].parse().unwrap_or(0.0),
            z: p[4].parse().unwrap_or(0.0),
            optional: p[5] == "1",
            kind: p[6].to_string(),
            text: p[7].to_string(),
        });
    }

    // quest_keys.tsv
    for line in read_lines(&dir.join("quest_keys.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 5 {
            continue;
        }
        ds.quest_keys.push(QuestKeyReq {
            quest_id: p[0].to_string(),
            objective_id: p[1].to_string(),
            map_key: p[2].to_string(),
            alt_group: p[3].to_string(),
            key_item_id: p[4].to_string(),
        });
    }

    // items.tsv
    for line in read_lines(&dir.join("items.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 5 {
            continue;
        }
        let id = p[0].to_string();
        let item = Item {
            id: id.clone(),
            name: p[1].to_string(),
            short_name: p[2].to_string(),
            price: p[3].parse().unwrap_or(0),
            kappa: p[4] == "1",
            quest_ids: p.get(5).map(|s| parse_csv(s)).unwrap_or_default(),
        };
        ds.items.insert(id, item);
    }

    // item_parents.tsv
    for line in read_lines(&dir.join("item_parents.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 2 {
            ds.item_parents.insert(p[0].to_string(), p[1].to_string());
        }
    }

    // item_props.tsv
    for line in read_lines(&dir.join("item_props.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 12 {
            continue;
        }
        let id = p[0].to_string();
        ds.item_props.insert(
            id.clone(),
            ItemProps {
                id,
                width: p[1].parse().unwrap_or(1),
                height: p[2].parse().unwrap_or(1),
                grid_cells: p[3].parse().unwrap_or(1),
                armor_class: p[4].parse().unwrap_or(0),
                max_usage: p[5].parse().unwrap_or(0),
                caliber: p[6].to_string(),
                penetration: p[7].parse().unwrap_or(0),
                damage: p[8].parse().unwrap_or(0),
                hp_resource: p[9].parse().unwrap_or(0),
                energy: p[10].parse().unwrap_or(0.0),
                hydration: p[11].parse().unwrap_or(0.0),
            },
        );
    }

    // item_weights.tsv
    for line in read_lines(&dir.join("item_weights.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 2 {
            if let Ok(w) = p[1].parse::<f64>() {
                ds.item_weights.insert(p[0].to_string(), w);
            }
        }
    }

    // kappa.tsv
    for line in read_lines(&dir.join("kappa.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 5 {
            ds.kappa_items.push(KappaItem {
                id: p[0].to_string(),
                name: p[1].to_string(),
                short_name: p[2].to_string(),
                count: p[3].parse().unwrap_or(1),
                order: p[4].parse().unwrap_or(0),
            });
        }
    }
    ds.kappa_items.sort_by_key(|k| k.order);

    // bosses.tsv
    for line in read_lines(&dir.join("bosses.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 4 {
            ds.bosses.push(BossInfo {
                name: p[0].to_string(),
                hp: p[1].parse().unwrap_or(0),
                maps: p[2].to_string(),
                chance: p[3].parse().unwrap_or(0),
                image: p.get(4).unwrap_or(&"").to_string(),
            });
        }
    }

    // traders.tsv
    for line in read_lines(&dir.join("traders.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 2 {
            ds.traders.insert(p[0].to_string(), p[1].to_string());
        }
    }

    // weapon_specs.tsv
    for line in read_lines(&dir.join("weapon_specs.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 6 {
            continue;
        }
        let mut stats = Vec::new();
        for tok in p[3].split(';').filter(|s| !s.is_empty()) {
            let sp: Vec<&str> = tok.split('|').collect();
            if sp.len() >= 3 {
                stats.push(WeaponStatReq {
                    stat: sp[0].to_string(),
                    op: sp[1].to_string(),
                    value: sp[2].parse().unwrap_or(0.0),
                });
            }
        }
        ds.weapon_specs.push(WeaponSpec {
            quest_id: p[0].to_string(),
            weapon_id: p[1].to_string(),
            objective: p[2].to_string(),
            stats,
            parts: parse_csv(p[4]),
            categories: parse_csv(p[5]),
        });
    }

    // weapon_slots.tsv
    for line in read_lines(&dir.join("weapon_slots.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 4 {
            continue;
        }
        let owner = p[0].to_string();
        let slot = WeaponSlot {
            owner: owner.clone(),
            name: p[1].to_string(),
            required: p[2] == "1",
            allowed: parse_csv(p[3]),
        };
        ds.weapon_slots.entry(owner).or_default().push(slot);
    }

    // weapon_conflicts.tsv
    for line in read_lines(&dir.join("weapon_conflicts.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 2 {
            ds.weapon_conflicts.insert(p[0].to_string(), parse_csv(p[1]));
        }
    }

    // weapon_presets.tsv
    for line in read_lines(&dir.join("weapon_presets.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 4 {
            ds.weapon_presets
                .entry(p[0].to_string())
                .or_default()
                .push(WeaponPresetPart {
                    slot_path: p[2].to_string(),
                    item_id: p[3].to_string(),
                });
        }
    }

    // quest_images.tsv
    for line in read_lines(&dir.join("quest_images.tsv")) {
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() >= 3 {
            let remote = p[2].trim();
            if !remote.is_empty() && remote.starts_with("https://assets.tarkov.dev/") {
                ds.quest_images.insert(p[0].trim().to_string(), remote.to_string());
            }
        }
    }

    // data_audit.json
    if let Ok(audit_txt) = fs::read_to_string(dir.join("data_audit.json")) {
        ds.data_audit = serde_json::from_str(&audit_txt).ok();
    }

    // Deduplicate map_order
    let mut seen = HashSet::new();
    ds.map_order.retain(|k| seen.insert(k.clone()));

    ds
}

#[cfg(test)]
mod coverage_tests {
    use super::*;

    #[test]
    fn additional_quests_pvp_and_pve_load_without_duplicates() {
        let data = load_data_store();
        let extra_pvp = data
            .quests
            .iter()
            .find(|q| q.id == "66058cc72cee99303f1ba069")
            .expect("extra pvp quest");
        assert_eq!(extra_pvp.requirements.as_ref().unwrap().modes, "pvp");
        assert!(extra_pvp.is_partial);

        let extra_pve = data
            .quests
            .iter()
            .find(|q| q.id == "6834145ebc1f443d7603c8a7")
            .expect("extra pve quest");
        assert_eq!(extra_pve.requirements.as_ref().unwrap().modes, "pve");
        assert!(!extra_pve.objectives.is_empty());

        let ids: HashSet<_> = data.quests.iter().map(|q| q.id.as_str()).collect();
        assert_eq!(ids.len(), data.quests.len());
        assert_eq!(data.quests.len(), 598);
        assert!(data.quests.iter().any(|q| q.map_key == "multi"));
        assert!(data.quests.iter().any(|q| q.map_key == "offraid"));
        assert!(data.quest_images.len() >= 500);
    }

    #[test]
    fn resolves_data_dir_independently_of_working_directory() {
        let actual_data = find_data_dir();
        assert!(actual_data.join("quests.tsv").exists());
        let project_root = actual_data.parent().expect("project root");
        let fake_exe = project_root.join("bin").join("OpenRaid.exe");
        let unrelated_cwd = std::env::temp_dir();
        let resolved = resolve_data_dir_from(None, Some(fake_exe), Some(unrelated_cwd));
        assert_eq!(resolved, actual_data);
    }
}
