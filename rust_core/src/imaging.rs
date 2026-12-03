pub fn detect_margins(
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
    let stride = bytes_per_row as usize;
    let bpp = bytes_per_pixel as usize;
    let slice = unsafe { std::slice::from_raw_parts(pixels, stride * h) };

    let is_bg = |r: u8, g: u8, b: u8| -> bool {
        match mode {
            1 => r >= threshold && g >= threshold && b >= threshold,
            2 => r <= threshold && g <= threshold && b <= threshold,
            _ => {
                (r >= threshold && g >= threshold && b >= threshold)
                    || (r <= 255u8.saturating_sub(threshold)
                        && g <= 255u8.saturating_sub(threshold)
                        && b <= 255u8.saturating_sub(threshold))
            }
        }
    };

    let row_is_bg = |y: usize| -> bool {
        let row = y * stride;
        (0..w).step_by(2).all(|x| {
            let idx = row + x * bpp;
            is_bg(slice[idx], slice[idx + 1], slice[idx + 2])
        })
    };

    let mut top = 0usize;
    while top < h / 2 && row_is_bg(top) {
        top += 1;
    }
    let mut bottom = 0usize;
    while bottom < h / 2 && row_is_bg(h - 1 - bottom) {
        bottom += 1;
    }

    let col_is_bg = |x: usize| -> bool {
        (top..(h - bottom)).step_by(2).all(|y| {
            let idx = y * stride + x * bpp;
            is_bg(slice[idx], slice[idx + 1], slice[idx + 2])
        })
    };

    let mut left = 0usize;
    while left < w / 2 && col_is_bg(left) {
        left += 1;
    }
    let mut right = 0usize;
    while right < w / 2 && col_is_bg(w - 1 - right) {
        right += 1;
    }

    unsafe {
        *out_top = top as i32;
        *out_bottom = bottom as i32;
        *out_left = left as i32;
        *out_right = right as i32;
    }
    1
}

pub fn apply_color_filter(
    pixels: *mut u8,
    width: i32,
    height: i32,
    bytes_per_row: i32,
    bytes_per_pixel: i32,
    brightness: i32,
    contrast_factor: f32,
    saturation_factor: f32,
) -> i32 {
    if pixels.is_null() || width <= 0 || height <= 0 || bytes_per_pixel < 3 {
        return 0;
    }
    let w = width as usize;
    let h = height as usize;
    let stride = bytes_per_row as usize;
    let bpp = bytes_per_pixel as usize;
    let slice = unsafe { std::slice::from_raw_parts_mut(pixels, stride * h) };

    for y in 0..h {
        let row = y * stride;
        for x in 0..w {
            let idx = row + x * bpp;
            let mut r = (slice[idx] as f32 - 128.0) * contrast_factor + 128.0 + brightness as f32;
            let mut g = (slice[idx + 1] as f32 - 128.0) * contrast_factor + 128.0 + brightness as f32;
            let mut b = (slice[idx + 2] as f32 - 128.0) * contrast_factor + 128.0 + brightness as f32;

            if (saturation_factor - 1.0).abs() > 0.001 {
                let luma = 0.299 * r + 0.587 * g + 0.114 * b;
                r = luma + (r - luma) * saturation_factor;
                g = luma + (g - luma) * saturation_factor;
                b = luma + (b - luma) * saturation_factor;
            }

            slice[idx] = r.clamp(0.0, 255.0) as u8;
            slice[idx + 1] = g.clamp(0.0, 255.0) as u8;
            slice[idx + 2] = b.clamp(0.0, 255.0) as u8;
        }
    }
    1
}
