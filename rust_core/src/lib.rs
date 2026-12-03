pub mod archive;
pub mod engine;
pub mod imaging;
pub mod queue;
pub mod tools;

use std::ffi::{CStr, CString};
use std::os::raw::c_char;

#[no_mangle]
pub extern "C" fn comic_core_version() -> i32 {
    engine::CORE_VERSION
}

#[no_mangle]
pub extern "C" fn comic_core_platform_info() -> *const c_char {
    engine::platform_info_ptr()
}

#[no_mangle]
pub extern "C" fn comic_core_init() -> i32 {
    engine::init_engine()
}

#[no_mangle]
pub extern "C" fn comic_core_set_cpu_threads(threads: i32) -> i32 {
    engine::set_cpu_threads(threads)
}

#[no_mangle]
pub extern "C" fn comic_core_get_cpu_threads() -> i32 {
    engine::get_cpu_threads()
}

#[no_mangle]
pub extern "C" fn comic_core_alloc_buffer(size: usize) -> *mut u8 {
    engine::alloc_buffer(size)
}

#[no_mangle]
pub extern "C" fn comic_core_free_buffer(ptr: *mut u8, size: usize) {
    engine::free_buffer(ptr, size)
}

#[no_mangle]
pub extern "C" fn comic_core_free_string(ptr: *mut c_char) {
    if !ptr.is_null() {
        unsafe {
            let _ = CString::from_raw(ptr);
        }
    }
}

#[no_mangle]
pub extern "C" fn comic_core_detect_source(url_ptr: *const c_char) -> *mut c_char {
    if url_ptr.is_null() {
        return std::ptr::null_mut();
    }
    let url = unsafe { CStr::from_ptr(url_ptr) }.to_string_lossy();
    let domain = queue::detect_source_domain(&url);
    CString::new(domain).map_or(std::ptr::null_mut(), CString::into_raw)
}

#[no_mangle]
pub extern "C" fn comic_core_calc_split_batches(total_chapters: i32, chunk_size: i32) -> i32 {
    queue::calc_split_batches(total_chapters, chunk_size)
}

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
    imaging::detect_margins(
        pixels,
        width,
        height,
        bytes_per_row,
        bytes_per_pixel,
        threshold,
        mode,
        out_top,
        out_bottom,
        out_left,
        out_right,
    )
}

#[no_mangle]
pub extern "C" fn comic_core_apply_color_filter(
    pixels: *mut u8,
    width: i32,
    height: i32,
    bytes_per_row: i32,
    bytes_per_pixel: i32,
    brightness: i32,
    contrast_factor: f32,
    saturation_factor: f32,
) -> i32 {
    imaging::apply_color_filter(
        pixels,
        width,
        height,
        bytes_per_row,
        bytes_per_pixel,
        brightness,
        contrast_factor,
        saturation_factor,
    )
}

#[no_mangle]
pub extern "C" fn comic_core_pack_cbz(
    folder_path: *const c_char,
    output_zip_path: *const c_char,
    compression_level: i32,
) -> i32 {
    archive::pack_cbz(folder_path, output_zip_path, compression_level)
}

#[no_mangle]
pub extern "C" fn comic_core_scan_missing_chapters(dir_path: *const c_char) -> *mut c_char {
    tools::scan_missing_chapters_in_dir(dir_path)
}

#[no_mangle]
pub extern "C" fn comic_core_batch_rename(
    dir_path: *const c_char,
    prefix: *const c_char,
    start_index: i32,
    zero_pad: i32,
) -> i32 {
    tools::batch_rename_in_dir(dir_path, prefix, start_index, zero_pad)
}

#[no_mangle]
pub extern "C" fn comic_core_split_folder(dir_path: *const c_char, chunk_size: i32) -> i32 {
    tools::split_folder_into_batches(dir_path, chunk_size)
}
