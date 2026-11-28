using System;
using System.Collections.Generic;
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
    // SỬ DỤNG CHUNG 100% NGUỒN PHÁT DÙNG CHUNG (SharedVideoPlaybackEngine)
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

    partial void OnVideoSeekPositionChanged(double value)
    {
        if (_isInternalVideoSeekUpdating) return;
        long effectiveDuration = VideoDurationMs > 0 ? VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
        if (effectiveDuration <= 0) return;

        long targetMs = (long)Math.Round(Math.Clamp(value, 0.0, 100.0) / 100.0 * effectiveDuration);
        VideoCurrentPlaybackMs = targetMs;
        VideoCurrentTimeText = VideoMetadataParser.FormatDuration(targetMs);
        VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";

        SharedVideoPlaybackEngine.Instance.SeekToMs(targetMs);
    }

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

    /// <summary>
    /// Phát video nội tuyến trong thư viện hoặc trong VideoPlayerWindow độc lập (Desktop).
    /// </summary>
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

        // Tự động khôi phục vị trí xem dở nếu có trong Lịch sử xem video (Resume Video)
        long resumePositionMs = VideoHistoryStore.Instance.GetLastPosition(videoPath);
        if (resumePositionMs > 0 && durMs > 0 && resumePositionMs >= durMs - 2000)
        {
            // Nếu đã xem hết video (còn dưới 2s) thì xem lại từ đầu
            resumePositionMs = 0;
        }

        VideoCurrentPlaybackMs = resumePositionMs;
        VideoCurrentTimeText = VideoMetadataParser.FormatDuration(resumePositionMs);
        VideoSeekPosition = durMs > 0 ? (double)resumePositionMs / durMs * 100.0 : 0;
        VideoSeekTimeText = durMs > 0 ? $"{VideoCurrentTimeText} / {durText}" : "00:00";

        // Ghi nhận ngay vào Video History Store
        VideoHistoryStore.Instance.AddOrUpdate(videoPath, PlayingVideoTitle, resumePositionMs, durMs);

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

        long lastSavedHistoryMs = resumePositionMs;

        // 3. Khởi động phát qua Single Source Engine (SharedVideoPlaybackEngine)
        _ = SharedVideoPlaybackEngine.Instance.StartPlaybackAsync(
            videoPath,
            onFrameRendered: bmp =>
            {
                if (IsInlineVideoPlayerVisible || isDesktop)
                {
                    VideoFrameBitmap = bmp;
                }
            },
            onPositionChanged: (curMs, durationMs, pct) =>
            {
                if (!_isInternalVideoSeekUpdating && !IsScrubbingDragging)
                {
                    _isInternalVideoSeekUpdating = true;
                    try
                    {
                        VideoCurrentPlaybackMs = curMs;
                        VideoCurrentTimeText = VideoMetadataParser.FormatDuration(curMs);
                        VideoSeekPosition = pct;
                        VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
                    }
                    finally
                    {
                        _isInternalVideoSeekUpdating = false;
                    }
                }

                // Định kỳ lưu tiến độ xem video mỗi 4 giây
                if (Math.Abs(curMs - lastSavedHistoryMs) >= 4000)
                {
                    lastSavedHistoryMs = curMs;
                    VideoHistoryStore.Instance.AddOrUpdate(videoPath, PlayingVideoTitle, curMs, durationMs > 0 ? durationMs : durMs);
                }
            },
            onPlayPauseChanged: isPlaying =>
            {
                IsVideoPlaying = isPlaying;
                OnPropertyChanged(nameof(VideoPlayPauseIcon));
            },
            initialVolume: VideoVolume,
            isMuted: IsVideoMuted,
            playbackSpeed: VideoPlaybackSpeed,
            startPositionMs: resumePositionMs);

        await Task.CompletedTask;
    }

    [RelayCommand]
    public void CloseInlineVideoPlayer()
    {
        CloseInlineVideoPlayerInternal();
    }

    public void CloseInlineVideoPlayerInternal()
    {
        _libraryVideoAutoHideCts?.Cancel();
        _libraryVideoAutoHideCts?.Dispose();
        _libraryVideoAutoHideCts = null;

        // Lưu tiến độ lần cuối trước khi tắt
        if (!string.IsNullOrWhiteSpace(PlayingVideoPath))
        {
            VideoHistoryStore.Instance.AddOrUpdate(PlayingVideoPath, PlayingVideoTitle, VideoCurrentPlaybackMs, VideoDurationMs);
        }

        SharedVideoPlaybackEngine.Instance.Stop();

        VideoFrameBitmap = null;
        IsInlineVideoPlayerVisible = false;
        IsVideoPlaying = false;
        IsVideoTrueFullScreen = false;
        PlayingVideoPath = string.Empty;
        PlayingVideoTitle = string.Empty;
    }

    [RelayCommand]
    public void PlayPreviousVideo()
    {
        var videoList = GetCurrentDirectoryVideos();
        if (videoList.Count == 0 || string.IsNullOrWhiteSpace(PlayingVideoPath)) return;

        int idx = videoList.FindIndex(p => string.Equals(p, PlayingVideoPath, StringComparison.OrdinalIgnoreCase));
        int prevIdx = idx > 0 ? idx - 1 : videoList.Count - 1;
        _ = PlayInlineVideoAsync(videoList[prevIdx]);
    }

    [RelayCommand]
    public void PlayNextVideo()
    {
        var videoList = GetCurrentDirectoryVideos();
        if (videoList.Count == 0 || string.IsNullOrWhiteSpace(PlayingVideoPath)) return;

        int idx = videoList.FindIndex(p => string.Equals(p, PlayingVideoPath, StringComparison.OrdinalIgnoreCase));
        int nextIdx = (idx >= 0 && idx < videoList.Count - 1) ? idx + 1 : 0;
        _ = PlayInlineVideoAsync(videoList[nextIdx]);
    }

    [RelayCommand]
    public void SetVideoOrientationLandscape()
    {
        try
        {
            if (OperatingSystem.IsAndroid())
            {
                AndroidScreenControlService.SetOrientationMode?.Invoke(1);
            }
        }
        catch { }
    }

    [RelayCommand]
    public void SetVideoOrientationPortrait()
    {
        try
        {
            if (OperatingSystem.IsAndroid())
            {
                AndroidScreenControlService.SetOrientationMode?.Invoke(2);
            }
        }
        catch { }
    }

    private List<string> GetCurrentDirectoryVideos()
    {
        var result = new List<string>();
        try
        {
            if (DirectoryItems.Count > 0)
            {
                result.AddRange(DirectoryItems.Where(x => x.IsVideoFile && !string.IsNullOrWhiteSpace(x.FullPath)).Select(x => x.FullPath));
            }

            if (result.Count == 0 && !string.IsNullOrWhiteSpace(CurrentDirectoryPath) && Directory.Exists(CurrentDirectoryPath))
            {
                var files = Directory.GetFiles(CurrentDirectoryPath);
                result.AddRange(files.Where(f => LibraryScannerService.IsVideoFile(f)));
            }

            if (result.Count == 0 && !string.IsNullOrWhiteSpace(PlayingVideoPath) && File.Exists(PlayingVideoPath))
            {
                string? dir = Path.GetDirectoryName(PlayingVideoPath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    var files = Directory.GetFiles(dir);
                    result.AddRange(files.Where(f => LibraryScannerService.IsVideoFile(f)));
                }
            }
        }
        catch { }
        return result;
    }

    [RelayCommand]
    public void ToggleVideoPlayPause()
    {
        SharedVideoPlaybackEngine.Instance.TogglePlayPause();
        IsVideoPlaying = SharedVideoPlaybackEngine.Instance.IsPlaying && !SharedVideoPlaybackEngine.Instance.IsPaused;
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
        long effectiveDuration = VideoDurationMs > 0 ? VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
        if (effectiveDuration <= 0) return;
        if (VideoDurationMs <= 0)
        {
            VideoDurationMs = effectiveDuration;
            VideoDurationText = VideoMetadataParser.FormatDuration(effectiveDuration);
        }

        targetMs = Math.Clamp(targetMs, 0, effectiveDuration);
        VideoCurrentPlaybackMs = targetMs;

        SharedVideoPlaybackEngine.Instance.SeekToMs(targetMs);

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
        SharedVideoPlaybackEngine.Instance.SetMute(IsVideoMuted);
        OnPropertyChanged(nameof(VideoVolumeIcon));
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
        SharedVideoPlaybackEngine.Instance.SetPlaybackSpeed(next);
        ShowVideoGestureHud("⏩", $"{next:0.0}x", next / 2.0, showProgress: false);
    }

    [RelayCommand]
    public void ToggleVideoTrueFullScreen()
    {
        IsVideoTrueFullScreen = !IsVideoTrueFullScreen;
        OnPropertyChanged(nameof(IsVideoTrueFullScreen));
        OnPropertyChanged(nameof(VideoTrueFullScreenIcon));
        OnPropertyChanged(nameof(VideoTrueFullScreenTooltip));
        OnPropertyChanged(nameof(IsVideoTopControlsVisible));

        if (IsVideoTrueFullScreen)
        {
            ResetVideoAutoHideTimer();
        }
    }

    [RelayCommand]
    public void ToggleVideoControlsOverlay()
    {
        IsVideoControlsVisible = !IsVideoControlsVisible;
        OnPropertyChanged(nameof(IsVideoControlsVisible));
        OnPropertyChanged(nameof(IsVideoTopControlsVisible));

        if (IsVideoControlsVisible && IsVideoTrueFullScreen)
        {
            ResetVideoAutoHideTimer();
        }
    }

    public void ResetVideoAutoHideTimer()
    {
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
        SharedVideoPlaybackEngine.Instance.SetVolume(volume);
        SharedVideoPlaybackEngine.Instance.SetMute(IsVideoMuted);
        OnPropertyChanged(nameof(VideoVolumeIcon));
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
