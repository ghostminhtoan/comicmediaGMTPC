using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ComicDownloaderGMTPC.Models;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// NGUỒN PHÁT VIDEO DUY NHẤT (Single Source of Truth) cho toàn bộ ứng dụng Comic Downloader GMTPC.
/// Đóng gói hoàn chỉnh toàn bộ thuật toán phát video:
/// 1. MPV Engine chuyên nghiệp (libmpv đa nền tảng)
/// 2. Media Foundation GPU DXVA native phần cứng trên Windows (Zero-lag, 4-byte stride alignment)
/// 3. Hardware Video Player chuyên dụng trên Android
/// 4. Đồng bộ âm thanh NativeAudioPlaybackService đa nền tảng
/// 5. Cơ chế Double Buffering WriteableBitmap chống xé hình và rò rỉ RAM
/// 6. A-B Looper, Instant Seek, Throttled UI Dispatch, và Single-Instance Resource Guard.
/// Cả 'Lọc ảnh song song' (Dual Picture Sort) và 'Thư viện' (Library) đều dùng chung duy nhất 1 Engine này.
/// </summary>
public sealed class SharedVideoPlaybackEngine : IDisposable
{
    private static readonly Lazy<SharedVideoPlaybackEngine> _lazyInstance = new(() => new SharedVideoPlaybackEngine());
    public static SharedVideoPlaybackEngine Instance => _lazyInstance.Value;

    private readonly object _stateLock = new();
    private CancellationTokenSource? _activeCts;
    private Thread? _renderThread;
    private AutoResetEvent? _renderWakeupEvent;
    private volatile bool _isDisposingRenderLoop;

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    // Decoders & Players
    private MpvVideoPlayerService? _mpvPlayer;
    private Func<string, IntPtr>? _glGetProcAddress;
    private Action? _glRequestRender;
    private IntPtr _nativeWindowHandle = IntPtr.Zero;

    public static Func<Avalonia.Platform.IPlatformHandle, Avalonia.Platform.IPlatformHandle?>? AndroidCreateNativeSurfaceHost { get; set; }
    public static Action<Avalonia.Platform.IPlatformHandle>? AndroidDestroyNativeSurfaceHost { get; set; }

    public bool IsOpenGlActive => _mpvPlayer?.IsOpenGlActive ?? false;
    public bool IsNativeWindowActive => _mpvPlayer?.IsNativeWindowActive ?? false;

    public void RegisterNativeWindowHost(IntPtr hwnd)
    {
        _nativeWindowHandle = hwnd;
    }

    public void UnregisterNativeWindowHost()
    {
        _nativeWindowHandle = IntPtr.Zero;
    }

    public void RegisterOpenGlHost(Func<string, IntPtr> getProcAddress, Action requestRender)
    {
        _glGetProcAddress = getProcAddress;
        _glRequestRender = requestRender;
    }

    public void UnregisterOpenGlHost()
    {
        _glGetProcAddress = null;
        _glRequestRender = null;
    }

    public void RenderCurrentOpenGlFrame(int fbo, int width, int height)
    {
        var mpv = _mpvPlayer;
        if (mpv != null && mpv.IsOpenGlActive)
        {
            mpv.RenderOpenGlFrame(fbo, width, height);
        }
    }
    private WindowsMediaFoundationExtractor.MediaFoundationVideoPlayer? _mfPlayer;
    private IAndroidVideoPlayerInstance? _androidPlayer;
    private NativeAudioPlaybackService? _audioPlayer;

    // Triple Buffering Bitmaps (Loại bỏ triệt để 100% bug nuốt frame do UI binding trùng object reference)
    private WriteableBitmap? _wbA;
    private WriteableBitmap? _wbB;
    private WriteableBitmap? _wbC;
    private Bitmap? _currentFrameBitmap;

    // Trạng thái phát
    private string _currentVideoPath = string.Empty;
    private bool _isPlaying = false;
    private bool _isPaused = false;
    private long _durationMs = 0;
    private long _currentPositionMs = 0;
    private double _volume = 80.0;
    private bool _isMuted = false;
    private double _playbackSpeed = 1.0;
    private int _videoWidth = 0;
    private int _videoHeight = 0;
    private int _origWidth = 0;
    private int _origHeight = 0;

    // A-B Looper
    private long? _looperPointAMs;
    private long? _looperPointBMs;

    // Cấu hình Bộ giải mã & Bộ lọc hình ảnh
    private string _currentDecoderMode = "Auto";
    private string _resolvedDecoderMode = "HW";
    private bool _isGpuPowerSaverActive = true;
    private bool _isDebandFilterActive = false;
    private bool _isSharpenFilterActive = false;

    public string CurrentDecoderMode => _currentDecoderMode;
    public string ResolvedDecoderMode => _resolvedDecoderMode;
    public bool IsGpuPowerSaverActive => _isGpuPowerSaverActive;
    public bool IsDebandFilterActive => _isDebandFilterActive;
    public bool IsSharpenFilterActive => _isSharpenFilterActive;

    // Seek tracking
    private long _lastSeekMs = -1;
    private long _lastSeekTicks = 0;

    // Callbacks người dùng
    private Action<Bitmap>? _onFrameRendered;
    private Action<long, long, double>? _onPositionChanged;
    private Action<bool>? _onPlayPauseChanged;
    private Action<int, int>? _onDimensionsResolved;
    public Action? OnPlaybackEnded { get; set; }
    private bool _hasHandledEnded = false;

    public string CurrentVideoPath => _currentVideoPath;
    public bool IsPlaying => _isPlaying;
    public bool IsPaused => _isPaused;
    public long DurationMs => _durationMs;
    public long CurrentPositionMs => _currentPositionMs;
    public double Volume => _volume;
    public bool IsMuted => _isMuted;
    public double PlaybackSpeed => _playbackSpeed;
    public int VideoWidth => _videoWidth;
    public int VideoHeight => _videoHeight;
    public int OriginalWidth => _origWidth;
    public int OriginalHeight => _origHeight;
    public Bitmap? CurrentFrameBitmap => _currentFrameBitmap;
    public long? LooperPointAMs => _looperPointAMs;
    public long? LooperPointBMs => _looperPointBMs;

    // Quản lý Tracks (Audio & Subtitle)
    private readonly List<VideoTrackInfo> _audioTracks = new();
    private readonly List<VideoTrackInfo> _subtitleTracks = new();
    private int _currentAudioTrackId = 1;
    private int _currentSubtitleTrackId = 0;

    public IReadOnlyList<VideoTrackInfo> AudioTracks { get { lock (_stateLock) return _audioTracks.ToArray(); } }
    public IReadOnlyList<VideoTrackInfo> SubtitleTracks { get { lock (_stateLock) return _subtitleTracks.ToArray(); } }
    public int CurrentAudioTrackId => _currentAudioTrackId;
    public int CurrentSubtitleTrackId => _currentSubtitleTrackId;

    public event Action<IReadOnlyList<VideoTrackInfo>, IReadOnlyList<VideoTrackInfo>>? OnTracksResolved;

    /// <summary>
    /// Cho phép tiếp tục phát âm thanh khi ứng dụng ở chế độ nền (Background Play)
    /// </summary>
    public bool IsBackgroundPlayActive { get; set; } = false;

    private bool _wasAutoPausedByBackground = false;

    private SharedVideoPlaybackEngine()
    {
        try
        {
            ThermalAndPowerOptimizationService.Instance.BackgroundStateChanged += HandleAppBackgroundStateChanged;
        }
        catch { }
    }

