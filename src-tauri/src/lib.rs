mod data_loader;
mod media;
mod wiki_media;
mod models;
mod quest_guide;
mod services;
mod route;
mod state_store;

use models::*;
use media::{image_mime, read_image, valid_id, MAX_IMAGE_BYTES};
use wiki_media::{article_parts, extract_gallery, norm_extract_key, plain_text, quest_article_sections, quest_gallery, RemotePhotoCandidate};
use services::{ScreenshotPositionEvent, ScreenshotWatcherHandle};
use std::collections::HashMap;
use std::fs::{self, File};
use std::io::Write;
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, OnceLock, RwLock};
use std::time::{Duration, Instant, SystemTime};
use tauri::{AppHandle, Emitter, Manager, State};
use tokio::sync::Semaphore;

pub struct AppContext {
    pub data: Arc<DataStore>,
    pub config: RwLock<AppConfig>,
    pub state: RwLock<AppState>,
    pub raid_prep: RwLock<RaidPrepStore>,
    pub watcher: ScreenshotWatcherHandle,
}

fn net_img_semaphore() -> &'static Semaphore {
    static SEM: OnceLock<Semaphore> = OnceLock::new();
    SEM.get_or_init(|| Semaphore::new(4))
}

fn neg_img_cache() -> &'static Mutex<HashMap<String, Instant>> {
    static NEG: OnceLock<Mutex<HashMap<String, Instant>>> = OnceLock::new();
    NEG.get_or_init(|| Mutex::new(HashMap::new()))
}

fn is_neg_cached(key: &str) -> bool {
    if let Ok(mut guard) = neg_img_cache().lock() {
        if let Some(&ts) = guard.get(key) {
            if ts.elapsed() < Duration::from_secs(300) {
                return true;
            }
            guard.remove(key);
        }
    }
    false
}

fn mark_neg_cached(key: String) {
    if let Ok(mut guard) = neg_img_cache().lock() {
        if guard.len() > 2000 {
            guard.retain(|_, ts| ts.elapsed() < Duration::from_secs(300));
        }
        guard.insert(key, Instant::now());
    }
}

fn clear_neg_cache() {
    if let Ok(mut guard) = neg_img_cache().lock() {
        guard.clear();
    }
}

const FANDOM_UA: &str = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36";

/// Fandom/GFU2 отдаёт 403 запросам без браузерного Referer, поэтому
/// все запросы к wiki идут с UA браузера и Referer'ом на escapefromtarkov.fandom.com.
fn fandom_headers() -> reqwest::header::HeaderMap {
    use reqwest::header::{HeaderValue, REFERER, USER_AGENT};
    let mut headers = reqwest::header::HeaderMap::new();
    headers.insert(USER_AGENT, HeaderValue::from_static(FANDOM_UA));
    headers.insert(REFERER, HeaderValue::from_static("https://escapefromtarkov.fandom.com/"));
    headers
}

fn media_client() -> Option<&'static reqwest::Client> {
    static HTTP: OnceLock<Option<reqwest::Client>> = OnceLock::new();
    HTTP.get_or_init(|| reqwest::Client::builder()
        .default_headers(fandom_headers())
        .timeout(Duration::from_secs(8))
        .build().ok()).as_ref()
}

async fn bounded_image_response(mut response: reqwest::Response) -> Option<(&'static str, Vec<u8>)> {
    if !response.status().is_success() || response.content_length().is_some_and(|n| n > MAX_IMAGE_BYTES as u64) {
        return None;
    }
    let mut bytes = Vec::new();
    while let Some(chunk) = response.chunk().await.ok()? {
        if chunk.len() > MAX_IMAGE_BYTES.saturating_sub(bytes.len()) {
            return None;
        }
        bytes.extend_from_slice(&chunk);
    }
    Some((image_mime(&bytes)?, bytes))
}

fn atomic_write_bytes(path: &Path, bytes: &[u8]) -> Result<(), String> {
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| e.to_string())?;
    }
    let pid = std::process::id();
    let nanos = SystemTime::now()
        .duration_since(SystemTime::UNIX_EPOCH)
        .map(|d| d.as_nanos())
        .unwrap_or(0);
    let fname = path.file_name().and_then(|n| n.to_str()).unwrap_or("asset");
    let tmp = path.with_file_name(format!(".{fname}.{pid}.{nanos}.tmp"));
    {
        let mut f = File::create(&tmp).map_err(|e| e.to_string())?;
        f.write_all(bytes).map_err(|e| {
            let _ = fs::remove_file(&tmp);
            e.to_string()
        })?;
        let _ = f.sync_all();
    }
    fs::rename(&tmp, path).map_err(|e| {
        let _ = fs::remove_file(&tmp);
        e.to_string()
    })
}

fn has_pending_exe_update() -> bool {
    std::env::current_exe()
        .ok()
        .and_then(|p| p.parent().map(|d| d.join("OpenRaid.next.exe").exists()))
        .unwrap_or(false)
}

#[derive(serde::Serialize)]
#[serde(rename_all = "camelCase")]
pub struct BootstrapPayload {
    pub data: Arc<DataStore>,
    pub config: AppConfig,
    pub state: AppState,
    pub raid_prep: RaidPrepStore,
    pub flea_regular: Option<FleaPricesPayload>,
    pub flea_pve: Option<FleaPricesPayload>,
    pub default_screenshot_folder: String,
    pub app_data_dir: String,
    pub app_version: String,
    pub build_time_utc: String,
    pub exe_path: String,
    pub cwd_path: String,
    pub has_pending_update: bool,
}

fn build_bootstrap_payload(ctx: &AppContext) -> BootstrapPayload {
    let config = ctx.config.read().unwrap().clone();
    let state = ctx.state.read().unwrap().clone();
    let raid_prep = ctx.raid_prep.read().unwrap().clone();
    let flea_regular = state_store::load_flea_cache("regular");
    let flea_pve = state_store::load_flea_cache("pve");
    let exe_path = std::env::current_exe()
        .ok()
        .map(data_loader::clean_windows_path)
        .map(|p| p.to_string_lossy().to_string())
        .unwrap_or_default();
    let cwd_path = std::env::current_dir()
        .ok()
        .map(data_loader::clean_windows_path)
        .map(|p| p.to_string_lossy().to_string())
        .unwrap_or_default();
    BootstrapPayload {
        data: Arc::clone(&ctx.data),
        config,
        state,
        raid_prep,
        flea_regular,
        flea_pve,
        default_screenshot_folder: services::default_screenshot_folder(),
        app_data_dir: state_store::app_data_dir().to_string_lossy().to_string(),
        app_version: env!("CARGO_PKG_VERSION").to_string(),
        build_time_utc: env!("OPENRAID_BUILD_UTC").to_string(),
        exe_path,
        cwd_path,
        has_pending_update: has_pending_exe_update(),
    }
}

#[tauri::command]
fn get_bootstrap(ctx: State<AppContext>) -> BootstrapPayload {
    build_bootstrap_payload(&ctx)
}

#[tauri::command]
fn save_config(ctx: State<AppContext>, app: AppHandle, config: AppConfig) -> Result<(), String> {
    let old_folder = ctx.config.read().unwrap().screenshot_folder.clone();
    let old_track = ctx.config.read().unwrap().screenshot_tracking;
    state_store::save_config(&config)?;
    let new_folder = if config.screenshot_folder.trim().is_empty() {
        services::default_screenshot_folder()
    } else {
        config.screenshot_folder.clone()
    };
    if config.screenshot_tracking != old_track || config.screenshot_folder != old_folder {
        if config.screenshot_tracking {
            ctx.watcher.start(&new_folder, app.clone());
        } else {
            ctx.watcher.stop();
        }
    }
    if let Some(win) = app.get_webview_window("main") {
        let _ = win.set_always_on_top(config.top_most);
    }
    *ctx.config.write().unwrap() = config;
    let _ = app.emit("sync-minimap", ());
    Ok(())
}

#[tauri::command]
fn save_state(
    ctx: State<AppContext>,
    app: AppHandle,
    state: AppState,
    force: Option<bool>,
) -> Result<(), String> {
    let profile = ctx.config.read().unwrap().active_profile.clone();
    state_store::save_state_checked(&profile, &state, force.unwrap_or(false))?;
    *ctx.state.write().unwrap() = state;
    let _ = app.emit("sync-minimap", ());
    Ok(())
}

#[tauri::command]
fn save_state_conflict_copy(ctx: State<AppContext>, state: AppState) -> Result<String, String> {
    let profile = ctx.config.read().unwrap().active_profile.clone();
    let path = state_store::save_conflict_copy(&profile, &state)?;
    Ok(path.to_string_lossy().to_string())
}

#[tauri::command]
fn reload_active_profile(ctx: State<AppContext>, app: AppHandle) -> AppState {
    let profile = ctx.config.read().unwrap().active_profile.clone();
    let fresh = state_store::load_state(&profile);
    *ctx.state.write().unwrap() = fresh.clone();
    let _ = app.emit("sync-minimap", ());
    fresh
}

#[derive(serde::Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SwitchProfilePayload {
    pub state: AppState,
    pub raid_prep: RaidPrepStore,
}

