use crate::models::*;
use crate::state_store;
use notify::{Event, EventKind, RecommendedWatcher, RecursiveMode, Watcher};
use regex::Regex;
use serde::{Deserialize, Serialize};
use std::collections::{BinaryHeap, HashMap, HashSet};
use std::cmp::Ordering;
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};
use std::time::{Duration, SystemTime};
use tauri::{AppHandle, Emitter};

// ============================================================================
// Screenshot Tracker
// ============================================================================

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ScreenshotPositionEvent {
    pub x: f32,
    pub y: f32,
    pub z: f32,
    pub dir_x: Option<f32>,
    pub dir_z: Option<f32>,
    pub file_name: String,
}

pub fn default_screenshot_folder() -> String {
    let docs = dirs::document_dir().unwrap_or_else(|| PathBuf::from("."));
    docs.join("Escape from Tarkov")
        .join("Screenshots")
        .to_string_lossy()
        .to_string()
}

pub fn parse_screenshot_filename(filename: &str) -> Option<ScreenshotPositionEvent> {
    let path = Path::new(filename);
    let ext = path.extension()?.to_str()?.to_lowercase();
    if ext != "png" && ext != "jpg" && ext != "jpeg" {
        return None;
    }
    let name = path.file_name()?.to_str()?;
    let coord_re = Regex::new(
        r"(?i)^\d{4}-\d{2}-\d{2}(?:\[\d{2}-\d{2}(?:-\d{2})?\]|_\d{2}-\d{2}-\d{2})_\s*(?P<x>-?\d+(?:\.\d+)?)\s*,\s*(?P<y>-?\d+(?:\.\d+)?)\s*,\s*(?P<z>-?\d+(?:\.\d+)?)_"
    ).ok()?;
    let cap = coord_re.captures(name)?;
    let x: f32 = cap.name("x")?.as_str().parse().ok()?;
    let y: f32 = cap.name("y")?.as_str().parse().ok()?;
    let z: f32 = cap.name("z")?.as_str().parse().ok()?;
    if !x.is_finite() || !y.is_finite() || !z.is_finite() {
        return None;
    }

    let mut dir_x = None;
    let mut dir_z = None;
    let first_end = cap.get(0)?.end();
    if first_end > 0 {
        let rot_re = Regex::new(
            r"(?i)^_\s*(?P<qx>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)\s*,\s*(?P<qy>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)\s*,\s*(?P<qz>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)\s*,\s*(?P<qw>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)_"
        ).ok()?;
        if let Some(rcap) = rot_re.captures(&name[first_end - 1..]) {
            if let (Ok(mut qx), Ok(mut qy), Ok(mut qz), Ok(mut qw)) = (
                rcap.name("qx").unwrap().as_str().parse::<f64>(),
                rcap.name("qy").unwrap().as_str().parse::<f64>(),
                rcap.name("qz").unwrap().as_str().parse::<f64>(),
                rcap.name("qw").unwrap().as_str().parse::<f64>(),
            ) {
                let mag = (qx * qx + qy * qy + qz * qz + qw * qw).sqrt();
                if mag.is_finite() && (0.9..=1.1).contains(&mag) {
                    qx /= mag;
                    qy /= mag;
                    qz /= mag;
                    qw /= mag;
                    let dx = 2.0 * (qx * qz + qw * qy);
                    let dz = 1.0 - 2.0 * (qx * qx + qy * qy);
                    let h = (dx * dx + dz * dz).sqrt();
                    if h >= 0.05 {
                        dir_x = Some((dx / h) as f32);
                        dir_z = Some((dz / h) as f32);
                    }
                }
            }
        }
    }

    Some(ScreenshotPositionEvent {
        x,
        y,
        z,
        dir_x,
        dir_z,
        file_name: name.to_string(),
    })
}

