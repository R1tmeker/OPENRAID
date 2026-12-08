# Customs outdoor routing pilot

The pilot is a hand-traced outdoor corridor on Customs: the main road between the Crossroads approach and the industrial area, the Main Bridge, and the turn toward RUAF Roadblock. The points were compared against the repository's existing `customs__g.png` and `customs__sat.png` background layers using the app's map projection. This is map-based annotation, not an in-game walk-through or a collision model.

- **Mapped**: a surveyed line on the map, drawn solid. The two Main Bridge segments also have a passage label.
- **Approximate**: the existing proximity graph, explicit unverified links from road to nearby POI or exits, or a straight estimate when there is no suitable graph path.
- **Connector**: a short link from an arbitrary input point to the nearest usable graph node. This is also unverified and is never drawn as a solid passage.

`data/nav-pilot-customs.tsv` is separate from the generated `data/nav_graph.tsv`. Legacy generated links cannot mark themselves as mapped even if an old file sets the flag. Mark a new link as mapped only after checking the whole segment, not just its endpoints. Recheck the five dashed tie-ins if imported POI IDs or coordinates change. An out-of-date tie-in whose length no longer matches is dropped.

Declared key requirements and power must be explicitly enabled in the route inputs; an unavailable edge is not a shortcut. If that leaves no path, the straight estimate is still an estimate, with the unresolved requirement when the graph identifies one. This does not read the game's door state or infer conditions that are absent from the source data. Polygon hazards block graph segments as well as connectors. The route and reported distance are planar; they do not prove that a wall, elevation change, one-way obstacle or multi-floor transition is traversable. Goal ordering itself still uses straight-line distances.

## Verification

Run the portable Rust tests from the repository root:

```sh
OPENRAID_DATA_DIR="$PWD/data" cargo test --locked --manifest-path tools/map-smoke/Cargo.toml
```

The real-data case verifies that `(111, -108) → (-224, -46)` uses the named Main Bridge segment, while the path to the Crossroads extraction includes an estimated final portion. The small synthetic graphs check a lock and power detour, an unavailable path, hazard avoidance, and the difference between approximate and mapped links. Run a separate Windows/WebView2 smoke test before calling the native release verified.