#[tauri::command]
fn switch_profile(ctx: State<AppContext>, app: AppHandle, profile: String) -> Result<SwitchProfilePayload, String> {
    let norm = RaidPrepStore::normalize_mode(&profile);
    {
        let mut cfg = ctx.config.write().unwrap();
        cfg.active_profile = norm.clone();
        state_store::save_config(&cfg)?;
    }
    let next_prep = {
        let mut prep = ctx.raid_prep.write().unwrap();
        prep.switch_to_mode(&norm);
        let _ = state_store::save_raid_prep(&prep);
        prep.clone()
    };
    let st = state_store::load_state(&norm);
    *ctx.state.write().unwrap() = st.clone();
    let _ = app.emit("sync-minimap", ());
    Ok(SwitchProfilePayload {
        state: st,
        raid_prep: next_prep,
    })
}

#[tauri::command]
fn save_raid_prep(ctx: State<AppContext>, raid_prep: RaidPrepStore) -> Result<(), String> {
    let mut updated = raid_prep;
    updated.flush_active_to_mode_data();
    state_store::save_raid_prep(&updated)?;
    *ctx.raid_prep.write().unwrap() = updated;
    Ok(())
}

#[tauri::command]
async fn fetch_flea_prices(mode: String) -> Result<FleaPricesPayload, String> {
    services::fetch_flea_prices(&mode).await
}

#[tauri::command]
fn sync_logs(ctx: State<AppContext>, logs_path: String) -> Result<services::LogSyncResult, String> {
    services::sync_eft_logs(&logs_path, &ctx.data)
}

#[tauri::command]
fn parse_spt_profile(path: String) -> Result<services::SptImportPreview, String> {
    services::parse_spt_profile(&path)
}

#[tauri::command]
fn create_local_backup(reason: String) -> Result<String, String> {
    let p = state_store::create_auto_backup(&reason)?;
    Ok(p.to_string_lossy().to_string())
}

#[tauri::command]
fn find_nav_path(
    ctx: State<AppContext>,
    map_key: String,
    from: Point2D,
    to: Point2D,
    access: Option<route::RouteAccess>,
) -> route::RouteLegResult {
    route::find_nav_path(&ctx.data, &map_key, from, to, access.as_ref())
}

#[tauri::command]
fn order_route_points(
    points: Vec<Point2D>,
    start: Option<Point2D>,
    end: Option<Point2D>,
) -> Vec<usize> {
    route::order_route_points(&points, start, end)
}

#[tauri::command]
fn find_latest_screenshot(folder: String) -> Option<ScreenshotPositionEvent> {
    let dir = if folder.trim().is_empty() {
        services::default_screenshot_folder()
    } else {
        folder
    };
    services::find_latest_screenshot(&dir)
}

#[tauri::command]
fn parse_screenshot_file(path: String) -> Option<ScreenshotPositionEvent> {
    services::parse_screenshot_filename(&path)
}

#[tauri::command]
fn set_always_on_top(app: AppHandle, on_top: bool) -> Result<(), String> {
    if let Some(win) = app.get_webview_window("main") {
        win.set_always_on_top(on_top).map_err(|e| e.to_string())?;
    }
    Ok(())
}

#[tauri::command]
fn set_fullscreen(app: AppHandle, fullscreen: bool) -> Result<(), String> {
    if let Some(win) = app.get_webview_window("main") {
        win.set_fullscreen(fullscreen).map_err(|e| e.to_string())?;
    }
    Ok(())
}

#[tauri::command]
fn get_integration_status(ctx: State<AppContext>) -> serde_json::Value {
    let cfg = ctx.config.read().unwrap();
    let logs_dir = if cfg.logs_path.trim().is_empty() {
        services::find_default_eft_logs()
    } else {
        let p = PathBuf::from(&cfg.logs_path);
        if p.is_dir() {
            Some(p)
        } else {
            None
        }
    };
    let ss_str = if cfg.screenshot_folder.trim().is_empty() {
        services::default_screenshot_folder()
    } else {
        cfg.screenshot_folder.clone()
    };
    let ss_dir = PathBuf::from(&ss_str);
    serde_json::json!({
        "logsFound": logs_dir.is_some(),
        "logsPath": logs_dir.map(|p| p.to_string_lossy().to_string()).unwrap_or_default(),
        "screenshotsFound": ss_dir.is_dir(),
        "screenshotsPath": ss_str,
    })
}

fn load_minimap_bounds() -> Option<(f64, f64, f64, f64)> {
    let p = state_store::app_data_dir().join("minimap_bounds.json");
    let txt = fs::read_to_string(p).ok()?;
    let v: serde_json::Value = serde_json::from_str(&txt).ok()?;
    if v.get("version").and_then(|v| v.as_u64()) != Some(2) { return None; }
    Some((
        v.get("x")?.as_f64()?,
        v.get("y")?.as_f64()?,
        v.get("w")?.as_f64()?.max(240.0),
        v.get("h")?.as_f64()?.max(240.0),
    ))
}

fn save_minimap_bounds(win: &tauri::WebviewWindow) {
    if let (Ok(pos), Ok(size), Ok(scale)) = (win.outer_position(), win.inner_size(), win.scale_factor()) {
        let doc = serde_json::json!({
            "version": 2,
            "x": pos.x as f64 / scale,
            "y": pos.y as f64 / scale,
            "w": size.width as f64 / scale,
            "h": size.height as f64 / scale,
        });
        if let Ok(txt) = serde_json::to_string(&doc) {
            let _ = state_store::atomic_write(&state_store::app_data_dir().join("minimap_bounds.json"), &txt, false);
        }
    }
}

fn toggle_minimap_internal(app: &AppHandle, show: Option<bool>) {
    if let Some(win) = app.get_webview_window("minimap") {
        let vis = win.is_visible().unwrap_or(true);
        let want_show = show.unwrap_or(!vis);
        if want_show {
            let _ = win.show();
            let _ = win.set_always_on_top(true);
        } else {
            save_minimap_bounds(&win);
            let _ = win.hide();
        }
        return;
    }
    if show == Some(false) {
        return;
    }
    let bounds = load_minimap_bounds();
    let (init_w, init_h) = bounds.map(|b| (b.2, b.3)).unwrap_or((390.0, 390.0));
    if let Ok(win) = tauri::WebviewWindowBuilder::new(
        app,
        "minimap",
        tauri::WebviewUrl::App("minimap.html".into()),
    )
    .title("OpenRaid Minimap")
    .inner_size(init_w, init_h)
    .min_inner_size(240.0, 240.0)
    .decorations(false)
    .always_on_top(true)
    .resizable(true)
    .skip_taskbar(true)
    .build()
    {
        if let Some((bx, by, _, _)) = bounds {
            let _ = win.set_position(tauri::Position::Logical(tauri::LogicalPosition::new(bx, by)));
        } else if let Ok(Some(mon)) = win.current_monitor() {
            let scale = mon.scale_factor();
            let sw = mon.size().width as f64 / scale;
            let sx = mon.position().x as f64 / scale;
            let sy = mon.position().y as f64 / scale;
            let _ = win.set_position(tauri::Position::Logical(tauri::LogicalPosition::new(
                sx + sw - init_w - 16.0,
                sy + 16.0,
            )));
        }
    }
}

#[tauri::command]
async fn toggle_minimap(app: AppHandle, show: Option<bool>) -> Result<(), String> {
    toggle_minimap_internal(&app, show);
    Ok(())
}

#[tauri::command]
fn drag_minimap(app: AppHandle) {
    if let Some(win) = app.get_webview_window("minimap") {
        let _ = win.start_dragging();
    }
}

#[tauri::command]
fn resize_minimap(app: AppHandle, delta: f64) -> Result<(), String> {
    let win = app.get_webview_window("minimap").ok_or("Мини-карта не открыта")?;
    let size = win.inner_size().map_err(|e| e.to_string())?;
    let scale = win.scale_factor().map_err(|e| e.to_string())?;
    let position = win.outer_position().map_err(|e| e.to_string())?;
    let width = (size.width as f64 / scale + delta).clamp(240.0, 1000.0);
    let height = (size.height as f64 / scale + delta).clamp(240.0, 1000.0);
    win.set_size(tauri::Size::Logical(tauri::LogicalSize::new(width, height))).map_err(|e| e.to_string())?;
    // Keep the right edge in place, so growing a top-right overlay stays on screen.
    let x = position.x as f64 / scale + size.width as f64 / scale - width;
    let y = position.y as f64 / scale;
    win.set_position(tauri::Position::Logical(tauri::LogicalPosition::new(x, y))).map_err(|e| e.to_string())?;
    save_minimap_bounds(&win);
    Ok(())
}

#[tauri::command]
fn export_backup(ctx: State<AppContext>, dest_path: String) -> Result<String, String> {
    // Ensure latest in-memory raid_prep is flushed first
    {
        let prep = ctx.raid_prep.read().unwrap().clone();
        let _ = state_store::save_raid_prep(&prep);
    }
    let target = state_store::export_backup_in(&state_store::app_data_dir(), &dest_path, Some("manual"))?;
    Ok(target.to_string_lossy().to_string())
}

#[tauri::command]
fn preview_backup(path: String) -> Result<state_store::BackupPreview, String> {
    state_store::preview_backup(&path)
}

#[tauri::command]
fn import_backup(ctx: State<AppContext>, app: AppHandle, path: String) -> Result<BootstrapPayload, String> {
    state_store::import_backup(&path)?;
    let cfg = state_store::load_config();
    let st = state_store::load_state(&cfg.active_profile);
    let prep = state_store::load_raid_prep_in(&state_store::app_data_dir(), &cfg.active_profile);
    *ctx.config.write().unwrap() = cfg;
    *ctx.state.write().unwrap() = st;
    *ctx.raid_prep.write().unwrap() = prep;
    let _ = app.emit("sync-minimap", ());
    Ok(build_bootstrap_payload(&ctx))
}