pub fn find_latest_screenshot(folder: &str) -> Option<ScreenshotPositionEvent> {
    let dir = Path::new(folder);
    if !dir.is_dir() {
        return None;
    }
    let mut best: Option<(SystemTime, ScreenshotPositionEvent)> = None;
    if let Ok(entries) = fs::read_dir(dir) {
        for entry in entries.flatten() {
            let p = entry.path();
            if let Some(ev) = p.to_str().and_then(parse_screenshot_filename) {
                let mtime = entry
                    .metadata()
                    .and_then(|m| m.modified())
                    .unwrap_or(SystemTime::UNIX_EPOCH);
                if best.as_ref().map(|(t, _)| mtime > *t).unwrap_or(true) {
                    best = Some((mtime, ev));
                }
            }
        }
    }
    best.map(|(_, ev)| ev)
}

pub struct ScreenshotWatcherHandle {
    watcher: Mutex<Option<RecommendedWatcher>>,
}

impl ScreenshotWatcherHandle {
    pub fn new() -> Self {
        Self {
            watcher: Mutex::new(None),
        }
    }

    pub fn start(&self, folder: &str, app: AppHandle) {
        self.stop();
        let path = PathBuf::from(folder);
        if !path.is_dir() {
            return;
        }
        let last_ev = Arc::new(Mutex::new((String::new(), SystemTime::UNIX_EPOCH)));
        let last_ev_cb = Arc::clone(&last_ev);
        let res = notify::recommended_watcher(move |res: notify::Result<Event>| {
            let Ok(event) = res else { return };
            if !matches!(event.kind, EventKind::Create(_) | EventKind::Modify(_)) {
                return;
            }
            for p in event.paths {
                let Some(s) = p.to_str() else { continue };
                let Some(parsed) = parse_screenshot_filename(s) else { continue };
                let now = SystemTime::now();
                let mut guard = last_ev_cb.lock().unwrap();
                let too_soon = guard.0.eq_ignore_ascii_case(s)
                    && now.duration_since(guard.1).unwrap_or(Duration::from_secs(10))
                        < Duration::from_secs(2);
                if too_soon {
                    continue;
                }
                *guard = (s.to_string(), now);
                drop(guard);
                let _ = app.emit("screenshot-position", parsed);
            }
        });
        if let Ok(mut w) = res {
            if w.watch(&path, RecursiveMode::NonRecursive).is_ok() {
                *self.watcher.lock().unwrap() = Some(w);
            }
        }
    }

    pub fn stop(&self) {
        *self.watcher.lock().unwrap() = None;
    }
}

// ============================================================================
// Flea Prices (tarkov.dev)
// ============================================================================

pub async fn fetch_flea_prices(mode: &str) -> Result<FleaPricesPayload, String> {
    if mode != "regular" && mode != "pve" {
        return Err("Unknown mode".into());
    }
    let url = format!("https://json.tarkov.dev/{}/items", mode);
    let client = reqwest::Client::builder()
        .user_agent("OpenRaid/2.0")
        .timeout(Duration::from_secs(30))
        .build()
        .map_err(|e| e.to_string())?;
    let val: serde_json::Value = client
        .get(&url)
        .send()
        .await
        .map_err(|e| e.to_string())?
        .json()
        .await
        .map_err(|e| e.to_string())?;

    let all = val
        .get("data")
        .and_then(|d| d.get("items"))
        .and_then(|i| i.as_object())
        .ok_or_else(|| "Неполный ответ источника цен.".to_string())?;

    let mut payload = FleaPricesPayload {
        mode: mode.to_string(),
        fetched_utc: chrono::Utc::now().to_rfc3339(),
        has_slot_data: true,
        items: HashMap::new(),
    };

    for (id, item) in all {
        if id.len() != 24 {
            continue;
        }
        let Some(obj) = item.as_object() else { continue };
        let mut banned = false;
        let mut simple = false;
        let mut variable = false;
        if let Some(types) = obj.get("types").and_then(|t| t.as_array()) {
            for t in types {
                if let Some(kind) = t.as_str() {
                    if kind.eq_ignore_ascii_case("noFlea") {
                        banned = true;
                    }
                    if matches!(kind, "barter" | "keys" | "meds" | "provisions" | "injectors") {
                        simple = true;
                    }
                    if matches!(kind, "gun" | "preset" | "wearable" | "container" | "mods") {
                        variable = true;
                    }
                }
            }
        }
        if banned {
            continue;
        }
        let last = obj.get("lastLowPrice").and_then(|v| v.as_i64()).unwrap_or(0);
        let avg = obj.get("avg24hPrice").and_then(|v| v.as_i64()).unwrap_or(0);
        if last <= 0 && avg <= 0 {
            continue;
        }
        let width = obj.get("width").and_then(|v| v.as_i64()).unwrap_or(1).clamp(1, 100) as i32;
        let height = obj.get("height").and_then(|v| v.as_i64()).unwrap_or(1).clamp(1, 100) as i32;
        let updated = obj.get("updated").and_then(|v| v.as_str()).unwrap_or("").to_string();
        payload.items.insert(
            id.clone(),
            FleaPrice {
                last: last.max(0),
                average: avg.max(0),
                width,
                height,
                slot_estimate: simple && !variable,
                updated,
            },
        );
    }

    if payload.items.len() < 100 {
        return Err("Источник вернул слишком мало цен.".into());
    }
    let _ = state_store::save_flea_cache(mode, &payload);
    Ok(payload)
}

