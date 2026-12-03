pub const SUPPORTED_DOMAINS: &[&str] = &[
    "truyenqq",
    "nettruyenviet10.com",
    "loppytoonn.com",
    "thuviensach.vn",
    "mangadex.org",
    "suicaodex.com",
    "daomeoden",
    "moetruyen",
    "cuutruyen",
    "comix.to",
    "vi-hentai",
    "damconuong.shop",
    "sayhentai",
    "hentai2read",
    "hitomi.la",
    "hentaiforce",
    "rule34.lol",
    "e-hentai.org",
];

pub fn detect_source_domain(url: &str) -> &'static str {
    let lower = url.to_ascii_lowercase();
    for &domain in SUPPORTED_DOMAINS {
        if lower.contains(domain) {
            return domain;
        }
    }
    "unknown"
}

pub fn calc_split_batches(total_chapters: i32, chunk_size: i32) -> i32 {
    if total_chapters <= 0 || chunk_size <= 0 {
        return 0;
    }
    (total_chapters + chunk_size - 1) / chunk_size
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::engine;

    #[test]
    fn test_domain_detection() {
        assert_eq!(detect_source_domain("https://mangadex.org/title/123"), "mangadex.org");
        assert_eq!(detect_source_domain("https://suicaodex.com/manga/abc"), "suicaodex.com");
        assert_eq!(detect_source_domain("https://example.com/a"), "unknown");
    }

    #[test]
    fn test_split_batches() {
        assert_eq!(calc_split_batches(250, 100), 3);
        assert_eq!(calc_split_batches(400, 200), 2);
        assert_eq!(calc_split_batches(0, 50), 0);
    }

    #[test]
    fn test_engine_threads() {
        assert_eq!(engine::init_engine(), 1);
        assert_eq!(engine::set_cpu_threads(6), 6);
        assert_eq!(engine::get_cpu_threads(), 6);
        assert_eq!(engine::set_cpu_threads(99), 32);
    }
}