#[tauri::command]
fn list_backups() -> Vec<state_store::LocalBackupEntry> {
    state_store::list_backups()
}

#[tauri::command]
fn reset_profile(ctx: State<AppContext>, app: AppHandle) -> Result<AppState, String> {
    let _ = state_store::create_auto_backup("before-reset");
    let profile = ctx.config.read().unwrap().active_profile.clone();
    let empty = AppState::default();
    state_store::save_state_checked(&profile, &empty, true)?;
    *ctx.state.write().unwrap() = empty.clone();
    let _ = app.emit("sync-minimap", ());
    Ok(empty)
}

#[tauri::command]
fn save_weapon_build(path: String, weapon_id: String, parts: HashMap<String, String>) -> Result<(), String> {
    let doc = serde_json::json!({
        "version": 1,
        "weaponId": weapon_id,
        "parts": parts,
    });
    let text = serde_json::to_string_pretty(&doc).map_err(|e| e.to_string())?;
    state_store::atomic_write(PathBuf::from(path).as_path(), &text, false)
}

#[tauri::command]
fn load_weapon_build(path: String) -> Result<serde_json::Value, String> {
    let text = fs::read_to_string(&path).map_err(|e| e.to_string())?;
    serde_json::from_str(&text).map_err(|e| e.to_string())
}

#[tauri::command]
fn load_meta_builds() -> Option<serde_json::Value> {
    let p = state_store::app_data_dir().join("meta_builds.json");
    let text = fs::read_to_string(p).ok()?;
    serde_json::from_str(&text).ok()
}

#[tauri::command]
fn load_hideout() -> Option<serde_json::Value> {
    let p = state_store::app_data_dir().join("hideout.json");
    let text = fs::read_to_string(p).ok()?;
    serde_json::from_str(&text).ok()
}

#[tauri::command]
async fn fetch_hideout() -> Result<serde_json::Value, String> {
    let query = r#"{
      hideoutStations(lang: ru) {
        id
        name
        levels {
          level
          itemRequirements {
            count
            item { id name shortName avg24hPrice lastLowPrice }
          }
        }
      }
      crafts(lang: ru) {
        id
        level
        duration
        station { id name }
        requiredItems {
          count
          item { id name shortName avg24hPrice lastLowPrice }
        }
        rewardItems {
          count
          item { id name shortName avg24hPrice lastLowPrice }
        }
      }
    }"#;
    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(20))
        .build()
        .map_err(|e| e.to_string())?;
    let resp = client
        .post("https://api.tarkov.dev/graphql")
        .json(&serde_json::json!({ "query": query }))
        .send()
        .await
        .map_err(|e| e.to_string())?;
    let json: serde_json::Value = resp.json().await.map_err(|e| e.to_string())?;
    let data_obj = json.get("data").ok_or_else(|| "Некорректный ответ tarkov.dev".to_string())?;
    let stations = data_obj.get("hideoutStations").cloned().unwrap_or(serde_json::json!([]));
    let crafts = data_obj.get("crafts").cloned().unwrap_or(serde_json::json!([]));
    let payload = serde_json::json!({
        "updatedAt": chrono::Utc::now().to_rfc3339(),
        "stations": stations,
        "crafts": crafts,
    });
    let cache_path = state_store::app_data_dir().join("hideout.json");
    let text = serde_json::to_string(&payload).map_err(|e| e.to_string())?;
    let _ = state_store::atomic_write(&cache_path, &text, false);
    Ok(payload)
}

#[tauri::command]
async fn fetch_meta_builds() -> Result<serde_json::Value, String> {
    let query = r#"{
      items(types: [preset], lang: ru) {
        id
        name
        shortName
        avg24hPrice
        lastLowPrice
        properties {
          ... on ItemPropertiesPreset {
            baseItem { id name shortName }
          }
        }
        containsItems {
          count
          item { id name shortName avg24hPrice lastLowPrice }
        }
      }
    }"#;
    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(20))
        .build()
        .map_err(|e| e.to_string())?;
    let resp = client
        .post("https://api.tarkov.dev/graphql")
        .json(&serde_json::json!({ "query": query }))
        .send()
        .await
        .map_err(|e| e.to_string())?;
    let json: serde_json::Value = resp.json().await.map_err(|e| e.to_string())?;
    let items = json
        .get("data")
        .and_then(|d| d.get("items"))
        .cloned()
        .ok_or_else(|| "Некорректный ответ tarkov.dev".to_string())?;
    let payload = serde_json::json!({
        "updatedAt": chrono::Utc::now().to_rfc3339(),
        "presets": items,
    });
    let cache_path = state_store::app_data_dir().join("meta_builds.json");
    let text = serde_json::to_string(&payload).map_err(|e| e.to_string())?;
    let _ = state_store::atomic_write(&cache_path, &text, false);
    Ok(payload)
}

// ============================================================================
// Verified Extract & Quest Photos (Multi-photo, Captions, 403/Offline Aware)
// ============================================================================

#[derive(Debug, Clone, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
struct MapExtractWikiIndex {
    pub updated_utc: String,
    pub source_url: String,
    pub entries: HashMap<String, Vec<RemotePhotoCandidate>>,
}

#[derive(Debug, Clone, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VerifiedPhotoItem {
    pub url: String,
    pub caption: String,
}

#[derive(Debug, Clone, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
struct VerifiedPhotoMeta {
    pub updated_utc: String,
    pub source_url: String,
    pub files: Vec<(String, String)>, // (file_name, caption)
}

#[derive(Debug, Clone, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PhotoFetchResult {
    pub status: String, // "ok" | "empty" | "forbidden" | "offline" | "error"
    pub reason: String,
    pub source_name: String,
    pub source_url: String,
    pub updated_utc: String,
    pub photos: Vec<VerifiedPhotoItem>,
}

fn wiki_page_for_map(map_key: &str) -> Option<&'static str> {
    match map_key {
        "customs" => Some("Таможня"),
        "woods" => Some("Лес"),
        "interchange" => Some("Развязка"),
        "shoreline" => Some("Берег"),
        "lighthouse" => Some("Маяк"),
        "reserve" => Some("Резерв"),
        "ground-zero" => Some("Эпицентр"),
        "streets-of-tarkov" => Some("Улицы_Таркова"),
        "factory" => Some("Завод"),
        "lab" => Some("Лаборатория"),
        _ => None,
    }
}


pub fn deterministic_photo_prefix(scope: &str, map_or_quest: &str, point_id: &str, exact_name: &str) -> String {
    let safe_scope: String = scope.chars().filter(|c| c.is_ascii_alphanumeric() || *c == '_').collect();
    let safe_mk: String = map_or_quest
        .chars()
        .filter(|c| c.is_ascii_alphanumeric() || *c == '-')
        .take(24)
        .collect();
    let payload = format!("{scope}|{map_or_quest}|{point_id}|{}", norm_extract_key(exact_name));
    let hash = state_store::fnv1a64(payload.as_bytes());
    format!("{safe_scope}_{safe_mk}_{hash:016x}")
}

pub fn lookup_exact_extract_candidates(
    entries: &HashMap<String, Vec<RemotePhotoCandidate>>,
    extract_name: &str,
) -> Vec<RemotePhotoCandidate> {
    let full = norm_extract_key(extract_name);
    if let Some(v) = entries.get(&full) {
        return v.clone();
    }
    // Only ignore recognized faction suffixes, never important exit conditions.
    if let Some((before, tag)) = extract_name.strip_suffix(')').and_then(|n| n.rsplit_once('(')) {
        let base = norm_extract_key(before);
        if base.chars().count() >= 4
            && matches!(norm_extract_key(tag).as_str(), "чвк" | "дикие" | "дикий" | "pmc" | "scav")
        {
            if let Some(v) = entries.get(&base) { return v.clone(); }
        }
    }

    Vec::new()
}


fn verified_photos_dir() -> PathBuf {
    let d = state_store::app_data_dir().join("verified_photos");
    let _ = fs::create_dir_all(&d);
    d
}

fn load_cached_verified_photos(prefix: &str) -> Option<PhotoFetchResult> {
    let dir = verified_photos_dir();
    let meta_path = dir.join(format!("{prefix}.meta.json"));
    let txt = fs::read_to_string(&meta_path).ok()?;
    let meta: VerifiedPhotoMeta = serde_json::from_str(&txt).ok()?;
    if meta.files.is_empty() {
        return None;
    }
    let mut photos = Vec::new();
    for (fname, caption) in &meta.files {
        let fpath = dir.join(fname);
        if read_image(&fpath).is_none() {
            // Keep the remaining good photos available without network access.
            continue;
        }
        photos.push(VerifiedPhotoItem {
            url: format!("http://openraid.localhost/photo_cache/{}", urlencoding::encode(fname)),
            caption: caption.clone(),
        });
    }
    if photos.is_empty() {
        return None;
    }
    Some(PhotoFetchResult {
        status: "ok".into(),
        reason: String::new(),
        source_name: "Escape from Tarkov Wiki".into(),
        source_url: meta.source_url,
        updated_utc: meta.updated_utc,
        photos,
    })
}