// ============================================================================
// Log Sync & Recent Map Detection
// ============================================================================

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LogSyncResult {
    pub files_scanned: usize,
    pub push_files_scanned: usize,
    pub updated_quests: Vec<(String, i32)>,
    pub inferred_completed: Vec<String>,
    pub detected_map: Option<String>,
}

pub fn sync_eft_logs(logs_path: &str, ds: &DataStore) -> Result<LogSyncResult, String> {
    let dir = if logs_path.trim().is_empty() {
        find_default_eft_logs().ok_or_else(|| "Папка логов EFT не найдена. Укажите путь в Настройках.".to_string())?
    } else {
        PathBuf::from(logs_path)
    };
    if !dir.is_dir() {
        return Err("Указанная папка логов не существует.".into());
    }

    let mut all_files: Vec<(SystemTime, PathBuf)> = Vec::new();
    collect_logs(&dir, &mut all_files, 0);

    // 1) Scan ALL push-notifications logs across the entire wipe/history (they are small JSON logs),
    //    sorted chronologically by folder/file path (log_YYYY.MM.DD_HH-MM-SS) and mtime.
    let mut push_files: Vec<(SystemTime, PathBuf)> = all_files
        .iter()
        .filter(|(_, p)| {
            let name = p.file_name().and_then(|n| n.to_str()).unwrap_or("").to_lowercase();
            name.contains("push-notifications") || name.contains("notifications")
        })
        .cloned()
        .collect();
    push_files.sort_by(|a, b| a.1.cmp(&b.1).then_with(|| a.0.cmp(&b.0)));

    // 2) For heavy logs (application, backend, output), only scan the last 3 days (max 60 files)
    //    for recent map detection and any non-push quest events.
    let now = SystemTime::now();
    let mut recent_files: Vec<(SystemTime, PathBuf)> = all_files
        .into_iter()
        .filter(|(t, p)| {
            let name = p.file_name().and_then(|n| n.to_str()).unwrap_or("").to_lowercase();
            if name.contains("push-notifications") || name.contains("notifications") {
                return false;
            }
            now.duration_since(*t)
                .map(|d| d <= Duration::from_secs(3 * 86400))
                .unwrap_or(false)
        })
        .collect();
    recent_files.sort_by_key(|(t, _)| *t);
    if recent_files.len() > 60 {
        let start = recent_files.len() - 60;
        recent_files = recent_files.split_off(start);
    }

    let quest_ids: HashSet<&str> = ds.quests.iter().map(|q| q.id.as_str()).collect();
    let hex_re = Regex::new(r"[0-9a-fA-F]{24}").unwrap();
    let mut updates: HashMap<String, i32> = HashMap::new();

    // Scan push-notifications first (chronological full history)
    for (_, p) in &push_files {
        let Ok(text) = fs::read_to_string(p) else { continue };
        let mut recent_lines: Vec<String> = Vec::with_capacity(6);
        for line in text.lines() {
            let lower = line.to_lowercase();
            if hex_re.is_match(line) {
                let ctx_hit = recent_lines.iter().any(|l| l.contains("quest started") || l.contains("\"type\": 10"));
                let status = if lower.contains("templateid") && lower.contains("successmessagetext") {
                    Some(2)
                } else if lower.contains("templateid") && lower.contains("startedmessagetext") {
                    Some(1)
                } else if lower.contains("templateid") && lower.contains("description") && ctx_hit {
                    Some(1)
                } else if lower.contains("templateid") && lower.contains("failmessagetext") {
                    Some(0)
                } else if lower.contains("availableforfinish") {
                    Some(3)
                } else if lower.contains("quest") && (lower.contains("complete") || lower.contains("success") || lower.contains("finish")) {
                    Some(2)
                } else if lower.contains("quest") && (lower.contains("accept") || lower.contains("start")) {
                    Some(1)
                } else if lower.contains("quest") && lower.contains("fail") {
                    Some(0)
                } else {
                    None
                };
                if let Some(st) = status {
                    for m in hex_re.find_iter(line) {
                        let id = m.as_str();
                        if quest_ids.contains(id) {
                            updates.insert(id.to_string(), st);
                        }
                    }
                }
            }
            if recent_lines.len() >= 5 {
                recent_lines.remove(0);
            }
            recent_lines.push(lower);
        }
    }

    // Scan recent non-push logs (skipping Unity quest-db load warnings)
    for (_, p) in &recent_files {
        let Ok(text) = fs::read_to_string(p) else { continue };
        let mut prev_lower = String::new();
        for line in text.lines() {
            let lower = line.to_lowercase();
            if !hex_re.is_match(line) || lower.contains("can't find condition for target") {
                prev_lower = lower;
                continue;
            }
            let status = if lower.contains("templateid") && lower.contains("successmessagetext") {
                Some(2)
            } else if lower.contains("templateid") && lower.contains("description") && prev_lower.contains("quest started") {
                Some(1)
            } else if lower.contains("templateid") && lower.contains("failmessagetext") {
                Some(0)
            } else if lower.contains("availableforfinish") {
                Some(3)
            } else if lower.contains("quest") && (lower.contains("complete") || lower.contains("success") || lower.contains("finish")) {
                Some(2)
            } else if lower.contains("quest") && (lower.contains("accept") || lower.contains("start")) {
                Some(1)
            } else if lower.contains("quest") && lower.contains("fail") {
                Some(0)
            } else {
                None
            };
            prev_lower = lower;
            let Some(st) = status else { continue };
            for m in hex_re.find_iter(line) {
                let id = m.as_str();
                if quest_ids.contains(id) {
                    updates.insert(id.to_string(), st);
                }
            }
        }
    }

    // 3) Infer completed prerequisite quests from any active/completed quest found in logs
    let quest_map: HashMap<&str, &Quest> = ds.quests.iter().map(|q| (q.id.as_str(), q)).collect();
    let mut inferred: HashSet<String> = HashSet::new();
    let mut stack: Vec<String> = updates
        .iter()
        .filter(|(_, &st)| st == 1 || st == 2 || st == 3)
        .map(|(id, _)| id.clone())
        .collect();
    let mut visited: HashSet<String> = HashSet::new();
    while let Some(qid) = stack.pop() {
        if !visited.insert(qid.clone()) {
            continue;
        }
        let Some(q) = quest_map.get(qid.as_str()) else { continue };
        let Some(reqs) = &q.requirements else { continue };
        for pre in &reqs.prereqs {
            // Standard completion prerequisite (status 4 in EFT = Success, or empty = completed)
            let needs_done = pre.statuses.is_empty() || pre.statuses.contains(&4);
            if needs_done && quest_ids.contains(pre.quest_id.as_str()) {
                if !updates.contains_key(&pre.quest_id) {
                    inferred.insert(pre.quest_id.clone());
                }
                stack.push(pre.quest_id.clone());
            }
        }
    }

    let detected_map = detect_recent_map_in_files(&recent_files, ds);
    Ok(LogSyncResult {
        files_scanned: push_files.len() + recent_files.len(),
        push_files_scanned: push_files.len(),
        updated_quests: updates.into_iter().collect(),
        inferred_completed: inferred.into_iter().collect(),
        detected_map,
    })
}

