use crate::models::{DataStore, Point2D};
use serde::{Deserialize, Serialize};
use std::cmp::Ordering;
use std::collections::{BinaryHeap, HashMap};

// ============================================================================
// Route Planner & Nav Graph Dijkstra
// ============================================================================

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RouteLegResult {
    pub waypoints: Vec<Point2D>,
    pub distance_meters: f64,
    pub used_passage: bool,
    pub warnings: Vec<String>,
    pub is_straight_estimate: bool,
    pub has_unverified_segments: bool,
    pub uses_mapped_passage: bool,
    pub segments: Vec<RouteSegment>,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RouteSegment {
    pub from: Point2D,
    pub to: Point2D,
    pub kind: SegmentKind,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub passage_label: Option<String>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase")]
pub enum SegmentKind {
    Mapped,
    Approximate,
    Connector,
}

#[derive(Debug, Default, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct RouteAccess {
    pub key_ids: Vec<String>,
    pub power_on: bool,
}

#[derive(Copy, Clone, PartialEq)]
struct HeapItem {
    cost: f64,
    idx: usize,
}
impl Eq for HeapItem {}
impl Ord for HeapItem {
    fn cmp(&self, other: &Self) -> Ordering {
        other
            .cost
            .total_cmp(&self.cost)
            .then_with(|| other.idx.cmp(&self.idx))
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

fn distance(a: &Point2D, b: &Point2D) -> f64 {
    (f64::from(a.x) - f64::from(b.x)).hypot(f64::from(a.z) - f64::from(b.z))
}

fn crosses_polygon(a: &Point2D, b: &Point2D, poly: &[Point2D]) -> bool {
    if poly.len() < 3 {
        return false;
    }
    if point_in_polygon(a.x, a.z, poly) || point_in_polygon(b.x, b.z, poly) {
        return true;
    }
    let orient = |a: &Point2D, b: &Point2D, p: &Point2D| {
        (f64::from(b.x) - f64::from(a.x)) * (f64::from(p.z) - f64::from(a.z))
            - (f64::from(b.z) - f64::from(a.z)) * (f64::from(p.x) - f64::from(a.x))
    };
    (0..poly.len()).any(|i| {
        let c = &poly[i];
        let d = &poly[(i + 1) % poly.len()];
        // The bounding test also handles collinear contacts without
        // mistaking disjoint lines for intersections.
        let overlap = |a: f32, b: f32, c: f32, d: f32| a.min(b) <= c.max(d) && c.min(d) <= a.max(b);
        let straddles = |x: f64, y: f64| (x <= 0. && y >= 0.) || (x >= 0. && y <= 0.);
        overlap(a.x, b.x, c.x, d.x)
            && overlap(a.z, b.z, c.z, d.z)
            && straddles(orient(a, b, c), orient(a, b, d))
            && straddles(orient(c, d, a), orient(c, d, b))
    })
}

pub fn find_nav_path(
    ds: &DataStore,
    map_key: &str,
    from: Point2D,
    to: Point2D,
    access: Option<&RouteAccess>,
) -> RouteLegResult {
    const MAX_SNAP_DISTANCE: f64 = 65.0;
    const COINCIDENT_DISTANCE: f64 = 0.1;
    let dist_straight = distance(&from, &to);
    let fallback = |warnings| RouteLegResult {
        waypoints: vec![from.clone(), to.clone()],
        distance_meters: dist_straight,
        used_passage: false,
        warnings,
        is_straight_estimate: true,
        has_unverified_segments: true,
        uses_mapped_passage: false,
        segments: vec![RouteSegment {
            from: from.clone(),
            to: to.clone(),
            kind: SegmentKind::Approximate,
            passage_label: None,
        }],
    };
    let (Some(nodes), Some(edges)) = (ds.nav_nodes.get(map_key), ds.nav_edges.get(map_key)) else {
        return fallback(vec![]);
    };
    if nodes.is_empty() || edges.is_empty() || !dist_straight.is_finite() {
        return fallback(vec![]);
    }

    let hazards = ds.hazards.get(map_key);
    let safe_segment = |a: &Point2D, b: &Point2D| {
        !hazards.is_some_and(|hz| hz.iter().any(|h| crosses_polygon(a, b, &h.outline)))
    };
    let id_to_idx: HashMap<&str, usize> = nodes
        .iter()
        .enumerate()
        .map(|(i, n)| (n.id.as_str(), i))
        .collect();
    let mut positions: Vec<_> = nodes.iter().map(|n| Point2D { x: n.x, z: n.z }).collect();
    let start_idx = positions.len();
    let end_idx = start_idx + 1;
    positions.extend([from.clone(), to.clone()]);

    #[derive(Clone, Copy)]
    struct Hop<'a> {
        to: usize,
        cost: f64,
        keys: [&'a str; 3],
        power: bool,
        kind: SegmentKind,
        label: Option<&'a str>,
    }
    let is_available = |hop: &Hop<'_>| {
        (!hop.power || access.is_some_and(|a| a.power_on))
            && hop
                .keys
                .iter()
                .all(|k| k.is_empty() || access.is_some_and(|a| a.key_ids.iter().any(|v| v == k)))
    };

    let mut adj: Vec<Vec<Hop<'_>>> = vec![Vec::new(); positions.len()];
    for e in edges {
        let (Some(&a), Some(&b)) = (
            id_to_idx.get(e.id_a.as_str()),
            id_to_idx.get(e.id_b.as_str()),
        ) else {
            continue;
        };
        let meters = distance(&positions[a], &positions[b]);
        if a == b || !e.dist.is_finite() || e.dist <= 0.0 || !meters.is_finite()
            || meters <= COINCIDENT_DISTANCE || !safe_segment(&positions[a], &positions[b])
            // Mapped data ties into a few versioned legacy IDs. If a data
            // refresh reassigns one, discard rather than misroute this link.
            || ((nodes[a].node_type.starts_with("mapped_") || nodes[b].node_type.starts_with("mapped_"))
                && (meters - f64::from(e.dist)).abs() > 0.1)
        {
            continue;
        }
        let keys = [
            e.key_id.as_str(),
            nodes[a].key_id.as_str(),
            nodes[b].key_id.as_str(),
        ];
        let power = e.needs_power || nodes[a].needs_power || nodes[b].needs_power;
        let label = if e.verified
            && nodes[a].node_type == "mapped_passage"
            && nodes[b].node_type == "mapped_passage"
            && nodes[a].label == nodes[b].label
            && !nodes[a].label.is_empty()
        {
            Some(nodes[a].label.as_str())
        } else {
            None
        };
        let hop = Hop {
            to: b,
            // A generated shortcut should not outrank a mapped road just
            // because the straight line is shorter.
            cost: if e.verified {
                meters
            } else {
                meters * 2.5 + 50.0
            },
            keys,
            power,
            kind: if e.verified {
                SegmentKind::Mapped
            } else {
                SegmentKind::Approximate
            },
            label,
        };
        adj[a].push(hop);
        adj[b].push(Hop { to: a, ..hop });
    }

    // Only the closest nearby node is used; multiple virtual links can otherwise
    // jump across a bridge, an unmarked wall, or a locked path. These arbitrary
    // attachments are displayed as dashed connectors, never as mapped paths.
    let snap = |pt: &Point2D| {
        nodes
            .iter()
            .enumerate()
            .filter(|(i, _)| !adj[*i].is_empty() && safe_segment(pt, &positions[*i]))
            .map(|(i, _)| (distance(pt, &positions[i]), i))
            .filter(|(d, _)| *d <= MAX_SNAP_DISTANCE)
            .min_by(|a, b| a.0.total_cmp(&b.0))
    };
    let (Some((from_dist, from_node)), Some((to_dist, to_node))) = (snap(&from), snap(&to)) else {
        return fallback(vec![]);
    };
    if from_node == to_node {
        return fallback(vec![]);
    }
    let connector = |node: usize, to, cost| Hop {
        to,
        cost,
        keys: [nodes[node].key_id.as_str(), "", ""],
        power: nodes[node].needs_power,
        kind: SegmentKind::Connector,
        label: None,
    };
    adj[start_idx].push(connector(from_node, from_node, from_dist));
    adj[to_node].push(connector(to_node, end_idx, to_dist));

    let search = |allow_gates: bool| -> Option<Vec<(usize, Hop<'_>)>> {
        let mut dist = vec![f64::INFINITY; positions.len()];
        let mut prev = vec![None; positions.len()];
        let mut heap = BinaryHeap::new();
        dist[start_idx] = 0.0;
        heap.push(HeapItem {
            cost: 0.0,
            idx: start_idx,
        });
        while let Some(HeapItem { cost, idx }) = heap.pop() {
            if idx == end_idx {
                break;
            }
            if cost > dist[idx] {
                continue;
            }
            for hop in &adj[idx] {
                let allowed = is_available(hop);
                if !allow_gates && !allowed {
                    continue;
                }
                let nc = cost + hop.cost + if allowed { 0.0 } else { 1000.0 };
                if nc < dist[hop.to] {
                    dist[hop.to] = nc;
                    prev[hop.to] = Some((idx, *hop));
                    heap.push(HeapItem {
                        cost: nc,
                        idx: hop.to,
                    });
                }
            }
        }
        if !dist[end_idx].is_finite() {
            return None;
        }
        let mut path = Vec::new();
        let mut cur = end_idx;
        while let Some((p, hop)) = prev[cur] {
            path.push((p, hop));
            cur = p;
        }
        path.reverse();
        Some(path)
    };

    let requirements = |path: &[(usize, Hop<'_>)], missing_only: bool| -> Vec<String> {
        let mut warnings = Vec::new();
        for (_, hop) in path {
            for key in hop.keys {
                if key.is_empty()
                    || (missing_only && access.is_some_and(|a| a.key_ids.iter().any(|v| v == key)))
                {
                    continue;
                }
                let name = ds
                    .items
                    .get(key)
                    .map(|i| i.short_name.as_str())
                    .unwrap_or(key);
                let warning = format!("Требуется ключ: {name}");
                if !warnings.contains(&warning) {
                    warnings.push(warning);
                }
            }
            let power = "Требуется питание".to_string();
            if hop.power
                && (!missing_only || !access.is_some_and(|a| a.power_on))
                && !warnings.contains(&power)
            {
                warnings.push(power);
            }
        }
        warnings
    };

    let Some(path) = search(false) else {
        let mut warnings = Vec::new();
        if let Some(blocked) = search(true) {
            warnings.push("Связанные проходы в графе закрыты при выбранных условиях".into());
            warnings.extend(requirements(&blocked, true));
        }
        return fallback(warnings);
    };

    let warnings = requirements(&path, false);
    let used_passage = !warnings.is_empty() || path.iter().any(|(_, hop)| hop.label.is_some());
    let mut total_m = 0.;
    let mut waypoints = vec![from];
    let mut segments = Vec::new();
    for (from_idx, hop) in path {
        let a = &positions[from_idx];
        let b = &positions[hop.to];
        let meters = distance(a, b);
        total_m += meters;
        if meters <= COINCIDENT_DISTANCE {
            continue;
        }
        waypoints.push(b.clone());
        segments.push(RouteSegment {
            from: a.clone(),
            to: b.clone(),
            kind: hop.kind,
            passage_label: hop.label.map(str::to_string),
        });
    }

    if let Some(last) = waypoints.last_mut() {
        *last = to;
    }

    RouteLegResult {
        waypoints,
        distance_meters: total_m,
        used_passage,
        warnings,
        is_straight_estimate: false,
        has_unverified_segments: segments.iter().any(|s| s.kind != SegmentKind::Mapped),
        uses_mapped_passage: segments.iter().any(|s| s.kind == SegmentKind::Mapped),
        segments,
    }
}

pub fn order_route_points(
    points: &[Point2D],
    start: Option<Point2D>,
    end: Option<Point2D>,
) -> Vec<usize> {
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
                        end.as_ref()
                            .map(|e| dist(&points[order[j]], e))
                            .unwrap_or(0.0)
                    };
                let d_after = dist(&points[order[i]], &points[order[j]])
                    + if j + 1 < n {
                        dist(&points[order[i + 1]], &points[order[j + 1]])
                    } else {
                        end.as_ref()
                            .map(|e| dist(&points[order[i + 1]], e))
                            .unwrap_or(0.0)
                    };
                if d_after < d_before {
                    order[i + 1..=j].reverse();
                }
            }
        }
    }
    order
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::models::{NavEdge, NavNode};

    fn open_path(ds: &DataStore, map: &str, a: Point2D, b: Point2D) -> RouteLegResult {
        find_nav_path(ds, map, a, b, None)
    }

    const MAP: &str = "test";
    fn point(x: f32, z: f32) -> Point2D {
        Point2D { x, z }
    }
    fn node(id: &str, x: f32, z: f32) -> NavNode {
        NavNode {
            id: id.into(),
            x,
            z,
            ..Default::default()
        }
    }
    fn edge(a: &str, b: &str, dist: f32, verified: bool) -> NavEdge {
        NavEdge {
            id_a: a.into(),
            id_b: b.into(),
            dist,
            verified,
            ..Default::default()
        }
    }
    fn store(edges: Vec<NavEdge>) -> DataStore {
        let mut ds = DataStore::default();
        ds.nav_nodes.insert(
            MAP.into(),
            vec![node("a", 0., 0.), node("b", 15., 20.), node("c", 30., 0.)],
        );
        ds.nav_edges.insert(MAP.into(), edges);
        ds
    }

    #[test]
    fn prefers_a_verified_detour_to_an_unverified_shortcut() {
        let ds = store(vec![
            edge("a", "c", 30., false),
            edge("a", "b", 25., true),
            edge("b", "c", 25., true),
        ]);
        let leg = open_path(&ds, MAP, point(0., 0.), point(30., 0.));
        assert_eq!(leg.distance_meters, 50.);
        assert!(leg.waypoints.iter().any(|wp| wp.z == 20.));
        assert!(!leg.is_straight_estimate && !leg.has_unverified_segments);
    }

    #[test]
    fn flags_unverified_edges_and_snaps() {
        let mut e = edge("a", "c", 30., false);
        e.key_id = "key-test".into();
        e.needs_power = true;
        let access = RouteAccess {
            key_ids: vec!["key-test".into()],
            power_on: true,
        };
        let leg = find_nav_path(
            &store(vec![e]),
            MAP,
            point(0., -2.),
            point(30., 0.),
            Some(&access),
        );
        assert!(!leg.is_straight_estimate && leg.has_unverified_segments);
        assert!(leg.used_passage);
        assert_eq!(leg.warnings.len(), 2);

        let leg = open_path(
            &store(vec![edge("a", "c", 30., true)]),
            MAP,
            point(0., -2.),
            point(30., 0.),
        );
        assert!(!leg.is_straight_estimate && leg.has_unverified_segments);
    }

    #[test]
    fn never_presents_disconnected_or_far_parts_as_a_known_passage() {
        let ds = store(vec![edge("a", "b", 25., true)]);
        let far = open_path(&ds, MAP, point(-100., 0.), point(15., 20.));
        assert!(far.is_straight_estimate && far.has_unverified_segments);
        let same_snap = open_path(&ds, MAP, point(-5., 0.), point(5., 0.));
        assert!(same_snap.is_straight_estimate && same_snap.has_unverified_segments);
        let mut ds = ds;
        ds.nav_nodes.get_mut(MAP).unwrap().push(node("d", 50., 0.));
        ds.nav_edges
            .get_mut(MAP)
            .unwrap()
            .push(edge("c", "d", 20., true));
        let disconnected = open_path(&ds, MAP, point(0., 0.), point(50., 0.));
        assert!(disconnected.is_straight_estimate && disconnected.has_unverified_segments);
    }

    #[test]
    fn unavailable_lock_and_power_do_not_become_a_shortcut() {
        let mut locked = edge("a", "c", 30., true);
        locked.key_id = "key-test".into();
        locked.needs_power = true;
        let ds = store(vec![
            locked.clone(),
            edge("a", "b", 25., true),
            edge("b", "c", 25., true),
        ]);
        let from = point(0., 0.);
        let to = point(30., 0.);
        let access = RouteAccess {
            key_ids: vec!["key-test".into()],
            power_on: false,
        };
        let detour = find_nav_path(&ds, MAP, from.clone(), to.clone(), Some(&access));
        assert_eq!(detour.distance_meters, 50.);
        assert!(detour.warnings.is_empty());

        let no_detour = store(vec![locked]);
        let blocked = find_nav_path(&no_detour, MAP, from.clone(), to.clone(), Some(&access));
        assert!(blocked.is_straight_estimate && !blocked.uses_mapped_passage);
        assert!(blocked.warnings.iter().any(|w| w == "Требуется питание"));
        assert!(!blocked.warnings.iter().any(|w| w.contains("key-test")));

        let open = find_nav_path(
            &ds,
            MAP,
            from,
            to,
            Some(&RouteAccess {
                power_on: true,
                ..access
            }),
        );
        assert_eq!(open.distance_meters, 30.);
        assert!(open.uses_mapped_passage && open.used_passage);
    }

    #[test]
    fn generated_edges_and_snaps_cannot_cross_a_known_hazard() {
        use crate::models::MapHazard;
        let mut ds = store(vec![
            edge("a", "c", 30., true),
            edge("a", "b", 25., true),
            edge("b", "c", 25., true),
        ]);
        ds.hazards.insert(
            MAP.into(),
            vec![MapHazard {
                outline: vec![
                    point(10., -4.),
                    point(20., -4.),
                    point(20., 4.),
                    point(10., 4.),
                ],
                ..Default::default()
            }],
        );
        let leg = open_path(&ds, MAP, point(0., 0.), point(30., 0.));
        assert_eq!(leg.distance_meters, 50.);
        assert!(leg.uses_mapped_passage);
        let hazardous_start = open_path(&ds, MAP, point(15., 0.), point(30., 0.));
        assert!(hazardous_start.is_straight_estimate && !hazardous_start.uses_mapped_passage);
    }

    #[test]
    fn customs_pilot_crosses_the_mapped_bridge_only_for_the_outdoor_pilot() {
        let ds = crate::data_loader::load_data_store();
        let mapped_count = |map: &str| ds.nav_edges[map].iter().filter(|e| e.verified).count();
        assert_eq!(mapped_count("shoreline"), 0);
        assert_eq!(mapped_count("customs"), 19);
        let from = point(111., -108.);
        let to = point(-224., -46.);
        let leg = open_path(&ds, "customs", from, to);
        assert!(leg.uses_mapped_passage && !leg.has_unverified_segments);
        assert!(leg
            .segments
            .iter()
            .any(|s| s.passage_label.as_deref() == Some("Главный мост")));
        let exit = open_path(&ds, "customs", point(111., -108.), point(-336.33, -86.39));
        assert!(exit.uses_mapped_passage && exit.has_unverified_segments);
        assert_eq!(exit.segments.last().unwrap().kind, SegmentKind::Approximate);
    }

    #[test]
    fn route_order_respects_start_and_exit() {
        let points = vec![point(10., 0.), point(2., 0.), point(7., 0.)];
        assert_eq!(
            order_route_points(&points, Some(point(0., 0.)), Some(point(12., 0.))),
            vec![1, 2, 0]
        );
    }
}
