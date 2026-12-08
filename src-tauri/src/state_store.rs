use crate::models::*;
use serde::{Deserialize, Serialize};
use std::collections::{HashMap, HashSet};
use std::fs::{self, File};
use std::io::Write;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Mutex, OnceLock};

static TMP_SEQ: AtomicU64 = AtomicU64::new(1);

fn known_hashes() -> &'static Mutex<HashMap<PathBuf, u64>> {
    static HASHES: OnceLock<Mutex<HashMap<PathBuf, u64>>> = OnceLock::new();
    HASHES.get_or_init(|| Mutex::new(HashMap::new()))
}

pub fn fnv1a64(bytes: &[u8]) -> u64 {
    let mut h: u64 = 0xcbf29ce484222325;
    for &b in bytes {
        h ^= b as u64;
        h = h.wrapping_mul(0x100000001b3);
    }
    h
}

pub fn app_data_dir() -> PathBuf {
    if let Some(ov) = std::env::var_os("OPENRAID_APPDATA_DIR") {
        let dir = PathBuf::from(ov);
        if !dir.as_os_str().is_empty() {
            let _ = fs::create_dir_all(&dir);
            return dir;
        }
    }
    let base = dirs::config_dir().unwrap_or_else(|| PathBuf::from("."));
    let dir = base.join("OpenRaid");
    let _ = fs::create_dir_all(&dir);
    dir
}

fn is_valid_text_bytes(bytes: &[u8]) -> Option<String> {
    if bytes.contains(&0) {
        return None;
    }
    String::from_utf8(bytes.to_vec()).ok()
}

pub fn read_text_with_recovery(path: &Path) -> Option<(String, bool)> {
    let bak = PathBuf::from(format!("{}.bak", path.display()));
    match fs::read(path) {
        Ok(bytes) if !bytes.is_empty() => {
            if let Some(txt) = is_valid_text_bytes(&bytes) {
                return Some((txt, false));
            }
        }
        Ok(_) => {
            // 0-byte file: if a non-empty valid .bak exists, recover from .bak; otherwise empty file is valid
            if let Ok(bbytes) = fs::read(&bak) {
                if !bbytes.is_empty() {
                    if let Some(btxt) = is_valid_text_bytes(&bbytes) {
                        return Some((btxt, true));
                    }
                }
            }
            return Some((String::new(), false));
        }
        Err(_) => {}
    }
    if let Ok(bbytes) = fs::read(&bak) {
        if !bbytes.is_empty() {
            if let Some(btxt) = is_valid_text_bytes(&bbytes) {
                return Some((btxt, true));
            }
        }
    }
    None
}

pub fn atomic_write(path: &Path, content: &str, backup: bool) -> Result<(), String> {
    if let Ok(existing_bytes) = fs::read(path) {
        if existing_bytes == content.as_bytes() {
            return Ok(());
        }
    }
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| format!("Не удалось создать папку {}: {e}", parent.display()))?;
    }
    let pid = std::process::id();
    let seq = TMP_SEQ.fetch_add(1, Ordering::Relaxed);
    let fname = path
        .file_name()
        .and_then(|n| n.to_str())
        .unwrap_or("openraid");
    let tmp = path.with_file_name(format!(".{fname}.{pid}.{seq}.tmp"));

    {
        let mut f = File::create(&tmp).map_err(|e| format!("Ошибка записи временного файла {}: {e}", tmp.display()))?;
        f.write_all(content.as_bytes())
            .map_err(|e| {
                let _ = fs::remove_file(&tmp);
                format!("Ошибка записи данных {}: {e}", tmp.display())
            })?;
        f.sync_all().map_err(|e| {
            let _ = fs::remove_file(&tmp);
            format!("Ошибка синхронизации файла на диск {}: {e}", tmp.display())
        })?;
    }

    if backup && path.exists() {
        if let Ok(cur_bytes) = fs::read(path) {
            if !cur_bytes.is_empty() && is_valid_text_bytes(&cur_bytes).is_some() {
                let bak = PathBuf::from(format!("{}.bak", path.display()));
                let _ = fs::copy(path, &bak);
            }
        }
    }

    fs::rename(&tmp, path).map_err(|e| {
        let _ = fs::remove_file(&tmp);
        format!("Не удалось заменить файл {}: {e}", path.display())
    })
}

fn record_known_hash(path: &Path, content: &[u8]) {
    let key = fs::canonicalize(path).unwrap_or_else(|_| path.to_path_buf());
    if let Ok(mut guard) = known_hashes().lock() {
        guard.insert(key, fnv1a64(content));
    }
}

fn check_external_conflict(path: &Path, new_content: &[u8]) -> Result<(), String> {
    if !path.exists() {
        return Ok(());
    }
    let Ok(disk_bytes) = fs::read(path) else {
        return Ok(());
    };
    let disk_hash = fnv1a64(&disk_bytes);
    let new_hash = fnv1a64(new_content);
    if disk_hash == new_hash {
        return Ok(());
    }
    let key = fs::canonicalize(path).unwrap_or_else(|_| path.to_path_buf());
    if let Ok(guard) = known_hashes().lock() {
        if let Some(&expected_hash) = guard.get(&key) {
            if expected_hash != disk_hash {
                return Err(
                    "CONFLICT:Файл прогресса на диске был изменён другой запущенной копией OpenRaid. Чтобы не перезаписать чужие изменения, сохраните отдельную копию или перезагрузите профиль."
                        .to_string(),
                );
            }
        }
    }
    Ok(())
}

// ============================================================================
// AppConfig
// ============================================================================

