// Dev-only adapter for verifying the webview on hosts without Tauri/WebView2.
#![allow(dead_code)]
#[path = "../../../src-tauri/src/data_loader.rs"]
mod data_loader;
#[path = "../../../src-tauri/src/models.rs"]
mod models;
#[path = "../../../src-tauri/src/media.rs"]
mod media;
#[path = "../../../src-tauri/src/wiki_media.rs"]
mod wiki_media;
#[path = "../../../src-tauri/src/route.rs"]
mod route;

use models::{AppConfig, AppState, Point2D, RaidPrepStore};
use serde::Deserialize;
use serde_json::{json, Value};
use std::io::{self, BufRead, Write};

#[derive(Deserialize)]
#[serde(tag = "cmd", content = "args", rename_all = "snake_case")]
enum Request {
    #[serde(rename_all = "camelCase")]
    FindNavPath {
        map_key: String,
        from: Point2D,
        to: Point2D,
        access: Option<route::RouteAccess>,
    },
    OrderRoutePoints {
        points: Vec<Point2D>,
        start: Option<Point2D>,
        end: Option<Point2D>,
    },
}

fn main() -> io::Result<()> {
    let data = data_loader::load_data_store();
    assert!(
        !data.map_order.is_empty(),
        "No maps loaded; set OPENRAID_DATA_DIR"
    );
    let config = AppConfig {
        last_map: "customs".into(),
        ..AppConfig::default()
    };
    let mut state = AppState::default();
    state
        .quest_state
        .insert("59c124d686f774189b3c843f".into(), 1);
    let mut stdout = io::BufWriter::new(io::stdout().lock());
    for line in io::stdin().lock().lines() {
        let line = line?;
        let response = if line == "bootstrap" {
            json!({"data": &data, "config": &config, "state": &state,
                "raidPrep": RaidPrepStore::default(), "appVersion": "smoke-test"})
        } else {
            match serde_json::from_str::<Request>(&line) {
                Ok(Request::FindNavPath { map_key, from, to, access }) => {
                    json!(route::find_nav_path(&data, &map_key, from, to, access.as_ref()))
                }
                Ok(Request::OrderRoutePoints { points, start, end }) => {
                    json!(route::order_route_points(&points, start, end))
                }
                Err(err) => json!({"error": err.to_string()}),
            }
        };
        let response: Value = response;
        serde_json::to_writer(&mut stdout, &response)?;
        stdout.write_all(b"\n")?;
        stdout.flush()?;
    }
    Ok(())
}
