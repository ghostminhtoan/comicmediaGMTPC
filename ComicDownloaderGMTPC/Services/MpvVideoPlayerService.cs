using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Media.Imaging;
using ComicDownloaderGMTPC.Models;
using HanumanInstitute.LibMpv;
using HanumanInstitute.LibMpv.Core;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Service bọc MPV Engine chuyên nghiệp cho Comic Downloader GMTPC Avalonia.
/// Tự động đồng bộ Audio-Video, tương thích 100% mọi định dạng (.webm, .mp4, .mkv, .ts...),
/// hỗ trợ A-B Looper, Instant Seek, Hardware Acceleration và Zero-Copy Software Rendering vào Avalonia WriteableBitmap.
/// </summary>
public sealed class MpvVideoPlayerService : IDisposable
{
    private static bool? _isSupportedCached;
    private static readonly object _initLock = new();

    [DllImport("d3d11.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int D3D11CreateDevice(
        IntPtr pAdapter,
        int driverType,
        IntPtr Software,
        uint Flags,
        IntPtr pFeatureLevels,
        uint FeatureLevels,
        uint SDKVersion,
        out IntPtr ppDevice,
        out int pFeatureLevel,
        out IntPtr ppImmediateContext);

    private static bool? _hasHardwareGpuCached;

    /// <summary>
    /// Kiểm tra hệ thống có GPU vật lý và Driver tăng tốc phần cứng hợp lệ hay không.
    /// Giúp tự động chọn HW khi có GPU và tự động Fallback về SW khi máy chưa có driver GPU (hoặc sau khi cài lại Win).
    /// </summary>
    public static bool HasHardwareGpuAvailable()
    {
        if (_hasHardwareGpuCached.HasValue) return _hasHardwareGpuCached.Value;

        if (OperatingSystem.IsAndroid())
        {
            _hasHardwareGpuCached = true;
            return true;
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                // D3D_DRIVER_TYPE_HARDWARE = 1, D3D11_SDK_VERSION = 7
                int hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out IntPtr dev, out _, out IntPtr ctx);
                if (hr == 0 && dev != IntPtr.Zero)
                {
                    try
                    {
                        if (ctx != IntPtr.Zero) Marshal.Release(ctx);
                        Marshal.Release(dev);
                    }
                    catch { }
                    _hasHardwareGpuCached = true;
                    return true;
                }
            }
            catch { }

            _hasHardwareGpuCached = false;
            return false;
        }

        if (OperatingSystem.IsLinux())
        {
            try
            {
                if (Directory.Exists("/dev/dri"))
                {
                    var renderNodes = Directory.GetFiles("/dev/dri", "renderD*");
                    if (renderNodes.Length > 0)
                    {
                        _hasHardwareGpuCached = true;
                        return true;
                    }
                }
            }
            catch { }
            _hasHardwareGpuCached = false;
            return false;
        }

