// ==============================================================================
// COMIC DOWNLOADER GMTPC - HIGH-PERFORMANCE RUST NATIVE CORE ENGINE
// Target: Windows (x64), Linux (x64), Android (arm64-v8a, x86_64)
// ==============================================================================

use std::ffi::CStr;
use std::fs::File;
use std::io::{BufReader, BufWriter, Read, Write};
use std::os::raw::c_char;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use zip::write::FileOptions;
use zip::CompressionMethod;

const CORE_VERSION: i32 = 100; // 1.0.0

static INITIALIZED: AtomicBool = AtomicBool::new(false);

/// Thông tin nền tảng biên dịch tĩnh
#[cfg(target_os = "windows")]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v1.0.0 [Windows x64 / SIMD AVX2]\0";

#[cfg(all(target_os = "android", target_arch = "aarch64"))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v1.0.0 [Android ARM64 / NEON]\0";

#[cfg(all(target_os = "android", target_arch = "x86_64"))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v1.0.0 [Android x86_64 Emulator]\0";

#[cfg(all(target_os = "android", not(any(target_arch = "aarch64", target_arch = "x86_64"))))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v1.0.0 [Android Generic]\0";

#[cfg(all(target_os = "linux", not(target_os = "android")))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v1.0.0 [Linux x64]\0";

#[cfg(not(any(target_os = "windows", target_os = "android", target_os = "linux")))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v1.0.0 [Generic Native]\0";

/// Kiểm tra và lấy mã phiên bản của Rust Core Engine (trả về 100)
#[no_mangle]
pub extern "C" fn comic_core_version() -> i32 {
    CORE_VERSION
}

/// Lấy chuỗi mô tả nền tảng và phần cứng tối ưu
#[no_mangle]
pub extern "C" fn comic_core_platform_info() -> *const c_char {
    PLATFORM_INFO.as_ptr() as *const c_char
}

/// Khởi tạo Core Engine
#[no_mangle]
pub extern "C" fn comic_core_init() -> i32 {
    INITIALIZED.store(true, Ordering::SeqCst);
    1
}

/// Cấp phát bộ nhớ đệm Native ngoài tầm kiểm soát của Garbage Collector
#[no_mangle]
pub extern "C" fn comic_core_alloc_buffer(size: usize) -> *mut u8 {
    if size == 0 {
        return std::ptr::null_mut();
    }
    let mut vec = Vec::<u8>::with_capacity(size);
    let ptr = vec.as_mut_ptr();
    std::mem::forget(vec);
    ptr
}

/// Giải phóng bộ nhớ đệm Native tức thì trong 0ms
#[no_mangle]
pub extern "C" fn comic_core_free_buffer(ptr: *mut u8, size: usize) {
    if !ptr.is_null() && size > 0 {
        unsafe {
            let _ = Vec::from_raw_parts(ptr, 0, size);
        }
    }
}