async fn download_and_cache_candidates(
    prefix: &str,
    source_url: &str,
    candidates: &[RemotePhotoCandidate],
) -> PhotoFetchResult {
    if candidates.is_empty() {
        return PhotoFetchResult {
            status: "empty".into(),
            reason: "В проверенном источнике фотографии для этой точки не указаны.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: source_url.to_string(),
            updated_utc: String::new(),
            photos: Vec::new(),
        };
    }

    let Some(client) = media_client() else {
        return PhotoFetchResult {
            status: "error".into(),
            reason: "Не удалось инициализировать сетевой клиент.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: source_url.to_string(),
            updated_utc: String::new(),
            photos: Vec::new(),
        };
    };

    let dir = verified_photos_dir();
    let mut saved_files: Vec<(String, String)> = Vec::new();
    let mut photos: Vec<VerifiedPhotoItem> = Vec::new();
    let mut saw_403 = false;
    let mut saw_net_err = false;
    let mut saw_rate_limit = false;

    for cand in candidates.iter().take(24) {
        let _permit = net_img_semaphore().acquire().await;
        match client.get(&cand.remote_url).send().await {
            Ok(resp) => {
                let code = resp.status();
                if code == reqwest::StatusCode::FORBIDDEN {
                    saw_403 = true;
                    break;
                }
                if code.as_u16() == 429 {
                    saw_rate_limit = true;
                    break;
                }
                if let Some((_, bytes)) = bounded_image_response(resp).await {
                    let photo_key = state_store::fnv1a64(cand.remote_url.as_bytes());
                    let fname = format!("{prefix}_{photo_key:016x}.img");
                    let fpath = dir.join(&fname);
                    if atomic_write_bytes(&fpath, &bytes).is_ok() {
                        saved_files.push((fname.clone(), cand.caption.clone()));
                        photos.push(VerifiedPhotoItem {
                            url: format!("http://openraid.localhost/photo_cache/{}", urlencoding::encode(&fname)),
                            caption: cand.caption.clone(),
                        });
                    }
                }
            }

            Err(_) => {
                saw_net_err = true;
                break;
            }
        }
    }

    if !photos.is_empty() {
        let interrupted = saw_rate_limit || saw_403 || saw_net_err;
        let old_meta = dir.join(format!("{prefix}.meta.json"));
        if interrupted {
            // Keep decodable files from the previous refresh, even if the
            // provider stopped partway through today's download.
            if let Some(old) = fs::read_to_string(&old_meta).ok().and_then(|txt| serde_json::from_str::<VerifiedPhotoMeta>(&txt).ok()) {
                for (fname, caption) in old.files {
                    if saved_files.len() >= 24 { break; }
                    if !saved_files.iter().any(|(name, _)| name == &fname) && read_image(&dir.join(&fname)).is_some() {
                        photos.push(VerifiedPhotoItem { url: format!("http://openraid.localhost/photo_cache/{}", urlencoding::encode(&fname)), caption: caption.clone() });
                        saved_files.push((fname, caption));
                    }
                }
            }
        }
        let updated_utc = chrono::Utc::now().format("%Y-%m-%d %H:%M UTC").to_string();
        let meta = VerifiedPhotoMeta {
            updated_utc: updated_utc.clone(),
            source_url: source_url.to_string(),
            files: saved_files,
        };
        if let Ok(txt) = serde_json::to_string_pretty(&meta) {
            let _ = state_store::atomic_write(&dir.join(format!("{prefix}.meta.json")), &txt, false);
        }
        return PhotoFetchResult {
            status: if saw_rate_limit { "rate_limit" } else if saw_403 { "forbidden" } else if saw_net_err { "offline" } else { "ok" }.into(),
            reason: if saw_rate_limit { "Wiki ограничила загрузку (HTTP 429); показаны доступные и сохранённые снимки." }
                else if saw_403 { "Источник не отдал часть фото (HTTP 403); показаны доступные и сохранённые снимки." }
                else if saw_net_err { "Загрузка прервалась; показаны доступные и сохранённые снимки." } else { "" }.into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: source_url.to_string(),
            updated_utc,
            photos,
        };
    }

    if saw_rate_limit {
        PhotoFetchResult {
            status: "rate_limit".into(),
            reason: "Источник просит снизить частоту запросов (HTTP 429).".into(),
            source_name: "Escape from Tarkov Wiki".into(), source_url: source_url.to_string(),
            updated_utc: String::new(), photos: Vec::new(),
        }
    } else if saw_403 {
        PhotoFetchResult {
            status: "forbidden".into(),
            reason: "Источник отклонил загрузку изображения (HTTP 403). Ограничения источника не обходятся — вы можете открыть страницу напрямую.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: source_url.to_string(),
            updated_utc: String::new(),
            photos: Vec::new(),
        }
    } else if saw_net_err {
        PhotoFetchResult {
            status: "offline".into(),
            reason: "Нет подключения к интернету или истекло время ожидания ответа источника.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: source_url.to_string(),
            updated_utc: String::new(),
            photos: Vec::new(),
        }
    } else {
        PhotoFetchResult {
            status: "error".into(),
            reason: "Не удалось получить корректный файл изображения из источника.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: source_url.to_string(),
            updated_utc: String::new(),
            photos: Vec::new(),
        }
    }
}

async fn get_map_extract_wiki_index(map_key: &str, force_refresh: bool) -> Result<MapExtractWikiIndex, (String, String, String)> {
    let Some(page) = wiki_page_for_map(map_key) else {
        return Err(("empty".into(), "Для выбранной локации страница выходов не настроена.".into(), String::new()));
    };
    let source_url = format!("https://escapefromtarkov.fandom.com/ru/wiki/{}", urlencoding::encode(page));
    let cache_dir = state_store::app_data_dir().join("extract_cache_v5");
    let _ = fs::create_dir_all(&cache_dir);
    let safe_mk: String = map_key.chars().filter(|c| c.is_ascii_alphanumeric() || *c == '-').collect();
    let cache_file = cache_dir.join(format!("{safe_mk}.json"));

    if !force_refresh {
        if let Ok(txt) = fs::read_to_string(&cache_file) {
            if let Ok(idx) = serde_json::from_str::<MapExtractWikiIndex>(&txt) {
                return Ok(idx);
            }
        }
    }

    let api_url = format!(
        "https://escapefromtarkov.fandom.com/ru/api.php?action=parse&page={}&prop=text&format=json",
        urlencoding::encode(page)
    );
    let client = reqwest::Client::builder()
        .default_headers(fandom_headers())
        .timeout(Duration::from_secs(12))
        .build()
        .map_err(|e| ("error".to_string(), e.to_string(), source_url.clone()))?;

    let resp = client
        .get(&api_url)
        .send()
        .await
        .map_err(|_| ("offline".to_string(), "Нет подключения к сети при обращении к Tarkov Wiki.".to_string(), source_url.clone()))?;

    if resp.status() == reqwest::StatusCode::FORBIDDEN {
        return Err((
            "forbidden".into(),
            "Tarkov Wiki вернула HTTP 403 при запросе таблицы выходов.".into(),
            source_url,
        ));
    }
    if resp.status().as_u16() == 429 {
        return Err(("rate_limit".into(), "Wiki просит снизить частоту запросов (HTTP 429).".into(), source_url));
    }
    if !resp.status().is_success() {
        return Err((
            "error".into(),
            format!("Ошибка ответа источника (HTTP {}).", resp.status().as_u16()),
            source_url,
        ));
    }

    let json: serde_json::Value = resp
        .json()
        .await
        .map_err(|_| ("error".to_string(), "Некорректный JSON-ответ источника.".to_string(), source_url.clone()))?;

    let html = json
        .get("parse")
        .and_then(|p| p.get("text"))
        .and_then(|t| t.get("*"))
        .and_then(|s| s.as_str())
        .unwrap_or("");

    let entries = extract_gallery(html);

    let index = MapExtractWikiIndex {
        updated_utc: chrono::Utc::now().format("%Y-%m-%d %H:%M UTC").to_string(),
        source_url,
        entries,
    };
    if let Ok(txt) = serde_json::to_string_pretty(&index) {
        let _ = state_store::atomic_write(&cache_file, &txt, false);
    }
    Ok(index)
}

async fn resolve_extract_photos_internal(
    map_key: &str,
    extract_id: &str,
    extract_name: &str,
    force_refresh: bool,
) -> PhotoFetchResult {
    let prefix = deterministic_photo_prefix("ext2", map_key, extract_id, extract_name);
    if !force_refresh {
        if let Some(cached) = load_cached_verified_photos(&prefix) {
            return cached;
        }
    }
    match get_map_extract_wiki_index(map_key, force_refresh).await {
        Ok(idx) => {
            let cands = lookup_exact_extract_candidates(&idx.entries, extract_name);
            download_and_cache_candidates(&prefix, &idx.source_url, &cands).await
        }
        Err((status, reason, source_url)) => PhotoFetchResult {
            status,
            reason,
            source_name: "Escape from Tarkov Wiki".into(),
            source_url,
            updated_utc: String::new(),
            photos: Vec::new(),
        },
    }
}