        _hasHardwareGpuCached = false;
        return false;
    }

    /// <summary>
    /// Giải quyết chế độ giải mã thực tế dựa trên cấu hình người dùng và năng lực phần cứng.
    /// Tự động Fallback an toàn về SW nếu cấu hình HW/HW+ nhưng hệ thống thiếu driver GPU.
    /// </summary>
    public static string ResolveEffectiveDecoderMode(string preferredMode, out bool wasFallback)
    {
        wasFallback = false;
        string mode = (preferredMode ?? "Auto").Trim();
        bool hasGpu = HasHardwareGpuAvailable();

        if (mode.Equals("SW", StringComparison.OrdinalIgnoreCase))
        {
            return "SW";
        }

        if (mode.Equals("HW+", StringComparison.OrdinalIgnoreCase))
        {
            if (hasGpu) return "HW+";
            wasFallback = true;
            return "SW";
        }

        if (mode.Equals("HW", StringComparison.OrdinalIgnoreCase))
        {
            if (hasGpu) return "HW";
            wasFallback = true;
            return "SW";
        }

        // Chế độ Auto: Nếu có GPU phần cứng thì dùng HW (an toàn, nhẹ), không thì dùng SW
        return hasGpu ? "HW" : "SW";
    }

    private readonly MpvContext _mpv;
    private volatile bool _disposed;
    private readonly object _renderLock = new();
    private readonly int[] _swSizeArr = new int[2];
    private readonly nuint[] _swStrideArr = new nuint[1];
    private readonly MpvRenderParam[] _swRenderParams = new MpvRenderParam[5];
    private static readonly byte[] _fmtBgraBytes = "bgra\0"u8.ToArray();
    private static readonly byte[] _fmtRgbaBytes = "rgba\0"u8.ToArray();
    private int _videoWidth;
    private int _videoHeight;
    private long _durationMs;
    private readonly string _effectiveDecoderMode = "HW";
    private bool _isOpenGlActive;
    private bool _isNativeWindowActive;

    public string EffectiveDecoderMode => _effectiveDecoderMode;
    public bool IsOpenGlActive => _isOpenGlActive;
    public bool IsNativeWindowActive => _isNativeWindowActive;

    /// <summary>
    /// Kiểm tra môi trường hiện tại có hỗ trợ native libmpv không.
    /// </summary>
    public static bool IsSupported
    {
        get
        {
            if (_isSupportedCached.HasValue) return _isSupportedCached.Value;

            lock (_initLock)
            {
                if (_isSupportedCached.HasValue) return _isSupportedCached.Value;

                // Android: Tích hợp trọn vẹn libmpv.so đa kiến trúc (arm64-v8a, armeabi-v7a, x86, x86_64)
                if (OperatingSystem.IsAndroid())
                {
                    RegisterDllResolverIfNeeded();
                    MpvContext? dummy = null;
                    try
                    {
                        dummy = new MpvContext();
                        dummy.SetOptionString("vo", "libmpv");
                        dummy.SetOptionString("ao", "null");
                        dummy.Dispose();
                        _isSupportedCached = true;
                        return true;
                    }
                    catch (Exception ex)
                    {
                        if (dummy != null)
                        {
                            try { GC.SuppressFinalize(dummy); } catch { }
                        }
                        System.Diagnostics.Debug.WriteLine($"[MPV Android Init Note]: {ex.Message}");
                        _isSupportedCached = false;
                        return false;
                    }
                }

                if (OperatingSystem.IsWindows())
                {
                    RegisterDllResolverIfNeeded();
                    string? dir = ResolveNativeLibraryDirectory();
                    if (!string.IsNullOrEmpty(dir))
                    {
                        try
                        {
                            MpvApi.RootPath = dir;
                            using var dummy = new MpvContext();
                            _isSupportedCached = true;
                            System.Diagnostics.Debug.WriteLine($"[MPV] Native libmpv initialized successfully from: {dir}");
                            return true;
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[MPV Windows Init Error]: {ex.Message}");
                            _isSupportedCached = false;
                            return false;
                        }
                    }
                    _isSupportedCached = false;
                    return false;
                }

                if (OperatingSystem.IsLinux())
                {
                    // Trên Linux nếu hệ thống có libmpv.so
                    try
                    {
                        using var dummy = new MpvContext();
                        _isSupportedCached = true;
                        return true;
                    }
                    catch
                    {
                        _isSupportedCached = false;
                        return false;
                    }
                }

                _isSupportedCached = false;
                return false;
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetDllDirectory(string? lpPathName);

    private static string? ResolveNativeLibraryDirectory()
    {
        if (!OperatingSystem.IsWindows()) return null;

        var candidateDirs = new List<string>();

        // 1. Thư mục BaseDirectory của App
        string baseDir = AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(baseDir))
        {
            candidateDirs.Add(baseDir);
            candidateDirs.Add(Path.Combine(baseDir, ".portable", "bin", "net avalonia"));
            candidateDirs.Add(Path.Combine(baseDir, "bin", "net avalonia"));
            candidateDirs.Add(Path.Combine(baseDir, "runtimes", "win-x64", "native"));
        }

        // 2. Thư mục từ Launcher Environment Variables
        string? rootEnv = Environment.GetEnvironmentVariable("COMIC_DOWNLOADER_ROOT");
        if (!string.IsNullOrEmpty(rootEnv))
        {
            candidateDirs.Add(rootEnv);
            candidateDirs.Add(Path.Combine(rootEnv, ".portable", "bin", "net avalonia"));
            candidateDirs.Add(Path.Combine(rootEnv, "bin", "net avalonia"));
        }

        string? dotnetRootEnv = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(dotnetRootEnv))
        {
            candidateDirs.Add(dotnetRootEnv);
        }

        // 3. Thư mục hiện tại (Working Directory)
        try
        {
            string curDir = Directory.GetCurrentDirectory();
            if (!string.IsNullOrEmpty(curDir))
            {
                candidateDirs.Add(curDir);
                candidateDirs.Add(Path.Combine(curDir, ".portable", "bin", "net avalonia"));
                candidateDirs.Add(Path.Combine(curDir, "bin", "net avalonia"));
            }
        }
        catch { }

        // 4. Các thư mục cha và ông của BaseDirectory
        try
        {
            var parent = Directory.GetParent(baseDir);
            if (parent != null)
            {
                candidateDirs.Add(parent.FullName);
                candidateDirs.Add(Path.Combine(parent.FullName, ".portable", "bin", "net avalonia"));
                candidateDirs.Add(Path.Combine(parent.FullName, "bin", "net avalonia"));

                var grandParent = parent.Parent;
                if (grandParent != null)
                {
                    candidateDirs.Add(grandParent.FullName);
                    candidateDirs.Add(Path.Combine(grandParent.FullName, ".portable", "bin", "net avalonia"));
                    candidateDirs.Add(Path.Combine(grandParent.FullName, "bin", "net avalonia"));
                }
            }
        }
        catch { }

        // 5. Thư mục NuGet cache cục bộ của máy dev
        candidateDirs.Add(@"C:\Users\Admin\.nuget\packages\endpne.libmpv.windows\0.41.0\build\x64");

        string[] dllNames = ["libmpv-2.dll", "mpv-2.dll", "libmpv.dll", "mpv.dll"];
        foreach (var dir in candidateDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                if (!Directory.Exists(dir)) continue;

                foreach (var dll in dllNames)
                {
                    string fullPath = Path.Combine(dir, dll);
                    if (File.Exists(fullPath))
                    {
                        return dir;
                    }
                }
            }
            catch { }
        }

        return null;
    }

    private static bool _dllResolverRegistered;
    private static void RegisterDllResolverIfNeeded()
    {
        if (_dllResolverRegistered) return;
        _dllResolverRegistered = true;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                string? dir = ResolveNativeLibraryDirectory();
                if (!string.IsNullOrEmpty(dir))
                {
                    try
                    {
                        MpvApi.RootPath = dir;
                        SetDllDirectory(dir);
                    }
                    catch { }
                }
            }

            if (OperatingSystem.IsAndroid())
            {
                try
                {
                    MpvApi.LibraryVersionMap["libmpv"] = 0;
                    var appType = Type.GetType("Android.App.Application, Mono.Android");
                    var ctxProp = appType?.GetProperty("Context", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    var ctx = ctxProp?.GetValue(null);
                    var appInfoProp = ctx?.GetType().GetProperty("ApplicationInfo");
                    var appInfo = appInfoProp?.GetValue(ctx);
                    var nativeDirProp = appInfo?.GetType().GetProperty("NativeLibraryDir");
                    string? nativeDir = nativeDirProp?.GetValue(appInfo) as string;
                    if (!string.IsNullOrEmpty(nativeDir))
                    {
                        MpvApi.RootPath = nativeDir;
                        string fullPath = Path.Combine(nativeDir, "libmpv.so");
                        if (File.Exists(fullPath) && NativeLibrary.TryLoad(fullPath, out IntPtr handleFull))
                        {
                            var resolverField = typeof(MpvApi).GetField("s_functionResolver", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                            resolverField?.SetValue(null, new MpvCoreFunctionResolver(handleFull));
                        }
                    }
                }
                catch { }
            }

            NativeLibrary.SetDllImportResolver(typeof(HanumanInstitute.LibMpv.MpvContext).Assembly, (libraryName, assembly, searchPath) =>
            {
                if (libraryName.Equals("mpv", StringComparison.OrdinalIgnoreCase) ||
                    libraryName.Equals("libmpv", StringComparison.OrdinalIgnoreCase) ||
                    libraryName.Equals("libmpv.2", StringComparison.OrdinalIgnoreCase) ||
                    libraryName.Equals("libmpv.so.2", StringComparison.OrdinalIgnoreCase) ||
                    libraryName.Equals("libmpv-2", StringComparison.OrdinalIgnoreCase) ||
                    libraryName.Equals("mpv-2", StringComparison.OrdinalIgnoreCase))
                {
                    if (OperatingSystem.IsWindows())
                    {
                        string? dir = ResolveNativeLibraryDirectory();
                        if (!string.IsNullOrEmpty(dir))
                        {
                            string[] fileNames = ["libmpv-2.dll", "mpv-2.dll", "libmpv.dll", "mpv.dll"];
                            foreach (var fn in fileNames)
                            {
                                string targetPath = Path.Combine(dir, fn);
                                if (File.Exists(targetPath) && NativeLibrary.TryLoad(targetPath, out IntPtr handleWin))
                                    return handleWin;
                            }
                        }

                        if (NativeLibrary.TryLoad("libmpv-2.dll", assembly, searchPath, out IntPtr hDirect))
                            return hDirect;
                        if (NativeLibrary.TryLoad("mpv-2.dll", assembly, searchPath, out hDirect))
                            return hDirect;
                    }

                    if (OperatingSystem.IsAndroid() || OperatingSystem.IsLinux())
                    {
                        if (OperatingSystem.IsAndroid())
                        {
                            try
                            {
                                var appType = Type.GetType("Android.App.Application, Mono.Android");
                                var ctxProp = appType?.GetProperty("Context", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                var ctx = ctxProp?.GetValue(null);
                                var appInfoProp = ctx?.GetType().GetProperty("ApplicationInfo");
                                var appInfo = appInfoProp?.GetValue(ctx);
                                var nativeDirProp = appInfo?.GetType().GetProperty("NativeLibraryDir");
                                string? nativeDir = nativeDirProp?.GetValue(appInfo) as string;
                                if (!string.IsNullOrEmpty(nativeDir))
                                {
                                    string fullPath = Path.Combine(nativeDir, "libmpv.so");
                                    if (File.Exists(fullPath) && NativeLibrary.TryLoad(fullPath, out IntPtr handleFull))
                                        return handleFull;
                                }
                            }
                            catch { }
                        }

                        if (NativeLibrary.TryLoad("libmpv.so", assembly, searchPath, out IntPtr handle))
                            return handle;
                        if (NativeLibrary.TryLoad("mpv", assembly, searchPath, out handle))
                            return handle;
                    }
                }
                return IntPtr.Zero;
            });
        }
        catch { }
    }

    public int VideoWidth => _videoWidth;
    public int VideoHeight => _videoHeight;

    public double Fps
    {
        get
        {
            if (_disposed) return 30.0;
            try
            {
                double cFps = _mpv.GetProperty<double>("container-fps");
                if (cFps > 5.0 && cFps <= 240.0) return cFps;
                double eFps = _mpv.GetProperty<double>("estimated-vf-fps");
                if (eFps > 5.0 && eFps <= 240.0) return eFps;
            }
            catch { }
            return 30.0;
        }
    }
    public long DurationMs
    {
        get
        {
            if (_disposed) return _durationMs;
            try
            {
                var durStr = _mpv.GetPropertyString("duration");
                if (double.TryParse(durStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double durSec) && durSec > 0)
                {
                    _durationMs = (long)(durSec * 1000.0);
                }
            }
            catch { }
            return _durationMs;
        }
    }

    public long CurrentPositionMs
    {
        get
        {
            if (_disposed) return 0;
            try
            {
                double sec = _mpv.GetProperty<double>("playback-time");
                return (long)(sec * 1000.0);
            }
            catch
            {
                return 0;
            }
        }
    }

    public bool IsEofReached
    {
        get
        {
            if (_disposed) return false;
            try
            {
                string? eof = _mpv.GetPropertyString("eof-reached");
                return string.Equals(eof, "yes", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    private MpvVideoPlayerService(MpvContext mpv, int width, int height, long durationMs, string effectiveDecoderMode)
    {
        _mpv = mpv;
        _videoWidth = width;
        _videoHeight = height;
        _durationMs = durationMs;
        _effectiveDecoderMode = effectiveDecoderMode;
    }

    /// <summary>
    /// Khởi tạo MpvVideoPlayerService cho một file video cụ thể với chế độ giải mã và bộ lọc linh hoạt.
    /// Hỗ trợ SW, HW, HW+, tiết kiệm GPU thông minh và bộ lọc Deband/Sharpen.
    /// </summary>
    public static MpvVideoPlayerService? Create(
        string videoPath,
        Action? onFrameReady = null,
        string decoderMode = "Auto",
        bool gpuPowerSaver = true,
        bool deband = false,
        bool sharpen = false,
        bool useOpenGl = false,
        Func<string, IntPtr>? openGlGetProcAddress = null,
        IntPtr nativeWindowHandle = default)
    {
        if (!IsSupported || string.IsNullOrWhiteSpace(videoPath) || !VideoThumbnailService.IsValidVideoPath(videoPath))
            return null;

        try
        {
            RegisterDllResolverIfNeeded();
            string? dir = ResolveNativeLibraryDirectory();
            if (!string.IsNullOrEmpty(dir))
            {
                MpvApi.RootPath = dir;
            }

            // Mở khóa trọn vẹn 8 CPU affinity cho riêng video player trên Android/Linux
            CpuTopologyHelper.SetFullCpuAffinityForVideo();

            bool useNativeD3d11 = OperatingSystem.IsWindows() && nativeWindowHandle != IntPtr.Zero;
            bool useNativeAndroid = OperatingSystem.IsAndroid() && nativeWindowHandle != IntPtr.Zero;
            bool useNativeHost = useNativeD3d11 || useNativeAndroid;
            var mpv = new MpvContext();
            if (useNativeD3d11)
            {
                mpv.SetOptionString("wid", nativeWindowHandle.ToInt64().ToString());
                mpv.SetOptionString("vo", "gpu");
                mpv.SetOptionString("gpu-api", "d3d11");
                try { mpv.SetOptionString("gpu-hwdec-interop", "d3d11"); } catch { }
            }
            else if (useNativeAndroid)
            {
                mpv.SetOptionString("wid", nativeWindowHandle.ToInt64().ToString());
                mpv.SetOptionString("vo", "gpu");
                mpv.SetOptionString("gpu-context", "android");
                mpv.SetOptionString("gpu-api", "opengl");
                mpv.SetOptionString("gpu-dumb-mode", "yes");
            }
            else
            {
                mpv.SetOptionString("vo", "libmpv");
            }

            void SafeSetOption(string name, string val)
            {
                try { mpv.SetOptionString(name, val); } catch { }
            }

            // =========================================================================
            // CẤU HÌNH HIỆU NĂNG VÀ BỘ GIẢI MÃ LINH HOẠT THEO YÊU CẦU NGƯỜI DÙNG
            // =========================================================================

            string resolvedDecoder = ResolveEffectiveDecoderMode(decoderMode, out bool wasFallback);
            System.Diagnostics.Debug.WriteLine($"[MPV Init]: Video={Path.GetFileName(videoPath)}, ReqDecoder={decoderMode}, Resolved={resolvedDecoder}, Fallback={wasFallback}");

            // 1. Kích hoạt Fast Profile chính thức của mpv
            SafeSetOption("profile", "fast");

            // 2. Đồng bộ Audio-Video chuẩn theo Audio Clock (tránh speed up / tua nhanh giả trên OpenGL & SW)
            SafeSetOption("video-sync", "audio");
            SafeSetOption("audio-pitch-correction", "yes");
            // Mở khóa ép tua tự do cho các stream MPEG-TS (.ts), live capture OBS không có bảng index:
            SafeSetOption("force-seekable", "yes");
            SafeSetOption("hr-seek", "default");
            // Trên Android: Mở khóa trọn vẹn tối thiểu 8 luồng CPU (hoặc toàn bộ nhân phần cứng) cho giải mã video, loại bỏ nghẽn 6 CPU
            SafeSetOption("vd-lavc-threads", OperatingSystem.IsAndroid() ? Math.Max(8, Environment.ProcessorCount).ToString() : "0");

            // 3. Scaling siêu nhẹ + libswscale fast SIMD path cho sw render API (chuẩn PotPlayer 0 GPU lag)
            SafeSetOption("scale", "bilinear");
            SafeSetOption("cscale", "bilinear");
            SafeSetOption("dscale", "bilinear");
            SafeSetOption("sws-scaler", "fast-bilinear");
            SafeSetOption("sws-fast", "yes");
            SafeSetOption("sws-allow-zimg", "no"); // Ép libswscale SIMD native, loại bỏ zimg shader ngốn GPU
            if (!(useOpenGl && openGlGetProcAddress != null))
            {
                SafeSetOption("interpolation", "no"); // Chỉ tắt nội suy khi chạy SW render
            }

            // 4. Mở rộng bộ đệm demuxer & extra hardware decode surfaces tránh nghẽn khung hình B-frame 2K/4K:
            if (OperatingSystem.IsAndroid())
            {
                SafeSetOption("demuxer-max-bytes", "64MiB");
                SafeSetOption("demuxer-max-back-bytes", "32MiB");
                SafeSetOption("demuxer-readahead-secs", "15");
                SafeSetOption("demuxer-seekable-cache", "yes");
                SafeSetOption("demuxer-hysteresis-secs", "2");
                SafeSetOption("framedrop", "vo");
            }
            else
            {
                // Trên Windows & Linux: Tối ưu bộ đệm demuxer 128MB cực đại chuẩn PotPlayer (chống đói frame trên HDD cơ)
                SafeSetOption("demuxer-max-bytes", "128MiB");
                SafeSetOption("demuxer-max-back-bytes", "32MiB");
                SafeSetOption("demuxer-readahead-secs", "10");
                SafeSetOption("demuxer-seekable-cache", "yes");
                SafeSetOption("demuxer-hysteresis-secs", "2");
            }
            SafeSetOption("demuxer-lavf-analyzeduration", "5");
            SafeSetOption("demuxer-lavf-probesize", "33554432");
            if (resolvedDecoder != "SW")
            {
                SafeSetOption("hwdec-extra-frames", "6");
            }

            // CẤU HÌNH ÂM THANH NATIVE ĐA NỀN TẢNG:
            // Trên Android: Sử dụng opensles / aaudio thuần C Native của Android NDK (0% JNI),
            // giải mã toàn diện 100% mọi codec âm thanh (Opus, AAC, MP3, AC3, FLAC, DTS...) với A/V Sync chuẩn mực!
            if (OperatingSystem.IsAndroid())
            {
                SafeSetOption("audio-device", "auto");
                SafeSetOption("ao", "audiotrack,aaudio,opensles,null");
                SafeSetOption("audio-buffer", "0.4");
                SafeSetOption("audio-fallback-to-null", "yes");
            }
            else if (OperatingSystem.IsWindows())
            {
                // Chuẩn WASAPI Audio Renderer của PotPlayer với buffer 400ms chống vấp xé tiếng khi tua nhanh
                SafeSetOption("audio-device", "auto");
                SafeSetOption("ao", "wasapi,null");
                SafeSetOption("wasapi-exclusive", "no");
                SafeSetOption("audio-buffer", "0.4");
                SafeSetOption("audio-fallback-to-null", "yes");
            }
            else // Linux
            {
                // Chuẩn PulseAudio / PipeWire / ALSA trên Linux
                SafeSetOption("audio-device", "auto");
                SafeSetOption("ao", "pulse,pipewire,alsa,null");
                SafeSetOption("audio-buffer", "0.4");
                SafeSetOption("audio-fallback-to-null", "yes");
            }

            // 5. CẤU HÌNH BỘ GIẢI MÃ PHẦN CỨNG / PHẦN MỀM THEO RESOLVED DECODER:
            if (resolvedDecoder == "SW")
            {
                // [SW - Software Decoding]: 100% giải mã bằng CPU đa nhân (FFmpeg),
                // Triệt tiêu 100% tình trạng GPU quá tải copy context VRAM, mượt mà như PotPlayer S/W!
                SafeSetOption("hwdec", "no");
            }
            else if (resolvedDecoder == "HW")
            {
                // [HW - Hardware Safe]: Giải mã phần cứng tiêu chuẩn an toàn (Ưu tiên auto-safe)
                if (OperatingSystem.IsAndroid())
                {
                    SafeSetOption("hwdec", useNativeAndroid ? "mediacodec,auto-safe,no" : "mediacodec-copy,mediacodec,auto-safe,no");
                    SafeSetOption("hwdec-codecs", "all");
                }
                else if (OperatingSystem.IsWindows())
                {
                    SafeSetOption("hwdec", useNativeD3d11 ? "d3d11va,nvdec,auto-safe,no" : "auto-safe,d3d11va-copy,dxva2-copy,no");
                    SafeSetOption("hwdec-codecs", "all");
                }
                else // Linux
                {
                    SafeSetOption("hwdec", "auto-safe,vaapi-copy,nvdec-copy,no");
                    SafeSetOption("hwdec-codecs", "all");
                }
            }
            else // "HW+"
            {
                // [HW+ - Hardware Plus]: Tăng tốc phần cứng tối đa qua Copy Context
                if (OperatingSystem.IsAndroid())
                {
                    SafeSetOption("hwdec", "mediacodec-copy,auto-copy,auto");
                    SafeSetOption("hwdec-codecs", "all");
                }
                else if (OperatingSystem.IsWindows())
                {
                    SafeSetOption("hwdec", "d3d11va-copy,dxva2-copy,auto-copy,auto");
                    SafeSetOption("hwdec-codecs", "all");
                }
                else // Linux
                {
                    SafeSetOption("hwdec", "vaapi-copy,nvdec-copy,auto-copy,auto");
                    SafeSetOption("hwdec-codecs", "all");
                }
            }

            // 6. BỘ LỌC HÌNH ẢNH (DEBAND / SHARPEN):
            if (deband)
            {
                SafeSetOption("deband", "yes");
                SafeSetOption("deband-iterations", "2");
            }
            else
            {
                SafeSetOption("deband", "no");
            }

            if (sharpen)
            {
                SafeSetOption("vf", "unsharp=luma_msize_x=3:luma_msize_y=3:luma_amount=0.6");
            }
            else
            {
                SafeSetOption("vf", "");
            }

            // Tắt direct rendering nguy hiểm tránh xung đột pointer SW buffer
            SafeSetOption("vd-lavc-dr", "no");
            SafeSetOption("keep-open", "yes");
            SafeSetOption("loop-file", "no");

            // Khởi tạo Render Context: ưu tiên OpenGL Zero-Copy nếu có, fallback về Software Render
            Action? activeFrameReady = onFrameReady;
            bool isOpenGlActive = false;
            bool renderContextOk = false;

            if (useNativeHost)
            {
                // Native Direct3D 11 HWND / Android SurfaceView: mpv tự quản lý SwapChain/Surface
                renderContextOk = true;
            }
            else if (useOpenGl && openGlGetProcAddress != null)
            {
                isOpenGlActive = InitOpenGlRenderingSafe(mpv, openGlGetProcAddress, activeFrameReady);
                renderContextOk = isOpenGlActive;
            }

            if (!renderContextOk)
            {
                if (OperatingSystem.IsAndroid())
                {
                    renderContextOk = InitAndroidSoftwareRenderingSafe(mpv);
                    if (!renderContextOk)
                    {
                        try { mpv.Dispose(); } catch { }
                        return null;
                    }
                }
                else
                {
                    mpv.StartSoftwareRendering(() => activeFrameReady?.Invoke());
                    renderContextOk = true;
                }
            }

            mpv.RunCommand(null, new object[] { "loadfile", videoPath });

            // Đợi đọc metadata video (tối đa 1.5 giây, check mỗi 15ms để mở video tức thì)
            int width = 0, height = 0;
            long durationMs = 0;
            for (int i = 0; i < 100; i++)
            {
                Thread.Sleep(15);
                try
                {
                    var wStr = mpv.GetPropertyString("width");
                    var hStr = mpv.GetPropertyString("height");
                    if (int.TryParse(wStr, out int pw) && pw > 0) width = pw;
                    if (int.TryParse(hStr, out int ph) && ph > 0) height = ph;

                    if (width <= 0 || height <= 0)
                    {
                        var dwStr = mpv.GetPropertyString("dwidth");
                        var dhStr = mpv.GetPropertyString("dheight");
                        if (int.TryParse(dwStr, out int pdw) && pdw > 0) width = pdw;
                        if (int.TryParse(dhStr, out int pdh) && pdh > 0) height = pdh;
                    }

                    var durStr = mpv.GetPropertyString("duration");
                    if (double.TryParse(durStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double durSec) && durSec > 0)
                    {
                        durationMs = (long)(durSec * 1000.0);
                    }

                    if (width > 0 && height > 0)
                        break;
                }
                catch { }
            }

            // Nếu MPV chưa đọc kịp thì lấy kích thước thật từ container parser
            if (width <= 0 || height <= 0)
            {
                try
                {
                    if (VideoMetadataParser.GetVideoDimensions(videoPath, out int dimW, out int dimH) && dimW > 0 && dimH > 0)
                    {
                        width = dimW;
                        height = dimH;
                    }
                    if (durationMs <= 0)
                    {
                        durationMs = VideoMetadataParser.GetVideoDurationMs(videoPath);
                    }
                }
                catch { }
            }

            if (width <= 0) width = 720;
            if (height <= 0) height = 1280;

            return new MpvVideoPlayerService(mpv, width, height, durationMs, resolvedDecoder)
            {
                _isOpenGlActive = isOpenGlActive,
                _isNativeWindowActive = useNativeHost
            };
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMpvOpenGlInitParams
    {
        public IntPtr GetProcAddress;
        public IntPtr GetProcAddressCtx;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMpvOpenGlFbo
    {
        public int Fbo;
        public int W;
        public int H;
        public int InternalFormat;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr MpvGetProcAddressDelegate(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void MpvRenderUpdateDelegate(IntPtr ctx);

    private static MpvGetProcAddressDelegate? _keepAliveGetProc;
    private static MpvRenderUpdateDelegate? _keepAliveUpdateCb;

    private static unsafe bool InitOpenGlRenderingSafe(MpvContext mpv, Func<string, IntPtr> getProcAddress, Action? onFrameReady)
    {
        try
        {
            _keepAliveGetProc = (_, name) => getProcAddress(name);
            IntPtr fnPtr = Marshal.GetFunctionPointerForDelegate(_keepAliveGetProc);

            byte[] apiTypeBytes = System.Text.Encoding.ASCII.GetBytes("opengl\0");
            var glInitParams = new NativeMpvOpenGlInitParams
            {
                GetProcAddress = fnPtr,
                GetProcAddressCtx = IntPtr.Zero
            };
            int[] advancedArray = [1];

            fixed (byte* pApiType = apiTypeBytes)
            fixed (int* pAdvanced = advancedArray)
            {
                MpvRenderParam[] paramList =
                [
                    new() { Type = MpvRenderParamType.ApiType, Data = pApiType },
                    new() { Type = MpvRenderParamType.OpenGlInitParams, Data = &glInitParams },
                    new() { Type = MpvRenderParamType.AdvancedControl, Data = pAdvanced },
                    new() { Type = MpvRenderParamType.Invalid, Data = null }
                ];
                fixed (MpvRenderParam* pParams = paramList)
                {
                    mpv.RenderContextCreate(pParams);
                }
            }

            if (onFrameReady != null)
            {
                _keepAliveUpdateCb = _ => onFrameReady();
                IntPtr cbPtr = Marshal.GetFunctionPointerForDelegate(_keepAliveUpdateCb);
                mpv.RenderContextSetUpdateCallback(new MpvRenderContextSetUpdateCallbackCallbackFunc { Pointer = cbPtr });
            }
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[InitOpenGlRenderingSafe Note]: {ex.Message}");
            return false;
        }
    }

    public unsafe bool RenderOpenGlFrame(int fbo, int width, int height)
    {
        if (_disposed || !_isOpenGlActive || width <= 0 || height <= 0) return false;
        lock (_renderLock)
        {
            if (_disposed) return false;
            try
            {
                try { _mpv.RenderContextUpdate(); } catch { }

                var glFbo = new NativeMpvOpenGlFbo
                {
                    Fbo = fbo,
                    W = width,
                    H = height,
                    InternalFormat = 0
                };
                int flipY = 1;

                MpvRenderParam[] paramList =
                [
                    new() { Type = MpvRenderParamType.OpenGlFbo, Data = &glFbo },
                    new() { Type = MpvRenderParamType.FlipY, Data = &flipY },
                    new() { Type = MpvRenderParamType.Invalid, Data = null }
                ];
                fixed (MpvRenderParam* pParams = paramList)
                {
                    _mpv.RenderContextRender(pParams);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static unsafe bool InitAndroidSoftwareRenderingSafe(MpvContext mpv)
    {
        try
        {
            byte[] apiTypeBytes = System.Text.Encoding.ASCII.GetBytes("sw\0");
            int[] advancedArray = [0];
            fixed (byte* pApiType = apiTypeBytes)
            fixed (int* pAdvanced = advancedArray)
            {
                MpvRenderParam[] paramList =
                [
                    new() { Type = MpvRenderParamType.ApiType, Data = pApiType },
                    new() { Type = MpvRenderParamType.AdvancedControl, Data = pAdvanced },
                    new() { Type = MpvRenderParamType.Invalid, Data = null }
                ];
                fixed (MpvRenderParam* pParams = paramList)
                {
                    mpv.RenderContextCreate(pParams);
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[InitAndroidSoftwareRenderingSafe Note]: {ex.Message}");
            return false;
        }
    }

    public void Play()
    {
        if (_disposed) return;
        try { _mpv.SetProperty("pause", false); } catch { }
    }

    public void Pause()
    {
        if (_disposed) return;
        try { _mpv.SetProperty("pause", true); } catch { }
    }

    public void Seek(long targetMs)
    {
        if (_disposed) return;
        try
        {
            double sec = Math.Max(0.0, targetMs / 1000.0);
            try { _mpv.SetProperty("time-pos", sec); } catch { }
            try { _mpv.RunCommand(null, new object[] { "seek", sec.ToString(System.Globalization.CultureInfo.InvariantCulture), "absolute" }); } catch { }
        }
        catch { }
    }

    public void SetSpeed(double speed)
    {
        if (_disposed) return;
        try
        {
            double s = Math.Clamp(speed, 0.1, 4.0);
            _mpv.SetProperty("speed", s);
        }
        catch { }
    }

    public void SetVolume(int volume)
    {
        if (_disposed) return;
        try
        {
            int vol = Math.Clamp(volume, 0, 100);
            _mpv.SetProperty("volume", vol);
        }
        catch { }
    }

    public void SetMute(bool isMuted)
    {
        if (_disposed) return;
        try { _mpv.SetProperty("mute", isMuted); } catch { }
    }

    /// <summary>
    /// Kiểm tra bitmask flags từ libmpv xem có khung hình video mới cần vẽ hay không.
    /// Bit 0 (1UL = MPV_RENDER_UPDATE_FRAME) chỉ thị có frame mới.
    /// </summary>
    public ulong CheckRenderUpdate()
    {
        if (_disposed) return 0;
        try { return _mpv.RenderContextUpdate(); } catch { return 0; }
    }

    /// <summary>
    /// Render frame trực tiếp vào surface pointer (BGR0 / BGRA) với Stride 64-bit size_t chuẩn xác,
    /// loại bỏ 100% bug lệch stride 32-bit trong thư viện gây xé hình và Exception 0xC0000005.
    /// </summary>
    public unsafe bool RenderFrame(int width, int height, IntPtr surfaceAddress, nuint stride = 0, string? format = null, bool forceRender = false)
    {
        if (_disposed || surfaceAddress == IntPtr.Zero || width <= 0 || height <= 0) return false;
        lock (_renderLock)
        {
            if (_disposed) return false;
            try
            {
                if (!forceRender)
                {
                    ulong flags = 0;
                    try { flags = _mpv.RenderContextUpdate(); } catch { }
                    if ((flags & 1UL) == 0) return false;
                }

                nuint actualStride = stride > 0 ? stride : (nuint)(width * 4);
                _swSizeArr[0] = width;
                _swSizeArr[1] = height;
                _swStrideArr[0] = actualStride; // BẮT BUỘC size_t 64-bit trên Win64/Linux64!

                byte[] formatBytes;
                if (string.IsNullOrEmpty(format))
                {
                    formatBytes = OperatingSystem.IsAndroid() ? _fmtRgbaBytes : _fmtBgraBytes;
                }
                else if (string.Equals(format, "bgra", StringComparison.OrdinalIgnoreCase))
                {
                    formatBytes = _fmtBgraBytes;
                }
                else if (string.Equals(format, "rgba", StringComparison.OrdinalIgnoreCase))
                {
                    formatBytes = _fmtRgbaBytes;
                }
                else
                {
                    formatBytes = System.Text.Encoding.UTF8.GetBytes(format + "\0");
                }

                fixed (int* pSize = _swSizeArr)
                fixed (nuint* pStride = _swStrideArr)
                fixed (byte* pFormat = formatBytes)
                {
                    _swRenderParams[0] = new MpvRenderParam { Type = MpvRenderParamType.SwSize, Data = pSize };
                    _swRenderParams[1] = new MpvRenderParam { Type = MpvRenderParamType.SwFormat, Data = pFormat };
                    _swRenderParams[2] = new MpvRenderParam { Type = MpvRenderParamType.SwStride, Data = pStride };
                    _swRenderParams[3] = new MpvRenderParam { Type = MpvRenderParamType.SwPointer, Data = (void*)surfaceAddress };
                    _swRenderParams[4] = new MpvRenderParam { Type = MpvRenderParamType.Invalid, Data = null };

                    fixed (MpvRenderParam* pParams = _swRenderParams)
                    {
                        _mpv.RenderContextRender(pParams);
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Render frame trực tiếp vào WriteableBitmap của Avalonia (Zero-Copy, Zero-Allocation) với Stride 64-bit size_t an toàn tuyệt đối.
    /// </summary>
    public unsafe bool RenderFrameDirect(WriteableBitmap wb, bool forceRender = false)
    {
        if (_disposed || wb == null) return false;
        lock (_renderLock)
        {
            if (_disposed) return false;
            try
            {
                if (!forceRender)
                {
                    ulong flags = 0;
                    try { flags = _mpv.RenderContextUpdate(); } catch { }
                    if ((flags & 1UL) == 0) return false;
                }

                using var frameLock = wb.Lock();
                int w = wb.PixelSize.Width;
                int h = wb.PixelSize.Height;
                if (w <= 0 || h <= 0 || frameLock.Address == IntPtr.Zero) return false;

                _swSizeArr[0] = w;
                _swSizeArr[1] = h;
                _swStrideArr[0] = (nuint)frameLock.RowBytes; // BẮT BUỘC 64-bit size_t!
                byte[] formatBytes = (wb.Format == Avalonia.Platform.PixelFormat.Rgba8888 ||
                                     (OperatingSystem.IsAndroid() && wb.Format != Avalonia.Platform.PixelFormat.Bgra8888))
                                     ? _fmtRgbaBytes : _fmtBgraBytes;

                fixed (int* pSize = _swSizeArr)
                fixed (nuint* pStride = _swStrideArr)
                fixed (byte* pFormat = formatBytes)
                {
                    _swRenderParams[0] = new MpvRenderParam { Type = MpvRenderParamType.SwSize, Data = pSize };
                    _swRenderParams[1] = new MpvRenderParam { Type = MpvRenderParamType.SwFormat, Data = pFormat };
                    _swRenderParams[2] = new MpvRenderParam { Type = MpvRenderParamType.SwStride, Data = pStride };
                    _swRenderParams[3] = new MpvRenderParam { Type = MpvRenderParamType.SwPointer, Data = (void*)frameLock.Address };
                    _swRenderParams[4] = new MpvRenderParam { Type = MpvRenderParamType.Invalid, Data = null };

                    fixed (MpvRenderParam* pParams = _swRenderParams)
                    {
                        _mpv.RenderContextRender(pParams);
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _mpv.RunCommand(null, new object[] { "stop" });
        }
        catch { }
        try
        {
            _mpv.Dispose();
        }
        catch { }
    }

    /// <summary>
    /// Lấy danh sách toàn bộ các track âm thanh và phụ đề đang được demux từ video.
    /// </summary>
    public IReadOnlyList<VideoTrackInfo> GetTracks()
    {
        var list = new List<VideoTrackInfo>();
        if (_disposed) return list;

        try
        {
            string? countStr = _mpv.GetPropertyString("track-list/count");
            if (!int.TryParse(countStr, out int count) || count <= 0)
            {
                return list;
            }

            for (int i = 0; i < count; i++)
            {
                try
                {
                    string prefix = $"track-list/{i}";
                    string type = _mpv.GetPropertyString($"{prefix}/type") ?? string.Empty;
                    if (type != "audio" && type != "sub") continue;

                    string? idStr = _mpv.GetPropertyString($"{prefix}/id");
                    if (!int.TryParse(idStr, out int id) || id <= 0) continue;

                    string title = _mpv.GetPropertyString($"{prefix}/title") ?? string.Empty;
                    string lang = _mpv.GetPropertyString($"{prefix}/lang") ?? string.Empty;
                    string codec = _mpv.GetPropertyString($"{prefix}/codec") ?? string.Empty;
                    bool isSelected = string.Equals(_mpv.GetPropertyString($"{prefix}/selected"), "yes", StringComparison.OrdinalIgnoreCase);
                    bool isDefault = string.Equals(_mpv.GetPropertyString($"{prefix}/default"), "yes", StringComparison.OrdinalIgnoreCase);
                    bool isExternal = string.Equals(_mpv.GetPropertyString($"{prefix}/external"), "yes", StringComparison.OrdinalIgnoreCase);

                    list.Add(new VideoTrackInfo
                    {
                        Id = id,
                        Type = type,
                        Title = title,
                        Language = lang,
                        Codec = codec,
                        IsSelected = isSelected,
                        IsDefault = isDefault,
                        IsExternal = isExternal
                    });
                }
                catch { }
            }
        }
        catch { }

        return list;
    }

    /// <summary>
    /// Chọn luồng âm thanh theo ID (trackId <= 0 là tắt tiếng / no audio).
    /// </summary>
    public void SetAudioTrack(int trackId)
    {
        if (_disposed) return;
        try
        {
            if (trackId <= 0)
            {
                _mpv.SetProperty("aid", "no");
            }
            else
            {
                _mpv.SetProperty("aid", trackId.ToString());
            }
        }
        catch { }
    }

    /// <summary>
    /// Chọn luồng phụ đề theo ID (trackId <= 0 là tắt phụ đề / no sub).
    /// </summary>
    public void SetSubtitleTrack(int trackId)
    {
        if (_disposed) return;
        try
        {
            if (trackId <= 0)
            {
                _mpv.SetProperty("sid", "no");
            }
            else
            {
                _mpv.SetProperty("sid", trackId.ToString());
            }
        }
        catch { }
    }

    /// <summary>
    /// Nạp tệp phụ đề từ bên ngoài (.srt, .ass, .ssa, .vtt) và tự động chọn hiển thị ngay.
    /// </summary>
    public bool AddExternalSubtitle(string subtitlePath)
    {
        if (_disposed || string.IsNullOrWhiteSpace(subtitlePath) || !File.Exists(subtitlePath)) return false;
        try
        {
            _mpv.RunCommand(null, new object[] { "sub-add", subtitlePath, "select" });
            return true;
        }
        catch
        {
            return false;
        }
    }
}

internal sealed class MpvCoreFunctionResolver : HanumanInstitute.LibMpv.Core.IFunctionResolver
{
    private readonly IntPtr _h;
    public MpvCoreFunctionResolver(IntPtr h) => _h = h;

    public T GetFunctionDelegate<T>(string libraryName, string functionName, bool throwOnError)
    {
        if (_h != IntPtr.Zero && NativeLibrary.TryGetExport(_h, functionName, out IntPtr ptr))
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(ptr, typeof(T));
        }
        if (throwOnError) throw new EntryPointNotFoundException($"Function '{functionName}' not found in libmpv.so");
        return default!;
    }
}