    /// <summary>
    /// Xử lý chuyển đổi trạng thái khi ứng dụng vào Background hoặc quay lại Foreground
    /// </summary>
    public void HandleAppBackgroundStateChanged(bool inBackground)
    {
        lock (_stateLock)
        {
            if (inBackground)
            {
                // Khi ứng dụng vào nền (Home / Chuyển app / Khóa màn hình / Thu nhỏ):
                // Nếu người dùng KHÔNG bật phát nền (IsBackgroundPlayActive == false) và video đang phát:
                if (!IsBackgroundPlayActive && _isPlaying && !_isPaused)
                {
                    _wasAutoPausedByBackground = true;
                    Pause();
                }
            }
            else
            {
                // Khi ứng dụng quay lại tiền cảnh:
                // Nếu trước đó bị tự động tạm dừng do vào nền -> Tự động khôi phục phát
                if (_wasAutoPausedByBackground)
                {
                    _wasAutoPausedByBackground = false;
                    Resume();
                }
            }
        }
    }

    /// <summary>
    /// Bắt đầu phát một video mới.
    /// Tự động dừng và giải phóng toàn bộ tài nguyên video trước đó (Single-Instance Resource Guard).
    /// </summary>
    public async Task<bool> StartPlaybackAsync(
        string videoPath,
        Action<Bitmap>? onFrameRendered = null,
        Action<long, long, double>? onPositionChanged = null,
        Action<bool>? onPlayPauseChanged = null,
        Action<int, int>? onDimensionsResolved = null,
        double initialVolume = 80.0,
        bool isMuted = false,
        double playbackSpeed = 1.0,
        long startPositionMs = 0,
        long? looperPointAMs = null,
        long? looperPointBMs = null,
        string decoderMode = "Auto",
        bool gpuPowerSaver = true,
        bool deband = false,
        bool sharpen = false)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
        {
            Stop();
            return false;
        }

        // 1. Dọn dẹp sạch sẽ phiên phát cũ
        StopInternal();

        CancellationTokenSource cts;
        lock (_stateLock)
        {
            _activeCts = new CancellationTokenSource();
            cts = _activeCts;

            _currentVideoPath = videoPath;
            _onFrameRendered = onFrameRendered;
            _onPositionChanged = onPositionChanged;
            _onPlayPauseChanged = onPlayPauseChanged;
            _onDimensionsResolved = onDimensionsResolved;
            _volume = Math.Clamp(initialVolume, 0.0, 100.0);
            _isMuted = isMuted;
            _playbackSpeed = playbackSpeed > 0 ? playbackSpeed : 1.0;
            _looperPointAMs = looperPointAMs;
            _looperPointBMs = looperPointBMs;
            _currentDecoderMode = decoderMode;
            _isGpuPowerSaverActive = gpuPowerSaver;
            _isDebandFilterActive = deband;
            _isSharpenFilterActive = sharpen;
            _isPlaying = true;
            _isPaused = false;
            _lastSeekMs = -1;
            _lastSeekTicks = 0;
            _hasHandledEnded = false;
            _audioTracks.Clear();
            _subtitleTracks.Clear();
            _currentAudioTrackId = 1;
            _currentSubtitleTrackId = 0;
        }

        // Đọc trước danh sách track tức thì từ container MKV/WebM để UI hiển thị ngay
        try
        {
            var fastTracks = VideoMetadataParser.GetVideoTracks(videoPath);
            if (fastTracks.Count > 0)
            {
                lock (_stateLock)
                {
                    foreach (var trk in fastTracks)
                    {
                        if (trk.Type == "audio") _audioTracks.Add(trk);
                        else if (trk.Type == "sub") _subtitleTracks.Add(trk);
                    }
                }
                var aTracks = AudioTracks;
                var sTracks = SubtitleTracks;
                Dispatcher.UIThread.Post(() => OnTracksResolved?.Invoke(aTracks, sTracks));
            }
        }
        catch { }

        // Lấy thời lượng chuẩn
        long durMs = VideoThumbnailService.GetVideoDurationMs(videoPath);
        _durationMs = durMs;
        _currentPositionMs = Math.Max(0, startPositionMs);

        // Phát poster đầu tiên ngay lập tức để người dùng không thấy màn hình đen
        try
        {
            var poster = VideoThumbnailService.GetVideoThumbnail(videoPath, 640, 640, out _, out _);
            if (poster != null && !cts.IsCancellationRequested)
            {
                _currentFrameBitmap = poster;
                _onFrameRendered?.Invoke(poster);
            }
        }
        catch { }