fn collect_logs(dir: &Path, out: &mut Vec<(SystemTime, PathBuf)>, depth: usize) {
    if depth > 3 {
        return;
    }
    let Ok(entries) = fs::read_dir(dir) else { return };
    for entry in entries.flatten() {
        let p = entry.path();
        if p.is_dir() {
            collect_logs(&p, out, depth + 1);
        } else if p.extension().and_then(|e| e.to_str()).map(|e| e.eq_ignore_ascii_case("log")).unwrap_or(false) {
            let mt = entry.metadata().and_then(|m| m.modified()).unwrap_or(SystemTime::UNIX_EPOCH);
            out.push((mt, p));
        }
    }
}

pub fn find_default_eft_logs() -> Option<PathBuf> {
    let subpaths = [
        r"Battlestate Games\EFT\Logs",
        r"Games\Escape from Tarkov\Logs",
        r"Games\Escape from Tarkov\build\Logs",
        r"SteamLibrary\steamapps\common\Escape from Tarkov\build\Logs",
        r"Steam\steamapps\common\Escape from Tarkov\build\Logs",
        r"Program Files (x86)\Steam\steamapps\common\Escape from Tarkov\build\Logs",
        r"Program Files\Steam\steamapps\common\Escape from Tarkov\build\Logs",
    ];
    for drive in ['C', 'D', 'E', 'F', 'G', 'H'] {
        for sub in &subpaths {
            let p = PathBuf::from(format!(r"{}:\{}", drive, sub));
            if p.is_dir() {
                return Some(p);
            }
        }
    }
    None
}