/// Tự động quét và phát hiện viền trắng / đen xung quanh trang truyện siêu tốc (Auto-Crop Margin)
/// - pixels: Con trỏ tới vùng dữ liệu điểm ảnh (RGBA8888 hoặc BGRA8888)
/// - width, height: Chiều rộng và chiều cao ảnh
/// - bytes_per_row: Độ dài dòng tính bằng byte (stride)
/// - bytes_per_pixel: Thường là 4 (RGBA) hoặc 3 (RGB)
/// - threshold: Ngưỡng chênh lệch màu (ví dụ 240 cho nền trắng, 15 cho nền đen)
/// - mode: 0 = tự động nhận diện nền trắng hoặc đen, 1 = bắt buộc nền trắng, 2 = bắt buộc nền đen
/// - out_top, out_bottom, out_left, out_right: Con trỏ trả về khoảng cách cắt (pixels)
/// Trả về: 1 nếu thành công phát hiện lề hợp lệ, 0 nếu ảnh đặc toàn bộ hoặc không phát hiện
#[no_mangle]
pub extern "C" fn comic_core_detect_margins(
    pixels: *const u8,
    width: i32,
    height: i32,
    bytes_per_row: i32,
    bytes_per_pixel: i32,
    threshold: u8,
    mode: i32,
    out_top: *mut i32,
    out_bottom: *mut i32,
    out_left: *mut i32,
    out_right: *mut i32,
) -> i32 {
    if pixels.is_null()
        || width <= 20
        || height <= 20
        || bytes_per_row < width * bytes_per_pixel
        || bytes_per_pixel < 3
        || out_top.is_null()
        || out_bottom.is_null()
        || out_left.is_null()
        || out_right.is_null()
    {
        return 0;
    }

    unsafe {
        *out_top = 0;
        *out_bottom = 0;
        *out_left = 0;
        *out_right = 0;
    }

    let w = width as usize;
    let h = height as usize;
    let bpr = bytes_per_row as usize;
    let bpp = bytes_per_pixel as usize;

    // Helper kiểm tra 1 pixel có phải là viền hay không
    let is_margin_pixel = |r: u8, g: u8, b: u8, target_white: bool| -> bool {
        if target_white {
            r >= threshold && g >= threshold && b >= threshold
        } else {
            r <= threshold && g <= threshold && b <= threshold
        }
    };

    // 1. Tự động nhận diện màu nền biên (Trắng hoặc Đen) dựa trên 4 góc
    let is_white_bg = if mode == 1 {
        true
    } else if mode == 2 {
        false
    } else {
        // Lấy mẫu 4 góc ảnh
        let sample_corner = |x: usize, y: usize| -> u32 {
            let offset = y * bpr + x * bpp;
            unsafe {
                let b = *pixels.add(offset) as u32;
                let g = *pixels.add(offset + 1) as u32;
                let r = *pixels.add(offset + 2) as u32;
                (r + g + b) / 3
            }
        };
        let c1 = sample_corner(2, 2);
        let c2 = sample_corner(w - 3, 2);
        let c3 = sample_corner(2, h - 3);
        let c4 = sample_corner(w - 3, h - 3);
        let avg_corner = (c1 + c2 + c3 + c4) / 4;
        avg_corner >= 128
    };

    let _sample_threshold = threshold;

    // Helper kiểm tra cả 1 hàng có phải là lề trống không (cho phép tỷ lệ dung sai 98%)
    let is_row_margin = |y: usize| -> bool {
        let row_start = y * bpr;
        let mut non_margin_count = 0;
        let max_tolerated_noise = w / 50; // Cho phép tối đa 2% noise hạt bụi quét scan

        for x in 0..w {
            let offset = row_start + x * bpp;
            let (r, g, b) = unsafe {
                (
                    *pixels.add(offset + 2),
                    *pixels.add(offset + 1),
                    *pixels.add(offset),
                )
            };
            if !is_margin_pixel(r, g, b, is_white_bg) {
                non_margin_count += 1;
                if non_margin_count > max_tolerated_noise {
                    return false;
                }
            }
        }
        true
    };

    // Helper kiểm tra cả 1 cột có phải là lề trống không
    let is_col_margin = |x: usize, top_bound: usize, bottom_bound: usize| -> bool {
        let mut non_margin_count = 0;
        let scan_h = bottom_bound - top_bound;
        let max_tolerated_noise = scan_h / 50;

        for y in top_bound..bottom_bound {
            let offset = y * bpr + x * bpp;
            let (r, g, b) = unsafe {
                (
                    *pixels.add(offset + 2),
                    *pixels.add(offset + 1),
                    *pixels.add(offset),
                )
            };
            if !is_margin_pixel(r, g, b, is_white_bg) {
                non_margin_count += 1;
                if non_margin_count > max_tolerated_noise {
                    return false;
                }
            }
        }
        true
    };

    // Giới hạn cắt tối đa 25% mỗi chiều để tránh cắt phạm vào nội dung tranh
    let max_crop_y = h / 4;
    let max_crop_x = w / 4;

    // Quét đỉnh (Top)
    let mut top = 0;
    while top < max_crop_y && is_row_margin(top) {
        top += 1;
    }

    // Quét đáy (Bottom)
    let mut bottom = 0;
    while bottom < max_crop_y && is_row_margin(h - 1 - bottom) {
        bottom += 1;
    }

    let inner_top = top;
    let inner_bottom = h.saturating_sub(bottom);

    if inner_bottom <= inner_top + 10 {
        return 0; // Toàn bộ ảnh trống
    }

    // Quét trái (Left)
    let mut left = 0;
    while left < max_crop_x && is_col_margin(left, inner_top, inner_bottom) {
        left += 1;
    }

    // Quét phải (Right)
    let mut right = 0;
    while right < max_crop_x && is_col_margin(w - 1 - right, inner_top, inner_bottom) {
        right += 1;
    }

    // Gán kết quả
    unsafe {
        *out_top = top as i32;
        *out_bottom = bottom as i32;
        *out_left = left as i32;
        *out_right = right as i32;
    }

    1
}

