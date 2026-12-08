// ============================================================================
// Quest Guide Photos — статический бандл Raid OS (data/quest_guide.json)
// ============================================================================
//
// Бандл извлечён из чанка raidos `questGuidePhotos-Dw4Yl6Ce.js` и сохранён в
// `data/quest_guide.json` (скрипт `extract_quest_guide.mjs`, отчёт —
// `data/quest_photos.tsv`):
//   quests: questId -> { wiki, photos: [{ id, caption, captionEn, objectiveId }] }
//   files:  fileId  -> { file, url, width, height, own? }
//
// Фото с `own` и пустым `url` — локальные скриншоты Raid OS, в бандле их байтов
// нет; они пропускаются в candidates и добиваются wiki-fallback
// (`get_quest_photos`). Кандидаты строятся только из внешних wikia-URL.

use std::collections::HashMap;
use std::fs;
use std::path::Path;
use std::sync::OnceLock;

use serde::{Deserialize, Serialize};

use crate::wiki_media::RemotePhotoCandidate;

pub const GUIDE_SOURCE_NAME: &str = "Raid OS — бандл фото квестов";

#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct QuestGuidePhoto {
    pub id: String,
    #[serde(default)]
    pub caption: String,
    #[serde(default)]
    pub caption_en: String,
    #[serde(default)]
    pub objective_id: String,
}

#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct QuestGuideQuest {
    #[serde(default)]
    pub wiki: String,
    #[serde(default)]
    pub photos: Vec<QuestGuidePhoto>,
}

#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct QuestGuideFile {
    #[serde(default)]
    pub file: String,
    #[serde(default)]
    pub url: String,
    #[serde(default)]
    pub width: u32,
    #[serde(default)]
    pub height: u32,
    #[serde(default)]
    pub own: bool,
}

#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct QuestGuideBundle {
    #[serde(default)]
    pub built_at: String,
    #[serde(default)]
    pub source: String,
    #[serde(default)]
    pub quests: HashMap<String, QuestGuideQuest>,
    #[serde(default)]
    pub files: HashMap<String, QuestGuideFile>,
}

pub fn parse_quest_guide_bundle(text: &str) -> Result<QuestGuideBundle, String> {
    serde_json::from_str(text).map_err(|e| e.to_string())
}

pub fn load_quest_guide_bundle(path: &Path) -> Option<QuestGuideBundle> {
    let text = fs::read_to_string(path).ok()?;
    parse_quest_guide_bundle(&text).ok()
}

/// Кандидаты фото квеста из бандла: только файлы с внешним URL.
/// Приоритет подписи: caption (RU) → captionEn → пусто.
pub fn guide_photo_candidates(
    bundle: &QuestGuideBundle,
    quest: &QuestGuideQuest,
) -> Vec<RemotePhotoCandidate> {
    quest
        .photos
        .iter()
        .filter_map(|photo| {
            let file = bundle.files.get(&photo.id)?;
            let url = file.url.trim();
            if url.is_empty() {
                // `own`-скриншот без URL — доберётся wiki-fallback.
                return None;
            }
            let caption = if !photo.caption.trim().is_empty() {
                photo.caption.trim().to_string()
            } else if !photo.caption_en.trim().is_empty() {
                photo.caption_en.trim().to_string()
            } else {
                String::new()
            };
            Some(RemotePhotoCandidate {
                remote_url: url.to_string(),
                caption,
            })
        })
        .collect()
}

static BUNDLE: OnceLock<Option<QuestGuideBundle>> = OnceLock::new();

/// Ленивая загрузка бандла из `{data_dir}/quest_guide.json` (тот же data_dir,
/// что и у DataStore: OPENRAID_DATA_DIR → exe-родители → cwd-родитель).
pub fn quest_guide_bundle() -> Option<&'static QuestGuideBundle> {
    BUNDLE
        .get_or_init(|| {
            let dir = crate::data_loader::find_data_dir();
            load_quest_guide_bundle(&dir.join("quest_guide.json"))
        })
        .as_ref()
}