pub fn load_config_in(base_dir: &Path) -> AppConfig {
    let path = base_dir.join("config.ini");
    let mut c = AppConfig::default();
    let Some((text, _)) = read_text_with_recovery(&path) else {
        return c;
    };
    for line in text.lines() {
        let Some((k, v)) = line.split_once('=') else { continue };
        let k = k.trim();
        let v = v.trim();
        match k {
            "theme" => c.theme = v.to_string(),
            "profile" => {
                c.active_profile = if v == "pve" || v == "spt" {
                    v.to_string()
                } else {
                    "pvp".to_string()
                }
            }
            "topmost" => c.top_most = v == "1",
            "x" => c.x = v.parse().unwrap_or(-1),
            "y" => c.y = v.parse().unwrap_or(-1),
            "w" => c.w = v.parse().unwrap_or(1440),
            "h" => c.h = v.parse().unwrap_or(920),
            "map" => c.last_map = v.to_string(),
            "floor" => c.last_floor = v.to_string(),
            "pmc" => c.show_pmc = v == "1",
            "scav" => c.show_scav = v == "1",
            "shared" => c.show_shared = v == "1",
            "transitions" => c.show_transitions = v == "1",
            "keys" => c.show_keys = v == "1",
            "hazards" => c.show_hazards = v == "1",
            "places" => c.show_places = v == "1",
            "bosses" => c.show_bosses = v == "1",
            "zones" => c.show_zones = v == "1",
            "onlymy" => c.only_my_quests = v == "1",
            "quest_scope" => c.quest_scope = v.parse().unwrap_or(0),
            "sidebar_collapsed" => c.sidebar_collapsed = v == "1",
            "logs" => c.logs_path = v.to_string(),
            "screenshot_folder" => c.screenshot_folder = v.to_string(),
            "screenshot_tracking" => c.screenshot_tracking = v == "1",
            "auto_switch_map_by_logs" => c.auto_switch_map_by_logs = v != "0",
            "auto_minimap_on_raid" => c.auto_minimap_on_raid = v != "0",
            _ => {}
        }
    }
    c
}

pub fn load_config() -> AppConfig {
    load_config_in(&app_data_dir())
}

pub fn save_config_in(base_dir: &Path, c: &AppConfig) -> Result<(), String> {
    let b = |v: bool| if v { "1" } else { "0" };
    let out = format!(
        "theme={}\nprofile={}\ntopmost={}\nx={}\ny={}\nw={}\nh={}\nmap={}\nfloor={}\npmc={}\nscav={}\nshared={}\ntransitions={}\nkeys={}\nhazards={}\nplaces={}\nbosses={}\nzones={}\nonlymy={}\nquest_scope={}\nsidebar_collapsed={}\nlogs={}\nscreenshot_folder={}\nscreenshot_tracking={}\nauto_switch_map_by_logs={}\nauto_minimap_on_raid={}\n",
        c.theme,
        c.active_profile,
        b(c.top_most),
        c.x,
        c.y,
        c.w,
        c.h,
        c.last_map,
        c.last_floor,
        b(c.show_pmc),
        b(c.show_scav),
        b(c.show_shared),
        b(c.show_transitions),
        b(c.show_keys),
        b(c.show_hazards),
        b(c.show_places),
        b(c.show_bosses),
        b(c.show_zones),
        b(c.only_my_quests),
        c.quest_scope,
        b(c.sidebar_collapsed),
        c.logs_path,
        c.screenshot_folder,
        b(c.screenshot_tracking),
        b(c.auto_switch_map_by_logs),
        b(c.auto_minimap_on_raid),
    );
    atomic_write(&base_dir.join("config.ini"), &out, true)
}

pub fn save_config(c: &AppConfig) -> Result<(), String> {
    save_config_in(&app_data_dir(), c)
}

// ============================================================================
// AppState (PvP / PvE / SPT isolated)
// ============================================================================

pub fn state_path_in(base_dir: &Path, profile: &str) -> PathBuf {
    match profile.to_lowercase().as_str() {
        "pve" => base_dir.join("state-pve.ini"),
        "spt" => base_dir.join("state-spt.ini"),
        _ => base_dir.join("state.ini"),
    }
}

pub fn state_path_for_profile(profile: &str) -> PathBuf {
    state_path_in(&app_data_dir(), profile)
}

fn escape_inline(s: &str) -> String {
    s.replace('\\', "\\\\")
        .replace('\n', "\\n")
        .replace('\r', "")
        .replace('|', "\\p")
        .replace(';', "\\s")
}

fn unescape_inline(s: &str) -> String {
    let mut out = String::with_capacity(s.len());
    let mut chars = s.chars();
    while let Some(ch) = chars.next() {
        if ch == '\\' {
            match chars.next() {
                Some('n') => out.push('\n'),
                Some('p') => out.push('|'),
                Some('s') => out.push(';'),
                Some('\\') => out.push('\\'),
                Some(other) => {
                    out.push('\\');
                    out.push(other);
                }
                None => out.push('\\'),
            }
        } else {
            out.push(ch);
        }
    }
    out
}

pub fn load_state_in(base_dir: &Path, profile: &str) -> AppState {
    let path = state_path_in(base_dir, profile);
    let mut s = AppState::default();
    let Some((text, recovered)) = read_text_with_recovery(&path) else {
        if path.exists() {
            // Unrecoverable file on disk; do not record hash as empty
        }
        return s;
    };
    s.recovered_from_backup = recovered;
    if !recovered {
        if let Ok(raw) = fs::read(&path) {
            record_known_hash(&path, &raw);
        }
    }
    for line in text.lines() {
        let Some((k, v)) = line.split_once('=') else { continue };
        let k = k.trim();
        let v = v.trim();
        let kl = k.to_lowercase();
        if kl.starts_with("quest.") {
            if let Ok(st) = v.parse::<i32>() {
                if st != 0 {
                    s.quest_state.insert(k[6..].to_string(), st);
                }
            }
        } else if kl.starts_with("objective.") {
            if let Ok(pr) = v.parse::<i32>() {
                if pr > 0 {
                    s.objective_state.insert(k[10..].to_string(), pr);
                }
            }
        } else if kl.starts_with("kappa.") {
            if v == "1" {
                s.kappa.insert(k[6..].to_string());
            }
        } else if kl.starts_with("player.y.") {
            if let Ok(py) = v.parse::<f32>() {
                s.player_elevation.insert(k[9..].to_string(), py);
            }
        } else if kl.starts_with("player.dir.") {
            let parts: Vec<&str> = v.split(',').collect();
            if parts.len() == 2 {
                if let (Ok(dx), Ok(dz)) = (parts[0].trim().parse::<f32>(), parts[1].trim().parse::<f32>()) {
                    s.player_dir.insert(k[11..].to_string(), PlayerDir { dx, dz });
                }
            }
        } else if kl.starts_with("pins.") {
            let mk = k[5..].to_string();
            let mut pins = Vec::new();
            for item in v.split(';').filter(|x| !x.is_empty()) {
                let (coords, lbl) = item.split_once('|').unwrap_or((item, ""));
                let cp: Vec<&str> = coords.split(',').collect();
                if cp.len() == 2 {
                    if let (Ok(x), Ok(z)) = (cp[0].trim().parse::<f32>(), cp[1].trim().parse::<f32>()) {
                        pins.push(CustomPin {
                            x,
                            z,
                            label: unescape_inline(lbl),
                        });
                    }
                }
            }
            if !pins.is_empty() {
                s.custom_pins.insert(mk, pins);
            }
        } else if kl.starts_with("note.") {
            let mk = k[5..].to_string();
            let val = unescape_inline(v);
            if !val.trim().is_empty() {
                s.map_notes.insert(mk, val);
            }
        } else if kl == "player.level" {
            if let Ok(lvl) = v.parse::<i32>() {
                if lvl >= 0 {
                    s.character_level = lvl;
                }
            }
        } else if kl == "player.faction" {
            s.character_faction = v.to_string();
        } else if kl.starts_with("trader.ll.") {
            if let Ok(ll) = v.parse::<i32>() {
                if ll > 0 {
                    s.trader_loyalty.insert(k[10..].to_string(), ll);
                }
            }
        } else if kl.starts_with("trader.rep.") {
            if let Ok(rep) = v.parse::<f64>() {
                s.trader_standing.insert(k[11..].to_string(), rep);
            }
        } else if kl.starts_with("route.quest.") {
            if v == "1" {
                s.selected_route_quests.insert(k[12..].to_string());
            }
        } else if kl.starts_with("player.") {
            let parts: Vec<&str> = v.split(',').collect();
            if parts.len() == 2 {
                if let (Ok(x), Ok(z)) = (parts[0].trim().parse::<f32>(), parts[1].trim().parse::<f32>()) {
                    s.player.insert(k[7..].to_string(), PlayerPos { x, z });
                }
            }
        }
    }
    s
}