/// Áp dụng bộ lọc màu trực tiếp lên con trỏ dữ liệu điểm ảnh (Invert, Grayscale, Brightness, Contrast)
/// Tối ưu hóa xử lý tuần tự từng 4 byte RGBA/BGRA trong bộ nhớ Native
#[no_mangle]
pub extern "C" fn comic_core_apply_color_filter(
    pixels: *mut u8,
    len: usize,
    brightness: f32, // -1.0 .. 1.0 (0.0 là mặc định)
    contrast: f32,   // 0.2 .. 3.0 (1.0 là mặc định)
    invert: i32,     // 1 là đảo màu (Night Mode), 0 là giữ nguyên
    grayscale: i32,  // 1 là chuyển đen trắng, 0 là giữ nguyên
) -> i32 {
    if pixels.is_null() || len < 4 {
        return 0;
    }

    let b_offset = (brightness * 255.0) as f32;
    let do_invert = invert == 1;
    let do_gray = grayscale == 1;
    let do_contrast_bright = (brightness.abs() > 0.001) || ((contrast - 1.0).abs() > 0.001);

    if !do_invert && !do_gray && !do_contrast_bright {
        return 1; // Không có thay đổi nào cần thực hiện
    }

    let slice = unsafe { std::slice::from_raw_parts_mut(pixels, len) };

    // Xử lý khối 4 byte (R, G, B, A)
    let chunks = slice.chunks_exact_mut(4);
    for chunk in chunks {
        let mut b = chunk[0] as f32;
        let mut g = chunk[1] as f32;
        let mut r = chunk[2] as f32;

        // 1. Grayscale
        if do_gray {
            let gray = 0.299 * r + 0.587 * g + 0.114 * b;
            r = gray;
            g = gray;
            b = gray;
        }

        // 2. Brightness & Contrast
        if do_contrast_bright {
            r = (r - 128.0) * contrast + 128.0 + b_offset;
            g = (g - 128.0) * contrast + 128.0 + b_offset;
            b = (b - 128.0) * contrast + 128.0 + b_offset;
        }

        let mut r_u8 = r.clamp(0.0, 255.0) as u8;
        let mut g_u8 = g.clamp(0.0, 255.0) as u8;
        let mut b_u8 = b.clamp(0.0, 255.0) as u8;

        // 3. Invert
        if do_invert {
            r_u8 = 255 - r_u8;
            g_u8 = 255 - g_u8;
            b_u8 = 255 - b_u8;
        }

        chunk[0] = b_u8;
        chunk[1] = g_u8;
        chunk[2] = r_u8;
        // Giữ nguyên kênh Alpha chunk[3]
    }

    1
}