fn detect_recent_map_in_files(files: &[(SystemTime, PathBuf)], ds: &DataStore) -> Option<String> {
    let now = SystemTime::now();
    for (mt, p) in files.iter().rev() {
        let name = p.file_name().and_then(|n| n.to_str()).unwrap_or("").to_lowercase();
        if !name.contains("application") {
            continue;
        }
        if now.duration_since(*mt).unwrap_or(Duration::from_secs(999999)) > Duration::from_secs(12 * 3600) {
            continue;
        }
        let Ok(text) = fs::read_to_string(p) else { continue };
        let lines: Vec<&str> = text.lines().collect();
        let start = lines.len().saturating_sub(300);
        for line in lines[start..].iter().rev() {
            let lower = line.to_lowercase();
            for sc in &ds.scenes {
                if (!sc.name_id.is_empty() && lower.contains(&sc.name_id.to_lowercase()))
                    || (!sc.scene_path.is_empty() && lower.contains(&sc.scene_path.to_lowercase()))
                {
                    return Some(sc.map_key.clone());
                }
            }
        }
        break;
    }
    None
}

// ============================================================================
// SPT Profile Import
// ============================================================================

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SptImportPreview {
    pub level: i32,
    pub faction: String,
    pub quest_updates: HashMap<String, i32>,
    pub trader_loyalty: HashMap<String, i32>,
    pub trader_standing: HashMap<String, f64>,
    pub inventory: HashMap<String, i32>,
    pub total_quests_found: usize,
}

