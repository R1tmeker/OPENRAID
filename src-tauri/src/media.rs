use std::fs;
use std::path::Path;

pub const MAX_IMAGE_BYTES: usize = 16 * 1024 * 1024;
pub fn valid_id(id: &str) -> bool {
    !id.is_empty()
        && id.len() <= 64
        && id
            .bytes()
            .all(|c| c.is_ascii_alphanumeric() || c == b'-' || c == b'_')
}

// Validate the container, not the extension or HTTP Content-Type. These
// checks reject incomplete and HTML responses before writing the cache;
// decoding still belongs to the webview.
pub fn image_mime(bytes: &[u8]) -> Option<&'static str> {
    if bytes.len() < 16 || bytes.len() > MAX_IMAGE_BYTES {
        return None;
    }
    if bytes.starts_with(b"\x89PNG\r\n\x1a\n") {
        let start = bytes.get(8..33)?;
        let w = u32::from_be_bytes(start[8..12].try_into().ok()?);
        let h = u32::from_be_bytes(start[12..16].try_into().ok()?);
        if &start[..4] == b"\0\0\0\x0d"
            && &start[4..8] == b"IHDR"
            && w > 0
            && h > 0
            && bytes.ends_with(b"\0\0\0\0IEND\xaeB\x60\x82")
        {
            return Some("image/png");
        }
    } else if bytes.starts_with(&[0xff, 0xd8, 0xff]) {
        if bytes.len() >= 32 && bytes.ends_with(&[0xff, 0xd9]) {
            return Some("image/jpeg");
        }
    } else if bytes.starts_with(b"RIFF") && &bytes[8..12] == b"WEBP" {
        let riff_size = u32::from_le_bytes(bytes[4..8].try_into().ok()?) as usize;
        let chunk = bytes.get(12..20)?;
        let chunk_size = u32::from_le_bytes(chunk[4..8].try_into().ok()?) as usize;
        if matches!(&chunk[..4], b"VP8 " | b"VP8L" | b"VP8X")
            && chunk_size > 0
            && riff_size.checked_add(8) == Some(bytes.len())
            && chunk_size <= bytes.len().saturating_sub(20)
        {
            return Some("image/webp");
        }
    }
    None
}

pub fn read_image(path: &Path) -> Option<(&'static str, Vec<u8>)> {
    let len = fs::metadata(path).ok()?.len();
    if len == 0 || len > MAX_IMAGE_BYTES as u64 {
        return None;
    }
    let bytes = fs::read(path).ok()?;
    Some((image_mime(&bytes)?, bytes))
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::{
        env,
        time::{SystemTime, UNIX_EPOCH},
    };

    #[test]
    fn rejects_html_and_truncated_containers() {
        for bytes in [
            b"<html>cdn error</html>".as_slice(),
            b"\x89PNG\r\n\x1a\nabcd012345".as_slice(),
            b"RIFF1234WEBPVP8X0000".as_slice(),
            &[0xff, 0xd8, 0xff, 0xe0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11],
        ] {
            assert_eq!(image_mime(bytes), None);
        }
    }

    #[test]
    fn recognizes_bundled_art_and_rejects_truncated_file() {
        let dir = crate::data_loader::find_data_dir();
        let p = Path::new(&dir).join("img/maps/customs.jpg");
        let (mime, bytes) = read_image(&p).expect("bundled map thumbnail");
        assert_eq!(mime, "image/jpeg");
        assert_eq!(image_mime(&bytes[..bytes.len() - 3]), None);
        let (mime, _) =
            read_image(&Path::new(&dir).join("customs__g.png")).expect("bundled map layer");
        assert_eq!(mime, "image/png");
    }

    #[test]
    fn uses_actual_bytes_even_with_a_generic_cache_extension() {
        let dir = env::temp_dir().join(format!(
            "openraid-media-{}-{}",
            std::process::id(),
            SystemTime::now()
                .duration_since(UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir_all(&dir).unwrap();
        let data = crate::data_loader::find_data_dir();
        fs::copy(data.join("customs__g.png"), dir.join("test.img")).unwrap();
        assert_eq!(
            read_image(&dir.join("test.img")).map(|p| p.0),
            Some("image/png")
        );
        fs::write(dir.join("test.img"), b"<html>offline</html>").unwrap();
        assert!(read_image(&dir.join("test.img")).is_none());
        fs::remove_dir_all(dir).unwrap();
    }
}
