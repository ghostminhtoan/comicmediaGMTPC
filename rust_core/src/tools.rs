use std::cmp::Ordering;
use std::collections::BTreeSet;
use std::ffi::{CStr, CString};
use std::fs;
use std::os::raw::c_char;
use std::path::{Path, PathBuf};

/// So sánh tự nhiên (Natural Sort): "chap 2" < "chap 10"
pub fn natural_cmp(a: &str, b: &str) -> Ordering {
    let ab = a.as_bytes();
    let bb = b.as_bytes();
    let (mut i, mut j) = (0usize, 0usize);

    while i < ab.len() && j < bb.len() {
        let ca = ab[i];
        let cb = bb[j];
        if ca.is_ascii_digit() && cb.is_ascii_digit() {
            let start_i = i;
            let start_j = j;
            while i < ab.len() && ab[i].is_ascii_digit() {
                i += 1;
            }
            while j < bb.len() && bb[j].is_ascii_digit() {
                j += 1;
            }
            let na: u64 = std::str::from_utf8(&ab[start_i..i])
                .ok()
                .and_then(|s| s.parse().ok())
                .unwrap_or(0);
            let nb: u64 = std::str::from_utf8(&bb[start_j..j])
                .ok()
                .and_then(|s| s.parse().ok())
                .unwrap_or(0);
            match na.cmp(&nb) {
                Ordering::Equal => continue,
                ord => return ord,
            }
        } else {
            let la = ca.to_ascii_lowercase();
            let lb = cb.to_ascii_lowercase();
            match la.cmp(&lb) {
                Ordering::Equal => {
                    i += 1;
                    j += 1;
                }
                ord => return ord,
            }
        }
    }
    ab.len().cmp(&bb.len())
}

fn extract_first_number(name: &str) -> Option<u32> {
    let mut digits = String::new();
    for ch in name.chars() {
        if ch.is_ascii_digit() {
            digits.push(ch);
        } else if !digits.is_empty() {
            break;
        }
    }
    if digits.is_empty() {
        None
    } else {
        digits.parse::<u32>().ok()
    }
}

pub fn scan_missing_chapters_in_dir(dir_path: *const c_char) -> *mut c_char {
    if dir_path.is_null() {
        return std::ptr::null_mut();
    }
    let dir_str = unsafe { CStr::from_ptr(dir_path) }.to_string_lossy();
    let path = Path::new(dir_str.as_ref());
    if !path.is_dir() {
        return CString::new("ERR:INVALID_DIR").map_or(std::ptr::null_mut(), CString::into_raw);
    }

    let mut found_nums = BTreeSet::new();
    if let Ok(entries) = fs::read_dir(path) {
        for entry in entries.flatten() {
            if let Some(name) = entry.file_name().to_str() {
                if let Some(n) = extract_first_number(name) {
                    found_nums.insert(n);
                }
            }
        }
    }

    if found_nums.is_empty() {
        return CString::new("OK:FOUND=0;MISSING=NONE").map_or(std::ptr::null_mut(), CString::into_raw);
    }

    let min_chap = *found_nums.iter().next().unwrap_or(&1);
    let max_chap = *found_nums.iter().next_back().unwrap_or(&1);
    let mut missing = Vec::new();
    for n in min_chap..=max_chap {
        if !found_nums.contains(&n) {
            missing.push(n.to_string());
        }
    }

    let missing_str = if missing.is_empty() {
        "NONE".to_string()
    } else {
        missing.join(",")
    };
    let report = format!(
        "OK:FOUND={};RANGE={}-{};MISSING={}",
        found_nums.len(),
        min_chap,
        max_chap,
        missing_str
    );
    CString::new(report).map_or(std::ptr::null_mut(), CString::into_raw)
}

pub fn batch_rename_in_dir(
    dir_path: *const c_char,
    prefix: *const c_char,
    start_index: i32,
    zero_pad: i32,
) -> i32 {
    if dir_path.is_null() || prefix.is_null() {
        return -1;
    }
    let dir_str = unsafe { CStr::from_ptr(dir_path) }.to_string_lossy();
    let prefix_str = unsafe { CStr::from_ptr(prefix) }.to_string_lossy();
    let path = Path::new(dir_str.as_ref());
    if !path.is_dir() {
        return -1;
    }

    let mut items: Vec<PathBuf> = match fs::read_dir(path) {
        Ok(entries) => entries.flatten().map(|e| e.path()).collect(),
        Err(_) => return -1,
    };
    items.sort_by(|a, b| {
        let na = a.file_name().and_then(|s| s.to_str()).unwrap_or("");
        let nb = b.file_name().and_then(|s| s.to_str()).unwrap_or("");
        natural_cmp(na, nb)
    });

    let pad = zero_pad.clamp(1, 6) as usize;
    let mut renamed = 0i32;
    let mut idx = start_index.max(0) as usize;

    // Two-pass rename via temporary suffix to avoid name collisions
    let mut temps: Vec<(PathBuf, String)> = Vec::new();
    for item in items {
        let ext = if item.is_file() {
            item.extension()
                .and_then(|e| e.to_str())
                .map(|e| format!(".{e}"))
                .unwrap_or_default()
        } else {
            String::new()
        };
        let target_name = format!("{}{:0width$}{}", prefix_str, idx, ext, width = pad);
        let tmp_path = path.join(format!(".__gmtpc_tmp_{}_{}", idx, renamed));
        if fs::rename(&item, &tmp_path).is_ok() {
            temps.push((tmp_path, target_name));
            idx += 1;
            renamed += 1;
        }
    }

    for (tmp_path, final_name) in temps {
        let _ = fs::rename(tmp_path, path.join(final_name));
    }

    renamed
}

pub fn split_folder_into_batches(dir_path: *const c_char, chunk_size: i32) -> i32 {
    if dir_path.is_null() || chunk_size <= 0 {
        return -1;
    }
    let dir_str = unsafe { CStr::from_ptr(dir_path) }.to_string_lossy();
    let path = Path::new(dir_str.as_ref());
    if !path.is_dir() {
        return -1;
    }

    let mut items: Vec<PathBuf> = match fs::read_dir(path) {
        Ok(entries) => entries
            .flatten()
            .map(|e| e.path())
            .filter(|p| {
                let name = p.file_name().and_then(|s| s.to_str()).unwrap_or("");
                !name.starts_with("Part_")
            })
            .collect(),
        Err(_) => return -1,
    };

    items.sort_by(|a, b| {
        let na = a.file_name().and_then(|s| s.to_str()).unwrap_or("");
        let nb = b.file_name().and_then(|s| s.to_str()).unwrap_or("");
        natural_cmp(na, nb)
    });

    let chunk = chunk_size as usize;
    let mut part_idx = 0usize;
    for group in items.chunks(chunk) {
        part_idx += 1;
        let part_dir = path.join(format!("Part_{:02}", part_idx));
        if fs::create_dir_all(&part_dir).is_err() {
            return -1;
        }
        for item in group {
            if let Some(name) = item.file_name() {
                let _ = fs::rename(item, part_dir.join(name));
            }
        }
    }

    part_idx as i32
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_natural_cmp_order() {
        assert_eq!(natural_cmp("Chapter 2", "Chapter 10"), Ordering::Less);
        assert_eq!(natural_cmp("chap_001.jpg", "chap_002.jpg"), Ordering::Less);
    }

    #[test]
    fn test_extract_number() {
        assert_eq!(extract_first_number("Chapter 125 - End"), Some(125));
        assert_eq!(extract_first_number("Cover"), None);
    }
}