async fn resolve_quest_photos_internal(
    data: &DataStore,
    quest_id: &str,
    force_refresh: bool,
) -> PhotoFetchResult {
    let clean_qid = quest_id;
    if !valid_id(clean_qid) {
        return PhotoFetchResult {
            status: "empty".into(),
            reason: "Некорректный ID задания.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: String::new(),
            updated_utc: String::new(),
            photos: Vec::new(),
        };
    }

    let wiki_url = data
        .quests
        .iter()
        .find(|x| x.id == clean_qid)
        .map(|x| {
            if !x.wiki_url.is_empty() {
                x.wiki_url.clone()
            } else {
                x.requirements.as_ref().map(|r| r.wiki_url.clone()).unwrap_or_default()
            }
        })
        .unwrap_or_default();

    let prefix = deterministic_photo_prefix("qst2", clean_qid, clean_qid, clean_qid);
    if !force_refresh {
        if let Some(cached) = load_cached_verified_photos(&prefix) {
            return cached;
        }
    }

    let Some((lang, page)) = article_parts(&wiki_url) else {
        return PhotoFetchResult {
            status: "empty".into(),
            reason: "У задания нет ссылки на статью Escape from Tarkov Wiki.".into(),
            source_name: "Escape from Tarkov Wiki".into(),
            source_url: wiki_url,
            updated_utc: String::new(),
            photos: Vec::new(),
        };
    };
    let page_decoded = urlencoding::decode(page)
        .map(|c| c.into_owned())
        .unwrap_or_else(|_| page.to_string());
    let wiki_api = if lang.is_empty() { "https://escapefromtarkov.fandom.com/api.php".to_string() }
        else { format!("https://escapefromtarkov.fandom.com/{lang}/api.php") };
    let cache_dir = state_store::app_data_dir().join("quest_wiki_cache_v3");
    let _ = fs::create_dir_all(&cache_dir);
    let cache_file = cache_dir.join(format!("{clean_qid}.json"));

    let mut cached_cands: Option<Vec<RemotePhotoCandidate>> = None;
    if !force_refresh {
        if let Ok(txt) = fs::read_to_string(&cache_file) {
            cached_cands = serde_json::from_str::<Vec<RemotePhotoCandidate>>(&txt).ok();
        }
    }

    let candidates = if let Some(c) = cached_cands {
        c
    } else {
        let api_url = format!(
            "{wiki_api}?action=parse&page={}&redirects=1&prop=text&format=json",
            urlencoding::encode(&page_decoded)
        );
        let Ok(client) = reqwest::Client::builder()
            .default_headers(fandom_headers())
            .timeout(Duration::from_secs(12))
            .build()
        else {
            return PhotoFetchResult {
                status: "error".into(),
                reason: "Ошибка инициализации HTTP-клиента.".into(),
                source_name: "Escape from Tarkov Wiki".into(),
                source_url: wiki_url,
                updated_utc: String::new(),
                photos: Vec::new(),
            };
        };

        let resp = match client.get(&api_url).send().await {
            Ok(r) => r,
            Err(_) => {
                return PhotoFetchResult {
                    status: "offline".into(),
                    reason: "Нет подключения к сети при обращении к Tarkov Wiki.".into(),
                    source_name: "Escape from Tarkov Wiki".into(),
                    source_url: wiki_url,
                    updated_utc: String::new(),
                    photos: Vec::new(),
                };
            }
        };

        if resp.status() == reqwest::StatusCode::FORBIDDEN {
            return PhotoFetchResult {
                status: "forbidden".into(),
                reason: "Источник Tarkov Wiki отклонил запрос (HTTP 403). Откройте статью напрямую по ссылке.".into(),
                source_name: "Escape from Tarkov Wiki".into(),
                source_url: wiki_url,
                updated_utc: String::new(),
                photos: Vec::new(),
            };
        }

        if resp.status().as_u16() == 429 {
            return PhotoFetchResult { status: "rate_limit".into(), reason: "Wiki просит снизить частоту запросов (HTTP 429).".into(),
                source_name: "Escape from Tarkov Wiki".into(), source_url: wiki_url, updated_utc: String::new(), photos: Vec::new() };
        }
        let Ok(json) = resp.json::<serde_json::Value>().await else {
            return PhotoFetchResult {
                status: "error".into(),
                reason: "Некорректный ответ источника.".into(),
                source_name: "Escape from Tarkov Wiki".into(),
                source_url: wiki_url,
                updated_utc: String::new(),
                photos: Vec::new(),
            };
        };

        if let Some(error) = json.get("error").and_then(|value| value.get("code")).and_then(|v| v.as_str()) {
            return PhotoFetchResult {
                status: if error == "missingtitle" { "empty" } else { "error" }.into(),
                reason: if error == "missingtitle" { "Wiki не нашла статью по ссылке из базы." } else { "Wiki вернула ошибку вместо статьи." }.into(),
                source_name: "Escape from Tarkov Wiki".into(),
                source_url: wiki_url,
                updated_utc: String::new(),
                photos: Vec::new(),
            };
        }
        let html = json
            .get("parse")
            .and_then(|p| p.get("text"))
            .and_then(|t| t.get("*"))
            .and_then(|s| s.as_str())
            .unwrap_or("");
        let list = quest_gallery(html);

        if let Ok(txt) = serde_json::to_string_pretty(&list) {
            let _ = state_store::atomic_write(&cache_file, &txt, false);
        }
        list
    };

    download_and_cache_candidates(&prefix, &wiki_url, &candidates).await
}

fn keep_cached_photos(result: PhotoFetchResult, fallback: Option<PhotoFetchResult>) -> PhotoFetchResult {
    if !result.photos.is_empty() {
        return result;
    }
    if let Some(mut cached) = fallback {
        cached.reason = format!("Не удалось обновить. Показаны сохранённые фотографии. {}", result.reason);
        cached
    } else {
        result
    }
}

#[tauri::command]
async fn get_extract_photos(
    map_key: String,
    extract_id: String,
    extract_name: String,
    force_refresh: Option<bool>,
) -> Result<PhotoFetchResult, String> {
    let refresh = force_refresh.unwrap_or(false);
    let fallback = refresh.then(|| load_cached_verified_photos(&deterministic_photo_prefix("ext2", &map_key, &extract_id, &extract_name))).flatten();
    let result = resolve_extract_photos_internal(&map_key, &extract_id, &extract_name, refresh).await;
    Ok(keep_cached_photos(result, fallback))
}

#[tauri::command]
async fn get_quest_photos(
    ctx: State<'_, AppContext>,
    quest_id: String,
    force_refresh: Option<bool>,
) -> Result<PhotoFetchResult, String> {
    let data = Arc::clone(&ctx.data);
    let refresh = force_refresh.unwrap_or(false);
    let fallback = refresh.then(|| load_cached_verified_photos(&deterministic_photo_prefix("qst2", &quest_id, &quest_id, &quest_id))).flatten();
    let result = resolve_quest_photos_internal(&data, &quest_id, refresh).await;
    Ok(keep_cached_photos(result, fallback))
}

#[tauri::command]
async fn fetch_quest_photos(ctx: State<'_, AppContext>, quest_id: String) -> Result<Vec<String>, String> {
    let data = Arc::clone(&ctx.data);
    let res = resolve_quest_photos_internal(&data, &quest_id, false).await;
    Ok(res.photos.into_iter().map(|p| p.url).collect())
}

// ============================================================================
// Quest Wiki Article — полное описание и прохождение задания из Tarkov Wiki
// ============================================================================

#[derive(serde::Serialize, serde::Deserialize, Clone)]
#[serde(rename_all = "camelCase")]
struct QuestWikiSection {
    heading: String,
    html: String,
}

#[derive(serde::Serialize, Clone)]
#[serde(rename_all = "camelCase")]
struct QuestWikiResult {
    status: String,
    reason: String,
    source_url: String,
    updated_utc: String,
    title: String,
    sections: Vec<QuestWikiSection>,
}

#[derive(serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
struct CachedQuestWiki {
    status: String,
    reason: String,
    source_url: String,
    updated_utc: String,
    title: String,
    sections: Vec<QuestWikiSection>,
}

fn quest_wiki_cache_path(quest_id: &str) -> PathBuf {
    state_store::app_data_dir()
        .join("quest_wiki_content_v1")
        .join(format!("{quest_id}.json"))
}