#[cfg(test)]
mod tests {
    use super::*;

    const SYNTHETIC: &str = r#"{
      "builtAt": "2026-10-28",
      "source": "EFT Wiki (escapefromtarkov.fandom.com), CC BY-SA",
      "quests": {
        "657315ddab5a49b71f098853": {
          "wiki": "https://escapefromtarkov.fandom.com/ru/wiki/Test",
          "photos": [
            { "id": "cd9bbe9c6f9bce8f", "caption": "Станция МЧС", "objectiveId": "o1", "captionEn": "The Emercom station" },
            { "id": "8cc66ac7e3649ede", "caption": "own без URL", "objectiveId": "o1" },
            { "id": "missing-id", "caption": "" }
          ]
        }
      },
      "files": {
        "cd9bbe9c6f9bce8f": { "file": "Ground Zero Emercom Station.png", "url": "https://static.wikia.nocookie.net/escapefromtarkov_gamepedia/images/a/a9/Ground_Zero_Emercom_Station.png/revision/latest/scale-to-width-down/1280?cb=20250708202351", "width": 1280, "height": 720 },
        "8cc66ac7e3649ede": { "file": "gazel-place.jpg", "width": 1280, "height": 720, "own": true }
      }
    }"#;

    #[test]
    fn parses_bundle_and_builds_candidates_with_ru_caption() {
        let bundle = parse_quest_guide_bundle(SYNTHETIC).expect("parse");
        assert_eq!(bundle.built_at, "2026-10-28");
        let quest = bundle.quests.get("657315ddab5a49b71f098853").expect("quest");
        assert!(!quest.wiki.is_empty());
        let candidates = guide_photo_candidates(&bundle, quest);
        assert_eq!(candidates.len(), 1);
        assert_eq!(candidates[0].caption, "Станция МЧС");
        assert!(candidates[0]
            .remote_url
            .starts_with("https://static.wikia.nocookie.net/"));
    }

    #[test]
    fn caption_en_used_when_ru_caption_empty() {
        let mut bundle = parse_quest_guide_bundle(SYNTHETIC).expect("parse");
        {
            let quest = bundle.quests.get_mut("657315ddab5a49b71f098853").expect("quest");
            quest.photos[0].caption = "   ".to_string();
        }
        let quest = bundle.quests.get("657315ddab5a49b71f098853").expect("quest");
        let candidates = guide_photo_candidates(&bundle, quest);
        assert_eq!(candidates.len(), 1);
        assert_eq!(candidates[0].caption, "The Emercom station");
    }

    #[test]
    fn own_file_without_url_and_missing_file_are_skipped() {
        let bundle = parse_quest_guide_bundle(SYNTHETIC).expect("parse");
        let quest = bundle.quests.get("657315ddab5a49b71f098853").expect("quest");
        assert!(quest.photos.iter().any(|p| p.id == "8cc66ac7e3649ede"));
        assert!(quest.photos.iter().any(|p| p.id == "missing-id"));
        let candidates = guide_photo_candidates(&bundle, quest);
        assert_eq!(candidates.len(), 1);
        assert!(bundle.files["8cc66ac7e3649ede"].own);
    }

    #[test]
    fn load_returns_none_for_missing_path() {
        assert!(load_quest_guide_bundle(Path::new("no/such/quest_guide.json")).is_none());
    }

    #[test]
    fn real_bundle_resolves_from_data_dir() {
        let bundle = quest_guide_bundle().expect("quest_guide.json должен резолвиться из OPENRAID/data");
        assert!(!bundle.built_at.is_empty());
        assert!(!bundle.quests.is_empty());
        let quest = bundle
            .quests
            .get("657315ddab5a49b71f098853")
            .expect("sample quest from bundle");
        let candidates = guide_photo_candidates(bundle, quest);
        assert!(!candidates.is_empty());
    }
}