pub fn load_state(profile: &str) -> AppState {
    load_state_in(&app_data_dir(), profile)
}

pub fn serialize_state(s: &AppState) -> String {
    let mut lines = Vec::new();
    if s.character_level > 0 {
        lines.push(format!("player.level={}", s.character_level));
    }
    if !s.character_faction.is_empty() {
        lines.push(format!("player.faction={}", s.character_faction));
    }
    let mut keys: Vec<_> = s.trader_loyalty.keys().cloned().collect();
    keys.sort();
    for k in keys {
        if let Some(&v) = s.trader_loyalty.get(&k) {
            if v > 0 {
                lines.push(format!("trader.ll.{}={}", k, v));
            }
        }
    }
    let mut rkeys: Vec<_> = s.trader_standing.keys().cloned().collect();
    rkeys.sort();
    for k in rkeys {
        if let Some(&v) = s.trader_standing.get(&k) {
            lines.push(format!("trader.rep.{}={}", k, v));
        }
    }
    let mut qkeys: Vec<_> = s.quest_state.keys().cloned().collect();
    qkeys.sort();
    for k in qkeys {
        if let Some(&v) = s.quest_state.get(&k) {
            if v != 0 {
                lines.push(format!("quest.{}={}", k, v));
            }
        }
    }
    let mut okeys: Vec<_> = s.objective_state.keys().cloned().collect();
    okeys.sort();
    for k in okeys {
        if let Some(&v) = s.objective_state.get(&k) {
            if v > 0 {
                lines.push(format!("objective.{}={}", k, v));
            }
        }
    }
    let mut kkeys: Vec<_> = s.kappa.iter().cloned().collect();
    kkeys.sort();
    for k in kkeys {
        lines.push(format!("kappa.{}=1", k));
    }
    let mut rqkeys: Vec<_> = s.selected_route_quests.iter().cloned().collect();
    rqkeys.sort();
    for k in rqkeys {
        lines.push(format!("route.quest.{}=1", k));
    }
    let mut pkeys: Vec<_> = s.player.keys().cloned().collect();
    pkeys.sort();
    for k in pkeys {
        if let Some(p) = s.player.get(&k) {
            lines.push(format!("player.{}={},{}", k, p.x, p.z));
        }
    }
    let mut ykeys: Vec<_> = s.player_elevation.keys().cloned().collect();
    ykeys.sort();
    for k in ykeys {
        if let Some(&y) = s.player_elevation.get(&k) {
            lines.push(format!("player.y.{}={}", k, y));
        }
    }
    let mut dkeys: Vec<_> = s.player_dir.keys().cloned().collect();
    dkeys.sort();
    for k in dkeys {
        if let Some(d) = s.player_dir.get(&k) {
            lines.push(format!("player.dir.{}={},{}", k, d.dx, d.dz));
        }
    }
    let mut pinkeys: Vec<_> = s.custom_pins.keys().cloned().collect();
    pinkeys.sort();
    for k in pinkeys {
        if let Some(pins) = s.custom_pins.get(&k) {
            if !pins.is_empty() {
                let enc: Vec<String> = pins
                    .iter()
                    .map(|p| format!("{},{}|{}", p.x, p.z, escape_inline(&p.label)))
                    .collect();
                lines.push(format!("pins.{}={}", k, enc.join(";")));
            }
        }
    }
    let mut notekeys: Vec<_> = s.map_notes.keys().cloned().collect();
    notekeys.sort();
    for k in notekeys {
        if let Some(note) = s.map_notes.get(&k) {
            if !note.trim().is_empty() {
                lines.push(format!("note.{}={}", k, escape_inline(note)));
            }
        }
    }
    if lines.is_empty() {
        String::new()
    } else {
        lines.join("\n") + "\n"
    }
}

pub fn save_state_checked_in(base_dir: &Path, profile: &str, s: &AppState, force: bool) -> Result<(), String> {
    let path = state_path_in(base_dir, profile);
    let out = serialize_state(s);
    if !force {
        check_external_conflict(&path, out.as_bytes())?;
    }
    atomic_write(&path, &out, true)?;
    record_known_hash(&path, out.as_bytes());
    Ok(())
}

pub fn save_state_in(base_dir: &Path, profile: &str, s: &AppState) -> Result<(), String> {
    save_state_checked_in(base_dir, profile, s, false)
}

pub fn save_state_checked(profile: &str, s: &AppState, force: bool) -> Result<(), String> {
    save_state_checked_in(&app_data_dir(), profile, s, force)
}

pub fn save_state(profile: &str, s: &AppState) -> Result<(), String> {
    save_state_checked(profile, s, false)
}