async fn resolve_quest_wiki_internal(
    data: &DataStore,
    quest_id: &str,
    force_refresh: bool,
) -> QuestWikiResult {
    let empty = |reason: &str, source_url: String| QuestWikiResult {
        status: "empty".into(),
        reason: reason.into(),
        source_url,
        updated_utc: String::new(),
        title: String::new(),
        sections: Vec::new(),
    };
    let failed = |status: &str, reason: &str, source_url: String| QuestWikiResult {
        status: status.into(),
        reason: reason.into(),
        source_url,
        updated_utc: String::new(),
        title: String::new(),
        sections: Vec::new(),
    };

    let quest = data.quests.iter().find(|x| x.id == quest_id);
    let wiki_url = quest
        .map(|x| {
            if !x.wiki_url.is_empty() {
                x.wiki_url.clone()
            } else {
                x.requirements.as_ref().map(|r| r.wiki_url.clone()).unwrap_or_default()
            }
        })
        .unwrap_or_default();

    let Some((lang, page)) = article_parts(&wiki_url) else {
        return empty("Для этого задания нет ссылки на статью в Tarkov Wiki.", wiki_url);
    };

    let cache_path = quest_wiki_cache_path(quest_id);
    if !force_refresh {
        if let Ok(txt) = fs::read_to_string(&cache_path) {
            if let Ok(cached) = serde_json::from_str::<CachedQuestWiki>(&txt) {
                if cached.status == "ok" && !cached.sections.is_empty() {
                    return QuestWikiResult {
                        status: cached.status,
                        reason: cached.reason,
                        source_url: cached.source_url,
                        updated_utc: cached.updated_utc,
                        title: cached.title,
                        sections: cached.sections,
                    };
                }
            }
        }
    }

    let page_decoded = urlencoding::decode(&page)
        .map(|c| c.into_owned())
        .unwrap_or_else(|_| page.to_string());
    let api_root = if lang.is_empty() {
        "https://escapefromtarkov.fandom.com"
    } else {
        match lang.strip_prefix('-') {
            Some(_) => "https://escapefromtarkov.fandom.com",
            None => &format!("https://escapefromtarkov.fandom.com/{lang}"),
        }
    };
    let api_url = format!(
        "{api_root}/api.php?action=parse&page={}&redirects=1&prop=text&format=json",
        urlencoding::encode(&page_decoded)
    );

    let client = match reqwest::Client::builder()
        .default_headers(fandom_headers())
        .timeout(Duration::from_secs(15))
        .build()
    {
        Ok(c) => c,
        Err(e) => return failed("error", &format!("HTTP-клиент: {e}"), wiki_url_link(&wiki_url)),
    };
    let resp = match client.get(&api_url).send().await {
        Ok(r) => r,
        Err(e) => return failed("offline", &format!("Tarkov Wiki недоступна — проверьте подключение. ({e})"), wiki_url_link(&wiki_url)),
    };
    let status_code = resp.status();
    if status_code == reqwest::StatusCode::FORBIDDEN {
        return failed("forbidden", "Tarkov Wiki отклонила запрос (HTTP 403).", wiki_url_link(&wiki_url));
    }
    if status_code.as_u16() == 429 {
        return failed("rate_limit", "Tarkov Wiki ограничивает частоту запросов (HTTP 429).", wiki_url_link(&wiki_url));
    }
    if !status_code.is_success() {
        return failed(
            "error",
            &format!("Tarkov Wiki вернула HTTP {}.", status_code.as_u16()),
            wiki_url_link(&wiki_url),
        );
    }
    let json: serde_json::Value = match resp.json().await {
        Ok(v) => v,
        Err(_) => return failed("error", "Некорректный ответ Tarkov Wiki.", wiki_url_link(&wiki_url)),
    };
    if let Some(err) = json.get("error").and_then(|e| e.get("code")).and_then(|c| c.as_str()) {
        return if err == "missingtitle" {
            empty("Статья в Tarkov Wiki не найдена.", wiki_url_link(&wiki_url))
        } else {
            failed("error", "Tarkov Wiki вернула ошибку вместо статьи.", wiki_url_link(&wiki_url))
        };
    }
    let html = json
        .pointer("/parse/text/*")
        .and_then(|t| t.as_str())
        .unwrap_or("");
    let title = json
        .pointer("/parse/title")
        .and_then(|t| t.as_str())
        .map(|t| plain_text(&format!("<i>{t}</i>")))
        .unwrap_or_default();

    let sections = quest_article_sections(html)
        .into_iter()
        .map(|s| QuestWikiSection {
            heading: s.heading,
            html: s.html,
        })
        .collect::<Vec<_>>();

    if sections.is_empty() {
        return failed("empty", "В статье нет текстового содержимого.", wiki_url_link(&wiki_url));
    }

    let result = QuestWikiResult {
        status: "ok".into(),
        reason: String::new(),
        source_url: wiki_url_link(&wiki_url),
        updated_utc: chrono::Utc::now().format("%Y-%m-%d %H:%M UTC").to_string(),
        title,
        sections: sections.clone(),
    };
    if let Ok(txt) = serde_json::to_string(&CachedQuestWiki {
        status: result.status.clone(),
        reason: result.reason.clone(),
        source_url: result.source_url.clone(),
        updated_utc: result.updated_utc.clone(),
        title: result.title.clone(),
        sections: result.sections.clone(),
    }) {
        let _ = fs::create_dir_all(cache_path.parent().unwrap());
        let _ = fs::write(&cache_path, txt);
    }
    result
}

fn wiki_url_link(base: &str) -> String {
    if base.is_empty() {
        String::new()
    } else {
        base.to_string()
    }
}

#[tauri::command]
async fn get_quest_wiki_article(
    ctx: State<'_, AppContext>,
    quest_id: String,
    force_refresh: Option<bool>,
) -> Result<QuestWikiResult, String> {
    let data = Arc::clone(&ctx.data);
    let result = resolve_quest_wiki_internal(&data, &quest_id, force_refresh.unwrap_or(false)).await;
    Ok(result)
}

// ============================================================================
// Quest Guide Photos — статический бандл Raid OS (кэш-first, wiki — fallback)
// ============================================================================

#[tauri::command]
async fn get_quest_guide_photos(
    quest_id: String,
    force_refresh: Option<bool>,
) -> Result<PhotoFetchResult, String> {
    let refresh = force_refresh.unwrap_or(false);
    let prefix = deterministic_photo_prefix("qgd", &quest_id, &quest_id, &quest_id);
    let fallback = refresh
        .then(|| load_cached_verified_photos(&prefix))
        .flatten();

    if !valid_id(&quest_id) {
        return Ok(PhotoFetchResult {
            status: "empty".into(),
            reason: "Некорректный ID задания.".into(),
            source_name: quest_guide::GUIDE_SOURCE_NAME.into(),
            source_url: String::new(),
            updated_utc: String::new(),
            photos: Vec::new(),
        });
    }

    let Some(bundle) = quest_guide::quest_guide_bundle() else {
        return Ok(PhotoFetchResult {
            status: "empty".into(),
            reason: "Статический бандл фото квестов не найден (data/quest_guide.json).".into(),
            source_name: quest_guide::GUIDE_SOURCE_NAME.into(),
            source_url: String::new(),
            updated_utc: String::new(),
            photos: Vec::new(),
        });
    };

    let built_at = bundle.built_at.clone();
    let Some(guide) = bundle.quests.get(&quest_id) else {
        return Ok(PhotoFetchResult {
            status: "empty".into(),
            reason: "Задание отсутствует в бандле Raid OS — используются фотографии Wiki.".into(),
            source_name: quest_guide::GUIDE_SOURCE_NAME.into(),
            source_url: String::new(),
            updated_utc: built_at,
            photos: Vec::new(),
        });
    };

    let wiki_url = guide.wiki.clone();

    // Кэш-first: ранее скачанные фото бандла отвечают без сети.
    if !refresh {
        if let Some(mut cached) = load_cached_verified_photos(&prefix) {
            cached.source_name = quest_guide::GUIDE_SOURCE_NAME.into();
            return Ok(cached);
        }
    }

    let candidates = quest_guide::guide_photo_candidates(bundle, guide);
    if candidates.is_empty() {
        return Ok(PhotoFetchResult {
            status: "empty".into(),
            reason: "В бандле Raid OS для этого задания нет внешних фотографий — используются фотографии Wiki.".into(),
            source_name: quest_guide::GUIDE_SOURCE_NAME.into(),
            source_url: wiki_url,
            updated_utc: built_at,
            photos: Vec::new(),
        });
    }

    let mut result = download_and_cache_candidates(&prefix, &wiki_url, &candidates).await;
    result.source_name = quest_guide::GUIDE_SOURCE_NAME.into();
    if result.updated_utc.is_empty() {
        result.updated_utc = built_at;
    }
    Ok(keep_cached_photos(result, fallback))
}

// ============================================================================
// Diagnostics & Media Cache Control
// ============================================================================

fn dir_stats(dir: &Path) -> (usize, u64, String) {
    let Ok(entries) = fs::read_dir(dir) else {
        return (0, 0, String::new());
    };
    let mut count = 0usize;
    let mut bytes = 0u64;
    let mut newest = SystemTime::UNIX_EPOCH;
    for e in entries.flatten() {
        let p = e.path();
        if p.is_file() {
            if let Ok(m) = e.metadata() {
                count += 1;
                bytes += m.len();
                if let Ok(mt) = m.modified() {
                    if mt > newest {
                        newest = mt;
                    }
                }
            }
        }
    }
    let updated = if newest > SystemTime::UNIX_EPOCH {
        let dt: chrono::DateTime<chrono::Utc> = newest.into();
        dt.format("%Y-%m-%d %H:%M UTC").to_string()
    } else {
        String::new()
    };
    (count, bytes, updated)
}

#[tauri::command]
fn get_diagnostics(ctx: State<AppContext>) -> serde_json::Value {
    let app_dir = state_store::app_data_dir();
    let (qa_cnt, qa_bytes, qa_upd) = dir_stats(&app_dir.join("quest_art_cache"));
    let (vp_cnt, vp_bytes, vp_upd) = dir_stats(&app_dir.join("verified_photos"));
    let (ic_cnt, ic_bytes, ic_upd) = dir_stats(&app_dir.join("icons"));
    let backups = state_store::list_backups();

    serde_json::json!({
        "appVersion": env!("CARGO_PKG_VERSION"),
        "buildTimeUtc": env!("OPENRAID_BUILD_UTC"),
        "hasPendingUpdate": has_pending_exe_update(),
        "dataDir": ctx.data.data_dir,
        "appDataDir": app_dir.to_string_lossy(),
        "dataMeta": ctx.data.meta,
        "dataAudit": ctx.data.data_audit,
        "warnings": ctx.data.warnings,
        "backupsCount": backups.len(),
        "cache": {
            "questArt": { "files": qa_cnt, "bytes": qa_bytes, "updatedUtc": qa_upd },
            "verifiedPhotos": { "files": vp_cnt, "bytes": vp_bytes, "updatedUtc": vp_upd },
            "itemIcons": { "files": ic_cnt, "bytes": ic_bytes, "updatedUtc": ic_upd },
        }
    })
}

