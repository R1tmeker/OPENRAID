use serde::{Deserialize, Serialize};
use std::collections::{HashMap, HashSet};

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct MapInfo {
    pub key: String,
    pub svg: String,
    pub vb_w: f64,
    pub vb_h: f64,
    pub t0: f64,
    pub t1: f64,
    pub t2: f64,
    pub t3: f64,
    pub rotation: f64,
    pub b0_x: f64,
    pub b0_z: f64,
    pub b1_x: f64,
    pub b1_z: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct MapPoint {
    pub id: String,
    pub map_key: String,
    pub name: String,
    pub faction: String,
    pub requirement: String,
    pub x: f64,
    pub y: f64,
    pub z: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FloorInfo {
    pub map_key: String,
    pub view_id: String,
    pub png: String,
    pub label: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FloorExtent {
    pub map_key: String,
    pub view_id: String,
    pub min_y: f32,
    pub max_y: f32,
    pub has_bounds: bool,
    pub min_x: f32,
    pub min_z: f32,
    pub max_x: f32,
    pub max_z: f32,
    pub hint: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct SceneMapping {
    pub map_key: String,
    pub name_id: String,
    pub scene_path: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct MapTransit {
    pub map_key: String,
    pub target_map_key: String,
    pub x: f64,
    pub y: f64,
    pub z: f64,
    pub name: String,
    pub conditions: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct MapLock {
    pub map_key: String,
    pub lock_type: String,
    pub key_id: String,
    pub key_name: String,
    pub key_short: String,
    pub needs_power: bool,
    pub x: f64,
    pub y: f64,
    pub z: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct MapSwitch {
    pub map_key: String,
    pub id: String,
    pub x: f64,
    pub y: f64,
    pub z: f64,
    pub name: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct Point2D {
    pub x: f32,
    pub z: f32,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct MapHazard {
    pub map_key: String,
    pub hazard_type: String,
    pub x: f64,
    pub y: f64,
    pub z: f64,
    pub name: String,
    pub outline: Vec<Point2D>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct NavNode {
    pub map_key: String,
    pub id: String,
    pub node_type: String,
    pub x: f32,
    pub y: f32,
    pub z: f32,
    pub label: String,
    pub key_id: String,
    pub needs_power: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct NavEdge {
    pub map_key: String,
    pub id_a: String,
    pub id_b: String,
    pub dist: f32,
    pub verified: bool,
    pub key_id: String,
    pub needs_power: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct BossSpawn {
    pub map_key: String,
    pub x: f64,
    pub z: f64,
    pub names: String,
    pub chance: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct BossInfo {
    pub name: String,
    pub hp: i32,
    pub maps: String,
    pub chance: i32,
    pub image: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestZone {
    pub map_key: String,
    pub name: String,
    pub points: Vec<Point2D>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestItemRef {
    pub item_id: String,
    pub count: i32,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestLocationPoint {
    pub quest_id: String,
    pub objective_id: String,
    pub map_key: String,
    pub zone_id: String,
    pub point_kind: String,
    pub is_alternative: bool,
    pub x: f32,
    pub y: f32,
    pub z: f32,
    pub top: f32,
    pub bottom: f32,
    pub outline: Vec<Point2D>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestObjective {
    pub id: String,
    pub text: String,
    pub count: i32,
    pub kind: String,
    pub found_in_raid: bool,
    pub optional: bool,
    pub map_keys: Vec<String>,
    pub required_key_ids: Vec<String>,
    pub action_item_ids: Vec<String>,
    pub plant_time: i32,
    pub modes: String,
    pub locations: Vec<QuestLocationPoint>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestPrereq {
    pub quest_id: String,
    pub statuses: Vec<i32>,
    pub delay_seconds: i32,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct TraderReq {
    pub trader: String,
    pub kind: String, // "LL" or "REP"
    pub op: String,
    pub value: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestRequirement {
    pub quest_id: String,
    pub min_level: i32,
    pub faction: String,
    pub modes: String,
    pub kappa_req: bool,
    pub lightkeeper_req: bool,
    pub prereqs: Vec<QuestPrereq>,
    pub trader_reqs: Vec<TraderReq>,
    pub fail_quests: Vec<String>,
    pub other_uncertain: String,
    pub wiki_url: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestObjectivePoint {
    pub quest_id: String,
    pub map_key: String,
    pub objective_id: String,
    pub x: f32,
    pub z: f32,
    pub optional: bool,
    pub kind: String,
    pub text: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct QuestKeyReq {
    pub quest_id: String,
    pub objective_id: String,
    pub map_key: String,
    pub alt_group: String,
    pub key_item_id: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct Quest {
    pub id: String,
    pub name: String,
    pub trader: String,
    pub map_key: String,
    pub map_name: String,
    pub level: i32,
    pub quest_type: String,
    pub description: String,
    pub items: Vec<QuestItemRef>,
    pub objectives: Vec<QuestObjective>,
    pub requirements: Option<QuestRequirement>,
    pub wiki_url: String,
    pub is_kappa: bool,
    #[serde(default)]
    pub source: String,
    #[serde(default)]
    pub is_partial: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct Item {
    pub id: String,
    pub name: String,
    pub short_name: String,
    pub price: i64,
    pub kappa: bool,
    pub quest_ids: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct ItemProps {
    pub id: String,
    pub width: i32,
    pub height: i32,
    pub grid_cells: i32,
    pub armor_class: i32,
    pub max_usage: i32,
    pub caliber: String,
    pub penetration: i32,
    pub damage: i32,
    pub hp_resource: i32,
    pub energy: f64,
    pub hydration: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct KappaItem {
    pub id: String,
    pub name: String,
    pub short_name: String,
    pub count: i32,
    pub order: i32,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct WeaponStatReq {
    pub stat: String,
    pub op: String,
    pub value: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct WeaponSpec {
    pub quest_id: String,
    pub weapon_id: String,
    pub objective: String,
    pub stats: Vec<WeaponStatReq>,
    pub parts: Vec<String>,
    pub categories: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct WeaponSlot {
    pub owner: String,
    pub name: String,
    pub required: bool,
    pub allowed: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct WeaponPresetPart {
    pub slot_path: String,
    pub item_id: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct DataStore {
    pub data_dir: String,
    pub meta: HashMap<String, String>,
    pub maps: HashMap<String, MapInfo>,
    pub map_names: HashMap<String, String>,
    pub map_order: Vec<String>,
    pub floors: HashMap<String, Vec<FloorInfo>>,
    pub floor_extents: HashMap<String, Vec<FloorExtent>>,
    pub scenes: Vec<SceneMapping>,
    pub extracts: HashMap<String, Vec<MapPoint>>,
    pub places: HashMap<String, Vec<MapPoint>>,
    pub bosses_on_map: HashMap<String, Vec<BossSpawn>>,
    pub zones: HashMap<String, Vec<QuestZone>>,
    pub transits: HashMap<String, Vec<MapTransit>>,
    pub locks: HashMap<String, Vec<MapLock>>,
    pub switches: HashMap<String, Vec<MapSwitch>>,
    pub hazards: HashMap<String, Vec<MapHazard>>,
    pub nav_nodes: HashMap<String, Vec<NavNode>>,
    pub nav_edges: HashMap<String, Vec<NavEdge>>,
    pub quests: Vec<Quest>,
    pub objective_points: Vec<QuestObjectivePoint>,
    pub quest_keys: Vec<QuestKeyReq>,
    pub items: HashMap<String, Item>,
    pub item_parents: HashMap<String, String>,
    pub item_props: HashMap<String, ItemProps>,
    pub item_weights: HashMap<String, f64>,
    pub kappa_items: Vec<KappaItem>,
    pub bosses: Vec<BossInfo>,
    pub traders: HashMap<String, String>,
    pub weapon_specs: Vec<WeaponSpec>,
    pub weapon_slots: HashMap<String, Vec<WeaponSlot>>,
    pub weapon_conflicts: HashMap<String, Vec<String>>,
    pub weapon_presets: HashMap<String, Vec<WeaponPresetPart>>,
    #[serde(default)]
    pub quest_images: HashMap<String, String>,
    #[serde(default)]
    pub data_audit: Option<serde_json::Value>,
    pub warnings: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AppConfig {
    pub theme: String,
    pub active_profile: String,
    pub top_most: bool,
    pub x: i32,
    pub y: i32,
    pub w: i32,
    pub h: i32,
    pub last_map: String,
    pub last_floor: String,
    pub show_pmc: bool,
    pub show_scav: bool,
    pub show_shared: bool,
    pub show_transitions: bool,
    pub show_keys: bool,
    pub show_hazards: bool,
    pub show_places: bool,
    pub show_bosses: bool,
    pub show_zones: bool,
    pub only_my_quests: bool,
    pub quest_scope: i32,
    pub sidebar_collapsed: bool,
    pub logs_path: String,
    pub screenshot_folder: String,
    pub screenshot_tracking: bool,
    #[serde(default = "default_true")]
    pub auto_switch_map_by_logs: bool,
    #[serde(default = "default_true")]
    pub auto_minimap_on_raid: bool,
}

fn default_true() -> bool {
    true
}

impl Default for AppConfig {
    fn default() -> Self {
        Self {
            theme: "olive".into(),
            active_profile: "pvp".into(),
            top_most: false,
            x: -1,
            y: -1,
            w: 1440,
            h: 920,
            last_map: "customs".into(),
            last_floor: "".into(),
            show_pmc: true,
            show_scav: true,
            show_shared: true,
            show_transitions: true,
            show_keys: true,
            show_hazards: true,
            show_places: true,
            show_bosses: true,
            show_zones: true,
            only_my_quests: false,
            quest_scope: 0,
            sidebar_collapsed: false,
            logs_path: "".into(),
            screenshot_folder: "".into(),
            screenshot_tracking: true,
            auto_switch_map_by_logs: true,
            auto_minimap_on_raid: true,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, Default, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct PlayerPos {
    pub x: f32,
    pub z: f32,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct PlayerDir {
    pub dx: f32,
    pub dz: f32,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct CustomPin {
    pub x: f32,
    pub z: f32,
    pub label: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct AppState {
    #[serde(default)]
    pub quest_state: HashMap<String, i32>,
    #[serde(default)]
    pub objective_state: HashMap<String, i32>,
    #[serde(default)]
    pub kappa: HashSet<String>,
    #[serde(default)]
    pub player: HashMap<String, PlayerPos>,
    #[serde(default)]
    pub player_elevation: HashMap<String, f32>,
    #[serde(default)]
    pub player_dir: HashMap<String, PlayerDir>,
    #[serde(default)]
    pub custom_pins: HashMap<String, Vec<CustomPin>>,
    #[serde(default)]
    pub map_notes: HashMap<String, String>,
    #[serde(default)]
    pub character_level: i32,
    #[serde(default)]
    pub character_faction: String,
    #[serde(default)]
    pub trader_loyalty: HashMap<String, i32>,
    #[serde(default)]
    pub trader_standing: HashMap<String, f64>,
    #[serde(default)]
    pub selected_route_quests: HashSet<String>,
    #[serde(default)]
    pub recovered_from_backup: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct CustomLoadoutPreset {
    pub id: String,
    pub name: String,
    pub armor_id: String,
    pub helmet_id: String,
    pub headset_id: String,
    pub rig_id: String,
    pub backpack_id: String,
    pub weapon_id: String,
    pub ammo_id: String,
    pub extra_item_ids: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct PlannedRaid {
    pub id: String,
    pub name: String,
    pub map_key: String,
    pub extract_name: String,
    #[serde(default)]
    pub quest_ids: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RaidPrepModeData {
    pub selected_map: String,
    pub selected_extract: String,
    pub auto_include_active_quests: bool,
    pub selected_quests: HashSet<String>,
    pub excluded_quests: HashSet<String>,
    pub excluded_objectives: HashSet<String>,
    pub prepared_keys: HashSet<String>,
    pub max_budget: i64,
    pub active_preset: String,
    pub planned_raids: Vec<PlannedRaid>,
}

impl Default for RaidPrepModeData {
    fn default() -> Self {
        Self {
            selected_map: "customs".into(),
            selected_extract: "".into(),
            auto_include_active_quests: true,
            selected_quests: HashSet::new(),
            excluded_quests: HashSet::new(),
            excluded_objectives: HashSet::new(),
            prepared_keys: HashSet::new(),
            max_budget: 0,
            active_preset: "balanced".into(),
            planned_raids: Vec::new(),
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RaidPrepStore {
    #[serde(default)]
    pub selected_map: String,
    #[serde(default)]
    pub selected_extract: String,
    #[serde(default = "default_true")]
    pub auto_include_active_quests: bool,
    #[serde(default)]
    pub selected_quests: HashSet<String>,
    #[serde(default)]
    pub excluded_quests: HashSet<String>,
    #[serde(default)]
    pub excluded_objectives: HashSet<String>,
    #[serde(default)]
    pub prepared_keys: HashSet<String>,
    #[serde(default)]
    pub collapsed_categories: HashSet<String>,
    #[serde(default)]
    pub mode: String,
    #[serde(default)]
    pub max_budget: i64,
    #[serde(default)]
    pub active_preset: String,
    #[serde(default)]
    pub custom_presets: HashMap<String, CustomLoadoutPreset>,
    #[serde(default)]
    pub inventory_by_mode: HashMap<String, HashMap<String, i32>>,
    #[serde(default)]
    pub key_uses_by_mode: HashMap<String, HashMap<String, i32>>,
    #[serde(default)]
    pub inventory_source_by_mode: HashMap<String, String>,
    #[serde(default)]
    pub planned_raids: Vec<PlannedRaid>,
    #[serde(default)]
    pub mode_data: HashMap<String, RaidPrepModeData>,
}

impl Default for RaidPrepStore {
    fn default() -> Self {
        let mut inv = HashMap::new();
        let mut ku = HashMap::new();
        let mut md = HashMap::new();
        for m in ["pvp", "pve", "spt"] {
            inv.insert(m.to_string(), HashMap::new());
            ku.insert(m.to_string(), HashMap::new());
            md.insert(m.to_string(), RaidPrepModeData::default());
        }
        Self {
            selected_map: "customs".into(),
            selected_extract: "".into(),
            auto_include_active_quests: true,
            selected_quests: HashSet::new(),
            excluded_quests: HashSet::new(),
            excluded_objectives: HashSet::new(),
            prepared_keys: HashSet::new(),
            collapsed_categories: HashSet::new(),
            mode: "pvp".into(),
            max_budget: 0,
            active_preset: "balanced".into(),
            custom_presets: HashMap::new(),
            inventory_by_mode: inv,
            key_uses_by_mode: ku,
            inventory_source_by_mode: HashMap::new(),
            planned_raids: Vec::new(),
            mode_data: md,
        }
    }
}

impl RaidPrepStore {
    pub fn normalize_mode(m: &str) -> String {
        match m.to_lowercase().as_str() {
            "pve" => "pve".to_string(),
            "spt" => "spt".to_string(),
            _ => "pvp".to_string(),
        }
    }

    pub fn flush_active_to_mode_data(&mut self) {
        let cur = Self::normalize_mode(&self.mode);
        self.mode = cur.clone();
        self.mode_data.insert(
            cur,
            RaidPrepModeData {
                selected_map: self.selected_map.clone(),
                selected_extract: self.selected_extract.clone(),
                auto_include_active_quests: self.auto_include_active_quests,
                selected_quests: self.selected_quests.clone(),
                excluded_quests: self.excluded_quests.clone(),
                excluded_objectives: self.excluded_objectives.clone(),
                prepared_keys: self.prepared_keys.clone(),
                max_budget: self.max_budget,
                active_preset: self.active_preset.clone(),
                planned_raids: self.planned_raids.clone(),
            },
        );
    }

    pub fn switch_to_mode(&mut self, next_mode: &str) {
        self.flush_active_to_mode_data();
        let target = Self::normalize_mode(next_mode);
        let entry = self.mode_data.entry(target.clone()).or_default().clone();
        self.mode = target;
        self.selected_map = entry.selected_map;
        self.selected_extract = entry.selected_extract;
        self.auto_include_active_quests = entry.auto_include_active_quests;
        self.selected_quests = entry.selected_quests;
        self.excluded_quests = entry.excluded_quests;
        self.excluded_objectives = entry.excluded_objectives;
        self.prepared_keys = entry.prepared_keys;
        self.max_budget = entry.max_budget;
        self.active_preset = entry.active_preset;
        self.planned_raids = entry.planned_raids;
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FleaPrice {
    pub last: i64,
    pub average: i64,
    pub width: i32,
    pub height: i32,
    pub slot_estimate: bool,
    pub updated: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FleaPricesPayload {
    pub mode: String,
    pub fetched_utc: String,
    pub has_slot_data: bool,
    pub items: HashMap<String, FleaPrice>,
}