pub fn save_conflict_copy_in(base_dir: &Path, profile: &str, s: &AppState) -> Result<PathBuf, String> {
    let dir = base_dir.join("backups");
    fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    let norm = RaidPrepStore::normalize_mode(profile);
    let ts = chrono::Utc::now().format("%Y%m%d-%H%M%S");
    let pid = std::process::id();
    let target = dir.join(format!("conflict-{norm}-{ts}-pid{pid}.openraid.json"));
    let mut profiles = serde_json::Map::new();
    profiles.insert(norm.clone(), serde_json::to_value(s).map_err(|e| e.to_string())?);
    let bundle = serde_json::json!({
        "format": "OpenRaid.ProgressBackup",
        "version": 3,
        "appVersion": env!("CARGO_PKG_VERSION"),
        "reason": format!("conflict-{norm}"),
        "exportedUtc": chrono::Utc::now().to_rfc3339(),
        "profiles": profiles,
    });
    let text = serde_json::to_string_pretty(&bundle).map_err(|e| e.to_string())?;
    atomic_write(&target, &text, false)?;
    Ok(target)
}

pub fn save_conflict_copy(profile: &str, s: &AppState) -> Result<PathBuf, String> {
    save_conflict_copy_in(&app_data_dir(), profile, s)
}

// ============================================================================
// RaidPrepStore (PvP / PvE / SPT separated)
// ============================================================================

fn split_set(v: &str) -> HashSet<String> {
    v.split(',')
        .map(|s| s.trim().to_string())
        .filter(|s| !s.is_empty())
        .collect()
}

fn join_set(set: &HashSet<String>) -> String {
    let mut v: Vec<_> = set.iter().cloned().collect();
    v.sort();
    v.join(",")
}

pub fn load_raid_prep_in(base_dir: &Path, active_profile_hint: &str) -> RaidPrepStore {
    let path = base_dir.join("raidprep.ini");
    let mut s = RaidPrepStore::default();
    s.mode = RaidPrepStore::normalize_mode(active_profile_hint);
    let Some((text, _)) = read_text_with_recovery(&path) else {
        return s;
    };

    let mut has_v2_mode_keys = false;
    let mut legacy_plans = Vec::new();

    for line in text.lines() {
        let Some((k, v)) = line.split_once('=') else { continue };
        let k = k.trim();
        let v = v.trim();
        let kl = k.to_lowercase();
        match k {
            "map" => s.selected_map = v.to_string(),
            "extract" => s.selected_extract = v.to_string(),
            "auto_active" => s.auto_include_active_quests = v == "1",
            "mode" => s.mode = RaidPrepStore::normalize_mode(v),
            "budget" => s.max_budget = v.parse().unwrap_or(0),
            "preset" => s.active_preset = v.to_string(),
            "sel_quests" => s.selected_quests = split_set(v),
            "exc_quests" => s.excluded_quests = split_set(v),
            "exc_objectives" => s.excluded_objectives = split_set(v),
            "prepared" => s.prepared_keys = split_set(v),
            "collapsed" => s.collapsed_categories = split_set(v),
            _ if kl.starts_with("m.") => {
                has_v2_mode_keys = true;
                let rest = &k[2..];
                if let Some((mode_raw, field)) = rest.split_once('.') {
                    let mode = RaidPrepStore::normalize_mode(mode_raw);
                    let md = s.mode_data.entry(mode).or_default();
                    match field {
                        "map" => md.selected_map = v.to_string(),
                        "extract" => md.selected_extract = v.to_string(),
                        "auto_active" => md.auto_include_active_quests = v == "1",
                        "budget" => md.max_budget = v.parse().unwrap_or(0),
                        "preset" => md.active_preset = v.to_string(),
                        "sel_quests" => md.selected_quests = split_set(v),
                        "exc_quests" => md.excluded_quests = split_set(v),
                        "exc_objectives" => md.excluded_objectives = split_set(v),
                        "prepared" => md.prepared_keys = split_set(v),
                        _ if field.starts_with("plan.") => {
                            let pid = field[5..].to_string();
                            let p: Vec<&str> = v.split('|').collect();
                            if p.len() >= 3 {
                                md.planned_raids.push(PlannedRaid {
                                    id: pid,
                                    name: p[0].to_string(),
                                    map_key: p[1].to_string(),
                                    extract_name: p[2].to_string(),
                                    quest_ids: p
                                        .get(3)
                                        .map(|q| q.split(',').filter(|x| !x.is_empty()).map(|x| x.to_string()).collect())
                                        .unwrap_or_default(),
                                });
                            }
                        }
                        _ => {}
                    }
                }
            }
            _ if kl.starts_with("inv.") => {
                let rest = &k[4..];
                if let Some((mode, item_id)) = rest.split_once('.') {
                    if let Ok(cnt) = v.parse::<i32>() {
                        if cnt >= 0 {
                            s.inventory_by_mode
                                .entry(RaidPrepStore::normalize_mode(mode))
                                .or_default()
                                .insert(item_id.to_string(), cnt);
                        }
                    }
                }
            }
            _ if kl.starts_with("keyuse.") => {
                let rest = &k[7..];
                if let Some((mode, item_id)) = rest.split_once('.') {
                    if let Ok(uses) = v.parse::<i32>() {
                        if uses > 0 {
                            s.key_uses_by_mode
                                .entry(RaidPrepStore::normalize_mode(mode))
                                .or_default()
                                .insert(item_id.to_string(), uses);
                        }
                    }
                }
            }
            _ if kl.starts_with("invsrc.") => {
                let mode = RaidPrepStore::normalize_mode(&k[7..]);
                s.inventory_source_by_mode.insert(mode, v.to_string());
            }
            _ if kl.starts_with("cpreset.") => {
                let id = k[8..].to_string();
                let p: Vec<&str> = v.split('|').collect();
                if p.len() >= 8 {
                    s.custom_presets.insert(
                        id.clone(),
                        CustomLoadoutPreset {
                            id,
                            name: p[0].to_string(),
                            armor_id: p[1].to_string(),
                            helmet_id: p[2].to_string(),
                            headset_id: p[3].to_string(),
                            rig_id: p[4].to_string(),
                            backpack_id: p[5].to_string(),
                            weapon_id: p[6].to_string(),
                            ammo_id: p[7].to_string(),
                            extra_item_ids: p
                                .get(8)
                                .map(|e| e.split(',').filter(|x| !x.is_empty()).map(|x| x.to_string()).collect())
                                .unwrap_or_default(),
                        },
                    );
                }
            }
            _ if kl.starts_with("plan.") => {
                let id = k[5..].to_string();
                let p: Vec<&str> = v.split('|').collect();
                if p.len() >= 3 {
                    legacy_plans.push(PlannedRaid {
                        id,
                        name: p[0].to_string(),
                        map_key: p[1].to_string(),
                        extract_name: p[2].to_string(),
                        quest_ids: p
                            .get(3)
                            .map(|q| q.split(',').filter(|x| !x.is_empty()).map(|x| x.to_string()).collect())
                            .unwrap_or_default(),
                    });
                }
            }
            _ => {}
        }
    }

    if !has_v2_mode_keys {
        s.planned_raids = legacy_plans;
        s.flush_active_to_mode_data();
    }
    let desired = RaidPrepStore::normalize_mode(active_profile_hint);
    if has_v2_mode_keys {
        let entry = s.mode_data.entry(desired.clone()).or_default().clone();
        s.mode = desired;
        s.selected_map = entry.selected_map;
        s.selected_extract = entry.selected_extract;
        s.auto_include_active_quests = entry.auto_include_active_quests;
        s.selected_quests = entry.selected_quests;
        s.excluded_quests = entry.excluded_quests;
        s.excluded_objectives = entry.excluded_objectives;
        s.prepared_keys = entry.prepared_keys;
        s.max_budget = entry.max_budget;
        s.active_preset = entry.active_preset;
        s.planned_raids = entry.planned_raids;
    } else if s.mode != desired {
        s.switch_to_mode(&desired);
    }
    s
}