#[tauri::command]
fn clear_media_cache(scope: String) -> Result<serde_json::Value, String> {
    let app_dir = state_store::app_data_dir();
    let mut removed = 0usize;
    let mut dirs_to_clean = Vec::new();
    match scope.as_str() {
        "photos" => {
            dirs_to_clean.push(app_dir.join("verified_photos"));
            dirs_to_clean.push(app_dir.join("extract_cache_v5"));
            dirs_to_clean.push(app_dir.join("extract_cache_v4"));
            dirs_to_clean.push(app_dir.join("quest_wiki_cache_v3"));
            dirs_to_clean.push(app_dir.join("quest_wiki_cache_v2"));
        }
        "quest_art" => {
            dirs_to_clean.push(app_dir.join("quest_art_cache"));
        }
        "icons" => {
            dirs_to_clean.push(app_dir.join("icons"));
        }
        _ => {
            dirs_to_clean.push(app_dir.join("verified_photos"));
            dirs_to_clean.push(app_dir.join("extract_cache_v5"));
            dirs_to_clean.push(app_dir.join("extract_cache_v4"));
            dirs_to_clean.push(app_dir.join("quest_wiki_cache_v3"));
            dirs_to_clean.push(app_dir.join("quest_wiki_cache_v2"));
            dirs_to_clean.push(app_dir.join("quest_art_cache"));
            dirs_to_clean.push(app_dir.join("icons"));
        }
    }
    for d in dirs_to_clean {
        if let Ok(entries) = fs::read_dir(&d) {
            for e in entries.flatten() {
                if e.path().is_file() && fs::remove_file(e.path()).is_ok() {
                    removed += 1;
                }
            }
        }
    }
    clear_neg_cache();
    Ok(serde_json::json!({ "removedFiles": removed }))
}

fn guess_mime(path: &str) -> &'static str {
    let lower = path.to_lowercase();
    if lower.ends_with(".png") {
        "image/png"
    } else if lower.ends_with(".jpg") || lower.ends_with(".jpeg") {
        "image/jpeg"
    } else if lower.ends_with(".webp") {
        "image/webp"
    } else if lower.ends_with(".svg") {
        "image/svg+xml"
    } else if lower.ends_with(".ttf") {
        "font/ttf"
    } else if lower.ends_with(".ico") {
        "image/x-icon"
    } else {
        "application/octet-stream"
    }
}

fn missing_media_response() -> tauri::http::Response<Vec<u8>> {
    tauri::http::Response::builder()
        .status(404)
        .header("Cache-Control", "no-store")
        .body(Vec::new())
        .unwrap()
}