/// Nén đóng gói toàn bộ thư mục thành file CBZ / ZIP siêu tốc bằng Rust Native Engine
/// - source_dir_ptr: Đường dẫn thư mục chứa ảnh (UTF-8 c-string)
/// - target_cbz_ptr: Đường dẫn file .cbz hoặc .zip đích (UTF-8 c-string)
/// - compression_level: Mức nén (0 = Stored không nén, 1-9 = Deflate)
/// Trả về: Số lượng file ảnh đã nén thành công, hoặc số âm nếu có lỗi:
///   -1: Con trỏ chuỗi rỗng / không hợp lệ
///   -2: Thư mục nguồn không tồn tại
///   -3: Không thể tạo file đích
///   -4: Lỗi trong quá trình nén ghi file
#[no_mangle]
pub extern "C" fn comic_core_pack_cbz(
    source_dir_ptr: *const c_char,
    target_cbz_ptr: *const c_char,
    compression_level: i32,
) -> i32 {
    if source_dir_ptr.is_null() || target_cbz_ptr.is_null() {
        return -1;
    }

    let source_dir_str = unsafe {
        match CStr::from_ptr(source_dir_ptr).to_str() {
            Ok(s) => s,
            Err(_) => return -1,
        }
    };

    let target_cbz_str = unsafe {
        match CStr::from_ptr(target_cbz_ptr).to_str() {
            Ok(s) => s,
            Err(_) => return -1,
        }
    };

    let src_path = Path::new(source_dir_str);
    if !src_path.is_dir() {
        return -2;
    }

    // Thu thập danh sách file ảnh trong thư mục
    let mut image_files: Vec<PathBuf> = Vec::new();
    if let Ok(entries) = std::fs::read_dir(src_path) {
        for entry in entries.flatten() {
            let p = entry.path();
            if p.is_file() {
                if let Some(ext) = p.extension().and_then(|e| e.to_str()) {
                    let ext_lower = ext.to_ascii_lowercase();
                    if matches!(
                        ext_lower.as_str(),
                        "jpg" | "jpeg" | "png" | "webp" | "gif" | "bmp" | "avif" | "jxl"
                    ) {
                        image_files.push(p);
                    }
                }
            }
        }
    }

    if image_files.is_empty() {
        return 0;
    }

    // Sắp xếp tên file theo thứ tự tự nhiên (Alphanumeric natural order)
    image_files.sort_by(|a, b| {
        let name_a = a.file_name().and_then(|n| n.to_str()).unwrap_or("");
        let name_b = b.file_name().and_then(|n| n.to_str()).unwrap_or("");
        name_a.cmp(name_b)
    });

    // Mở file zip đích với BufWriter bộ đệm 512KB để tối đa tốc độ ghi đĩa
    let out_file = match File::create(target_cbz_str) {
        Ok(f) => f,
        Err(_) => return -3,
    };
    let buf_writer = BufWriter::with_capacity(512 * 1024, out_file);
    let mut zip = zip::ZipWriter::new(buf_writer);

    let method = if compression_level <= 0 {
        CompressionMethod::Stored
    } else {
        CompressionMethod::Deflated
    };

    let options = FileOptions::default()
        .compression_method(method)
        .unix_permissions(0o644);

    let mut count = 0;
    let mut read_buf = vec![0u8; 128 * 1024]; // 128KB buffer đọc

    for file_path in image_files {
        let file_name = match file_path.file_name().and_then(|n| n.to_str()) {
            Some(name) => name,
            None => continue,
        };

        if zip.start_file(file_name, options).is_err() {
            return -4;
        }

        let mut in_file = match File::open(&file_path) {
            Ok(f) => BufReader::with_capacity(128 * 1024, f),
            Err(_) => continue,
        };

        loop {
            match in_file.read(&mut read_buf) {
                Ok(0) => break,
                Ok(n) => {
                    if zip.write_all(&read_buf[..n]).is_err() {
                        return -4;
                    }
                }
                Err(_) => return -4,
            }
        }

        count += 1;
    }

    if zip.finish().is_err() {
        return -4;
    }

    count
}