pub fn parse_spt_profile(path: &str) -> Result<SptImportPreview, String> {
    let text = fs::read_to_string(path).map_err(|e| format!("Не удалось прочитать файл: {e}"))?;
    let val: serde_json::Value = serde_json::from_str(&text).map_err(|e| format!("Некорректный JSON: {e}"))?;
    let pmc = val
        .pointer("/characters/pmc")
        .ok_or_else(|| "В файле не найден раздел characters.pmc".to_string())?;

    let level = pmc.pointer("/Info/Level").and_then(|v| v.as_i64()).unwrap_or(0) as i32;
    let faction = pmc.pointer("/Info/Side").and_then(|v| v.as_str()).unwrap_or("").to_string();

    let mut quest_updates = HashMap::new();
    if let Some(quests) = pmc.get("Quests").and_then(|v| v.as_array()) {
        for q in quests {
            let Some(qid) = q.get("qid").and_then(|v| v.as_str()) else { continue };
            let st = q.get("status").and_then(|v| v.as_i64()).unwrap_or(0);
            let mapped = match st {
                2 => 1,
                3 => 3,
                4 => 2,
                _ => 0,
            };
            if mapped > 0 {
                quest_updates.insert(qid.to_string(), mapped);
            }
        }
    }

    let trader_id_names: HashMap<&str, &str> = [
        ("54cb50c76803fa8b248b4571", "Прапор"),
        ("54cb57776803fa99248b456e", "Терапевт"),
        ("579dc571d53a0658a154fbec", "Скупщик"),
        ("58330581ace78e27b8b10cee", "Лыжник"),
        ("5935c25fb3acc3127c3d8cd9", "Миротворец"),
        ("5a7c2eca46aef81a7ca2145d", "Механик"),
        ("5ac3b934156ae10c4430e83c", "Барахольщик"),
        ("5c0647fdd443bc2504c2d371", "Егерь"),
        ("638f541a29ffd1183d187f57", "Смотритель"),
        ("656f0f98d80a697f855d34b1", "Водитель БТР"),
        ("6617beeaa9cfa777ca915b7c", "Реф"),
    ]
    .into_iter()
    .collect();

    let mut trader_loyalty = HashMap::new();
    let mut trader_standing = HashMap::new();
    if let Some(traders) = pmc.get("TradersInfo").and_then(|v| v.as_object()) {
        for (tid, info) in traders {
            if let Some(&name) = trader_id_names.get(tid.as_str()) {
                if let Some(ll) = info.get("loyaltyLevel").and_then(|v| v.as_i64()) {
                    trader_loyalty.insert(name.to_string(), ll as i32);
                }
                if let Some(rep) = info.get("standing").and_then(|v| v.as_f64()) {
                    trader_standing.insert(name.to_string(), rep);
                }
            }
        }
    }

    let mut inventory: HashMap<String, i32> = HashMap::new();
    if let Some(items) = pmc.pointer("/Inventory/items").and_then(|v| v.as_array()) {
        for item in items {
            let Some(tpl) = item.get("_tpl").and_then(|v| v.as_str()) else { continue };
            let cnt = item
                .pointer("/upd/StackObjectsCount")
                .and_then(|v| v.as_i64())
                .unwrap_or(1) as i32;
            *inventory.entry(tpl.to_string()).or_insert(0) += cnt.max(1);
        }
    }

    let total_quests_found = quest_updates.len();
    Ok(SptImportPreview {
        level,
        faction,
        quest_updates,
        trader_loyalty,
        trader_standing,
        inventory,
        total_quests_found,
    })
}

// ============================================================================
// Route Planner & Nav Graph Dijkstra
// ============================================================================

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RouteLegResult {
    pub waypoints: Vec<Point2D>,
    pub distance_meters: f64,
    pub used_passage: bool,
    pub warnings: Vec<String>,
    pub is_straight_estimate: bool,
}

#[derive(Copy, Clone, PartialEq)]
struct HeapItem {
    cost: f64,
    idx: usize,
}
impl Eq for HeapItem {}
impl Ord for HeapItem {
    fn cmp(&self, other: &Self) -> Ordering {
        other.cost.partial_cmp(&self.cost).unwrap_or(Ordering::Equal)
    }
}
impl PartialOrd for HeapItem {
    fn partial_cmp(&self, other: &Self) -> Option<Ordering> {
        Some(self.cmp(other))
    }
}

fn point_in_polygon(x: f32, z: f32, poly: &[Point2D]) -> bool {
    if poly.len() < 3 {
        return false;
    }
    let mut inside = false;
    let mut j = poly.len() - 1;
    for i in 0..poly.len() {
        let xi = poly[i].x;
        let zi = poly[i].z;
        let xj = poly[j].x;
        let zj = poly[j].z;
        if ((zi > z) != (zj > z)) && (x < (xj - xi) * (z - zi) / (zj - zi + 1e-6) + xi) {
            inside = !inside;
        }
        j = i;
    }
    inside
}