pub fn load_raid_prep() -> RaidPrepStore {
    let cfg = load_config();
    load_raid_prep_in(&app_data_dir(), &cfg.active_profile)
}

pub fn save_raid_prep_in(base_dir: &Path, store: &RaidPrepStore) -> Result<(), String> {
    let mut s = store.clone();
    s.flush_active_to_mode_data();

    let mut lines = vec![
        format!("map={}", s.selected_map),
        format!("extract={}", s.selected_extract),
        format!("auto_active={}", if s.auto_include_active_quests { "1" } else { "0" }),
        format!("mode={}", s.mode),
        format!("budget={}", s.max_budget),
        format!("preset={}", s.active_preset),
        format!("sel_quests={}", join_set(&s.selected_quests)),
        format!("exc_quests={}", join_set(&s.excluded_quests)),
        format!("exc_objectives={}", join_set(&s.excluded_objectives)),
        format!("prepared={}", join_set(&s.prepared_keys)),
        format!("collapsed={}", join_set(&s.collapsed_categories)),
    ];

    for m in ["pvp", "pve", "spt"] {
        if let Some(md) = s.mode_data.get(m) {
            lines.push(format!("m.{m}.map={}", md.selected_map));
            lines.push(format!("m.{m}.extract={}", md.selected_extract));
            lines.push(format!("m.{m}.auto_active={}", if md.auto_include_active_quests { "1" } else { "0" }));
            lines.push(format!("m.{m}.budget={}", md.max_budget));
            lines.push(format!("m.{m}.preset={}", md.active_preset));
            lines.push(format!("m.{m}.sel_quests={}", join_set(&md.selected_quests)));
            lines.push(format!("m.{m}.exc_quests={}", join_set(&md.excluded_quests)));
            lines.push(format!("m.{m}.exc_objectives={}", join_set(&md.excluded_objectives)));
            lines.push(format!("m.{m}.prepared={}", join_set(&md.prepared_keys)));
            for pr in &md.planned_raids {
                lines.push(format!(
                    "m.{m}.plan.{}={}|{}|{}|{}",
                    pr.id,
                    pr.name,
                    pr.map_key,
                    pr.extract_name,
                    pr.quest_ids.join(",")
                ));
            }
        }
    }

    let mut src_keys: Vec<_> = s.inventory_source_by_mode.keys().cloned().collect();
    src_keys.sort();
    for mode in src_keys {
        if let Some(src) = s.inventory_source_by_mode.get(&mode) {
            if !src.is_empty() {
                lines.push(format!("invsrc.{}={}", mode, src));
            }
        }
    }

    for mode in ["pvp", "pve", "spt"] {
        if let Some(dict) = s.inventory_by_mode.get(mode) {
            let mut ikeys: Vec<_> = dict.keys().cloned().collect();
            ikeys.sort();
            for iid in ikeys {
                if let Some(&cnt) = dict.get(&iid) {
                    if cnt >= 0 {
                        lines.push(format!("inv.{}.{}={}", mode, iid, cnt));
                    }
                }
            }
        }
        if let Some(dict) = s.key_uses_by_mode.get(mode) {
            let mut kkeys: Vec<_> = dict.keys().cloned().collect();
            kkeys.sort();
            for iid in kkeys {
                if let Some(&uses) = dict.get(&iid) {
                    if uses > 0 {
                        lines.push(format!("keyuse.{}.{}={}", mode, iid, uses));
                    }
                }
            }
        }
    }

    let mut cpkeys: Vec<_> = s.custom_presets.keys().cloned().collect();
    cpkeys.sort();
    for id in cpkeys {
        if let Some(cp) = s.custom_presets.get(&id) {
            lines.push(format!(
                "cpreset.{}={}|{}|{}|{}|{}|{}|{}|{}|{}",
                id,
                cp.name,
                cp.armor_id,
                cp.helmet_id,
                cp.headset_id,
                cp.rig_id,
                cp.backpack_id,
                cp.weapon_id,
                cp.ammo_id,
                cp.extra_item_ids.join(",")
            ));
        }
    }
    let out = lines.join("\n") + "\n";
    atomic_write(&base_dir.join("raidprep.ini"), &out, true)
}

pub fn save_raid_prep(s: &RaidPrepStore) -> Result<(), String> {
    save_raid_prep_in(&app_data_dir(), s)
}

