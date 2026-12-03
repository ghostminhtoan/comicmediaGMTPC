use std::os::raw::c_char;
use std::sync::atomic::{AtomicBool, AtomicI32, Ordering};

pub const CORE_VERSION: i32 = 200; // 2.0.0 - Comic Media GMTPC

static INITIALIZED: AtomicBool = AtomicBool::new(false);
static CPU_THREADS: AtomicI32 = AtomicI32::new(4);

#[cfg(target_os = "windows")]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v2.0.0 [Windows x64]\0";

#[cfg(all(target_os = "android", target_arch = "aarch64"))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v2.0.0 [Android ARM64]\0";

#[cfg(all(target_os = "android", target_arch = "x86_64"))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v2.0.0 [Android x86_64]\0";

#[cfg(all(target_os = "linux", not(target_os = "android")))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v2.0.0 [Linux x64]\0";

#[cfg(not(any(
    target_os = "windows",
    all(target_os = "linux", not(target_os = "android")),
    all(target_os = "android", any(target_arch = "aarch64", target_arch = "x86_64"))
)))]
const PLATFORM_INFO: &[u8] = b"Rust ComicCore v2.0.0 [Generic Native]\0";

pub fn platform_info_ptr() -> *const c_char {
    PLATFORM_INFO.as_ptr() as *const c_char
}

pub fn init_engine() -> i32 {
    INITIALIZED.store(true, Ordering::SeqCst);
    1
}

pub fn is_initialized() -> bool {
    INITIALIZED.load(Ordering::SeqCst)
}

pub fn set_cpu_threads(threads: i32) -> i32 {
    let clamped = threads.clamp(1, 32);
    CPU_THREADS.store(clamped, Ordering::SeqCst);
    clamped
}

pub fn get_cpu_threads() -> i32 {
    CPU_THREADS.load(Ordering::SeqCst)
}

pub fn alloc_buffer(size: usize) -> *mut u8 {
    if size == 0 {
        return std::ptr::null_mut();
    }
    let mut vec = Vec::<u8>::with_capacity(size);
    let ptr = vec.as_mut_ptr();
    std::mem::forget(vec);
    ptr
}

pub fn free_buffer(ptr: *mut u8, size: usize) {
    if !ptr.is_null() && size > 0 {
        unsafe {
            let _ = Vec::from_raw_parts(ptr, 0, size);
        }
    }
}