pub fn find_nav_path(
    ds: &DataStore,
    map_key: &str,
    from: Point2D,
    to: Point2D,
) -> RouteLegResult {
    let dist_straight = (((from.x - to.x) as f64).powi(2) + ((from.z - to.z) as f64).powi(2)).sqrt();
    let nodes = ds.nav_nodes.get(map_key);
    let edges = ds.nav_edges.get(map_key);
    let hazards = ds.hazards.get(map_key);

    let (Some(nodes), Some(edges)) = (nodes, edges) else {
        return RouteLegResult {
            waypoints: vec![from, to],
            distance_meters: dist_straight,
            used_passage: false,
            warnings: vec![],
            is_straight_estimate: true,
        };
    };
    if nodes.is_empty() || edges.is_empty() {
        return RouteLegResult {
            waypoints: vec![from, to],
            distance_meters: dist_straight,
            used_passage: false,
            warnings: vec![],
            is_straight_estimate: true,
        };
    }

    let id_to_idx: HashMap<&str, usize> = nodes
        .iter()
        .enumerate()
        .map(|(i, n)| (n.id.as_str(), i))
        .collect();

    let n = nodes.len();
    let start_idx = n;
    let end_idx = n + 1;
    let mut adj: Vec<Vec<(usize, f64, String, bool)>> = vec![Vec::new(); n + 2];

    for e in edges {
        let (Some(&a), Some(&b)) = (id_to_idx.get(e.id_a.as_str()), id_to_idx.get(e.id_b.as_str())) else {
            continue;
        };
        let penalty = if !e.key_id.is_empty() { 65.0 } else { 0.0 };
        let w = (e.dist as f64).max(0.5) + penalty;
        adj[a].push((b, w, e.key_id.clone(), e.needs_power));
        adj[b].push((a, w, e.key_id.clone(), e.needs_power));
    }

    let is_safe = |pt: &NavNode| -> bool {
        if let Some(hz) = hazards {
            for h in hz {
                if point_in_polygon(pt.x, pt.z, &h.outline) {
                    return false;
                }
            }
        }
        true
    };

    let connect_virtual = |v_idx: usize, pt: &Point2D, adj: &mut Vec<Vec<(usize, f64, String, bool)>>| {
        let mut nearest: Vec<(f64, usize)> = nodes
            .iter()
            .enumerate()
            .filter(|(_, nd)| is_safe(nd))
            .map(|(i, nd)| {
                let d = (((nd.x - pt.x) as f64).powi(2) + ((nd.z - pt.z) as f64).powi(2)).sqrt();
                (d, i)
            })
            .collect();
        nearest.sort_by(|a, b| a.0.partial_cmp(&b.0).unwrap_or(Ordering::Equal));
        for (d, i) in nearest.into_iter().take(5) {
            if v_idx == start_idx {
                adj[start_idx].push((i, d, String::new(), false));
            } else {
                adj[i].push((end_idx, d, String::new(), false));
            }
        }
    };

    connect_virtual(start_idx, &from, &mut adj);
    connect_virtual(end_idx, &to, &mut adj);

    let mut dist = vec![f64::INFINITY; n + 2];
    let mut prev: Vec<Option<(usize, String, bool)>> = vec![None; n + 2];
    let mut heap = BinaryHeap::new();
    dist[start_idx] = 0.0;
    heap.push(HeapItem { cost: 0.0, idx: start_idx });

    while let Some(HeapItem { cost, idx }) = heap.pop() {
        if idx == end_idx {
            break;
        }
        if cost > dist[idx] {
            continue;
        }
        for (nxt, w, key_id, power) in &adj[idx] {
            let nc = cost + w;
            if nc < dist[*nxt] {
                dist[*nxt] = nc;
                prev[*nxt] = Some((idx, key_id.clone(), *power));
                heap.push(HeapItem { cost: nc, idx: *nxt });
            }
        }
    }

    if !dist[end_idx].is_finite() {
        return RouteLegResult {
            waypoints: vec![from, to],
            distance_meters: dist_straight,
            used_passage: false,
            warnings: vec![],
            is_straight_estimate: true,
        };
    }

    let mut path_indices = Vec::new();
    let mut warnings = Vec::new();
    let mut used_passage = false;
    let mut cur = end_idx;
    while let Some((p, key_id, power)) = &prev[cur] {
        if !key_id.is_empty() {
            used_passage = true;
            let kname = ds.items.get(key_id).map(|i| i.short_name.as_str()).unwrap_or(key_id.as_str());
            warnings.push(format!("Требуется ключ: {}", kname));
        }
        if *power {
            warnings.push("Требуется питание".to_string());
        }
        if *p < n {
            path_indices.push(*p);
        }
        cur = *p;
        if cur == start_idx {
            break;
        }
    }
    path_indices.reverse();

    let mut waypoints = vec![from];
    for idx in path_indices {
        waypoints.push(Point2D {
            x: nodes[idx].x,
            z: nodes[idx].z,
        });
    }
    waypoints.push(to);

    let mut total_m = 0.0;
    for w in waypoints.windows(2) {
        total_m += (((w[0].x - w[1].x) as f64).powi(2) + ((w[0].z - w[1].z) as f64).powi(2)).sqrt();
    }

    RouteLegResult {
        waypoints,
        distance_meters: total_m,
        used_passage,
        warnings,
        is_straight_estimate: false,
    }
}