fn ok_media_response(mime: &str, bytes: Vec<u8>) -> tauri::http::Response<Vec<u8>> {
    tauri::http::Response::builder()
        .status(200)
        .header("Content-Type", mime)
        .header("Access-Control-Allow-Origin", "*")
        .body(bytes)
        .unwrap()
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let data = Arc::new(data_loader::load_data_store());
    let config = state_store::load_config();
    let state = state_store::load_state(&config.active_profile);
    let raid_prep = state_store::load_raid_prep_in(&state_store::app_data_dir(), &config.active_profile);

    let data_for_proto = Arc::clone(&data);
    let data_dir_for_proto = PathBuf::from(&data.data_dir);
    let icons_dir = state_store::app_data_dir().join("icons");
    let _ = fs::create_dir_all(&icons_dir);

    let ctx = AppContext {
        data,
        config: RwLock::new(config.clone()),
        state: RwLock::new(state),
        raid_prep: RwLock::new(raid_prep),
        watcher: ScreenshotWatcherHandle::new(),
    };

    tauri::Builder::default()
        .manage(ctx)
        .register_asynchronous_uri_scheme_protocol("openraid", move |_ctx, request, responder| {
            let data_store = Arc::clone(&data_for_proto);
            let data_dir = data_dir_for_proto.clone();
            let icons_dir = icons_dir.clone();
            tauri::async_runtime::spawn(async move {
                let uri = request.uri().to_string();
                let force_retry = uri.contains("retry=");
                let path_part = uri
                    .strip_prefix("openraid://localhost/")
                    .or_else(|| uri.strip_prefix("openraid://"))
                    .or_else(|| uri.strip_prefix("http://openraid.localhost/"))
                    .or_else(|| uri.strip_prefix("https://openraid.localhost/"))
                    .unwrap_or("")
                    .trim_start_matches("localhost/");
                let path_part = path_part.split('?').next().unwrap_or("");
                let decoded = urlencoding::decode(path_part)
                    .map(|c| c.into_owned())
                    .unwrap_or_else(|_| path_part.to_string());

                if let Some(photo_file) = decoded.strip_prefix("photo_cache/") {
                    let clean_name: String = photo_file
                        .chars()
                        .filter(|c| c.is_ascii_alphanumeric() || matches!(*c, '_' | '-' | '.'))
                        .collect();
                    if !clean_name.is_empty() && !clean_name.contains("..") {
                        let p = verified_photos_dir().join(&clean_name);
                        if let Some((mime, bytes)) = read_image(&p) {
                            responder.respond(ok_media_response(mime, bytes));
                            return;
                        }
                    }
                } else if let Some(rel) = decoded.strip_prefix("data/") {
                    let clean = rel.replace("..", "");
                    if let Some(qrest) = clean.strip_prefix("img/quest/") {
                        let qid_stem = qrest
                            .rsplit_once('.')
                            .map(|(s, _)| s)
                            .unwrap_or(qrest);
                        let clean_qid: String = qid_stem.chars().filter(|c| c.is_ascii_alphanumeric()).collect();
                        if !clean_qid.is_empty() {
                            // 1) Local verified quest illustration (.jpg, .jpeg, .png, .webp)
                            for ext in ["jpg", "jpeg", "png", "webp"] {
                                let cand = data_dir.join("img").join("quest").join(format!("{clean_qid}.{ext}"));
                                if let Ok(bytes) = fs::read(&cand) {
                                    if let Some(mime) = image_mime(&bytes) {
                                        responder.respond(ok_media_response(mime, bytes));
                                        return;
                                    }
                                }
                            }
                            // 2) Verified quest_art_cache (.img or legacy .webp)
                            let qcache_dir = state_store::app_data_dir().join("quest_art_cache");
                            let _ = fs::create_dir_all(&qcache_dir);
                            for cext in ["img", "webp"] {
                                let qcached = qcache_dir.join(format!("{clean_qid}.{cext}"));
                                if let Ok(bytes) = fs::read(&qcached) {
                                    if let Some(mime) = image_mime(&bytes) {
                                        responder.respond(ok_media_response(mime, bytes));
                                        return;
                                    } else {
                                        let _ = fs::remove_file(&qcached);
                                    }
                                }
                            }
                            // 3) Official verified URL from tarkov.dev dataset (concurrency-limited + negative cache)
                            let neg_key = format!("qart:{clean_qid}");
                            if let Some(official_url) = data_store.quest_images.get(&clean_qid) {
                                if force_retry || !is_neg_cached(&neg_key) {
                                    let _permit = net_img_semaphore().acquire().await;
                                    if let Ok(client) = reqwest::Client::builder()
                                        .user_agent("OpenRaid/2.0")
                                        .timeout(Duration::from_secs(12))
                                        .build()
                                    {
                                        if let Ok(resp_net) = client.get(official_url).send().await {
                                            if resp_net.status().is_success() {
                                                if let Ok(bytes) = resp_net.bytes().await {
                                                    if let Some(mime) = image_mime(&bytes) {
                                                        let vec_bytes = bytes.to_vec();
                                                        let _ = atomic_write_bytes(
                                                            &qcache_dir.join(format!("{clean_qid}.img")),
                                                            &vec_bytes,
                                                        );
                                                        responder.respond(ok_media_response(mime, vec_bytes));
                                                        return;
                                                    }
                                                }
                                            }
                                        }
                                    }
                                    mark_neg_cached(neg_key);
                                }
                            }
                        }
                        let resp = tauri::http::Response::builder().status(404).body(Vec::new()).unwrap();
                        responder.respond(resp);
                        return;
                    }

                    let file_path = data_dir.join(&clean);
                    if let Ok(bytes) = fs::read(&file_path) {
                        let mime = image_mime(&bytes).unwrap_or_else(|| guess_mime(rel));
                        responder.respond(ok_media_response(mime, bytes));
                        return;
                    }
                } else if let Some(item_id) = decoded.strip_prefix("icon/") {
                    let clean_id: String = item_id.chars().filter(|c| c.is_ascii_alphanumeric()).collect();
                    if !clean_id.is_empty() {
                        for cext in ["img", "jpg"] {
                            let cached = icons_dir.join(format!("{clean_id}.{cext}"));
                            if let Ok(bytes) = fs::read(&cached) {
                                if let Some(mime) = image_mime(&bytes) {
                                    responder.respond(ok_media_response(mime, bytes));
                                    return;
                                } else {
                                    let _ = fs::remove_file(&cached);
                                }
                            }
                        }
                        let neg_key = format!("icon:{clean_id}");
                        if force_retry || !is_neg_cached(&neg_key) {
                            let _permit = net_img_semaphore().acquire().await;
                            if let Ok(client) = reqwest::Client::builder()
                                .user_agent("OpenRaid/2.0")
                                .timeout(Duration::from_secs(10))
                                .build()
                            {
                                for suffix in ["icon.jpg", "base-image.png", "grid-image.webp"] {
                                    let url = format!("https://assets.tarkov.dev/{clean_id}-{suffix}");
                                    if let Ok(resp_net) = client.get(&url).send().await {
                                        if resp_net.status().is_success() {
                                            if let Ok(bytes) = resp_net.bytes().await {
                                                if let Some(mime) = image_mime(&bytes) {
                                                    let vec_bytes = bytes.to_vec();
                                                    let _ = atomic_write_bytes(
                                                        &icons_dir.join(format!("{clean_id}.img")),
                                                        &vec_bytes,
                                                    );
                                                    responder.respond(ok_media_response(mime, vec_bytes));
                                                    return;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            mark_neg_cached(neg_key);
                        }
                    }
                } else if let Some(rest) = decoded.strip_prefix("extract/") {
                    let parts: Vec<&str> = rest.splitn(2, '/').collect();
                    if parts.len() == 2 {
                        let mk = parts[0];
                        let ex_raw = parts[1];
                        let res = resolve_extract_photos_internal(mk, "", ex_raw, force_retry).await;
                        if let Some(first) = res.photos.first() {
                            if let Some(fname) = first.url.rsplit('/').next() {
                                let decoded_f = urlencoding::decode(fname)
                                    .map(|c| c.into_owned())
                                    .unwrap_or_else(|_| fname.to_string());
                                let fpath = verified_photos_dir().join(decoded_f);
                                if let Ok(bytes) = fs::read(&fpath) {
                                    if let Some(mime) = image_mime(&bytes) {
                                        responder.respond(ok_media_response(mime, bytes));
                                        return;
                                    }
                                }
                            }
                        }
                    }
                }

                responder.respond(missing_media_response());
            });
        })
        .setup(move |app| {
            let handle = app.handle().clone();
            let ctx = app.state::<AppContext>();
            let cfg = ctx.config.read().unwrap();
            if cfg.screenshot_tracking {
                let folder = if cfg.screenshot_folder.trim().is_empty() {
                    services::default_screenshot_folder()
                } else {
                    cfg.screenshot_folder.clone()
                };
                ctx.watcher.start(&folder, handle.clone());
            }
            if let Some(win) = app.get_webview_window("main") {
                let _ = win.set_always_on_top(cfg.top_most);
            }
            let bg_handle = app.handle().clone();
            let bg_data = Arc::clone(&ctx.data);
            let bg_logs = cfg.logs_path.clone();
            tauri::async_runtime::spawn(async move {
                let mut last_map = String::new();
                let mut last_quests: HashMap<String, i32> = HashMap::new();
                loop {
                    tokio::time::sleep(Duration::from_secs(6)).await;
                    let current_logs = {
                        let st = bg_handle.state::<AppContext>();
                        let c = st.config.read().unwrap().logs_path.clone();
                        if c.trim().is_empty() {
                            bg_logs.clone()
                        } else {
                            c
                        }
                    };
                    if let Ok(res) = services::sync_eft_logs(&current_logs, &bg_data) {
                        if let Some(mk) = res.detected_map {
                            if !mk.is_empty() && mk != last_map {
                                last_map = mk.clone();
                                let _ = bg_handle.emit("log-map-detected", mk);
                            }
                        }
                        let mut changed = Vec::new();
                        for (qid, st) in res.updated_quests {
                            if last_quests.get(&qid) != Some(&st) {
                                last_quests.insert(qid.clone(), st);
                                changed.push((qid, st));
                            }
                        }
                        if !changed.is_empty() {
                            let _ = bg_handle.emit("log-quests-updated", changed);
                        }
                    }
                }
            });
            #[cfg(target_os = "windows")]
            {
                let hk_handle = app.handle().clone();
                std::thread::spawn(move || {
                    #[repr(C)]
                    struct Msg {
                        hwnd: isize,
                        message: u32,
                        wparam: usize,
                        lparam: isize,
                        time: u32,
                        pt_x: i32,
                        pt_y: i32,
                    }
                    extern "system" {
                        fn RegisterHotKey(hwnd: isize, id: i32, fs_modifiers: u32, vk: u32) -> i32;
                        fn GetMessageW(lp_msg: *mut Msg, hwnd: isize, w_min: u32, w_max: u32) -> i32;
                    }
                    const MOD_ALT: u32 = 0x0001;
                    const MOD_NOREPEAT: u32 = 0x4000;
                    const VK_M: u32 = 0x4D;
                    const VK_N: u32 = 0x4E;
                    const WM_HOTKEY: u32 = 0x0312;
                    unsafe {
                        let ok_m = RegisterHotKey(0, 1, MOD_ALT | MOD_NOREPEAT, VK_M) != 0;
                        let ok_n = RegisterHotKey(0, 2, MOD_ALT | MOD_NOREPEAT, VK_N) != 0;
                        if ok_m || ok_n {
                            let mut msg: Msg = std::mem::zeroed();
                            while GetMessageW(&mut msg, 0, 0, 0) > 0 {
                                if msg.message == WM_HOTKEY {
                                    if msg.wparam == 1 {
                                        if let Some(win) = hk_handle.get_webview_window("main") {
                                            let visible = win.is_visible().unwrap_or(true);
                                            if visible {
                                                let _ = win.hide();
                                            } else {
                                                let _ = win.show();
                                                let _ = win.set_focus();
                                            }
                                        }
                                    } else if msg.wparam == 2 {
                                        toggle_minimap_internal(&hk_handle, None);
                                    }
                                }
                            }
                        }
                    }
                });
            }
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            get_bootstrap,
            save_config,
            save_state,
            save_state_conflict_copy,
            reload_active_profile,
            switch_profile,
            save_raid_prep,
            fetch_flea_prices,
            sync_logs,
            parse_spt_profile,
            create_local_backup,
            find_nav_path,
            order_route_points,
            find_latest_screenshot,
            parse_screenshot_file,
            set_always_on_top,
            set_fullscreen,
            toggle_minimap,
            drag_minimap,
            resize_minimap,
            get_integration_status,
            export_backup,
            preview_backup,
            import_backup,
            list_backups,
            reset_profile,
            save_weapon_build,
            load_weapon_build,
            load_meta_builds,
            fetch_meta_builds,
            load_hideout,
            fetch_hideout,
            fetch_quest_photos,
            get_quest_photos,
            get_quest_wiki_article,
            get_quest_guide_photos,
            get_extract_photos,
            get_diagnostics,
            clear_media_cache,
        ])
        .run(tauri::generate_context!())
        .expect("error while running tauri application");
}

#[cfg(test)]
mod asset_tests {
    use super::*;

    #[test]
    fn extract_row_pattern_is_supported_by_rust_regex() {
        let re = regex::Regex::new(r"(?s)<tr\b[^>]*>.*?</tr>").unwrap();
        assert_eq!(re.find_iter("<table><tr><td>one</td></tr><tr><td>two</td></tr></table>").count(), 2);
    }

    #[test]
    fn deterministic_cache_keys_avoid_long_russian_collisions() {
        let k1 = deterministic_photo_prefix("ext", "customs", "ex1", "Перекрёсток у общежития (восточный)");
        let k2 = deterministic_photo_prefix("ext", "customs", "ex2", "Перекрёсток у общежития (западный)");
        let k1_again = deterministic_photo_prefix("ext", "customs", "ex1", "Перекрёсток у общежития (восточный)");
        assert_eq!(k1, k1_again);
        assert_ne!(k1, k2);
    }

    #[test]
    fn extract_matching_rejects_ambiguous_substrings() {
        let mut entries = HashMap::new();
        entries.insert(
            norm_extract_key("Временный КПП Диких"),
            vec![RemotePhotoCandidate {
                remote_url: "https://static.wikia.nocookie.net/eft/images/a/a1/scav_cp.png".into(),
                caption: "Временный КПП".into(),
            }],
        );
        // Must NOT match "КПП" or "Военный КПП" by fuzzy substring!
        assert!(lookup_exact_extract_candidates(&entries, "КПП").is_empty());
        assert!(lookup_exact_extract_candidates(&entries, "Военный КПП").is_empty());
        // Must match exact name or exact name with faction suffix "(Дикие)"
        assert_eq!(lookup_exact_extract_candidates(&entries, "Временный КПП Диких").len(), 1);
        assert_eq!(lookup_exact_extract_candidates(&entries, "Временный КПП Диких (Дикие)").len(), 1);
    }

    #[tokio::test]
    async fn quest_guide_command_resolves_bundle_leniently() {
        // Бандл резолвится из OPENRAID/data; сеть может быть офлайн — статус
        // любой из допустимых, но результат обязан быть PhotoFetchResult-формы.
        let ok = get_quest_guide_photos("657315ddab5a49b71f098853".into(), None)
            .await
            .expect("command ok");
        assert!(
            matches!(
                ok.status.as_str(),
                "ok" | "empty" | "forbidden" | "offline" | "error" | "rate_limit"
            ),
            "unexpected status: {}",
            ok.status
        );
        if ok.status == "ok" {
            assert!(!ok.photos.is_empty());
            assert!(ok.photos[0].url.starts_with("http://openraid.localhost/photo_cache/"));
        }
        let unknown = get_quest_guide_photos("nope-nope".into(), None)
            .await
            .expect("command ok");
        assert_eq!(unknown.status, "empty");
    }
}