// ============================================================================
// Backups: Export, Preview, Import & Auto-Backup
// ============================================================================

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct BackupProfileSummary {
    pub level: i32,
    pub faction: String,
    pub active_quests: usize,
    pub completed_quests: usize,
    pub objectives_tracked: usize,
    pub custom_pins: usize,
    pub raid_plans: usize,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct BackupPreview {
    pub path: String,
    pub format: String,
    pub version: i32,
    pub app_version: String,
    pub exported_utc: String,
    pub has_raid_prep: bool,
    pub profiles: HashMap<String, BackupProfileSummary>,
    pub warnings: Vec<String>,
}

struct ParsedBackupBundle {
    preview: BackupPreview,
    profiles: HashMap<String, AppState>,
    raid_prep: Option<RaidPrepStore>,
}

fn summarize_profile(st: &AppState, raid_plans: usize) -> BackupProfileSummary {
    let active_quests = st.quest_state.values().filter(|&&v| v == 1 || v == 3).count();
    let completed_quests = st.quest_state.values().filter(|&&v| v == 2).count();
    let custom_pins = st.custom_pins.values().map(|v| v.len()).sum();
    BackupProfileSummary {
        level: st.character_level,
        faction: st.character_faction.clone(),
        active_quests,
        completed_quests,
        objectives_tracked: st.objective_state.len(),
        custom_pins,
        raid_plans,
    }
}

pub fn export_backup_in(base_dir: &Path, dest_path: &str, reason: Option<&str>) -> Result<PathBuf, String> {
    let config = load_config_in(base_dir);
    let pvp = load_state_in(base_dir, "pvp");
    let pve = load_state_in(base_dir, "pve");
    let spt = load_state_in(base_dir, "spt");
    let mut raid_prep = load_raid_prep_in(base_dir, &config.active_profile);
    raid_prep.flush_active_to_mode_data();

    let bundle = serde_json::json!({
        "format": "OpenRaid.ProgressBackup",
        "version": 3,
        "appVersion": env!("CARGO_PKG_VERSION"),
        "reason": reason.unwrap_or("manual"),
        "exportedUtc": chrono::Utc::now().to_rfc3339(),
        "config": config,
        "profiles": {
            "pvp": pvp,
            "pve": pve,
            "spt": spt,
        },
        "raidPrep": raid_prep,
    });
    let text = serde_json::to_string_pretty(&bundle).map_err(|e| e.to_string())?;
    let target = if dest_path.trim().is_empty() {
        let dir = base_dir.join("backups");
        fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
        let prefix = reason.unwrap_or("manual");
        dir.join(format!(
            "{prefix}-{}.openraid.json",
            chrono::Utc::now().format("%Y%m%d-%H%M%S-%3f")
        ))
    } else {
        PathBuf::from(dest_path)
    };
    atomic_write(&target, &text, false)?;
    Ok(target)
}

pub fn create_auto_backup_in(base_dir: &Path, reason: &str) -> Result<PathBuf, String> {
    let clean_reason: String = reason
        .chars()
        .map(|c| if c.is_ascii_alphanumeric() || c == '-' { c } else { '-' })
        .collect();
    let tag = format!("auto-{clean_reason}");
    let created = export_backup_in(base_dir, "", Some(&tag))?;

    // Prune auto-backups beyond 25 newest files
    let bdir = base_dir.join("backups");
    if let Ok(entries) = fs::read_dir(&bdir) {
        let mut autos: Vec<(std::time::SystemTime, PathBuf)> = entries
            .flatten()
            .filter_map(|e| {
                let p = e.path();
                let name = p.file_name()?.to_str()?;
                if name.starts_with("auto-") && name.ends_with(".openraid.json") {
                    let mt = e.metadata().and_then(|m| m.modified()).unwrap_or(std::time::SystemTime::UNIX_EPOCH);
                    Some((mt, p))
                } else {
                    None
                }
            })
            .collect();
        if autos.len() > 25 {
            autos.sort_by_key(|(t, _)| *t);
            let remove_count = autos.len() - 25;
            for (_, p) in autos.into_iter().take(remove_count) {
                let _ = fs::remove_file(p);
            }
        }
    }
    Ok(created)
}

pub fn create_auto_backup(reason: &str) -> Result<PathBuf, String> {
    create_auto_backup_in(&app_data_dir(), reason)
}

fn parse_backup_bundle(path: &Path) -> Result<ParsedBackupBundle, String> {
    let raw = fs::read(path).map_err(|e| format!("Не удалось прочитать файл архива: {e}"))?;
    let txt = is_valid_text_bytes(&raw).ok_or_else(|| "Файл архива повреждён (некорректная кодировка или нулевые байты).".to_string())?;
    let val: serde_json::Value =
        serde_json::from_str(&txt).map_err(|e| format!("Файл не является корректным JSON-архивом OpenRaid: {e}"))?;

    let format = val
        .get("format")
        .and_then(|v| v.as_str())
        .unwrap_or("")
        .to_string();
    if format != "OpenRaid.ProgressBackup" {
        return Err("Неподдерживаемый формат файла (ожидается OpenRaid.ProgressBackup).".into());
    }

    let version = val.get("version").and_then(|v| v.as_i64()).unwrap_or(0) as i32;
    if !(1..=3).contains(&version) {
        return Err(format!("Неподдерживаемая версия архива: {version} (поддерживаются 1–3)."));
    }

    let mut warnings = Vec::new();
    if version < 3 {
        warnings.push(format!("Архив старой версии (v{version}): планы подготовки к рейду могут отсутствовать."));
    }

    let prof_obj = val
        .get("profiles")
        .and_then(|v| v.as_object())
        .ok_or_else(|| "В архиве отсутствует раздел profiles.".to_string())?;

    let raid_prep: Option<RaidPrepStore> = val
        .get("raidPrep")
        .and_then(|rp| serde_json::from_value(rp.clone()).ok());

    let mut profiles = HashMap::new();
    let mut summaries = HashMap::new();
    for mode in ["pvp", "pve", "spt"] {
        if let Some(pval) = prof_obj.get(mode) {
            let st: AppState = serde_json::from_value(pval.clone())
                .map_err(|e| format!("Повреждены данные профиля {mode}: {e}"))?;
            let plans_cnt = raid_prep
                .as_ref()
                .and_then(|rp| rp.mode_data.get(mode))
                .map(|md| md.planned_raids.len())
                .unwrap_or(0);
            summaries.insert(mode.to_string(), summarize_profile(&st, plans_cnt));
            profiles.insert(mode.to_string(), st);
        }
    }

    if profiles.is_empty() {
        return Err("Архив не содержит ни одного профиля (pvp/pve/spt).".into());
    }

    let preview = BackupPreview {
        path: path.to_string_lossy().to_string(),
        format,
        version,
        app_version: val
            .get("appVersion")
            .and_then(|v| v.as_str())
            .unwrap_or("1.x / 2.0")
            .to_string(),
        exported_utc: val
            .get("exportedUtc")
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .to_string(),
        has_raid_prep: raid_prep.is_some(),
        profiles: summaries,
        warnings,
    };

    Ok(ParsedBackupBundle {
        preview,
        profiles,
        raid_prep,
    })
}

pub fn preview_backup(path: &str) -> Result<BackupPreview, String> {
    parse_backup_bundle(Path::new(path)).map(|b| b.preview)
}

pub fn import_backup_in(base_dir: &Path, path: &str) -> Result<BackupPreview, String> {
    let parsed = parse_backup_bundle(Path::new(path))?;
    // Always create a local safety backup before overwriting current progress
    create_auto_backup_in(base_dir, "before-restore")?;

    for (mode, st) in &parsed.profiles {
        save_state_checked_in(base_dir, mode, st, true)?;
    }
    if let Some(mut rp) = parsed.raid_prep {
        let cfg = load_config_in(base_dir);
        rp.switch_to_mode(&cfg.active_profile);
        save_raid_prep_in(base_dir, &rp)?;
    }
    Ok(parsed.preview)
}

pub fn import_backup(path: &str) -> Result<BackupPreview, String> {
    import_backup_in(&app_data_dir(), path)
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LocalBackupEntry {
    pub file_name: String,
    pub path: String,
    pub size_bytes: u64,
    pub modified_utc: String,
}

pub fn list_backups_in(base_dir: &Path) -> Vec<LocalBackupEntry> {
    let dir = base_dir.join("backups");
    let Ok(entries) = fs::read_dir(dir) else {
        return Vec::new();
    };
    let mut list: Vec<(std::time::SystemTime, LocalBackupEntry)> = entries
        .flatten()
        .filter_map(|e| {
            let p = e.path();
            let name = p.file_name()?.to_str()?.to_string();
            if !name.ends_with(".json") {
                return None;
            }
            let meta = e.metadata().ok()?;
            let mt = meta.modified().unwrap_or(std::time::SystemTime::UNIX_EPOCH);
            let dt: chrono::DateTime<chrono::Utc> = mt.into();
            Some((
                mt,
                LocalBackupEntry {
                    file_name: name,
                    path: p.to_string_lossy().to_string(),
                    size_bytes: meta.len(),
                    modified_utc: dt.format("%Y-%m-%d %H:%M:%S UTC").to_string(),
                },
            ))
        })
        .collect();
    list.sort_by(|a, b| b.0.cmp(&a.0));
    list.into_iter().take(20).map(|(_, x)| x).collect()
}

pub fn list_backups() -> Vec<LocalBackupEntry> {
    list_backups_in(&app_data_dir())
}

// ============================================================================
// Flea Cache
// ============================================================================

pub fn load_flea_cache(mode: &str) -> Option<FleaPricesPayload> {
    let fname = match mode {
        "regular" => "flea-regular.tsv",
        "pve" => "flea-pve.tsv",
        _ => return None,
    };
    let path = app_data_dir().join(fname);
    let (text, _) = read_text_with_recovery(&path)?;
    let mut payload = FleaPricesPayload {
        mode: mode.to_string(),
        ..Default::default()
    };
    for line in text.lines() {
        if let Some(rest) = line.strip_prefix('#') {
            payload.fetched_utc = rest.trim().to_string();
            continue;
        }
        let p: Vec<&str> = line.split('\t').collect();
        if p.len() < 6 || p[0].len() != 24 {
            continue;
        }
        let Ok(last) = p[1].parse::<i64>() else { continue };
        let Ok(avg) = p[2].parse::<i64>() else { continue };
        let Ok(w) = p[3].parse::<i32>() else { continue };
        let Ok(h) = p[4].parse::<i32>() else { continue };
        if p.len() >= 7 {
            payload.has_slot_data = true;
        }
        payload.items.insert(
            p[0].to_string(),
            FleaPrice {
                last,
                average: avg,
                width: w,
                height: h,
                updated: p[5].to_string(),
                slot_estimate: p.len() >= 7 && p[6] == "1",
            },
        );
    }
    if payload.items.len() >= 100 {
        Some(payload)
    } else {
        None
    }
}

pub fn save_flea_cache(mode: &str, payload: &FleaPricesPayload) -> Result<(), String> {
    let fname = match mode {
        "regular" => "flea-regular.tsv",
        "pve" => "flea-pve.tsv",
        _ => return Err("Unknown mode".into()),
    };
    let mut out = format!("#{}\n", payload.fetched_utc);
    for (id, p) in &payload.items {
        let upd = p.updated.replace(['\t', '\r', '\n'], "");
        out.push_str(&format!(
            "{}\t{}\t{}\t{}\t{}\t{}\t{}\n",
            id,
            p.last,
            p.average,
            p.width,
            p.height,
            upd,
            if p.slot_estimate { "1" } else { "0" }
        ));
    }
    atomic_write(&app_data_dir().join(fname), &out, false)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn temp_test_dir(tag: &str) -> PathBuf {
        let seq = TMP_SEQ.fetch_add(1, Ordering::Relaxed);
        let dir = std::env::temp_dir().join(format!("openraid_test_{}_{}_{}", tag, std::process::id(), seq));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        dir
    }

    #[test]
    fn modes_pvp_pve_spt_are_isolated_for_state_and_raid_plans() {
        let dir = temp_test_dir("modes");

        let mut pvp = AppState::default();
        pvp.character_level = 42;
        pvp.quest_state.insert("q_pvp".into(), 2);
        pvp.objective_state.insert("q_pvp.o1".into(), 3);
        pvp.custom_pins.insert(
            "customs".into(),
            vec![CustomPin { x: 12.5, z: -40.0, label: "Схрон | кусты".into() }],
        );
        pvp.map_notes.insert("customs".into(), "Строка 1\nСтрока 2".into());
        save_state_in(&dir, "pvp", &pvp).unwrap();

        let mut pve = AppState::default();
        pve.character_level = 18;
        pve.quest_state.insert("q_pve".into(), 1);
        save_state_in(&dir, "pve", &pve).unwrap();

        let mut spt = AppState::default();
        spt.character_level = 55;
        spt.quest_state.insert("q_spt".into(), 3);
        save_state_in(&dir, "spt", &spt).unwrap();

        let mut prep = RaidPrepStore::default();
        prep.mode = "pvp".into();
        prep.selected_map = "customs".into();
        prep.selected_quests.insert("q_pvp".into());
        prep.planned_raids.push(PlannedRaid {
            id: "r1".into(),
            name: "Таможня PvP".into(),
            map_key: "customs".into(),
            extract_name: "Блокпост".into(),
            quest_ids: vec!["q_pvp".into()],
        });
        prep.switch_to_mode("pve");
        prep.selected_map = "woods".into();
        prep.planned_raids.push(PlannedRaid {
            id: "r2".into(),
            name: "Лес PvE".into(),
            map_key: "woods".into(),
            extract_name: "Окраина".into(),
            quest_ids: vec!["q_pve".into()],
        });
        save_raid_prep_in(&dir, &prep).unwrap();

        let loaded_pvp = load_state_in(&dir, "pvp");
        let loaded_pve = load_state_in(&dir, "pve");
        let loaded_spt = load_state_in(&dir, "spt");
        assert_eq!(loaded_pvp.character_level, 42);
        assert_eq!(loaded_pve.character_level, 18);
        assert_eq!(loaded_spt.character_level, 55);
        assert_eq!(loaded_pvp.custom_pins["customs"][0].label, "Схрон | кусты");
        assert_eq!(loaded_pvp.map_notes["customs"], "Строка 1\nСтрока 2");
        assert!(!loaded_pve.quest_state.contains_key("q_pvp"));

        let prep_pvp = load_raid_prep_in(&dir, "pvp");
        let prep_pve = load_raid_prep_in(&dir, "pve");
        assert_eq!(prep_pvp.selected_map, "customs");
        assert_eq!(prep_pvp.planned_raids.len(), 1);
        assert_eq!(prep_pvp.planned_raids[0].name, "Таможня PvP");
        assert_eq!(prep_pve.selected_map, "woods");
        assert_eq!(prep_pve.planned_raids.len(), 1);
        assert_eq!(prep_pve.planned_raids[0].name, "Лес PvE");

        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn distinguishes_manually_absent_items_from_unrecorded_items_after_reload() {
        let dir = temp_test_dir("stash-zero");
        let mut prep = RaidPrepStore::default();
        prep.inventory_by_mode.entry("pvp".into()).or_default().insert("missing_key".into(), 0);
        prep.inventory_by_mode.entry("pve".into()).or_default().insert("missing_key".into(), 1);
        save_raid_prep_in(&dir, &prep).unwrap();
        let reloaded = load_raid_prep_in(&dir, "pvp");
        assert_eq!(reloaded.inventory_by_mode["pvp"].get("missing_key"), Some(&0));
        assert_eq!(reloaded.inventory_by_mode["pvp"].get("unknown_key"), None);
        assert_eq!(reloaded.inventory_by_mode["pve"].get("missing_key"), Some(&1));
        assert_eq!(reloaded.inventory_by_mode["spt"].get("missing_key"), None);
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn recovers_from_corrupted_primary_file_using_bak() {
        let dir = temp_test_dir("corrupt");
        let mut st = AppState::default();
        st.character_level = 31;
        st.quest_state.insert("5936d90786f7742b1420ba5b".into(), 2);
        save_state_in(&dir, "pvp", &st).unwrap();
        // Trigger a second save so .bak holds valid v1 state
        st.character_level = 32;
        save_state_in(&dir, "pvp", &st).unwrap();

        // Simulate power-loss NUL corruption on primary state.ini
        let primary = state_path_in(&dir, "pvp");
        fs::write(&primary, b"\x00\x00\x00truncated").unwrap();

        let recovered = load_state_in(&dir, "pvp");
        assert!(recovered.recovered_from_backup);
        assert_eq!(recovered.character_level, 31);
        assert_eq!(recovered.quest_state.get("5936d90786f7742b1420ba5b"), Some(&2));

        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn detects_conflict_between_two_instances_and_saves_separate_copy() {
        let dir = temp_test_dir("conflict");
        let mut s1 = AppState::default();
        s1.character_level = 10;
        save_state_in(&dir, "pvp", &s1).unwrap();

        // Instance A loads state (records hash for lvl 10)
        let mut inst_a = load_state_in(&dir, "pvp");

        // Instance B externally modifies state.ini on disk
        let path = state_path_in(&dir, "pvp");
        fs::write(&path, "player.level=25\nquest.other=2\n").unwrap();

        // Instance A tries to save its own edit without force -> must NOT overwrite Instance B!
        inst_a.character_level = 11;
        let err = save_state_checked_in(&dir, "pvp", &inst_a, false).unwrap_err();
        assert!(err.starts_with("CONFLICT:"));

        // Disk still has Instance B's changes intact
        let disk_text = fs::read_to_string(&path).unwrap();
        assert!(disk_text.contains("player.level=25"));

        // Instance A saves a separate conflict copy
        let copy_path = save_conflict_copy_in(&dir, "pvp", &inst_a).unwrap();
        assert!(copy_path.exists());
        let prev = preview_backup(copy_path.to_str().unwrap()).unwrap();
        assert_eq!(prev.profiles["pvp"].level, 11);

        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn backup_preview_does_not_mutate_progress_and_restore_creates_auto_backup() {
        let dir = temp_test_dir("backup");
        let mut orig = AppState::default();
        orig.character_level = 20;
        orig.quest_state.insert("q1".into(), 1);
        save_state_in(&dir, "pvp", &orig).unwrap();

        let archive_path = dir.join("exported.openraid.json");
        export_backup_in(&dir, archive_path.to_str().unwrap(), None).unwrap();

        // Now user progresses to level 35
        let mut current = load_state_in(&dir, "pvp");
        current.character_level = 35;
        current.quest_state.insert("q2".into(), 2);
        save_state_in(&dir, "pvp", &current).unwrap();

        // Previewing archive (and canceling) must NOT alter current progress (level 35)
        let preview = preview_backup(archive_path.to_str().unwrap()).unwrap();
        assert_eq!(preview.version, 3);
        assert_eq!(preview.profiles["pvp"].level, 20);
        assert_eq!(load_state_in(&dir, "pvp").character_level, 35);

        // Restoring archive restores level 20 AND creates an automatic pre-restore backup of level 35
        import_backup_in(&dir, archive_path.to_str().unwrap()).unwrap();
        assert_eq!(load_state_in(&dir, "pvp").character_level, 20);

        let backups = list_backups_in(&dir);
        assert!(!backups.is_empty());
        assert!(backups.iter().any(|b| b.file_name.starts_with("auto-before-restore")));

        let _ = fs::remove_dir_all(&dir);
    }
}
