use regex::Regex;
use std::collections::HashSet;
use std::sync::OnceLock;

#[derive(Debug, Clone, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RemotePhotoCandidate {
    pub remote_url: String,
    pub caption: String,
}

/// Keeps the language already specified by the quest's authoritative Wiki URL.
pub fn article_parts(url: &str) -> Option<(&str, &str)> {
    let path = url
        .strip_prefix("https://escapefromtarkov.fandom.com/")?
        .split(['?', '#'])
        .next()?;
    let (api_prefix, article) = if let Some(title) = path.strip_prefix("wiki/") {
        ("", title)
    } else {
        let (lang, rest) = path.split_once('/')?;
        if !(2..=8).contains(&lang.len())
            || !lang.bytes().all(|c| c.is_ascii_lowercase() || c == b'-')
        {
            return None;
        }
        (lang, rest.strip_prefix("wiki/")?)
    };
    (!article.is_empty()).then_some((api_prefix, article))
}

fn decode_markup(value: &str) -> String {
    value
        .replace("&quot;", "\"")
        .replace("&#39;", "'")
        .replace("&apos;", "'")
        .replace("&nbsp;", " ")
        .replace("&lt;", "<")
        .replace("&gt;", ">")
        .replace("&amp;", "&")
}

/// Strips all markup from a wiki snippet, decodes entities and normalises whitespace.
pub fn plain_text(html: &str) -> String {
    decode_markup(&patterns().tags.replace_all(html, " "))
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ")
}

fn file_key(url: &str) -> Option<&str> {
    let rest = url.strip_prefix("https://static.wikia.nocookie.net/")?;
    let (project, path) = rest.split_once("/images/")?;
    if !project.starts_with("escapefromtarkov") || project.contains('/') {
        return None;
    }
    let path = path.split('?').next()?;
    let mut segments = path.split('/');
    let _bucket = segments.next()?;
    let _prefix = segments.next()?;
    let file = segments.next()?;
    let ext = file.rsplit_once('.')?.1.to_ascii_lowercase();
    matches!(ext.as_str(), "png" | "jpg" | "jpeg" | "webp").then_some(file)
}

struct Patterns {
    heading: Regex,
    guide_id: Regex,
    gallery_box: Regex,
    figure: Regex,
    caption: Regex,
    img: Regex,
    anchor: Regex,
    attribute: Regex,
    tags: Regex,
    any_heading: Regex,
    noise_block: Regex,
    sup_ref: Regex,
    edit_span: Regex,
    text_block: Regex,
    text_li: Regex,
    text_tr: Regex,
    table_cell: Regex,
}

