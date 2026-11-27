using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.Views;

namespace ComicDownloaderGMTPC.ViewModels;

public partial class LibraryViewModel
{
    // ==========================================
    // TRÌNH PHÁT VIDEO NỘI TUYẾN TRONG THƯ VIỆN (INLINE VIDEO PLAYER)
    // ==========================================

    [ObservableProperty]
    private bool _isInlineVideoPlayerVisible = false;

    [ObservableProperty]
    private string _playingVideoPath = string.Empty;

    [ObservableProperty]
    private string _playingVideoTitle = string.Empty;

    [ObservableProperty]
    private Bitmap? _videoFrameBitmap;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoPlayPauseIcon))]
    private bool _isVideoPlaying = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVideoTopControlsVisible))]
    private bool _isVideoControlsVisible = true;

    public bool IsVideoTopControlsVisible => !IsVideoTrueFullScreen || IsVideoControlsVisible;

    [ObservableProperty]
    private double _videoSeekPosition = 0; // 0% - 100%

    [ObservableProperty]
    private long _videoDurationMs = 0;

    [ObservableProperty]
    private long _videoCurrentPlaybackMs = 0;

    [ObservableProperty]
    private string _videoCurrentTimeText = "00:00";

    [ObservableProperty]
    private string _videoDurationText = "00:00";

    [ObservableProperty]
    private string _videoSeekTimeText = "00:00 / 00:00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoVolumeIcon))]
    private double _videoVolume = 80.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoVolumeIcon))]
    private bool _isVideoMuted = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoBrightnessOverlayOpacity))]
    private double _videoBrightness = 100.0;

    public double VideoBrightnessOverlayOpacity => Math.Max(0.0, Math.Min(0.9, (100.0 - VideoBrightness) / 100.0));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoTrueFullScreenIcon))]
    [NotifyPropertyChangedFor(nameof(VideoTrueFullScreenTooltip))]
    [NotifyPropertyChangedFor(nameof(IsVideoTopControlsVisible))]
    private bool _isVideoTrueFullScreen = false;

    public string VideoTrueFullScreenIcon => IsVideoTrueFullScreen ? "🗗" : "⛶";
    public string VideoTrueFullScreenTooltip => IsVideoTrueFullScreen ? "Thoát toàn màn hình" : "Toàn màn hình thực sự (Ẩn toàn bộ công cụ)";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoPlaybackSpeedText))]
    private double _videoPlaybackSpeed = 1.0;

    public string VideoPlaybackSpeedText => $"{VideoPlaybackSpeed:0.0}x";

    public string VideoPlayPauseIcon => IsVideoPlaying ? "⏸" : "▶";

    public string VideoVolumeIcon => IsVideoMuted || VideoVolume <= 0 ? "🔇" : (VideoVolume > 50 ? "🔊" : "🔉");

    // Gesture HUD
    [ObservableProperty]
    private string _videoGestureHudIcon = "☀️";

    [ObservableProperty]
    private string _videoGestureHudText = "100%";

    [ObservableProperty]
    private double _videoGestureHudProgress = 1.0;

    [ObservableProperty]
    private bool _isVideoGestureHudVisible = false;

    [ObservableProperty]
    private bool _isVideoGestureHudProgressVisible = true;

    private System.Threading.CancellationTokenSource? _videoGestureHudCts;

    // Services
    private MpvVideoPlayerService? _libraryMpvPlayer;
    private WindowsMediaFoundationExtractor.MediaFoundationVideoPlayer? _libraryActivePlayer;
    private NativeAudioPlaybackService? _libraryAudioPlayer;
    private WriteableBitmap? _libraryWbA;
    private WriteableBitmap? _libraryWbB;
    private CancellationTokenSource? _libraryVideoCts;
    private CancellationTokenSource? _libraryVideoAutoHideCts;
    private bool _isInternalVideoSeekUpdating = false;

    public long LastVideoOpenedTick { get; private set; } = 0;

    [ObservableProperty]
    private bool _isScrubbingDragging = false;

    // ==========================================
    // BỘ LỌC MEDIA FILTER TRONG THƯ VIỆN
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllMediaFilterActive))]
    [NotifyPropertyChangedFor(nameof(IsComicsFilterActive))]
    [NotifyPropertyChangedFor(nameof(IsVideosFilterActive))]
    [NotifyPropertyChangedFor(nameof(AllFilterBackground))]
    [NotifyPropertyChangedFor(nameof(ComicsFilterBackground))]
    [NotifyPropertyChangedFor(nameof(VideosFilterBackground))]
    [NotifyPropertyChangedFor(nameof(AllFilterForeground))]
    [NotifyPropertyChangedFor(nameof(ComicsFilterForeground))]
    [NotifyPropertyChangedFor(nameof(VideosFilterForeground))]
    private string _mediaFilterMode = "All"; // "All", "Comics", "Videos"

    public bool IsAllMediaFilterActive => MediaFilterMode == "All";
    public bool IsComicsFilterActive => MediaFilterMode == "Comics";
    public bool IsVideosFilterActive => MediaFilterMode == "Videos";

    public string AllFilterBackground => IsAllMediaFilterActive ? "#0284C7" : "#1E293B";
    public string ComicsFilterBackground => IsComicsFilterActive ? "#0284C7" : "#1E293B";
    public string VideosFilterBackground => IsVideosFilterActive ? "#0284C7" : "#1E293B";

    public string AllFilterForeground => IsAllMediaFilterActive ? "#FFFFFF" : "#94A3B8";
    public string ComicsFilterForeground => IsComicsFilterActive ? "#FFFFFF" : "#94A3B8";
    public string VideosFilterForeground => IsVideosFilterActive ? "#FFFFFF" : "#94A3B8";

    [RelayCommand]
    public void SetMediaFilter(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) mode = "All";
        MediaFilterMode = mode;
        LoadDirectory(CurrentDirectoryPath);
    }

    // ==========================================
    // KHỞI ĐỘNG PHÁT VIDEO NỘI TUYẾN
    // ==========================================

    public async Task PlayInlineVideoAsync(string videoPath, string? title = null)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

        // 1. Đóng trình đọc truyện nếu đang mở
        if (InlineReaderVm != null)
        {
            try { InlineReaderVm.Cleanup(); } catch { }
            InlineReaderVm = null;
            IsInlineReaderVisible = false;
        }

        // 2. Dọn dẹp phiên video cũ nếu có
        CloseInlineVideoPlayerInternal();

        PlayingVideoPath = videoPath;
        PlayingVideoTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(videoPath) : title;
        IsVideoControlsVisible = true;
        IsVideoTrueFullScreen = false;
        VideoBrightness = 100.0;
        IsVideoGestureHudVisible = false;
        LastVideoOpenedTick = Environment.TickCount64;

        bool isDesktop = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime;
        IsInlineVideoPlayerVisible = !isDesktop;

        // Trên Desktop: Xem video có cửa sổ riêng biệt VideoPlayerWindow theo yêu cầu của người dùng
        if (isDesktop && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Dispatcher.UIThread.Post(() =>
            {
                var existingWin = desktop.Windows.OfType<VideoPlayerWindow>().FirstOrDefault(w => w.IsVisible);
                if (existingWin != null)
                {
                    existingWin.Activate();
                    existingWin.Focus();
                }
                else
                {
                    var videoWin = new VideoPlayerWindow
                    {
                        DataContext = this
                    };
                    videoWin.Show();
                }
            });
        }

        long durMs = VideoThumbnailService.GetVideoDurationMs(videoPath);
        string durText = VideoMetadataParser.FormatDuration(durMs);
        VideoDurationMs = durMs;
        VideoDurationText = durText;
        VideoCurrentPlaybackMs = 0;
        VideoCurrentTimeText = "00:00";
        VideoSeekPosition = 0;
        VideoSeekTimeText = durMs > 0 ? $"00:00 / {durText}" : "00:00";

        // Thử nạp poster ban đầu từ VideoThumbnailService ngay lập tức
        try
        {
            var poster = VideoThumbnailService.GetVideoThumbnail(videoPath, 640, 640, out _, out _);
            if (poster != null)
            {
                VideoFrameBitmap = poster;
            }
        }
        catch { }

        var cts = new CancellationTokenSource();
        _libraryVideoCts = cts;

        await Task.Run(() =>
        {
            if (cts.IsCancellationRequested) return;

            try
            {
                if (MpvVideoPlayerService.IsSupported)
                {
                    var mpv = MpvVideoPlayerService.Create(videoPath);
                    if (mpv != null)
                    {
                        _libraryMpvPlayer = mpv;

                        int vW = mpv.VideoWidth > 0 ? mpv.VideoWidth : 1280;
                        int vH = mpv.VideoHeight > 0 ? mpv.VideoHeight : 720;

                        int maxDim = OperatingSystem.IsAndroid() ? 640 : 1280;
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

                        _libraryWbA = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), pixelFormat, Avalonia.Platform.AlphaFormat.Premul);
                        _libraryWbB = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), pixelFormat, Avalonia.Platform.AlphaFormat.Premul);

                        mpv.SetVolume((int)VideoVolume);
                        mpv.SetMute(IsVideoMuted);
                        mpv.SetSpeed(VideoPlaybackSpeed);

                        // Trên Android: Sử dụng NativeAudioPlaybackService để giải mã âm thanh
                        if (OperatingSystem.IsAndroid())
                        {
                            try
                            {
                                var audioService = new NativeAudioPlaybackService();
                                audioService.Play(videoPath, (int)VideoVolume);
                                _libraryAudioPlayer = audioService;
                            }
                            catch { }
                        }

                        mpv.Play();

                        Dispatcher.UIThread.Post(() =>
                        {
                            IsVideoPlaying = true;
                            OnPropertyChanged(nameof(VideoPlayPauseIcon));
                        });

                        // Vòng lặp render khung hình và đồng bộ tiến độ mượt mà 30 FPS với Frame Guard chống nghẽn UI Thread
                        _ = Task.Run(async () =>
                        {
                            bool useWbA = true;
                            bool isFrameRendering = false;
                            while (!cts.IsCancellationRequested && _libraryMpvPlayer != null)
                            {
                                try
                                {
                                    if (IsVideoPlaying)
                                    {
                                        var currentWb = useWbA ? _libraryWbA : _libraryWbB;
                                        if (currentWb != null && !isFrameRendering)
                                        {
                                            if (_libraryMpvPlayer.RenderFrameDirect(currentWb))
                                            {
                                                isFrameRendering = true;
                                                var curRenderedWb = currentWb;
                                                Dispatcher.UIThread.Post(() =>
                                                {
                                                    try
                                                    {
                                                        if (!cts.IsCancellationRequested && (IsInlineVideoPlayerVisible || isDesktop))
                                                        {
                                                            VideoFrameBitmap = curRenderedWb;
                                                        }
                                                    }
                                                    catch { }
                                                    finally
                                                    {
                                                        isFrameRendering = false;
                                                    }
                                                }, DispatcherPriority.Render);

                                                useWbA = !useWbA;
                                            }
                                        }
                                    }

                                    // Đồng bộ lại tổng thời lượng từ MPV nếu ban đầu parser chưa đọc kịp (đặc biệt hữu ích cho TS/MKV)
                                    if (VideoDurationMs <= 0 && _libraryMpvPlayer.DurationMs > 0)
                                    {
                                        long resolvedDuration = _libraryMpvPlayer.DurationMs;
                                        Dispatcher.UIThread.Post(() =>
                                        {
                                            if (!cts.IsCancellationRequested && VideoDurationMs <= 0)
                                            {
                                                VideoDurationMs = resolvedDuration;
                                                VideoDurationText = VideoMetadataParser.FormatDuration(resolvedDuration);
                                                VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
                                            }
                                        });
                                    }

                                    // Cập nhật vị trí phát (chỉ khi người dùng không đang kéo thả Slider)
                                    long curMs = _libraryMpvPlayer.CurrentPositionMs;
                                    if (curMs >= 0 && !_isInternalVideoSeekUpdating && !IsScrubbingDragging)
                                    {
                                        Dispatcher.UIThread.Post(() =>
                                        {
                                            if (!cts.IsCancellationRequested && !_isInternalVideoSeekUpdating && !IsScrubbingDragging)
                                            {
                                                VideoCurrentPlaybackMs = curMs;
                                                VideoCurrentTimeText = VideoMetadataParser.FormatDuration(curMs);
                                                if (VideoDurationMs > 0)
                                                {
                                                    VideoSeekPosition = (double)curMs / VideoDurationMs * 100.0;
                                                    VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
                                                }
                                            }
                                        });
                                    }

                                    double spd = VideoPlaybackSpeed > 0 ? VideoPlaybackSpeed : 1.0;
                                    await Task.Delay((int)Math.Max(12, 33 / spd), cts.Token);
                                }
                                catch (OperationCanceledException) { break; }
                                catch { await Task.Delay(33); }
                            }
                        }, cts.Token);

                        return;
                    }
                }

                // 2. Dự phòng trên Windows: Nếu MPV không khả dụng hoặc lỗi, tự động kích hoạt Media Foundation phần cứng GPU (DXVA native) giống hệt Lọc ảnh song song
                if (OperatingSystem.IsWindows() && _libraryMpvPlayer == null)
                {
                    var player = WindowsMediaFoundationExtractor.MediaFoundationVideoPlayer.Create(videoPath);
                    if (player != null)
                    {
                        _libraryActivePlayer = player;
                        int vW = player.VideoWidth > 0 ? player.VideoWidth : 1280;
                        int vH = player.VideoHeight > 0 ? player.VideoHeight : 720;

                        int maxDim = OperatingSystem.IsAndroid() ? 640 : 1920;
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

                        _libraryWbA = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                        _libraryWbB = new WriteableBitmap(new PixelSize(bufW, bufH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);

                        try
                        {
                            var audioService = NativeAudioPlaybackService.CreateAndPlay(videoPath, 0);
                            audioService.SetVolume((int)VideoVolume);
                            audioService.SetMute(IsVideoMuted);
                            audioService.SetPlaybackRate(VideoPlaybackSpeed);
                            _libraryAudioPlayer = audioService;
                        }
                        catch { }

                        Dispatcher.UIThread.Post(() =>
                        {
                            IsVideoPlaying = true;
                            OnPropertyChanged(nameof(VideoPlayPauseIcon));
                        });

                        _ = Task.Run(async () =>
                        {
                            bool useWbA = true;
                            bool isFrameRendering = false;
                            string lastReportedTimeStr = string.Empty;
                            while (!cts.IsCancellationRequested && _libraryActivePlayer != null)
                            {
                                try
                                {
                                    if (IsVideoPlaying)
                                    {
                                        var currentWb = useWbA ? _libraryWbA : _libraryWbB;
                                        if (currentWb != null && !isFrameRendering)
                                        {
                                            long targetAudioMs;
                                            double curSec = _libraryAudioPlayer?.CurrentPositionSeconds ?? -1;
                                            long curAudioMs = (long)(curSec * 1000.0);
                                            targetAudioMs = curAudioMs >= 0 ? curAudioMs : VideoCurrentPlaybackMs;

                                            if (OperatingSystem.IsWindows() && _libraryActivePlayer.ReadNextFrameSynced(targetAudioMs, currentWb, out long frameMs))
                                            {
                                                isFrameRendering = true;
                                                VideoCurrentPlaybackMs = frameMs;
                                                var curRenderedWb = currentWb;
                                                Dispatcher.UIThread.Post(() =>
                                                {
                                                    try
                                                    {
                                                        if (!cts.IsCancellationRequested && (IsInlineVideoPlayerVisible || isDesktop))
                                                        {
                                                            VideoFrameBitmap = curRenderedWb;
                                                        }
                                                    }
                                                    catch { }
                                                    finally
                                                    {
                                                        isFrameRendering = false;
                                                    }
                                                }, DispatcherPriority.Render);

                                                string curTimeStr = VideoMetadataParser.FormatDuration(frameMs);
                                                if (curTimeStr != lastReportedTimeStr && !_isInternalVideoSeekUpdating && !IsScrubbingDragging)
                                                {
                                                    lastReportedTimeStr = curTimeStr;
                                                    double pct = VideoDurationMs > 0 ? (double)frameMs / VideoDurationMs * 100.0 : 0;
                                                    Dispatcher.UIThread.Post(() =>
                                                    {
                                                        if (!cts.IsCancellationRequested && !_isInternalVideoSeekUpdating && !IsScrubbingDragging)
                                                        {
                                                            _isInternalVideoSeekUpdating = true;
                                                            try
                                                            {
                                                                VideoCurrentTimeText = curTimeStr;
                                                                VideoSeekPosition = pct;
                                                                VideoSeekTimeText = $"{curTimeStr} / {VideoDurationText}";
                                                            }
                                                            finally
                                                            {
                                                                _isInternalVideoSeekUpdating = false;
                                                            }
                                                        }
                                                    }, DispatcherPriority.Background);
                                                }

                                                useWbA = !useWbA;
                                            }
                                        }
                                    }

                                    double spd = VideoPlaybackSpeed > 0 ? VideoPlaybackSpeed : 1.0;
                                    await Task.Delay((int)Math.Max(12, 33 / spd), cts.Token);
                                }
                                catch (OperationCanceledException) { break; }
                                catch { await Task.Delay(33); }
                            }
                        }, cts.Token);

                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    StatusMessage = $"⚠️ Lỗi khởi động Video Player: {ex.Message}";
                });
            }
        });
    }

    [RelayCommand]
    public void CloseInlineVideoPlayer()
    {
        CloseInlineVideoPlayerInternal();
    }

    private void CloseInlineVideoPlayerInternal()
    {
        _libraryVideoCts?.Cancel();
        _libraryVideoCts?.Dispose();
        _libraryVideoCts = null;

        _libraryVideoAutoHideCts?.Cancel();
        _libraryVideoAutoHideCts?.Dispose();
        _libraryVideoAutoHideCts = null;

        try { _libraryAudioPlayer?.Stop(); } catch { }
        try { _libraryAudioPlayer?.Dispose(); } catch { }
        _libraryAudioPlayer = null;

        try { _libraryMpvPlayer?.Dispose(); } catch { }
        _libraryMpvPlayer = null;

        var activePlayer = _libraryActivePlayer;
        _libraryActivePlayer = null;
        if (OperatingSystem.IsWindows() && activePlayer != null)
        {
            Task.Run(() =>
            {
                if (OperatingSystem.IsWindows())
                {
                    try { activePlayer.Dispose(); } catch { }
                }
            });
        }

        var wbA = _libraryWbA;
        var wbB = _libraryWbB;
        _libraryWbA = null;
        _libraryWbB = null;
        Task.Run(async () =>
        {
            await Task.Delay(100);
            try { wbA?.Dispose(); } catch { }
            try { wbB?.Dispose(); } catch { }
        });

        VideoFrameBitmap = null;
        IsInlineVideoPlayerVisible = false;
        IsVideoPlaying = false;
        IsVideoTrueFullScreen = false;
        PlayingVideoPath = string.Empty;
        PlayingVideoTitle = string.Empty;
    }

    [RelayCommand]
    public void ToggleVideoPlayPause()
    {
        IsVideoPlaying = !IsVideoPlaying;
        try
        {
            if (IsVideoPlaying)
            {
                _libraryMpvPlayer?.Play();
                _libraryAudioPlayer?.Resume();
            }
            else
            {
                _libraryMpvPlayer?.Pause();
                _libraryAudioPlayer?.Pause();
            }
        }
        catch { }
        OnPropertyChanged(nameof(VideoPlayPauseIcon));
    }

    [RelayCommand]
    public void SeekVideoForward5s()
    {
        SeekVideoToMs(VideoCurrentPlaybackMs + 5000);
    }

    [RelayCommand]
    public void SeekVideoBackward5s()
    {
        SeekVideoToMs(VideoCurrentPlaybackMs - 5000);
    }

    public void SeekVideoToMs(long targetMs)
    {
        long effectiveDuration = VideoDurationMs > 0 ? VideoDurationMs : (_libraryMpvPlayer?.DurationMs ?? 0);
        if (effectiveDuration <= 0) return;
        if (VideoDurationMs <= 0)
        {
            VideoDurationMs = effectiveDuration;
            VideoDurationText = VideoMetadataParser.FormatDuration(effectiveDuration);
        }

        targetMs = Math.Clamp(targetMs, 0, effectiveDuration);
        VideoCurrentPlaybackMs = targetMs;

        try { _libraryMpvPlayer?.Seek(targetMs); } catch { }
        if (OperatingSystem.IsWindows() && _libraryActivePlayer != null)
        {
            var targetWb = (VideoFrameBitmap == _libraryWbA) ? (_libraryWbB ?? _libraryWbA) : (_libraryWbA ?? _libraryWbB);
            if (targetWb != null)
            {
                if (_libraryActivePlayer.SeekDirect(targetMs, targetWb, out _))
                {
                    VideoFrameBitmap = targetWb;
                }
            }
            else
            {
                try { _libraryActivePlayer.Seek(targetMs); } catch { }
            }
        }
        try { _libraryAudioPlayer?.Seek(targetMs / 1000.0); } catch { }

        _isInternalVideoSeekUpdating = true;
        try
        {
            VideoSeekPosition = (double)targetMs / effectiveDuration * 100.0;
            VideoCurrentTimeText = VideoMetadataParser.FormatDuration(targetMs);
            VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
        }
        finally
        {
            _isInternalVideoSeekUpdating = false;
        }
    }

    [RelayCommand]
    public void ToggleVideoMute()
    {
        IsVideoMuted = !IsVideoMuted;
        try
        {
            _libraryMpvPlayer?.SetMute(IsVideoMuted);
            _libraryAudioPlayer?.SetMute(IsVideoMuted);
            _libraryAudioPlayer?.SetVolume(IsVideoMuted ? 0 : (int)VideoVolume);
        }
        catch { }
    }

    [RelayCommand]
    public void CycleVideoPlaybackSpeed()
    {
        double current = VideoPlaybackSpeed;
        double next = current switch
        {
            0.5 => 1.0,
            1.0 => 1.25,
            1.25 => 1.5,
            1.5 => 2.0,
            _ => 1.0
        };
        VideoPlaybackSpeed = next;
        try { _libraryMpvPlayer?.SetSpeed(next); } catch { }
        try { _libraryAudioPlayer?.SetPlaybackRate(next); } catch { }
        ShowVideoGestureHud("⏩", $"{next:0.0}x", next / 2.0, showProgress: false);
    }

    [RelayCommand]
    public void ToggleVideoTrueFullScreen()
    {
        IsVideoTrueFullScreen = !IsVideoTrueFullScreen;
        // Mặc định khi vào True Full Screen thì ẩn toàn bộ công cụ (Top + Bottom), khi tap vào giữa thì mới show
        IsVideoControlsVisible = !IsVideoTrueFullScreen;
        if (IsVideoTrueFullScreen)
        {
            ResetVideoAutoHideTimer();
        }
    }

    public void ToggleVideoControlsOverlay()
    {
        IsVideoControlsVisible = !IsVideoControlsVisible;
        if (IsVideoControlsVisible && IsVideoTrueFullScreen)
        {
            ResetVideoAutoHideTimer();
        }
    }

    public void ResetVideoAutoHideTimer()
    {
        if (!IsVideoTrueFullScreen || !IsVideoControlsVisible) return;
        _libraryVideoAutoHideCts?.Cancel();
        _libraryVideoAutoHideCts = new CancellationTokenSource();
        var ct = _libraryVideoAutoHideCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(3500, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested && IsVideoTrueFullScreen && IsVideoControlsVisible)
                    {
                        IsVideoControlsVisible = false;
                    }
                });
            }
            catch { }
        });
    }

    public void SetVideoVolume(double volume)
    {
        volume = Math.Clamp(volume, 0.0, 100.0);
        VideoVolume = volume;
        if (volume > 0 && IsVideoMuted)
        {
            IsVideoMuted = false;
        }
        try { _libraryMpvPlayer?.SetVolume((int)volume); } catch { }
        try { _libraryAudioPlayer?.SetVolume((int)volume); } catch { }
    }

    public void ShowVideoGestureHud(string icon, string text, double progress, bool showProgress = true)
    {
        VideoGestureHudIcon = icon;
        VideoGestureHudText = text;
        VideoGestureHudProgress = Math.Clamp(progress, 0.0, 1.0);
        IsVideoGestureHudProgressVisible = showProgress;
        IsVideoGestureHudVisible = true;

        _videoGestureHudCts?.Cancel();
        _videoGestureHudCts = new CancellationTokenSource();
        var ct = _videoGestureHudCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1300, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        IsVideoGestureHudVisible = false;
                    }
                });
            }
            catch { }
        });
    }
}