        // Chạy nền tác vụ khởi tạo và giải mã
        await Task.Run(async () =>
        {
            if (cts.IsCancellationRequested) return;

            try
            {
                // ==============================================================
                // CHIẾN LƯỢC 1: LibMpv Engine Đa Nền Tảng (Windows, Linux, Android)
                // ==============================================================
                if (MpvVideoPlayerService.IsSupported)
                {
                    AutoResetEvent? frameReadyEvent = OperatingSystem.IsAndroid() ? null : new AutoResetEvent(false);
                    Action? onMpvFrameReady = frameReadyEvent == null
                        ? null
                        : () =>
                        {
                            if (!cts.IsCancellationRequested && !_isDisposingRenderLoop)
                            {
                                try { frameReadyEvent.Set(); } catch (ObjectDisposedException) { }
                            }
                        };

                    bool useNativeHost = (OperatingSystem.IsWindows() || OperatingSystem.IsAndroid()) && _nativeWindowHandle != IntPtr.Zero;
                    bool useGl = !useNativeHost && _glGetProcAddress != null && _glRequestRender != null;
                    Action? effectiveCallback = useGl ? _glRequestRender : onMpvFrameReady;
                    var mpv = MpvVideoPlayerService.Create(
                        videoPath,
                        effectiveCallback,
                        _currentDecoderMode,
                        _isGpuPowerSaverActive,
                        _isDebandFilterActive,
                        _isSharpenFilterActive,
                        useOpenGl: useGl,
                        openGlGetProcAddress: _glGetProcAddress,
                        nativeWindowHandle: useNativeHost ? _nativeWindowHandle : IntPtr.Zero);
                    if (mpv != null)
                    {
                        _resolvedDecoderMode = mpv.EffectiveDecoderMode;
                        long mpvDur = mpv.DurationMs;
                        if (mpvDur > 0 && (_durationMs <= 0 || Math.Abs(mpvDur - _durationMs) > 3000))
                        {
                            _durationMs = mpvDur;
                        }

                        int vW = mpv.VideoWidth > 0 ? mpv.VideoWidth : 1280;
                        int vH = mpv.VideoHeight > 0 ? mpv.VideoHeight : 720;
                        _videoWidth = vW;
                        _videoHeight = vH;
                        _origWidth = vW;
                        _origHeight = vH;

                        onDimensionsResolved?.Invoke(_origWidth, _origHeight);

                        // Điều chỉnh kích thước buffer thông minh cho Full HD, 2K và 4K:
                        // - Android: 1280 khi tiết kiệm GPU, 1920 Full HD khi tắt tiết kiệm
                        // - Desktop (Windows/Linux): 1280 khi đang tải truyện song song; 1920 (Full HD 1:1) khi bật tiết kiệm GPU;
                        //   3840 (4K Native 2160p) khi tắt tiết kiệm GPU để bung trọn vẹn sức mạnh phần cứng như PotPlayer.
                        int maxDim;
                        if (OperatingSystem.IsAndroid())
                        {
                            maxDim = _isGpuPowerSaverActive ? 1280 : 1600;
                        }
                        else
                        {
                            bool isBusy = DownloadEngineService.Instance.IsDownloading;
                            if (isBusy)
                            {
                                maxDim = 1280;
                            }
                            else if (_isGpuPowerSaverActive)
                            {
                                maxDim = 1920;
                            }
                            else
                            {
                                // Giới hạn tối đa 1600px cho SW WriteableBitmap (tương đương 1600x900 chuẩn PotPlayer) để tránh nghẽn copy CPU ở 50/60fps
                                maxDim = 1600;
                            }
                        }
                        int bufW = vW;
                        int bufH = vH;
                        if (bufW > maxDim || bufH > maxDim)
                        {
                            double scale = (double)maxDim / Math.Max(bufW, bufH);
                            bufW = Math.Max(2, (int)Math.Round(bufW * scale));
                            bufH = Math.Max(2, (int)Math.Round(bufH * scale));
                            bufW = (bufW + 1) & ~1;
                            bufH = (bufH + 1) & ~1;
                        }

                        var pixelFormat = OperatingSystem.IsAndroid()
                            ? Avalonia.Platform.PixelFormat.Rgba8888
                            : Avalonia.Platform.PixelFormat.Bgra8888;

                        var testWbA = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), pixelFormat, Avalonia.Platform.AlphaFormat.Premul);
                        var testWbB = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), pixelFormat, Avalonia.Platform.AlphaFormat.Premul);
                        var testWbC = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), pixelFormat, Avalonia.Platform.AlphaFormat.Premul);

                        mpv.SetVolume((int)_volume);
                        mpv.SetMute(_isMuted);
                        mpv.SetSpeed(_playbackSpeed);

                        if (startPositionMs > 0)
                        {
                            mpv.Seek(startPositionMs);
                        }

                        mpv.Play();

                        // Kiểm tra khả năng render thực tế (Probe Frame) trong 350ms
                        bool canRender = mpv.IsNativeWindowActive || mpv.IsOpenGlActive || mpv.RenderFrameDirect(testWbA, forceRender: true);
                        if (!canRender)
                        {
                            for (int retry = 0; retry < 12 && !cts.IsCancellationRequested; retry++)
                            {
                                await Task.Delay(25, cts.Token);
                                if (mpv.RenderFrameDirect(testWbA, forceRender: true))
                                {
                                    canRender = true;
                                    break;
                                }
                            }
                        }

                        if (canRender)
                        {
                            lock (_stateLock)
                            {
                                if (cts.IsCancellationRequested || _activeCts != cts)
                                {
                                    try { mpv.Dispose(); } catch { }
                                    try { testWbA.Dispose(); } catch { }
                                    try { testWbB.Dispose(); } catch { }
                                    try { testWbC.Dispose(); } catch { }
                                    try { frameReadyEvent?.Dispose(); } catch { }
                                    return;
                                }

                                _isDisposingRenderLoop = false;
                                _mpvPlayer = mpv;
                                _wbA = testWbA;
                                _wbB = testWbB;
                                _wbC = testWbC;
                                _renderWakeupEvent = frameReadyEvent;
                                _currentFrameBitmap = testWbA;
                            }

                            Dispatcher.UIThread.Post(() =>
                            {
                                if (!cts.IsCancellationRequested)
                                {
                                    _onFrameRendered?.Invoke(testWbA);
                                }
                            });

                            Dispatcher.UIThread.Post(() =>
                            {
                                _isPlaying = true;
                                _isPaused = false;
                                _onPlayPauseChanged?.Invoke(true);
                            });

                            // Đợi MPV demuxer nạp xong toàn bộ tracks và sync với UI
                            _ = Task.Run(async () =>
                            {
                                await Task.Delay(250);
                                RefreshTracks();
                            });

                            // Luồng render chuyên dụng ưu tiên cao (Zero-Allocation, Event-Driven Wakeup, Lock-Free 3-Slot Mailbox)
                            var renderThread = new Thread(() =>
                            {
                                bool highResTimer = false;
                                if (OperatingSystem.IsWindows())
                                {
                                    try { highResTimer = timeBeginPeriod(1) == 0; } catch { }
                                }

                                try
                                {
                                    // Kích hoạt trọn vẹn 8 CPU affinity cho luồng render video nền trên Android/Linux
                                    CpuTopologyHelper.SetFullCpuAffinityForVideo();

                                    WriteableBitmap?[] buffers = [testWbA, testWbB, testWbC];
                                    int uiHeldIdx = 0; // testWbA đang hiển thị frame đầu tiên
                                    int pendingIdx = -1;
                                    int writeIdx = 1;
                                    int uiUpdateScheduled = 0;
                                    string lastReportedTimeStr = string.Empty;
                                    long lastSyncCheckTick = 0;
                                    long lastPosCheckTick = 0;
                                    long lastEofCheckTick = 0;
                                    long lastRenderTimestamp = 0;
                                    WaitHandle[]? waitHandles = frameReadyEvent != null
                                        ? [frameReadyEvent, cts.Token.WaitHandle]
                                        : null;

                                    void ScheduleUiFrame()
                                    {
                                        if (Interlocked.CompareExchange(ref uiUpdateScheduled, 1, 0) == 0)
                                        {
                                            Dispatcher.UIThread.Post(() =>
                                            {
                                                try
                                                {
                                                    int idx = Interlocked.Exchange(ref pendingIdx, -1);
                                                    if (!cts.IsCancellationRequested && idx >= 0 && idx < 3)
                                                    {
                                                        var bmp = buffers[idx];
                                                        if (bmp != null)
                                                        {
                                                            Volatile.Write(ref uiHeldIdx, idx);
                                                            _onFrameRendered?.Invoke(bmp);
                                                        }
                                                    }
                                                }
                                                catch { }
                                                finally
                                                {
                                                    Interlocked.Exchange(ref uiUpdateScheduled, 0);
                                                    if (!cts.IsCancellationRequested && Volatile.Read(ref pendingIdx) >= 0)
                                                    {
                                                        ScheduleUiFrame();
                                                    }
                                                }
                                            }, DispatcherPriority.Render);
                                        }
                                    }

                                    while (!cts.IsCancellationRequested && _mpvPlayer != null)
                                    {
                                        try
                                        {
                                            if (_isPlaying && !_isPaused)
                                            {
                                                if (mpv.IsOpenGlActive)
                                                {
                                                    // OpenGL Zero-Copy: GPU tự render qua OnOpenGlRender, thread này chỉ đồng bộ thời gian/EOF/Looper
                                                    cts.Token.WaitHandle.WaitOne(100);
                                                    long nowTickPosGl = Environment.TickCount64;
                                                    bool hasLooperGl = _looperPointAMs.HasValue && _looperPointBMs.HasValue && _looperPointBMs.Value > _looperPointAMs.Value;
                                                    if (hasLooperGl || (nowTickPosGl - lastPosCheckTick >= 150))
                                                    {
                                                        lastPosCheckTick = nowTickPosGl;
                                                        long curMs = mpv.CurrentPositionMs;
                                                        if (curMs >= 0)
                                                        {
                                                            _currentPositionMs = curMs;
                                                            long liveDur = mpv.DurationMs;
                                                            if (liveDur > 0 && Math.Abs(liveDur - _durationMs) > 2000)
                                                                _durationMs = liveDur;

                                                            if (hasLooperGl)
                                                            {
                                                                long loopA = _looperPointAMs!.Value;
                                                                long loopB = _looperPointBMs!.Value;
                                                                if (curMs >= loopB || curMs < loopA - 500)
                                                                {
                                                                    SeekToMs(loopA);
                                                                    curMs = loopA;
                                                                }
                                                            }
                                                            else if (mpv.IsEofReached || (curMs >= _durationMs - 350 && _durationMs > 1000))
                                                            {
                                                                if (!_hasHandledEnded)
                                                                {
                                                                    _hasHandledEnded = true;
                                                                    Dispatcher.UIThread.Post(() =>
                                                                    {
                                                                        if (!cts.IsCancellationRequested)
                                                                            OnPlaybackEnded?.Invoke();
                                                                    });
                                                                }
                                                            }
                                                            else if (curMs < _durationMs - 1200)
                                                            {
                                                                _hasHandledEnded = false;
                                                            }

                                                            string curTimeStr = VideoMetadataParser.FormatDuration(curMs);
                                                            if (curTimeStr != lastReportedTimeStr)
                                                            {
                                                                lastReportedTimeStr = curTimeStr;
                                                                double pct = _durationMs > 0 ? (double)curMs / _durationMs * 100.0 : 0;
                                                                Dispatcher.UIThread.Post(() =>
                                                                {
                                                                    if (!cts.IsCancellationRequested)
                                                                        _onPositionChanged?.Invoke(curMs, _durationMs, pct);
                                                                }, DispatcherPriority.Background);
                                                            }
                                                        }
                                                    }
                                                    continue;
                                                }

                                                double playSpeed = _playbackSpeed > 0 ? _playbackSpeed : 1.0;

                                                // Chỉ giới hạn tần số render (~60 FPS) khi đang speed up (> 1.25x).
                                                // Ở tốc độ bình thường (<= 1.25x): TUYỆT ĐỐI KHÔNG pace/drop frame và KHÔNG gọi CheckRenderUpdate()
                                                // trước khi sẵn sàng render, vì mpv_render_context_update() sẽ xóa cờ MPV_RENDER_UPDATE_FRAME nội bộ.
                                                if (playSpeed > 1.25 && lastRenderTimestamp > 0)
                                                {
                                                    long nowTs = Stopwatch.GetTimestamp();
                                                    double elapsedMs = (double)(nowTs - lastRenderTimestamp) * 1000.0 / Stopwatch.Frequency;
                                                    if (elapsedMs < 16.0)
                                                    {
                                                        int sleepMs = Math.Max(1, (int)(16.0 - elapsedMs));
                                                        if (waitHandles != null)
                                                            WaitHandle.WaitAny(waitHandles, sleepMs);
                                                        else
                                                            cts.Token.WaitHandle.WaitOne(sleepMs);
                                                        continue;
                                                    }
                                                }

                                                ulong flags = mpv.CheckRenderUpdate();
                                                bool hasNewFrame = (flags & 1UL) != 0UL; // MPV_RENDER_UPDATE_FRAME

                                                if (hasNewFrame)
                                                {
                                                    // Chọn buffer hoàn toàn rảnh (không phải UI đang vẽ, không phải pending)
                                                    int held = Volatile.Read(ref uiHeldIdx);
                                                    int pend = Volatile.Read(ref pendingIdx);
                                                    for (int k = 0; k < 3; k++)
                                                    {
                                                        int candidate = (writeIdx + k) % 3;
                                                        if (candidate != held && candidate != pend)
                                                        {
                                                            writeIdx = candidate;
                                                            break;
                                                        }
                                                    }

                                                    var targetWb = buffers[writeIdx];
                                                    if (targetWb != null && mpv.RenderFrameDirect(targetWb, forceRender: true))
                                                    {
                                                        lastRenderTimestamp = Stopwatch.GetTimestamp();
                                                        _currentFrameBitmap = targetWb;
                                                        Interlocked.Exchange(ref pendingIdx, writeIdx);
                                                        ScheduleUiFrame();
                                                    }

                                                    long nowTickPos = Environment.TickCount64;
                                                    bool hasLooper = _looperPointAMs.HasValue && _looperPointBMs.HasValue && _looperPointBMs.Value > _looperPointAMs.Value;
                                                    if (hasLooper || (nowTickPos - lastPosCheckTick >= 150))
                                                    {
                                                        lastPosCheckTick = nowTickPos;
                                                        long curMs = mpv.CurrentPositionMs;
                                                        if (curMs >= 0)
                                                        {
                                                            _currentPositionMs = curMs;

                                                            // Đồng bộ thời lượng chuẩn xác từ MPV demuxer container (loại bỏ PCR ảo của MPEG-TS):
                                                            long liveDur = mpv.DurationMs;
                                                            if (liveDur > 0 && Math.Abs(liveDur - _durationMs) > 2000)
                                                            {
                                                                _durationMs = liveDur;
                                                            }

                                                                if (hasLooper)
                                                                {
                                                                    long loopA = _looperPointAMs!.Value;
                                                                    long loopB = _looperPointBMs!.Value;
                                                                    if (curMs >= loopB || curMs < loopA - 500)
                                                                    {
                                                                        SeekToMs(loopA);
                                                                        curMs = loopA;
                                                                    }
                                                                }
                                                                else if (nowTickPos - lastEofCheckTick >= 250 || (_durationMs > 1000 && curMs >= _durationMs - 1000))
                                                                {
                                                                    lastEofCheckTick = nowTickPos;
                                                                    if (mpv.IsEofReached || (curMs >= _durationMs - 350 && _durationMs > 1000))
                                                                    {
                                                                        if (!_hasHandledEnded)
                                                                        {
                                                                            _hasHandledEnded = true;
                                                                            Dispatcher.UIThread.Post(() =>
                                                                            {
                                                                                if (!cts.IsCancellationRequested)
                                                                                {
                                                                                    OnPlaybackEnded?.Invoke();
                                                                                }
                                                                            });
                                                                        }
                                                                    }
                                                                    else if (curMs < _durationMs - 1200)
                                                                    {
                                                                        _hasHandledEnded = false;
                                                                    }
                                                                }

                                                                string curTimeStr = VideoMetadataParser.FormatDuration(curMs);
                                                                if (curTimeStr != lastReportedTimeStr)
                                                                {
                                                                    lastReportedTimeStr = curTimeStr;
                                                                    double pct = _durationMs > 0 ? (double)curMs / _durationMs * 100.0 : 0;
                                                                    Dispatcher.UIThread.Post(() =>
                                                                    {
                                                                        if (!cts.IsCancellationRequested)
                                                                        {
                                                                            _onPositionChanged?.Invoke(curMs, _durationMs, pct);
                                                                        }
                                                                    }, DispatcherPriority.Background);
                                                                }
                                                            }
                                                        }

                                                    // ĐỒNG BỘ A/V SYNC DÀNH CHO NATIVE AUDIO FALLBACK (CHỈ KHI DÙNG MEDIAPLAYER NGOÀI)
                                                    if (_audioPlayer != null && _isPlaying && !_isPaused)
                                                    {
                                                        long nowTicks = Environment.TickCount64;
                                                        if (nowTicks - lastSyncCheckTick >= 250)
                                                        {
                                                            lastSyncCheckTick = nowTicks;
                                                            try
                                                            {
                                                                double spd = _playbackSpeed > 0 ? _playbackSpeed : 1.0;
                                                                double audioSec = _audioPlayer.CurrentPositionSeconds;
                                                                if (audioSec > 0)
                                                                {
                                                                    long audioMs = (long)(audioSec * 1000.0);
                                                                    long videoMs = mpv.CurrentPositionMs;
                                                                    long driftMs = audioMs - videoMs;

                                                                    if (Math.Abs(driftMs) > 1500)
                                                                    {
                                                                        mpv.Seek(audioMs);
                                                                        mpv.SetSpeed(spd);
                                                                    }
                                                                    else if (driftMs > 120)
                                                                    {
                                                                        double slewSpeed = spd * Math.Min(1.15, 1.0 + (driftMs / 1000.0) * 0.15);
                                                                        mpv.SetSpeed(slewSpeed);
                                                                    }
                                                                    else if (driftMs < -120)
                                                                    {
                                                                        double slowSpeed = spd * Math.Max(0.85, 1.0 - (-driftMs / 1000.0) * 0.15);
                                                                        mpv.SetSpeed(slowSpeed);
                                                                    }
                                                                    else
                                                                    {
                                                                        mpv.SetSpeed(spd);
                                                                    }
                                                                }
                                                            }
                                                            catch { }
                                                        }
                                                    }

                                                    if (OperatingSystem.IsAndroid())
                                                    {
                                                        Thread.Yield();
                                                    }
                                                }
                                                else
                                                {
                                                    // Chờ sự kiện frame mới từ MPV (Desktop <0.1ms latency, timeout 4ms để không trễ nhịp frame)
                                                    if (waitHandles != null)
                                                    {
                                                        WaitHandle.WaitAny(waitHandles, 4);
                                                    }
                                                    else
                                                    {
                                                        cts.Token.WaitHandle.WaitOne(1);
                                                    }
                                                }
                                            }
                                            else
                                            {
                                                if (waitHandles != null)
                                                {
                                                    WaitHandle.WaitAny(waitHandles, 40);
                                                }
                                                else
                                                {
                                                    cts.Token.WaitHandle.WaitOne(40);
                                                }
                                            }
                                        }
                                        catch (OperationCanceledException) { break; }
                                        catch (ObjectDisposedException) { break; }
                                        catch { Thread.Sleep(16); }
                                    }
                                }
                                finally
                                {
                                    if (highResTimer)
                                    {
                                        try { timeEndPeriod(1); } catch { }
                                    }
                                }
                            })
                            {
                                IsBackground = true,
                                Priority = ThreadPriority.AboveNormal,
                                Name = "GMTPC-MPV-Render"
                            };

                            lock (_stateLock)
                            {
                                if (!cts.IsCancellationRequested && _activeCts == cts)
                                {
                                    _renderThread = renderThread;
                                    renderThread.Start();
                                }
                            }

                            return;
                        }
                        else
                        {
                            // Giải phóng MPV nếu probe frame thất bại để chuyển sang Strategy tiếp theo
                            try { mpv.Dispose(); } catch { }
                            try { testWbA.Dispose(); } catch { }
                            try { testWbB.Dispose(); } catch { }
                            try { testWbC.Dispose(); } catch { }
                            try { frameReadyEvent?.Dispose(); } catch { }
                        }
                    }
                    else
                    {
                        try { frameReadyEvent?.Dispose(); } catch { }
                    }
                }

                // ==============================================================
                // CHIẾN LƯỢC 2: Windows Media Foundation GPU DXVA Native (Fallback siêu tốc trên Windows)
                // ==============================================================
                if (OperatingSystem.IsWindows() && _mpvPlayer == null)
                {
                    try
                    {
                        _audioPlayer?.Stop();
                        _audioPlayer?.Dispose();
                        _audioPlayer = NativeAudioPlaybackService.CreateAndPlay(videoPath, startPositionMs / 1000.0);
                        _audioPlayer?.SetVolume((int)_volume);
                        _audioPlayer?.SetMute(_isMuted);
                        _audioPlayer?.SetPlaybackRate(_playbackSpeed);
                    }
                    catch { }

                    var player = WindowsMediaFoundationExtractor.MediaFoundationVideoPlayer.Create(videoPath);
                    if (player != null)
                    {
                        _mfPlayer = player;
                        int vW = player.VideoWidth > 0 ? player.VideoWidth : 1280;
                        int vH = player.VideoHeight > 0 ? player.VideoHeight : 720;
                        _videoWidth = vW;
                        _videoHeight = vH;
                        _origWidth = player.OriginalWidth > 0 ? player.OriginalWidth : vW;
                        _origHeight = player.OriginalHeight > 0 ? player.OriginalHeight : vH;

                        onDimensionsResolved?.Invoke(_origWidth, _origHeight);

                        // Điều chỉnh kích thước buffer thông minh: Nếu đang download song song hoặc trên Android,
                        // giới hạn maxDim ở mức tối ưu (1280 trên Windows, 960 trên Android) để giảm 80% RAM copy,
                        // tránh tình trạng CPU quá tải dẫn đến văng app.
                        int maxDim;
                        if (OperatingSystem.IsAndroid())
                        {
                            maxDim = 960;
                        }
                        else
                        {
                            bool isBusy = DownloadEngineService.Instance.IsDownloading;
                            maxDim = isBusy ? 1280 : 1920;
                        }
                        int bufW = vW;
                        int bufH = vH;
                        if (bufW > maxDim || bufH > maxDim)
                        {
                            double scale = (double)maxDim / Math.Max(bufW, bufH);
                            bufW = Math.Max(2, (int)Math.Round(bufW * scale));
                            bufH = Math.Max(2, (int)Math.Round(bufH * scale));
                            bufW = (bufW + 1) & ~1;
                            bufH = (bufH + 1) & ~1;
                        }

                        _wbA = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                        _wbB = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);

                        // Render frame đầu tiên
                        if (OperatingSystem.IsWindows())
                        {
                            if (startPositionMs > 0)
                            {
                                player.SeekDirect(startPositionMs, _wbA, out _);
                            }
                            else
                            {
                                player.ReadNextFrameDirect(_wbA, out _);
                            }
                        }

                        _currentFrameBitmap = _wbA;
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (!cts.IsCancellationRequested)
                            {
                                _onFrameRendered?.Invoke(_wbA);
                            }
                        });

                        Dispatcher.UIThread.Post(() =>
                        {
                            _isPlaying = true;
                            _isPaused = false;
                            _onPlayPauseChanged?.Invoke(true);
                        });

                        // Vòng lặp giải mã Media Foundation
                        _ = Task.Run(async () =>
                        {
                            bool useWbA = false;
                            bool isFrameRendering = false;
                            string lastReportedTimeStr = string.Empty;

                            while (!cts.IsCancellationRequested && _mfPlayer != null)
                            {
                                try
                                {
                                    if (_isPlaying && !_isPaused)
                                    {
                                        var targetWb = useWbA ? _wbA : _wbB;
                                        if (targetWb != null && !isFrameRendering)
                                        {
                                            long targetAudioMs;
                                            double curSec = _audioPlayer?.CurrentPositionSeconds ?? -1;
                                            long curAudioMs = (long)(curSec * 1000.0);
                                            double speed = _playbackSpeed > 0 ? _playbackSpeed : 1.0;

                                            if (_lastSeekMs >= 0)
                                            {
                                                double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - _lastSeekTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                                                if (elapsedMs < 300 && (curAudioMs < 0 || Math.Abs(curAudioMs - _lastSeekMs) > 400))
                                                {
                                                    targetAudioMs = _lastSeekMs + (long)(elapsedMs * speed);
                                                }
                                                else
                                                {
                                                    _lastSeekMs = -1;
                                                    targetAudioMs = curAudioMs >= 0 ? curAudioMs : _currentPositionMs;
                                                }
                                            }
                                            else
                                            {
                                                targetAudioMs = curAudioMs >= 0 ? curAudioMs : _currentPositionMs;
                                            }

                                            // A-B Looper
                                            if (_looperPointAMs.HasValue && _looperPointBMs.HasValue)
                                            {
                                                long loopStart = _looperPointAMs.Value;
                                                long loopEnd = _looperPointBMs.Value;
                                                if (targetAudioMs >= loopEnd || targetAudioMs < loopStart - 500)
                                                {
                                                    targetAudioMs = loopStart;
                                                    _lastSeekMs = loopStart;
                                                    _lastSeekTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                                                    try { _audioPlayer?.Seek(loopStart / 1000.0); } catch { }
                                                }
                                            }

                                            long frameMs = 0;
                                            bool frameRead = OperatingSystem.IsWindows() && player.ReadNextFrameSynced(targetAudioMs, targetWb, out frameMs);
                                            if (frameRead)
                                            {
                                                isFrameRendering = true;
                                                _currentPositionMs = frameMs;
                                                var curRenderedWb = targetWb;
                                                _currentFrameBitmap = curRenderedWb;

                                                Dispatcher.UIThread.Post(() =>
                                                {
                                                    try
                                                    {
                                                        if (!cts.IsCancellationRequested && _currentFrameBitmap == curRenderedWb)
                                                        {
                                                            _onFrameRendered?.Invoke(curRenderedWb);
                                                        }
                                                    }
                                                    catch { }
                                                    finally
                                                    {
                                                        isFrameRendering = false;
                                                    }
                                                }, DispatcherPriority.Render);

                                                string curTimeStr = VideoMetadataParser.FormatDuration(frameMs);
                                                if (curTimeStr != lastReportedTimeStr)
                                                {
                                                    lastReportedTimeStr = curTimeStr;
                                                    double pct = _durationMs > 0 ? (double)frameMs / _durationMs * 100.0 : 0;
                                                    Dispatcher.UIThread.Post(() =>
                                                    {
                                                        if (!cts.IsCancellationRequested)
                                                        {
                                                            _onPositionChanged?.Invoke(frameMs, _durationMs, pct);
                                                        }
                                                    }, DispatcherPriority.Background);
                                                }

                                                useWbA = !useWbA;

                                                long diff = frameMs - targetAudioMs;
                                                if (diff > 2)
                                                {
                                                    int delayMs = (int)Math.Max(1, Math.Min(diff / speed, 40 / speed));
                                                    await Task.Delay(delayMs, cts.Token);
                                                }
                                                else
                                                {
                                                    await Task.Delay((int)Math.Max(1, 8 / speed), cts.Token);
                                                }
                                                continue;
                                            }
                                            else
                                            {
                                                // Hết video -> Loop hoặc lặp lại đoạn A
                                                long restartMs = _looperPointAMs.HasValue ? _looperPointAMs.Value : 0;
                                                try { _audioPlayer?.Seek(restartMs / 1000.0); } catch { }
                                                _lastSeekMs = restartMs;
                                                _lastSeekTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                                            }
                                        }
                                    }

                                    double spd = _playbackSpeed > 0 ? _playbackSpeed : 1.0;
                                    await Task.Delay((int)Math.Max(10, 33 / spd), cts.Token);
                                }
                                catch (OperationCanceledException) { break; }
                                catch { await Task.Delay(33); }
                            }
                        }, cts.Token);

                        return;
                    }
                }

                // ==============================================================
                // CHIẾN LƯỢC 3: Android Hardware Video Player chuyên dụng
                // ==============================================================
                if (OperatingSystem.IsAndroid() && VideoThumbnailService.ExternalAndroidVideoPlayerProvider != null)
                {
                    try
                    {
                        _audioPlayer?.Stop();
                        _audioPlayer?.Dispose();
                        _audioPlayer = NativeAudioPlaybackService.CreateAndPlay(videoPath, startPositionMs / 1000.0);
                        _audioPlayer?.SetVolume((int)_volume);
                        _audioPlayer?.SetMute(_isMuted);
                        _audioPlayer?.SetPlaybackRate(_playbackSpeed);
                    }
                    catch { }

                    var androidPlayer = VideoThumbnailService.ExternalAndroidVideoPlayerProvider(videoPath);
                    if (androidPlayer != null)
                    {
                        _androidPlayer = androidPlayer;
                        int vW = androidPlayer.VideoWidth > 0 ? androidPlayer.VideoWidth : 480;
                        int vH = androidPlayer.VideoHeight > 0 ? androidPlayer.VideoHeight : 270;
                        _videoWidth = vW;
                        _videoHeight = vH;
                        _origWidth = androidPlayer.OriginalWidth > 0 ? androidPlayer.OriginalWidth : vW;
                        _origHeight = androidPlayer.OriginalHeight > 0 ? androidPlayer.OriginalHeight : vH;

                        onDimensionsResolved?.Invoke(_origWidth, _origHeight);

                        int bufW = vW;
                        int bufH = vH;
                        if (bufW > 640 || bufH > 640)
                        {
                            double scale = 640.0 / Math.Max(bufW, bufH);
                            bufW = Math.Max(2, (int)Math.Round(bufW * scale));
                            bufH = Math.Max(2, (int)Math.Round(bufH * scale));
                            bufW = (bufW + 1) & ~1;
                            bufH = (bufH + 1) & ~1;
                        }

                        _wbA = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                        _wbB = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);

                        if (androidPlayer.ReadNextFrameSynced(0, _wbA, out _))
                        {
                            _currentFrameBitmap = _wbA;
                            Dispatcher.UIThread.Post(() =>
                            {
                                if (!cts.IsCancellationRequested)
                                {
                                    _onFrameRendered?.Invoke(_wbA);
                                }
                            });
                        }

                        Dispatcher.UIThread.Post(() =>
                        {
                            _isPlaying = true;
                            _isPaused = false;
                            _onPlayPauseChanged?.Invoke(true);
                        });

                        // Vòng lặp giải mã Android
                        _ = Task.Run(async () =>
                        {
                            bool useWbA = false;
                            bool isAndroidFrameRendering = false;
                            string lastReportedTimeStr = string.Empty;
                            var playbackSw = System.Diagnostics.Stopwatch.StartNew();

                            while (!cts.IsCancellationRequested && _androidPlayer != null)
                            {
                                try
                                {
                                    if (_isPlaying && !_isPaused)
                                    {
                                        var targetWb = useWbA ? _wbA : _wbB;
                                        if (targetWb != null && !isAndroidFrameRendering)
                                        {
                                            double curSec = _audioPlayer?.CurrentPositionSeconds ?? -1;
                                            long curAudioMs = curSec >= 0 ? (long)(curSec * 1000.0) : (long)playbackSw.Elapsed.TotalMilliseconds;

                                            // A-B Looper
                                            if (_looperPointAMs.HasValue && _looperPointBMs.HasValue)
                                            {
                                                long loopStart = _looperPointAMs.Value;
                                                long loopEnd = _looperPointBMs.Value;
                                                if (curAudioMs >= loopEnd || curAudioMs < loopStart - 500)
                                                {
                                                    curAudioMs = loopStart;
                                                    playbackSw.Restart();
                                                    try { _audioPlayer?.Seek(loopStart / 1000.0); } catch { }
                                                }
                                            }

                                            bool frameRead = androidPlayer.ReadNextFrameSynced(curAudioMs, targetWb, out long frameMs);
                                            if (frameRead)
                                            {
                                                isAndroidFrameRendering = true;
                                                _currentPositionMs = frameMs;
                                                var curRenderedWb = targetWb;
                                                _currentFrameBitmap = curRenderedWb;

                                                Dispatcher.UIThread.Post(() =>
                                                {
                                                    try
                                                    {
                                                        if (!cts.IsCancellationRequested && _currentFrameBitmap == curRenderedWb)
                                                        {
                                                            _onFrameRendered?.Invoke(curRenderedWb);
                                                        }
                                                    }
                                                    catch { }
                                                    finally
                                                    {
                                                        isAndroidFrameRendering = false;
                                                    }
                                                }, DispatcherPriority.Render);

                                                string curTimeStr = VideoMetadataParser.FormatDuration(frameMs);
                                                if (curTimeStr != lastReportedTimeStr)
                                                {
                                                    lastReportedTimeStr = curTimeStr;
                                                    double pct = _durationMs > 0 ? (double)frameMs / _durationMs * 100.0 : 0;
                                                    Dispatcher.UIThread.Post(() =>
                                                    {
                                                        if (!cts.IsCancellationRequested)
                                                        {
                                                            _onPositionChanged?.Invoke(frameMs, _durationMs, pct);
                                                        }
                                                    }, DispatcherPriority.Background);
                                                }

                                                useWbA = !useWbA;
                                            }
                                        }
                                    }

                                    double spd = _playbackSpeed > 0 ? _playbackSpeed : 1.0;
                                    await Task.Delay((int)Math.Max(12, 33 / spd), cts.Token);
                                }
                                catch (OperationCanceledException) { break; }
                                catch { await Task.Delay(33); }
                            }
                        }, cts.Token);

                        return;
                    }
                }

                // ==============================================================
                // CHIẾN LƯỢC 4: Dự phòng bằng chuỗi frames chuyển động + Audio Native (Real FPS)
                // ==============================================================
                int requestedFrames = OperatingSystem.IsAndroid() ? 45 : 30;
                var frames = await VideoThumbnailService.GetOrExtractVideoFramesAsync(videoPath, maxFrames: requestedFrames, maxWidth: 480, maxHeight: 480, ct: cts.Token).ConfigureAwait(false);
                if (frames != null && frames.Count >= 1)
                {
                    _currentPositionMs = 0;
                    _currentFrameBitmap = frames[0];
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!cts.IsCancellationRequested)
                        {
                            _onFrameRendered?.Invoke(frames[0]);
                        }
                    });

                    try
                    {
                        _audioPlayer?.Stop();
                        _audioPlayer?.Dispose();
                        _audioPlayer = NativeAudioPlaybackService.CreateAndPlay(videoPath, startPositionMs / 1000.0);
                        _audioPlayer?.SetVolume((int)_volume);
                        _audioPlayer?.SetMute(_isMuted);
                        _audioPlayer?.SetPlaybackRate(_playbackSpeed);
                    }
                    catch { }

                    Dispatcher.UIThread.Post(() =>
                    {
                        _isPlaying = true;
                        _isPaused = false;
                        _onPlayPauseChanged?.Invoke(true);
                    });

                    _ = Task.Run(async () =>
                    {
                        int totalF = frames.Count;
                        int lastRenderedFrameIdx = 0;
                        bool isFrameUpdating = false;
                        string lastReportedTimeStr = string.Empty;
                        var playbackSw = System.Diagnostics.Stopwatch.StartNew();

                        while (!cts.IsCancellationRequested && _isPlaying)
                        {
                            if (!_isPaused)
                            {
                                double curSec = _audioPlayer?.CurrentPositionSeconds ?? -1;
                                long curMs = curSec >= 0 ? (long)(curSec * 1000.0) : (long)playbackSw.Elapsed.TotalMilliseconds;

                                if (_looperPointAMs.HasValue && _looperPointBMs.HasValue)
                                {
                                    long loopStart = _looperPointAMs.Value;
                                    long loopEnd = _looperPointBMs.Value;
                                    if (curMs >= loopEnd || curMs < loopStart - 500)
                                    {
                                        curMs = loopStart;
                                        playbackSw.Restart();
                                        try { _audioPlayer?.Seek(loopStart / 1000.0); } catch { }
                                    }
                                }

                                if (_durationMs > 0 && curMs >= _durationMs)
                                {
                                    long restartMs = _looperPointAMs.HasValue ? _looperPointAMs.Value : 0;
                                    playbackSw.Restart();
                                    curMs = restartMs;
                                    try { _audioPlayer?.Seek(restartMs / 1000.0); } catch { }
                                }

                                double frameIntervalMs = 33.333;
                                int targetFrameIdx = (int)(curMs / frameIntervalMs) % totalF;

                                if (targetFrameIdx != lastRenderedFrameIdx && !isFrameUpdating)
                                {
                                    lastRenderedFrameIdx = targetFrameIdx;
                                    var curBmp = frames[targetFrameIdx];
                                    isFrameUpdating = true;
                                    _currentFrameBitmap = curBmp;

                                    Dispatcher.UIThread.Post(() =>
                                    {
                                        try
                                        {
                                            if (!cts.IsCancellationRequested && _currentFrameBitmap == curBmp)
                                            {
                                                _onFrameRendered?.Invoke(curBmp);
                                            }
                                        }
                                        catch { }
                                        finally
                                        {
                                            isFrameUpdating = false;
                                        }
                                    }, DispatcherPriority.Render);
                                }

                                string curTimeStr = VideoMetadataParser.FormatDuration(curMs);
                                if (curTimeStr != lastReportedTimeStr)
                                {
                                    lastReportedTimeStr = curTimeStr;
                                    double pct = _durationMs > 0 ? (double)curMs / _durationMs * 100.0 : 0;
                                    _currentPositionMs = curMs;
                                    Dispatcher.UIThread.Post(() =>
                                    {
                                        if (!cts.IsCancellationRequested)
                                        {
                                            _onPositionChanged?.Invoke(curMs, _durationMs, pct);
                                        }
                                    }, DispatcherPriority.Background);
                                }

                                if (curMs >= _durationMs - 350 && _durationMs > 1000)
                                {
                                    if (!_hasHandledEnded)
                                    {
                                        _hasHandledEnded = true;
                                        Dispatcher.UIThread.Post(() =>
                                        {
                                            if (!cts.IsCancellationRequested)
                                            {
                                                OnPlaybackEnded?.Invoke();
                                            }
                                        });
                                    }
                                }
                                else if (curMs < _durationMs - 1200)
                                {
                                    _hasHandledEnded = false;
                                }
                            }

                            await Task.Delay(25, cts.Token);
                        }
                    }, cts.Token);

                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharedVideoPlaybackEngine Error]: {ex.Message}");
            }
        });

        return true;
    }

    /// <summary>
    /// Tạm dừng phát video.
    /// </summary>
    public void Pause()
    {
        lock (_stateLock)
        {
            _isPaused = true;
            try { _mpvPlayer?.Pause(); } catch { }
            try { _audioPlayer?.Pause(); } catch { }
            _onPlayPauseChanged?.Invoke(false);
        }
    }

    /// <summary>
    /// Tiếp tục phát video.
    /// </summary>
    public void Resume()
    {
        lock (_stateLock)
        {
            _wasAutoPausedByBackground = false;
            _isPaused = false;
            try { _mpvPlayer?.Play(); } catch { }
            try { _audioPlayer?.Resume(); } catch { }
            try { _renderWakeupEvent?.Set(); } catch { }
            _onPlayPauseChanged?.Invoke(true);
        }
    }

    /// <summary>
    /// Bật / Tắt tạm dừng.
    /// </summary>
    public void TogglePlayPause()
    {
        if (_isPaused)
        {
            Resume();
        }
        else
        {
            Pause();
        }
    }

    /// <summary>
    /// Tua video đến vị trí chính xác (mili-giây).
    /// </summary>
    public void SeekToMs(long targetMs)
    {
        targetMs = Math.Max(0, Math.Min(targetMs, _durationMs > 0 ? _durationMs : targetMs));
        _currentPositionMs = targetMs;
        _lastSeekMs = targetMs;
        _lastSeekTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        _hasHandledEnded = false;

        try { _mpvPlayer?.Seek(targetMs); } catch { }
        try { _audioPlayer?.Seek(targetMs / 1000.0); } catch { }

        if (_mpvPlayer != null && _isPaused)
        {
            var targetWb = _wbA ?? _wbB ?? _wbC;
            if (targetWb != null && _mpvPlayer.RenderFrameDirect(targetWb, forceRender: true))
            {
                _currentFrameBitmap = targetWb;
                Dispatcher.UIThread.Post(() =>
                {
                    _onFrameRendered?.Invoke(targetWb);
                }, DispatcherPriority.Render);
            }
        }

        if (OperatingSystem.IsWindows() && _mfPlayer != null)
        {
            var targetWb = _wbA ?? _wbB ?? _wbC;
            if (targetWb != null)
            {
                if (_mfPlayer.SeekDirect(targetMs, targetWb, out _))
                {
                    _currentFrameBitmap = targetWb;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_currentFrameBitmap == targetWb)
                        {
                            _onFrameRendered?.Invoke(targetWb);
                        }
                    }, DispatcherPriority.Render);
                }
            }
            else
            {
                try { _mfPlayer.Seek(targetMs); } catch { }
            }
        }

        double pct = _durationMs > 0 ? (double)targetMs / _durationMs * 100.0 : 0;
        _onPositionChanged?.Invoke(targetMs, _durationMs, pct);
    }

    /// <summary>
    /// Tua tương đối theo số giây (tiến hoặc lùi).
    /// </summary>
    public void SeekRelative(double deltaSeconds)
    {
        long targetMs = _currentPositionMs + (long)(deltaSeconds * 1000.0);
        SeekToMs(targetMs);
    }

    /// <summary>
    /// Đặt âm lượng (0.0 đến 200.0 - Hỗ trợ Volume Boost 200% chuẩn MX Player).
    /// </summary>
    public void SetVolume(double volume)
    {
        _volume = Math.Clamp(volume, 0.0, 200.0);
        try { _mpvPlayer?.SetVolume((int)_volume); } catch { }
        try { _audioPlayer?.SetVolume((int)Math.Min(100.0, _volume)); } catch { }
    }

    /// <summary>
    /// Bật hoặc tắt tiếng.
    /// </summary>
    public void SetMute(bool isMuted)
    {
        _isMuted = isMuted;
        try { _mpvPlayer?.SetMute(isMuted); } catch { }
        try { _audioPlayer?.SetMute(isMuted); } catch { }
    }

    /// <summary>
    /// Đặt tốc độ phát video (0.25x đến 4.0x).
    /// </summary>
    public void SetPlaybackSpeed(double speed)
    {
        _playbackSpeed = Math.Clamp(speed, 0.25, 4.0);
        try { _mpvPlayer?.SetSpeed(_playbackSpeed); } catch { }
        try { _audioPlayer?.SetPlaybackRate(_playbackSpeed); } catch { }
    }

    /// <summary>
    /// Cài đặt điểm lặp A-B.
    /// </summary>
    public void SetLooper(long? pointAMs, long? pointBMs)
    {
        _looperPointAMs = pointAMs;
        _looperPointBMs = pointBMs;

        if (pointAMs.HasValue && pointBMs.HasValue && pointBMs.Value > pointAMs.Value)
        {
            if (_currentPositionMs >= pointBMs.Value || _currentPositionMs < pointAMs.Value)
            {
                SeekToMs(pointAMs.Value);
            }
        }
    }

    /// <summary>
    /// Dừng phát và dọn dẹp tài nguyên hoàn toàn.
    /// </summary>
    public void Stop()
    {
        StopInternal();
    }

    private void StopInternal()
    {
        lock (_stateLock)
        {
            _wasAutoPausedByBackground = false;
            _isDisposingRenderLoop = true;
            try { _activeCts?.Cancel(); } catch { }
            try { _renderWakeupEvent?.Set(); } catch { }

            var threadToJoin = _renderThread;
            _renderThread = null;
            if (threadToJoin != null && threadToJoin != Thread.CurrentThread && threadToJoin.IsAlive)
            {
                try { threadToJoin.Join(300); } catch { }
            }

            try { _renderWakeupEvent?.Dispose(); } catch { }
            _renderWakeupEvent = null;

            try { _activeCts?.Dispose(); } catch { }
            _activeCts = null;

            _isPlaying = false;
            _isPaused = false;
            _onPlayPauseChanged?.Invoke(false);

            try { _audioPlayer?.Stop(); _audioPlayer?.Dispose(); } catch { }
            _audioPlayer = null;

            try { _mpvPlayer?.Dispose(); } catch { }
            _mpvPlayer = null;

            if (OperatingSystem.IsWindows())
            {
                try { _mfPlayer?.Dispose(); } catch { }
            }
            _mfPlayer = null;

            try { _androidPlayer?.Dispose(); } catch { }
            _androidPlayer = null;

            var curBmp = _currentFrameBitmap;
            _currentFrameBitmap = null;
            if (curBmp != null && curBmp != _wbA && curBmp != _wbB && curBmp != _wbC)
            {
                try { curBmp.Dispose(); } catch { }
            }

            try { _wbA?.Dispose(); } catch { }
            try { _wbB?.Dispose(); } catch { }
            try { _wbC?.Dispose(); } catch { }
            _wbA = null;
            _wbB = null;
            _wbC = null;

            _currentVideoPath = string.Empty;
            _onFrameRendered = null;
            _onPositionChanged = null;
            _onPlayPauseChanged = null;
            _onDimensionsResolved = null;

            _audioTracks.Clear();
            _subtitleTracks.Clear();
            _currentAudioTrackId = 1;
            _currentSubtitleTrackId = 0;
        }
    }

    /// <summary>
    /// Đồng bộ lại danh sách Audio Tracks và Subtitle Tracks từ engine giải mã (MPV).
    /// </summary>
    public void RefreshTracks()
    {
        var player = _mpvPlayer;
        if (player == null) return;

        try
        {
            var tracks = player.GetTracks();
            if (tracks != null && tracks.Count > 0)
            {
                lock (_stateLock)
                {
                    _audioTracks.Clear();
                    _subtitleTracks.Clear();

                    foreach (var t in tracks)
                    {
                        if (t.Type == "audio")
                        {
                            if (t.IsSelected) _currentAudioTrackId = t.Id;
                            _audioTracks.Add(t);
                        }
                        else if (t.Type == "sub")
                        {
                            if (t.IsSelected) _currentSubtitleTrackId = t.Id;
                            _subtitleTracks.Add(t);
                        }
                    }

                    foreach (var a in _audioTracks) a.IsSelected = a.Id == _currentAudioTrackId;
                    foreach (var s in _subtitleTracks) s.IsSelected = s.Id == _currentSubtitleTrackId;
                }

                var aList = AudioTracks;
                var sList = SubtitleTracks;
                Dispatcher.UIThread.Post(() => OnTracksResolved?.Invoke(aList, sList));
            }
        }
        catch { }
    }

    /// <summary>
    /// Chuyển đổi luồng âm thanh (Audio Track) theo ID (<= 0 là tắt tiếng).
    /// </summary>
    public void SelectAudioTrack(int trackId)
    {
        lock (_stateLock)
        {
            _currentAudioTrackId = trackId;
            foreach (var a in _audioTracks)
            {
                a.IsSelected = a.Id == trackId;
            }
        }

        try
        {
            _mpvPlayer?.SetAudioTrack(trackId);
        }
        catch { }

        var aList = AudioTracks;
        var sList = SubtitleTracks;
        Dispatcher.UIThread.Post(() => OnTracksResolved?.Invoke(aList, sList));
    }

    /// <summary>
    /// Chuyển đổi phụ đề (Subtitle Track) theo ID (<= 0 là tắt phụ đề).
    /// </summary>
    public void SelectSubtitleTrack(int trackId)
    {
        lock (_stateLock)
        {
            _currentSubtitleTrackId = trackId;
            foreach (var s in _subtitleTracks)
            {
                s.IsSelected = s.Id == trackId;
            }
        }

        try
        {
            _mpvPlayer?.SetSubtitleTrack(trackId);
        }
        catch { }

        var aList = AudioTracks;
        var sList = SubtitleTracks;
        Dispatcher.UIThread.Post(() => OnTracksResolved?.Invoke(aList, sList));
    }

    /// <summary>
    /// Nạp tệp phụ đề rời từ máy tính (.srt, .ass, .ssa, .vtt) và tự động chọn phát.
    /// </summary>
    public bool AddExternalSubtitle(string subtitlePath)
    {
        if (string.IsNullOrWhiteSpace(subtitlePath) || !File.Exists(subtitlePath)) return false;

        bool added = false;
        try
        {
            if (_mpvPlayer != null)
            {
                added = _mpvPlayer.AddExternalSubtitle(subtitlePath);
            }
        }
        catch { }

        _ = Task.Run(async () =>
        {
            await Task.Delay(250);
            RefreshTracks();
        });

        return added;
    }

    /// <summary>
    /// Thay đổi cấu hình giải mã (SW / HW / HW+ / Filters) tức thì trong khi đang phát video.
    /// Tự động giữ nguyên vị trí thời gian hiện tại và tiếp tục phát mượt mà.
    /// </summary>
    public async Task<bool> ChangeDecoderSettingsAsync(string decoderMode, bool gpuPowerSaver, bool deband, bool sharpen)
    {
        if (string.IsNullOrWhiteSpace(_currentVideoPath)) return false;

        long curPos = _currentPositionMs;
        string path = _currentVideoPath;
        var onRender = _onFrameRendered;
        var onPos = _onPositionChanged;
        var onPlay = _onPlayPauseChanged;
        var onDim = _onDimensionsResolved;
        double vol = _volume;
        bool mute = _isMuted;
        double spd = _playbackSpeed;
        long? loopA = _looperPointAMs;
        long? loopB = _looperPointBMs;

        return await StartPlaybackAsync(
            path,
            onRender,
            onPos,
            onPlay,
            onDim,
            vol,
            mute,
            spd,
            curPos,
            loopA,
            loopB,
            decoderMode,
            gpuPowerSaver,
            deband,
            sharpen);
    }

    public void SeekRelativeMs(long deltaMs)
    {
        lock (_stateLock)
        {
            if (_mpvPlayer == null) return;
            long target = Math.Max(0, _currentPositionMs + deltaMs);
            _mpvPlayer.Seek(target);
            _currentPositionMs = target;
        }
    }

    public void SetMpvColorProperty(string propertyName, int value)
    {
        // Reserved for mpv color property binding
        _ = propertyName;
        _ = value;
    }

    public void CycleMpvTrack(string propertyName)
    {
        // Reserved for mpv track cycling
        _ = propertyName;
    }

    public void Dispose()
    {
        Stop();
    }
}