fn patterns() -> &'static Patterns {
    static RE: OnceLock<Patterns> = OnceLock::new();
    RE.get_or_init(|| Patterns {
        heading: Regex::new(r"(?is)<h2\b[^>]*>.*?</h2>").unwrap(),
        guide_id: Regex::new(r#"(?i)id\s*=\s*["'](?:Guide|Gallery|Walkthrough|Руководство|Гайд|Прохождение|Галерея|Lösung)(?:_[0-9]+)?["']"#).unwrap(),
        gallery_box: Regex::new(r#"(?is)<li\b[^>]*\bclass\s*=\s*["'][^"']*\bgallerybox\b[^"']*["'][^>]*>.*?</li>"#).unwrap(),
        figure: Regex::new(r"(?is)<figure\b[^>]*>.*?</figure>").unwrap(),
        caption: Regex::new(r#"(?is)<(?:figcaption\b[^>]*|div\b[^>]*\bclass\s*=\s*["'][^"']*\bgallerytext\b[^"']*["'][^>]*)>(.*?)</(?:figcaption|div)>"#).unwrap(),
        img: Regex::new(r"(?is)<img\b[^>]*>").unwrap(),
        anchor: Regex::new(r"(?is)<a\b[^>]*>").unwrap(),
        attribute: Regex::new(r#"(?i)\s([a-z][a-z0-9_:.-]*)\s*=\s*(?:"([^"]*)"|'([^']*)')"#).unwrap(),
        tags: Regex::new(r"(?s)<[^>]+>").unwrap(),
        any_heading: Regex::new(r"(?is)<h([2-6])\b[^>]*>.*?</h[2-6]>").unwrap(),
        noise_block: Regex::new(r"(?is)<(?:style|script|aside|nav|figure|gallery|map|form|iframe|video|audio|object|select|textarea)\b[^>]*>.*?</(?:style|script|aside|nav|figure|gallery|map|form|iframe|video|audio|object|select|textarea)>").unwrap(),
        sup_ref: Regex::new(r"(?is)<sup\b[^>]*>.*?</sup>").unwrap(),
        edit_span: Regex::new(r#"(?is)<span\b[^>]*mw-editsection[^>]*>.*?</span>"#).unwrap(),
        text_block: Regex::new(r"(?is)<p\b[^>]*>(.*?)</p>").unwrap(),
        text_li: Regex::new(r"(?is)<li\b[^>]*>(.*?)</li>").unwrap(),
        text_tr: Regex::new(r"(?is)<tr\b[^>]*>(.*?)</tr>").unwrap(),
        table_cell: Regex::new(r"(?is)<t[dh]\b[^>]*>(.*?)</t[dh]>").unwrap(),
    })
}

fn attribute<'a>(tag: &'a str, key: &str) -> Option<&'a str> {
    patterns().attribute.captures_iter(tag).find_map(|cap| {
        if cap[1].eq_ignore_ascii_case(key) {
            cap.get(2).or_else(|| cap.get(3)).map(|m| m.as_str())
        } else {
            None
        }
    })
}

fn build_candidate(block: &str, figure: bool) -> Option<RemotePhotoCandidate> {
    let p = patterns();
    let img = p.img.find(block)?.as_str();
    if figure
        && attribute(img, "width")
            .and_then(|v| v.parse::<u32>().ok())
            .is_some_and(|w| w < 160)
    {
        return None;
    }
    let urls = ["data-src", "src"]
        .into_iter()
        .filter_map(|attr| attribute(img, attr))
        .chain(
            p.anchor
                .find_iter(block)
                .filter_map(|a| attribute(a.as_str(), "href")),
        );
    let url = urls.map(decode_markup).find(|u| file_key(u).is_some())?;
    let caption = p
        .caption
        .captures(block)
        .and_then(|cap| cap.get(1))
        .map(|m| m.as_str())
        .filter(|text| !text.trim().is_empty())
        .or_else(|| attribute(img, "alt"))
        .unwrap_or_default();
    let caption = decode_markup(&p.tags.replace_all(caption, " "))
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ");
    Some(RemotePhotoCandidate {
        remote_url: url,
        caption,
    })
}

pub fn quest_gallery(html: &str) -> Vec<RemotePhotoCandidate> {
    let p = patterns();
    let headings: Vec<_> = p.heading.find_iter(html).collect();
    let mut sections: Vec<&str> = headings
        .iter()
        .enumerate()
        .filter_map(|(i, h)| {
            let matches = p.guide_id.is_match(h.as_str()) || {
                // Modern MediaWiki may put the stable ID on a wrapper heading.
                html[..h.start()]
                    .rsplit_once('<')
                    .is_some_and(|(_, wrapper)| p.guide_id.is_match(wrapper))
            };
            matches.then(|| {
                &html[h.end()..headings.get(i + 1).map(|h| h.start()).unwrap_or(html.len())]
            })
        })
        .collect();
    let found_guide = !sections.is_empty();
    if !found_guide {
        // Explicit gallery tiles are safe fallback; never scan all page images.
        sections.push(html);
    }

    let mut candidates = Vec::new();
    let mut seen = HashSet::new();
    for section in sections {
        let mut blocks: Vec<(usize, &str, bool)> = p
            .gallery_box
            .find_iter(section)
            .map(|m| (m.start(), m.as_str(), false))
            .collect();
        if found_guide {
            blocks.extend(
                p.figure
                    .find_iter(section)
                    .map(|m| (m.start(), m.as_str(), true)),
            );
        }
        blocks.sort_by_key(|row| row.0);
        for (_, block, figure) in blocks {
            let Some(candidate) = build_candidate(block, figure) else {
                continue;
            };
            let Some(key) = file_key(&candidate.remote_url) else {
                continue;
            };
            if seen.insert(key.to_ascii_lowercase()) {
                candidates.push(candidate);
            }
            if candidates.len() >= 24 {
                return candidates;
            }
        }
    }
    candidates
}

/// One heading + simplified safe HTML body of a wiki article.
#[derive(Debug, Clone, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WikiSection {
    pub heading: String,
    pub html: String,
}

fn escape_html_text(value: &str) -> String {
    value
        .replace('&', "&amp;")
        .replace('<', "&lt;")
        .replace('>', "&gt;")
}

/// Converts raw wiki article HTML into whitelised simplified sections:
/// headings become section markers, paragraphs/lists/table rows become safe
/// `<p>`/`<ul><li>`/`<p>` blocks with escaped text only.
pub fn quest_article_sections(html: &str) -> Vec<WikiSection> {
    let p = patterns();
    let mut s = html.to_string();
    for re in [
        &p.noise_block,
        &p.sup_ref,
        &p.edit_span,
        &Regex::new(r"(?s)<!--.*?-->").unwrap(),
    ] {
        s = re.replace_all(&s, " ").into_owned();
    }
    let mut sections: Vec<WikiSection> = Vec::new();
    let headings: Vec<(usize, usize)> = p
        .any_heading
        .find_iter(&s)
        .map(|m| (m.start(), m.end()))
        .collect();
    let mut bounds: Vec<(usize, usize, Option<String>)> = Vec::new();
    if headings.is_empty() {
        bounds.push((0, s.len(), None));
    } else {
        bounds.push((0, headings[0].0, None));
        for (i, head) in headings.iter().enumerate() {
            let title = norm_extract_key(&p.tags.replace_all(&s[head.0..head.1], " "));
            let end = headings
                .get(i + 1)
                .map(|h| h.0)
                .unwrap_or(s.len());
            bounds.push((head.1, end, Some(title)));
        }
    }
    for (from, to, title) in bounds {
        let body = chunk_to_html(p, &s[from..to.min(s.len())]);
        if body.trim().is_empty() {
            continue;
        }
        sections.push(WikiSection {
            heading: title.unwrap_or_default(),
            html: body,
        });
        if sections.len() >= 80 {
            break;
        }
    }
    sections
}

fn chunk_to_html(p: &Patterns, chunk: &str) -> String {
    let mut out = String::new();
    let mut list_items: Vec<String> = Vec::new();
    let mut chars_left = 12_000usize;
    let flush_list = |items: &mut Vec<String>, out: &mut String| {
        if items.is_empty() {
            return;
        }
        out.push_str("<ul>");
        for item in items.drain(..) {
            out.push_str("<li>");
            out.push_str(&item);
            out.push_str("</li>");
        }
        out.push_str("</ul>");
    };
    let mut blocks: Vec<(usize, usize, String, String)> = Vec::new();
    for (re, tag) in [
        (&p.text_block, "p"),
        (&p.text_li, "li"),
        (&p.text_tr, "tr"),
    ] {
        for cap in re.captures_iter(chunk) {
            let m = cap.get(0).unwrap();
            blocks.push((m.start(), m.end(), tag.to_string(), cap[1].to_string()));
        }
    }
    blocks.sort_by_key(|b| (b.0, b.1));
    let mut consumed_until = 0usize;
    for (_, end, tag, inner) in blocks {
        if chars_left == 0 {
            break;
        }
        // skip blocks nested inside an already-consumed outer <tr>/<li>/<p>
        if end <= consumed_until {
            continue;
        }
        consumed_until = end;
        let text = if tag == "tr" {
            let cells: Vec<String> = p
                .table_cell
                .captures_iter(&inner)
                .map(|c| plain_text(&c[1]))
                .filter(|t| !t.is_empty() && t.chars().count() <= 400)
                .collect();
            if cells.len() < 2 {
                continue;
            }
            cells.join(" · ")
        } else {
            plain_text(&inner)
        };
        if text.is_empty() || text.chars().count() > 1_200 {
            continue;
        }
        let take = text.chars().take(chars_left.min(text.chars().count())).count();
        chars_left = chars_left.saturating_sub(take);
        let text = escape_html_text(&text[..text.char_indices().nth(take).map(|(i, _)| i).unwrap_or(text.len())]);
        if tag == "li" {
            list_items.push(text);
        } else {
            flush_list(&mut list_items, &mut out);
            out.push_str("<p>");
            out.push_str(&text);
            out.push_str("</p>");
        }
    }
    flush_list(&mut list_items, &mut out);
    out
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn extracts_whitelisted_sections_from_article_html() {
        let html = r#"
            <div class="mw-parser-output">
              <style>.x{color:red}</style>
              <aside class="infobox"><table><tr><td>Infobox noise</td></tr></table></aside>
              <h2><span id="Guide">Guide</span><span class="mw-editsection">[ edit ]</span></h2>
              <p>Find the key <a href="/wiki/Key">Key</a><sup>[1]</sup> and extract.</p>
              <ul><li>Bring <b>few</b> meds</li><li>Go quietly</li></ul>
              <table><tr><th>Exit</th><th>Map</th></tr><tr><td>Zb-1011</td><td>Customs</td></tr></table>
            </div>"#;
        let sections = quest_article_sections(html);
        let guide = sections.iter().find(|s| s.heading == "guide").expect("guide section");
        assert!(guide.html.contains("<p>Find the key Key and extract.</p>"));
        assert!(guide.html.contains("<ul><li>Bring few meds</li><li>Go quietly</li></ul>"));
        assert!(guide.html.contains("Zb-1011 · Customs"));
        assert!(!guide.html.contains("Infobox noise"));
        assert!(!guide.html.contains("mw-editsection"));
        assert!(!guide.html.contains("<sup"));
    }

    #[test]
    fn keeps_article_language_and_removes_fragment() {
        assert_eq!(
            article_parts("https://escapefromtarkov.fandom.com/ru/wiki/Нефтянка#Гайд"),
            Some(("ru", "Нефтянка"))
        );
        assert_eq!(
            article_parts("https://escapefromtarkov.fandom.com/wiki/Oil_Run"),
            Some(("", "Oil_Run"))
        );
        assert!(article_parts("https://example.com/wiki/Oil_Run").is_none());
    }

    #[test]
    fn reads_lazy_gallery_tiles_and_deduplicates_scaled_copies() {
        let html = r#"
          <h2><span id="Rewards">Rewards</span></h2>
          <figure><img src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/1/11/reward.png"></figure>
          <h2><span id="Guide">Guide</span></h2>
          <li class="gallerybox"><img src="data:image/gif;base64,abc" data-src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/f/f2/map.png/revision/latest/scale-to-width-down/450?cb=1&amp;x=2"><div class="gallerytext">Map &amp; <strong>route</strong></div></li>
          <li class="gallerybox"><img src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/f/f2/map.png/revision/latest"></li>
          <figure><img src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/1/11/screen.webp" width="300"><figcaption>Cabin</figcaption></figure>
          <figure><img src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/1/11/tiny.png" width="32"></figure>
          <h2 id="Trivia">Trivia</h2>
          <li class="gallerybox"><img src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/1/12/unrelated.png"></li>"#;
        let found = quest_gallery(html);
        assert_eq!(found.len(), 2);
        assert_eq!(found[0].caption, "Map & route");
        assert!(found[0].remote_url.ends_with("?cb=1&x=2"));
        assert_eq!(found[1].caption, "Cabin");
    }

    #[test]
    fn handles_real_article_fixture_if_present() {
        let Some(path) = std::env::var_os("OPENRAID_WIKI_HTML") else {
            return;
        };
        let images = quest_gallery(&std::fs::read_to_string(path).unwrap());
        assert_eq!(images.len(), 5);
        assert!(images.iter().all(|p| !p.caption.is_empty()));
    }
}

pub fn norm_extract_key(value: &str) -> String {
    decode_markup(value)
        .to_lowercase()
        .replace('ё', "е")
        .replace(['«', '»', '"', '\''], "")
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ")
}

pub fn extract_gallery(html: &str) -> std::collections::HashMap<String, Vec<RemotePhotoCandidate>> {
    let p = patterns();
    let heading: Vec<_> = p.heading.find_iter(html).collect();
    let mut result = std::collections::HashMap::new();
    let row_re = Regex::new(r"(?is)<tr\b[^>]*>(.*?)</tr>").unwrap();
    let cell_re = Regex::new(r"(?is)<t[dh]\b[^>]*>(.*?)</t[dh]>").unwrap();
    for (index, h) in heading.iter().enumerate() {
        let title = norm_extract_key(&p.tags.replace_all(h.as_str(), " "));
        if ![
            "выходы",
            "точки выхода",
            "точки эвакуации",
            "extractions",
            "extraction points",
        ]
        .iter()
        .any(|label| title.starts_with(label))
        {
            continue;
        }
        let section = &html[h.end()
            ..heading
                .get(index + 1)
                .map(|h| h.start())
                .unwrap_or(html.len())];
        for row in row_re.captures_iter(section) {
            let cells: Vec<_> = cell_re
                .captures_iter(&row[1])
                .filter_map(|c| c.get(1))
                .map(|c| c.as_str())
                .collect();
            // The Tarkov Wiki's tables put photos first, followed by localized
            // and English names. Never infer a name from filename or nearby text.
            if cells.len() < 4 || p.img.find(cells[0]).is_none() {
                continue;
            }
            let mut photos = Vec::new();
            let mut seen = HashSet::new();
            let images = p.img.find_iter(cells[0]);
            for image in images {
                let tag = image.as_str();
                if attribute(tag, "width")
                    .and_then(|v| v.parse::<u32>().ok())
                    .is_some_and(|w| w < 120)
                {
                    continue;
                }
                if let Some(photo) = build_candidate(tag, false) {
                    if let Some(key) = file_key(&photo.remote_url) {
                        if seen.insert(key.to_ascii_lowercase()) {
                            photos.push(photo);
                        }
                    }
                }
            }
            if photos.is_empty() {
                continue;
            }
            for cell in &cells[1..3] {
                let name = norm_extract_key(&p.tags.replace_all(cell, " "));
                if (2..=90).contains(&name.chars().count())
                    && !matches!(name.as_str(), "выход" | "название" | "name" | "extraction")
                {
                    let group = result
                        .entry(name)
                        .or_insert_with(Vec::<RemotePhotoCandidate>::new);
                    for photo in &photos {
                        if !group
                            .iter()
                            .any(|existing| existing.remote_url == photo.remote_url)
                        {
                            group.push(photo.clone());
                        }
                    }
                }
            }
        }
    }
    result
}

#[cfg(test)]
mod exit_tests {
    use super::*;
    #[test]
    fn only_uses_identified_exit_rows_and_ignores_reward_icons() {
        let h = r#"<h2>Ключи</h2><table><tr><td><img width="220" src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/1/11/key.png"></td><td>Перекрёсток</td><td>Key</td><td>—</td></tr></table>
        <h2><span>Выходы</span></h2><table><tr><th><img width="200" src="data:image/gif;base64,abc" data-src="https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/2/21/exit.png"></th><th>Перекрёсток</th><th>Crossroads</th><th>Все</th></tr></table><h2>Карты</h2>"#;
        let found = extract_gallery(h);
        assert_eq!(found["перекресток"].len(), 1);
        assert!(found["crossroads"][0].remote_url.ends_with("/exit.png"));
        assert!(!found.contains_key("key"));
    }

    #[test]
    fn handles_real_exit_table_if_present() {
        let Some(path) = std::env::var_os("OPENRAID_WIKI_EXIT_HTML") else {
            return;
        };
        let found = extract_gallery(&std::fs::read_to_string(path).unwrap());
        assert!(found["старая заправка"][0]
            .remote_url
            .contains("Old_Gas_Station_Extraction"));
        assert!(found["перекресток"][0].remote_url.contains("Crossroads"));
    }
}
