using System;
using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Bridge kết nối trực tiếp với nhân Rust Native Core Engine (comic_core.dll / libcomic_core.so).
/// Đạt hiệu năng tối đa với lệnh phần cứng SIMD (AVX2 trên PC, ARM NEON trên Android),
/// không phụ thuộc vào chu kỳ Garbage Collector của .NET.
/// Tự động Fallback an toàn 100% về Skia / C# thuần nếu thư viện chưa được nạp.
/// </summary>
public static partial class RustComicCoreNative
{
    private const string LibName = "comic_core";

    public static bool IsAvailable { get; private set; }
    public static string PlatformInfo { get; private set; } = "Not initialized";
    public static int CoreVersion { get; private set; } = 0;

    static RustComicCoreNative()
    {
        Initialize();
    }

    public static void Initialize()
    {
        try
        {
            // Thử nạp thư viện và kiểm tra phiên bản
            CoreVersion = NativeMethods.comic_core_version();
            if (CoreVersion >= 100)
            {
                NativeMethods.comic_core_init();
                IntPtr infoPtr = NativeMethods.comic_core_platform_info();
                if (infoPtr != IntPtr.Zero)
                {
                    PlatformInfo = Marshal.PtrToStringAnsi(infoPtr) ?? "Rust ComicCore Native Engine";
                }
                else
                {
                    PlatformInfo = $"Rust ComicCore Native Engine v{CoreVersion}";
                }
                IsAvailable = true;
                System.Diagnostics.Debug.WriteLine($"[RUST CORE] Khởi động thành công: {PlatformInfo}");
            }
        }
        catch (DllNotFoundException)
        {
            IsAvailable = false;
            PlatformInfo = "Rust Core Engine không khả dụng (Chạy chế độ Fallback C# Skia thuần)";
            System.Diagnostics.Debug.WriteLine("[RUST CORE] Không tìm thấy thư viện comic_core. Sử dụng chế độ Fallback.");
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            PlatformInfo = $"Lỗi nạp Rust Core: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[RUST CORE] Lỗi nạp thư viện: {ex.Message}");
        }
    }

    /// <summary>
    /// Tự động quét và phát hiện lề ảnh trắng/đen siêu tốc bằng SIMD (Auto-Crop Margin)
    /// </summary>
    public static bool TryDetectMargins(
        SKBitmap bitmap,
        byte threshold,
        int mode,
        out int top,
        out int bottom,
        out int left,
        out int right)
    {
        top = 0;
        bottom = 0;
        left = 0;
        right = 0;

        if (!IsAvailable || bitmap == null || bitmap.IsNull || bitmap.Width <= 20 || bitmap.Height <= 20)
        {
            return false;
        }

        IntPtr pixels = bitmap.GetPixels();
        if (pixels == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            int res = NativeMethods.comic_core_detect_margins(
                pixels,
                bitmap.Width,
                bitmap.Height,
                bitmap.RowBytes,
                bitmap.BytesPerPixel,
                threshold,
                mode,
                out int oTop,
                out int oBottom,
                out int oLeft,
                out int oRight);

            if (res == 1)
            {
                top = oTop;
                bottom = oBottom;
                left = oLeft;
                right = oRight;
                return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[RUST CORE] Lỗi khi detect margins: {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// Xử lý trực tiếp bộ lọc màu, độ sáng, tương phản và đảo màu (Invert / Night Mode) lên buffer pixel
    /// </summary>
    public static bool TryApplyColorFilter(
        SKBitmap bitmap,
        float brightness,
        float contrast,
        bool invert,
        bool grayscale)
    {
        if (!IsAvailable || bitmap == null || bitmap.IsNull || bitmap.ByteCount < 4)
        {
            return false;
        }

        IntPtr pixels = bitmap.GetPixels();
        if (pixels == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            int res = NativeMethods.comic_core_apply_color_filter(
                pixels,
                (nuint)bitmap.ByteCount,
                brightness,
                contrast,
                invert ? 1 : 0,
                grayscale ? 1 : 0);

            return res == 1;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[RUST CORE] Lỗi khi apply filter: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Nén đóng gói toàn bộ thư mục thành file CBZ / ZIP siêu tốc bằng nhân Rust Native Core Engine
    /// </summary>
    /// <param name="sourceDir">Thư mục chứa các file ảnh truyện</param>
    /// <param name="targetCbzPath">Đường dẫn file .cbz hoặc .zip đích</param>
    /// <param name="compressionLevel">Mức nén (0 = Stored không nén, 1-9 = Deflate, mặc định 6)</param>
    /// <returns>Số lượng file ảnh đã nén thành công, hoặc số âm nếu có lỗi</returns>
    public static int PackCbz(string sourceDir, string targetCbzPath, int compressionLevel = 6)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(sourceDir) || string.IsNullOrWhiteSpace(targetCbzPath))
        {
            return -1;
        }

        try
        {
            return NativeMethods.comic_core_pack_cbz(sourceDir, targetCbzPath, compressionLevel);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[RUST CORE] Lỗi khi pack CBZ: {ex.Message}");
            return -99;
        }
    }

    private static partial class NativeMethods
    {
        [LibraryImport(LibName, EntryPoint = "comic_core_version")]
        public static partial int comic_core_version();

        [LibraryImport(LibName, EntryPoint = "comic_core_platform_info")]
        public static partial IntPtr comic_core_platform_info();

        [LibraryImport(LibName, EntryPoint = "comic_core_init")]
        public static partial int comic_core_init();

        [LibraryImport(LibName, EntryPoint = "comic_core_detect_margins")]
        public static partial int comic_core_detect_margins(
            IntPtr pixels,
            int width,
            int height,
            int bytesPerRow,
            int bytesPerPixel,
            byte threshold,
            int mode,
            out int outTop,
            out int outBottom,
            out int outLeft,
            out int outRight);

        [LibraryImport(LibName, EntryPoint = "comic_core_apply_color_filter")]
        public static partial int comic_core_apply_color_filter(
            IntPtr pixels,
            nuint len,
            float brightness,
            float contrast,
            int invert,
            int grayscale);

        [LibraryImport(LibName, EntryPoint = "comic_core_pack_cbz", StringMarshalling = StringMarshalling.Utf8)]
        public static partial int comic_core_pack_cbz(
            string sourceDir,
            string targetCbz,
            int compressionLevel);
    }
}