pub fn order_route_points(points: &[Point2D], start: Option<Point2D>, end: Option<Point2D>) -> Vec<usize> {
    let n = points.len();
    if n <= 1 {
        return (0..n).collect();
    }
    let dist = |a: &Point2D, b: &Point2D| -> f64 {
        (((a.x - b.x) as f64).powi(2) + ((a.z - b.z) as f64).powi(2)).sqrt()
    };

    if n <= 12 {
        let full = (1usize << n) - 1;
        let mut dp = vec![vec![f64::INFINITY; n]; 1 << n];
        let mut parent = vec![vec![usize::MAX; n]; 1 << n];

        for i in 0..n {
            let d0 = start.as_ref().map(|s| dist(s, &points[i])).unwrap_or(0.0);
            dp[1 << i][i] = d0;
        }
        for mask in 1..=full {
            for u in 0..n {
                if (mask & (1 << u)) == 0 || !dp[mask][u].is_finite() {
                    continue;
                }
                for v in 0..n {
                    if (mask & (1 << v)) != 0 {
                        continue;
                    }
                    let nm = mask | (1 << v);
                    let cand = dp[mask][u] + dist(&points[u], &points[v]);
                    if cand < dp[nm][v] {
                        dp[nm][v] = cand;
                        parent[nm][v] = u;
                    }
                }
            }
        }
        let mut best_last = 0;
        let mut best_cost = f64::INFINITY;
        for i in 0..n {
            let end_cost = end.as_ref().map(|e| dist(&points[i], e)).unwrap_or(0.0);
            let total = dp[full][i] + end_cost;
            if total < best_cost {
                best_cost = total;
                best_last = i;
            }
        }
        let mut order = Vec::with_capacity(n);
        let mut mask = full;
        let mut cur = best_last;
        while cur != usize::MAX {
            order.push(cur);
            let prev = parent[mask][cur];
            mask ^= 1 << cur;
            cur = prev;
        }
        order.reverse();
        return order;
    }

    // Nearest neighbor + 2-opt for n > 12
    let mut used = vec![false; n];
    let mut order = Vec::with_capacity(n);
    let mut cur_pt = start.clone().unwrap_or_else(|| points[0].clone());
    for _ in 0..n {
        let mut best_i = 0;
        let mut best_d = f64::INFINITY;
        for i in 0..n {
            if !used[i] {
                let d = dist(&cur_pt, &points[i]);
                if d < best_d {
                    best_d = d;
                    best_i = i;
                }
            }
        }
        used[best_i] = true;
        order.push(best_i);
        cur_pt = points[best_i].clone();
    }
    for _ in 0..4 {
        for i in 0..n.saturating_sub(2) {
            for j in (i + 2)..n {
                let d_before = dist(&points[order[i]], &points[order[i + 1]])
                    + if j + 1 < n {
                        dist(&points[order[j]], &points[order[j + 1]])
                    } else {
                        end.as_ref().map(|e| dist(&points[order[j]], e)).unwrap_or(0.0)
                    };
                let d_after = dist(&points[order[i]], &points[order[j]])
                    + if j + 1 < n {
                        dist(&points[order[i + 1]], &points[order[j + 1]])
                    } else {
                        end.as_ref().map(|e| dist(&points[order[i + 1]], e)).unwrap_or(0.0)
                    };
                if d_after < d_before {
                    order[i + 1..=j].reverse();
                }
            }
        }
    }
    order
}
