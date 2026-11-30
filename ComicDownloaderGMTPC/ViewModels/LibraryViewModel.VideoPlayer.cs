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

    /// <summary>
    /// ViewModel Trình phát Video dùng chung (Single Source of Truth cho Video UI Context)
    /// </summary>
    public SharedVideoPlayerViewModel VideoPlayer { get; } = new() { IsTrueFullScreenButtonVisible = true };

    /// <summary>
    /// Chuyển tiếp yêu cầu phát video sang Popup Video Player dùng chung của MainView (chuẩn Dual Sort)
    /// </summary>
    public Func<string, string?, long, Task>? RequestPlayVideoInGlobalPopup { get; set; }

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
    public async Task PlayInlineVideoAsync(string videoPath, string? title = null, long startPositionMs = -1)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

        // Hủy bỏ ngay các tác vụ tải ảnh bìa ngầm đang tranh chấp tài nguyên đĩa và CPU
        _directoryThumbnailCts?.Cancel();

        // ƯU TIÊN 1: Chuyển tiếp 100% sang Popup Video Player dùng chung của MainView (chuẩn Dual Sort)
        // 0 lag, không bị ScrollViewer hay TabControl nuốt mất thanh điều khiển, không bị màn hình đen
        if (RequestPlayVideoInGlobalPopup != null)
        {
            await RequestPlayVideoInGlobalPopup(videoPath, title, startPositionMs);
            return;
        }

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

        // CHUẨN DUAL SORT: Bật lớp phủ Inline Video Player trên chính MainWindow / MainActivity (0 lag, 0 context switch)
        IsInlineVideoPlayerVisible = true;

        // Đảm bảo các thuộc tính điều khiển của VideoPlayer luôn được kích hoạt đầy đủ và toolbar hiện ngay từ đầu
        VideoPlayer.IsTrueFullScreenButtonVisible = true;
        VideoPlayer.IsPlayerVisible = true;
        VideoPlayer.IsVideoControlsVisible = true;
        VideoPlayer.IsScreenLocked = false;
        VideoPlayer.RefreshControlsVisibility();
        VideoPlayer.ResetVideoAutoHideTimer();

        // Cài đặt các action callback cho Shared Video Player chuẩn Dual Sort
        VideoPlayer.RequestPreviousVideo = () => PlayPreviousVideo();
        VideoPlayer.RequestNextVideo = () => PlayNextVideo();
        VideoPlayer.RequestAutoNextVideo = () => PlayAutoNextVideo();
        VideoPlayer.RequestClose = () => CloseInlineVideoPlayer();
        VideoPlayer.RequestFullScreenChanged = isFs =>
        {
            IsVideoTrueFullScreen = isFs;
            VideoPlayer.ApplyOrientationBasedOnResolution(isFs);
            if (OperatingSystem.IsAndroid())
            {
                try
                {
                    AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(isFs);
                }
                catch { }
            }
            else if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null)
            {
                desktop.MainWindow.WindowState = isFs ? Avalonia.Controls.WindowState.FullScreen : Avalonia.Controls.WindowState.Normal;
            }
        };

        // 3. Đồng bộ danh sách phát từ thư mục hiện tại vào VideoPlayer
        var dirVideos = GetCurrentDirectoryVideos();
        if (dirVideos.Count > 0)
        {
            VideoPlayer.SetPlaylist(dirVideos, videoPath);
        }

        // 4. Khởi động phát video qua Background Task (chuẩn Dual Sort) để 0ms độ trễ và không nghẽn luồng UI
        _ = Task.Run(async () =>
        {
            await VideoPlayer.PlayVideoAsync(videoPath, PlayingVideoTitle, startPositionMs);
        });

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

        VideoPlayer.StopVideo();
        SharedVideoPlaybackEngine.Instance.Stop();

        VideoFrameBitmap = null;
        IsInlineVideoPlayerVisible = false;
        IsVideoPlaying = false;
        IsVideoTrueFullScreen = false;
        PlayingVideoPath = string.Empty;
        PlayingVideoTitle = string.Empty;

        // Phục hồi trạng thái cửa sổ bình thường nếu đang Toàn màn hình (chuẩn Dual Sort)
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null)
        {
            if (desktop.MainWindow.WindowState == Avalonia.Controls.WindowState.FullScreen)
            {
                desktop.MainWindow.WindowState = Avalonia.Controls.WindowState.Normal;
            }
        }
        else if (OperatingSystem.IsAndroid())
        {
            try
            {
                AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(false);
                AndroidScreenControlService.SetOrientationMode?.Invoke(0);
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(0);
            }
            catch { }
        }
    }

    [RelayCommand]
    public void PlayPreviousVideo()
    {
        var videoList = GetCurrentDirectoryVideos();
        if (videoList.Count == 0 || string.IsNullOrWhiteSpace(PlayingVideoPath)) return;

        int idx = videoList.FindIndex(p => string.Equals(p, PlayingVideoPath, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) idx = 0;
        int prevIdx = idx > 0 ? idx - 1 : videoList.Count - 1;
        _ = PlayInlineVideoAsync(videoList[prevIdx]);
    }

    [RelayCommand]
    public void PlayNextVideo()
    {
        var videoList = GetCurrentDirectoryVideos();
        if (videoList.Count == 0 || string.IsNullOrWhiteSpace(PlayingVideoPath)) return;

        int idx = videoList.FindIndex(p => string.Equals(p, PlayingVideoPath, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) idx = 0;
        int nextIdx = (idx >= 0 && idx < videoList.Count - 1) ? idx + 1 : 0;
        _ = PlayInlineVideoAsync(videoList[nextIdx]);
    }

    /// <summary>
    /// Tự động chuyển video khi phát hết (Tuân thủ 3 chế độ: Tắt loop -> dừng ở cuối; Loop All -> vòng về đầu; Loop 1 -> lặp lại)
    /// </summary>
    public void PlayAutoNextVideo()
    {
        var videoList = GetCurrentDirectoryVideos();
        if (videoList.Count == 0 || string.IsNullOrWhiteSpace(PlayingVideoPath)) return;

        int idx = videoList.FindIndex(p => string.Equals(p, PlayingVideoPath, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) idx = 0;

        if (VideoPlayer.LoopMode == 0) // Tắt loop: đến video cuối danh sách thì dừng
        {
            if (idx < videoList.Count - 1)
            {
                _ = PlayInlineVideoAsync(videoList[idx + 1]);
            }
            else
            {
                // Đã đến video cuối cùng của danh sách -> Dừng phát
                SharedVideoPlaybackEngine.Instance.Pause();
                VideoPlayer.IsVideoPlaying = false;
            }
        }
        else if (VideoPlayer.LoopMode == 2) // Loop all: đến video cuối danh sách thì về xem lại video đầu danh sách
        {
            int nextIdx = (idx < videoList.Count - 1) ? idx + 1 : 0;
            _ = PlayInlineVideoAsync(videoList[nextIdx]);
        }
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
