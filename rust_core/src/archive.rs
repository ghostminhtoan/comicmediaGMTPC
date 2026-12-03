use std::ffi::CStr;
use std::fs::File;
use std::io::{BufReader, BufWriter, Read, Write};
use std::os::raw::c_char;
use std::path::{Path, PathBuf};
use zip::write::FileOptions;
use zip::CompressionMethod;

pub fn pack_cbz(
    folder_path: *const c_char,
    output_zip_path: *const c_char,
    compression_level: i32,
) -> i32 {
    if folder_path.is_null() || output_zip_path.is_null() {
        return 0;
    }

    let folder_str = unsafe { CStr::from_ptr(folder_path) }.to_string_lossy();
    let output_str = unsafe { CStr::from_ptr(output_zip_path) }.to_string_lossy();

    let src_dir = Path::new(folder_str.as_ref());
    if !src_dir.is_dir() {
        return 0;
    }

    let out_file = match File::create(output_str.as_ref()) {
        Ok(f) => f,
        Err(_) => return 0,
    };

    let mut zip_writer = zip::ZipWriter::new(BufWriter::new(out_file));
    let method = if compression_level <= 0 {
        CompressionMethod::Stored
    } else {
        CompressionMethod::Deflated
    };
    let options = FileOptions::default()
        .compression_method(method)
        .unix_permissions(0o644);

    let mut files: Vec<PathBuf> = Vec::new();
    if let Ok(entries) = std::fs::read_dir(src_dir) {
        for entry in entries.flatten() {
            let path = entry.path();
            if path.is_file() {
                files.push(path);
            }
        }
    }
    files.sort();

    let mut buffer = Vec::with_capacity(64 * 1024);
    for file_path in files {
        let name = match file_path.file_name().and_then(|n| n.to_str()) {
            Some(n) => n,
            None => continue,
        };
        if zip_writer.start_file(name, options).is_err() {
            return 0;
        }
        if let Ok(f) = File::open(&file_path) {
            let mut reader = BufReader::new(f);
            buffer.clear();
            if reader.read_to_end(&mut buffer).is_err() || zip_writer.write_all(&buffer).is_err() {
                return 0;
            }
        }
    }

    if zip_writer.finish().is_err() {
        return 0;
    }
    1
}
