using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ComicDownloaderGMTPC.Models;
using ComicDownloaderGMTPC.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ComicDownloaderGMTPC.ViewModels;

/// <summary>
/// VIEWMODEL ĐIỀU KHIỂN VIDEO DÙNG CHUNG (Single Source of Truth cho Video UI Context)
/// Được dùng chung 100% bởi:
/// 1. Video Preview (Lọc ảnh song song trong MainViewModel)
/// 2. Video Player (Cửa sổ độc lập Desktop VideoPlayerWindow)
/// 3. Video Player (Lớp phủ nội tuyến trên Android trong LibraryViewModel)
/// </summary>
public partial class SharedVideoPlayerViewModel : ObservableObject
{
    // ==========================================
    // TRẠNG THÁI HIỂN THỊ CƠ BẢN
    // ==========================================

    [ObservableProperty]
    private bool _isPlayerVisible = false;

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
    [NotifyPropertyChangedFor(nameof(IsControlsAvailable))]
    private bool _isVideoControlsVisible = true;

    public bool IsVideoTopControlsVisible => !IsVideoTrueFullScreen || IsVideoControlsVisible;

    // ==========================================
    // QUẢN LÝ TRACKS (AUDIO & SUBTITLE)
    // ==========================================

    public ObservableCollection<VideoTrackInfo> AudioTracks { get; } = new();
    public ObservableCollection<VideoTrackInfo> SubtitleTracks { get; } = new();

    [ObservableProperty]
    private VideoTrackInfo? _selectedAudioTrack;

    [ObservableProperty]
    private VideoTrackInfo? _selectedSubtitleTrack;

    [ObservableProperty]
    private bool _hasMultipleAudioTracks = false;

    [ObservableProperty]
    private bool _hasSubtitles = false;

    [ObservableProperty]
    private string _audioTrackSummary = "Âm thanh";

    [ObservableProperty]
    private string _subtitleTrackSummary = "Tắt";

    public SharedVideoPlayerViewModel()
    {
        SharedVideoPlaybackEngine.Instance.OnTracksResolved += (aTracks, sTracks) =>
        {
            Dispatcher.UIThread.Post(() => UpdateTracksFromEngine(aTracks, sTracks));
        };

        SharedVideoPlaybackEngine.Instance.OnPlaybackEnded += () =>
        {
            Dispatcher.UIThread.Post(HandlePlaybackEnded);
        };
    }

    private void HandlePlaybackEnded()
    {
        if (LoopMode == 1) // Loop 1: chỉ loop video đang xem
        {
            SharedVideoPlaybackEngine.Instance.SeekToMs(0);
            SharedVideoPlaybackEngine.Instance.Resume();
            IsVideoPlaying = true;
        }
        else if (LoopMode == 2) // Loop all: đến video cuối danh sách thì về xem lại video đầu danh sách
        {
            RequestAutoNextVideo?.Invoke();
        }
        else // LoopMode == 0 (Tắt loop): đến video cuối danh sách thì dừng
        {
            RequestAutoNextVideo?.Invoke();
        }
    }

    private void UpdateTracksFromEngine(IReadOnlyList<VideoTrackInfo> aTracks, IReadOnlyList<VideoTrackInfo> sTracks)
    {
        AudioTracks.Clear();
        foreach (var a in aTracks)
        {
            AudioTracks.Add(a);
        }

        SubtitleTracks.Clear();
        foreach (var s in sTracks)
        {
            SubtitleTracks.Add(s);
        }

        HasMultipleAudioTracks = AudioTracks.Count > 1;
        HasSubtitles = SubtitleTracks.Count > 0;

        SelectedAudioTrack = AudioTracks.FirstOrDefault(a => a.IsSelected);
        SelectedSubtitleTrack = SubtitleTracks.FirstOrDefault(s => s.IsSelected);

        AudioTrackSummary = SelectedAudioTrack != null ? SelectedAudioTrack.DisplayName : (AudioTracks.Count > 0 ? AudioTracks[0].DisplayName : "Âm thanh");
        SubtitleTrackSummary = SelectedSubtitleTrack != null ? SelectedSubtitleTrack.DisplayName : "Tắt";

        OnPropertyChanged(nameof(AudioTracks));
        OnPropertyChanged(nameof(SubtitleTracks));
        OnPropertyChanged(nameof(HasMultipleAudioTracks));
        OnPropertyChanged(nameof(HasSubtitles));
        OnPropertyChanged(nameof(AudioTrackSummary));
        OnPropertyChanged(nameof(SubtitleTrackSummary));
    }

    // ==========================================
    // TIẾN ĐỘ & TUA VIDEO (SEEKBAR)
    // ==========================================

    [ObservableProperty]
    private double _videoSeekPosition = 0; // 0% - 100%

    partial void OnVideoSeekPositionChanged(double value)
    {
        if (_isInternalSeekUpdating) return;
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
    private bool _isScrubbingDragging = false;

    // ==========================================
    // ÂM LƯỢNG & ĐỘ SÁNG (HỖ TRỢ VOLUME BOOST 200%)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoVolumeIcon))]
    [NotifyPropertyChangedFor(nameof(VideoVolumePercentText))]
    private double _videoVolume = 80.0;

    public string VideoVolumePercentText => $"{(int)VideoVolume}%";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoVolumeIcon))]
    private bool _isVideoMuted = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoBrightnessOverlayOpacity))]
    private double _videoBrightness = 100.0;

    public double VideoBrightnessOverlayOpacity => Math.Max(0.0, Math.Min(0.9, (100.0 - VideoBrightness) / 100.0));

    // ==========================================
    // KHÓA MÀN HÌNH (SCREEN LOCK CHUẨN MX PLAYER)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScreenLockIcon))]
    [NotifyPropertyChangedFor(nameof(ScreenLockTooltip))]
    [NotifyPropertyChangedFor(nameof(IsControlsAvailable))]
    private bool _isScreenLocked = false;

    public string ScreenLockIcon => IsScreenLocked ? "🔒" : "🔓";
    public string ScreenLockTooltip => IsScreenLocked ? "Màn hình đang khóa (Bấm để mở)" : "Khóa màn hình chống chạm nhầm";
    public bool IsControlsAvailable => !IsScreenLocked && IsVideoControlsVisible;

    [RelayCommand]
    public void ToggleScreenLock()
    {
        IsScreenLocked = !IsScreenLocked;
        OnPropertyChanged(nameof(IsScreenLocked));
        OnPropertyChanged(nameof(ScreenLockIcon));
        OnPropertyChanged(nameof(ScreenLockTooltip));
        OnPropertyChanged(nameof(IsControlsAvailable));

        if (IsScreenLocked)
        {
            ShowVideoGestureHud("🔒", "ĐÃ KHÓA MÀN HÌNH", 0, showProgress: false);
        }
        else
        {
            ShowVideoGestureHud("🔓", "ĐÃ MỞ KHÓA MÀN HÌNH", 0, showProgress: false);
            ResetVideoAutoHideTimer();
        }
    }

    // ==========================================
    // TỶ LỆ KHUNG HÌNH (ASPECT RATIO MODES)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoStretchMode))]
    [NotifyPropertyChangedFor(nameof(AspectRatioButtonText))]
    private string _aspectRatioMode = "Fit"; // "Fit", "Crop", "Stretch"

    public Avalonia.Media.Stretch VideoStretchMode => AspectRatioMode switch
    {
        "Crop" => Avalonia.Media.Stretch.UniformToFill,
        "Stretch" => Avalonia.Media.Stretch.Fill,
        _ => Avalonia.Media.Stretch.Uniform
    };

    public string AspectRatioButtonText => AspectRatioMode switch
    {
        "Crop" => "📐 Cắt viền",
        "Stretch" => "📐 Giãn đầy",
        _ => "📐 Vừa khung"
    };

    [RelayCommand]
    public void CycleAspectRatio()
    {
        AspectRatioMode = AspectRatioMode switch
        {
            "Fit" => "Crop",
            "Crop" => "Stretch",
            _ => "Fit"
        };
        OnPropertyChanged(nameof(AspectRatioMode));
        OnPropertyChanged(nameof(VideoStretchMode));
        OnPropertyChanged(nameof(AspectRatioButtonText));
        ShowVideoGestureHud("📐", AspectRatioButtonText, 0, showProgress: false);
    }

    // ==========================================
    // ĐỔI HƯỚNG XOAY (SMART ORIENTATION SENSOR)
    // ==========================================

    [ObservableProperty]
    private string _currentOrientationText = "🔄 Auto";

    [RelayCommand]
    public void CycleOrientation()
    {
        string next = CurrentOrientationText switch
        {
            "🔄 Auto" => "📲 Ngang",
            "📲 Ngang" => "📱 Dọc",
            _ => "🔄 Auto"
        };
        CurrentOrientationText = next;
        int mode = next switch
        {
            "📲 Ngang" => 1,
            "📱 Dọc" => 2,
            _ => 0
        };
        try
        {
            if (OperatingSystem.IsAndroid())
            {
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(mode);
                AndroidScreenControlService.SetOrientationMode?.Invoke(mode);
            }
        }
        catch { }
        ShowVideoGestureHud("🔄", next, 0, showProgress: false);
    }

    // ==========================================
    // TUA NHANH 2.0X KHI GIỮ MÀN HÌNH (LONG-PRESS 2X)
    // ==========================================

    private double _savedSpeedBeforeFastForward = 1.0;

    [ObservableProperty]
    private bool _isFastForwardActive = false;

    public void StartFastForward2x()
    {
        if (IsFastForwardActive) return;
        _savedSpeedBeforeFastForward = VideoPlaybackSpeed;
        IsFastForwardActive = true;
        SharedVideoPlaybackEngine.Instance.SetPlaybackSpeed(2.0);
        ShowVideoGestureHud("⏩", "2.0X (TUA NHANH)", 1.0, showProgress: false);
    }

    public void StopFastForward()
    {
        if (!IsFastForwardActive) return;
        IsFastForwardActive = false;
        SharedVideoPlaybackEngine.Instance.SetPlaybackSpeed(_savedSpeedBeforeFastForward);
        ShowVideoGestureHud("▶", $"{_savedSpeedBeforeFastForward:0.0}x", _savedSpeedBeforeFastForward / 2.0, showProgress: false);
    }

    // ==========================================
    // TOÀN MÀN HÌNH & TỐC ĐỘ PHÁT
    // ==========================================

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

    public string VideoVolumeIcon => IsVideoMuted || VideoVolume <= 0 ? "🔇" : (VideoVolume > 100 ? "🔊+" : (VideoVolume > 50 ? "🔊" : "🔉"));

    // ==========================================
    // A-B LOOPER (LẶP ĐOẠN)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LooperIcon))]
    [NotifyPropertyChangedFor(nameof(LooperStatusText))]
    private long? _looperPointAMs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LooperIcon))]
    [NotifyPropertyChangedFor(nameof(LooperStatusText))]
    private long? _looperPointBMs;

    public string LooperIcon => LooperPointAMs.HasValue && LooperPointBMs.HasValue ? "🔁 [A-B]" : (LooperPointAMs.HasValue ? "🔁 [A-?]" : "🔁");
    public string LooperStatusText => LooperPointAMs.HasValue && LooperPointBMs.HasValue
        ? $"A-B: {VideoMetadataParser.FormatDuration(LooperPointAMs.Value)} - {VideoMetadataParser.FormatDuration(LooperPointBMs.Value)}"
        : (LooperPointAMs.HasValue ? $"A: {VideoMetadataParser.FormatDuration(LooperPointAMs.Value)}" : "Lặp A-B");

    // ==========================================
    // THANH CÔNG CỤ NHANH MX PLAYER (QUICK ACTIONS BAR)
    // ==========================================

    [ObservableProperty]
    private bool _isQuickActionsExpanded = false;

    [RelayCommand]
    public void ToggleQuickActionsExpand()
    {
        IsQuickActionsExpanded = !IsQuickActionsExpanded;
    }

    [ObservableProperty]
    private bool _isNightModeActive = false;

    [RelayCommand]
    public void ToggleNightMode()
    {
        IsNightModeActive = !IsNightModeActive;
        if (IsNightModeActive)
        {
            VideoBrightness = 40.0;
            ShowVideoGestureHud("🌙", "Chế độ ban đêm: 40%", 0.4, showProgress: false);
        }
        else
        {
            VideoBrightness = 100.0;
            ShowVideoGestureHud("☀️", "Chế độ bình thường: 100%", 1.0, showProgress: false);
        }
    }

    [ObservableProperty]
    private int _sleepTimerMinutes = 0;

    [ObservableProperty]
    private string _sleepTimerText = "Hẹn giờ tắt";

    [RelayCommand]
    public void CycleSleepTimer()
    {
        SleepTimerMinutes = SleepTimerMinutes switch
        {
            0 => 15,
            15 => 30,
            30 => 60,
            _ => 0
        };
        SleepTimerText = SleepTimerMinutes > 0 ? $"{SleepTimerMinutes}p" : "Hẹn giờ tắt";
        string msg = SleepTimerMinutes > 0 ? $"Hẹn giờ tắt sau {SleepTimerMinutes} phút" : "Đã hủy hẹn giờ tắt";
        ShowVideoGestureHud("⏱️", msg, SleepTimerMinutes / 60.0, showProgress: false);
    }

    [ObservableProperty]
    private bool _isShuffleActive = false;

    [RelayCommand]
    public void ToggleShuffle()
    {
        IsShuffleActive = !IsShuffleActive;
        string msg = IsShuffleActive ? "Bật phát ngẫu nhiên" : "Tắt phát ngẫu nhiên";
        ShowVideoGestureHud("🔀", msg, 0, showProgress: false);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackgroundPlayBackgroundBrush))]
    [NotifyPropertyChangedFor(nameof(BackgroundPlayBorderBrush))]
    [NotifyPropertyChangedFor(nameof(BackgroundPlayIconForeground))]
    [NotifyPropertyChangedFor(nameof(BackgroundPlayTextForeground))]
    [NotifyPropertyChangedFor(nameof(BackgroundPlayStatusText))]
    [NotifyPropertyChangedFor(nameof(BackgroundPlayTooltip))]
    private bool _isBackgroundPlayActive = false;

    partial void OnIsBackgroundPlayActiveChanged(bool value)
    {
        SharedVideoPlaybackEngine.Instance.IsBackgroundPlayActive = value;
    }

    public Avalonia.Media.IBrush BackgroundPlayBackgroundBrush => IsBackgroundPlayActive
        ? Avalonia.Media.Brush.Parse("#0284C7")
        : Avalonia.Media.Brush.Parse("#40334155");

    public Avalonia.Media.IBrush BackgroundPlayBorderBrush => IsBackgroundPlayActive
        ? Avalonia.Media.Brush.Parse("#38BDF8")
        : Avalonia.Media.Brush.Parse("#64748B");

    public Avalonia.Media.IBrush BackgroundPlayIconForeground => IsBackgroundPlayActive
        ? Avalonia.Media.Brush.Parse("#38BDF8")
        : Avalonia.Media.Brush.Parse("#CBD5E1");

    public Avalonia.Media.IBrush BackgroundPlayTextForeground => IsBackgroundPlayActive
        ? Avalonia.Media.Brush.Parse("#38BDF8")
        : Avalonia.Media.Brush.Parse("#CBD5E1");

    public string BackgroundPlayStatusText => IsBackgroundPlayActive ? "Phát nền: BẬT" : "Phát nền";

    public string BackgroundPlayTooltip => IsBackgroundPlayActive
        ? "Phát ở chế độ nền: ĐANG BẬT (Âm thanh vẫn tiếp tục phát khi thu nhỏ ứng dụng)"
        : "Phát ở chế độ nền: ĐANG TẮT (Tự động tạm dừng khi thu nhỏ ứng dụng)";

    [RelayCommand]
    public void ToggleBackgroundPlay()
    {
        IsBackgroundPlayActive = !IsBackgroundPlayActive;
        string msg = IsBackgroundPlayActive ? "Phát nền: BẬT" : "Phát nền: TẮT";
        ShowVideoGestureHud("🎧", msg, 0, showProgress: false);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoopModeIcon))]
    private int _loopMode = 1;

    public string LoopModeIcon => LoopMode switch
    {
        1 => "🔁 1",
        2 => "🔁 All",
        _ => "🔁"
    };

    [RelayCommand]
    public void CycleLoopMode()
    {
        LoopMode = (LoopMode + 1) % 3;
        OnPropertyChanged(nameof(LoopModeIcon));
        string msg = LoopMode switch
        {
            1 => "Lặp lại: 1 Video",
            2 => "Lặp lại: Toàn bộ",
            _ => "Tắt lặp lại"
        };
        ShowVideoGestureHud("🔁", msg, 0, showProgress: false);
    }

    [RelayCommand]
    public void BoostVolumeStep()
    {
        double next = VideoVolume switch
        {
            < 100 => 100,
            < 150 => 150,
            < 200 => 200,
            _ => 80
        };
        SetVideoVolume(next);
        ShowVideoGestureHud("🎚️", $"Âm lượng: {(int)next}%", next / 200.0);
    }

    // ==========================================
    // DẤU TRANG VIDEO (VIDEO BOOKMARKS - CHUẨN XÁC TỪNG MILI GIÂY)
    // ==========================================

    public ObservableCollection<VideoBookmarkItem> CurrentVideoBookmarks { get; } = new();

    public bool HasCurrentVideoBookmarks => CurrentVideoBookmarks.Count > 0;

    public int CurrentVideoBookmarksCount => CurrentVideoBookmarks.Count;

    [ObservableProperty]
    private bool _isBookmarkListPopupOpen = false;

    [ObservableProperty]
    private string _newBookmarkMemo = string.Empty;

    public void RefreshCurrentVideoBookmarks()
    {
        CurrentVideoBookmarks.Clear();
        if (!string.IsNullOrWhiteSpace(PlayingVideoPath))
        {
            var list = VideoBookmarkStore.Instance.GetBookmarksForVideo(PlayingVideoPath);
            foreach (var b in list)
            {
                CurrentVideoBookmarks.Add(b);
            }
        }
        OnPropertyChanged(nameof(CurrentVideoBookmarks));
        OnPropertyChanged(nameof(HasCurrentVideoBookmarks));
        OnPropertyChanged(nameof(CurrentVideoBookmarksCount));
    }

    [RelayCommand]
    public void AddBookmarkCurrentPosition()
    {
        if (string.IsNullOrWhiteSpace(PlayingVideoPath)) return;
        long posMs = VideoCurrentPlaybackMs > 0 ? VideoCurrentPlaybackMs : SharedVideoPlaybackEngine.Instance.CurrentPositionMs;
        long durMs = VideoDurationMs > 0 ? VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
        var bm = VideoBookmarkStore.Instance.AddBookmark(PlayingVideoPath, PlayingVideoTitle, posMs, durMs, NewBookmarkMemo);
        NewBookmarkMemo = string.Empty;
        RefreshCurrentVideoBookmarks();
        ShowVideoGestureHud("🔖", $"ĐÃ LƯU DẤU TRANG: {bm.FormattedTimeWithMs}", durMs > 0 ? (double)posMs / durMs : 0.0, showProgress: false);
    }

    [RelayCommand]
    public void ToggleBookmarkListPopup()
    {
        IsBookmarkListPopupOpen = !IsBookmarkListPopupOpen;
        if (IsBookmarkListPopupOpen)
        {
            RefreshCurrentVideoBookmarks();
        }
    }

    [RelayCommand]
    public void CloseBookmarkListPopup()
    {
        IsBookmarkListPopupOpen = false;
    }

    [RelayCommand]
    public void SeekToBookmark(VideoBookmarkItem? item)
    {
        if (item == null) return;
        VideoCurrentPlaybackMs = item.PositionMs;
        VideoCurrentTimeText = VideoMetadataParser.FormatDuration(item.PositionMs);
        VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
        double effectiveDuration = VideoDurationMs > 0 ? VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
        if (effectiveDuration > 0)
        {
            _isInternalSeekUpdating = true;
            VideoSeekPosition = Math.Clamp((double)item.PositionMs / effectiveDuration * 100.0, 0.0, 100.0);
            _isInternalSeekUpdating = false;
        }
        SharedVideoPlaybackEngine.Instance.SeekToMs(item.PositionMs);
        ShowVideoGestureHud("🔖", $"DẤU TRANG: {item.FormattedTimeWithMs}", effectiveDuration > 0 ? (double)item.PositionMs / effectiveDuration : 0.0, showProgress: false);
        IsBookmarkListPopupOpen = false;
    }

    [RelayCommand]
    public void RemoveBookmark(VideoBookmarkItem? item)
    {
        if (item == null) return;
        VideoBookmarkStore.Instance.RemoveBookmark(item.Id);
        RefreshCurrentVideoBookmarks();
    }

    [RelayCommand]
    public void ClearAllCurrentVideoBookmarks()
    {
        if (string.IsNullOrWhiteSpace(PlayingVideoPath)) return;
        VideoBookmarkStore.Instance.ClearBookmarksForVideo(PlayingVideoPath);
        RefreshCurrentVideoBookmarks();
    }

    // ==========================================
    // GESTURE HUD FEEDBACK (GLASSMORPHISM)
    // ==========================================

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

    private CancellationTokenSource? _gestureHudCts;
    private CancellationTokenSource? _autoHideCts;
    private bool _isInternalSeekUpdating = false;
    private long _lastSavedHistoryMs = 0;

    public long LastVideoOpenedTick { get; private set; } = 0;

    // ==========================================
    // ACTION CALLBACKS ĐIỀU HƯỚNG TỪ HOST VIEW
    // ==========================================

    public Action? RequestPreviousVideo { get; set; }
    public Action? RequestNextVideo { get; set; }
    public Action? RequestAutoNextVideo { get; set; }
    public Action? RequestClose { get; set; }
    public Action<bool>? RequestFullScreenChanged { get; set; }

    // ==========================================
    // CÁC HÀM PHÁT VIDEO & ĐIỀU KHIỂN
    // ==========================================

    public async Task PlayVideoAsync(string videoPath, string? title = null, long startPositionMs = -1)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

        StopVideo();

        SharedVideoPlaybackEngine.Instance.IsBackgroundPlayActive = IsBackgroundPlayActive;

        PlayingVideoPath = videoPath;
        PlayingVideoTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(videoPath) : title;
        IsPlayerVisible = true;
        IsVideoControlsVisible = true;
        IsVideoTrueFullScreen = false;
        VideoBrightness = 100.0;
        IsNightModeActive = false;
        IsQuickActionsExpanded = false;
        IsVideoGestureHudVisible = false;
        IsScreenLocked = false;
        LastVideoOpenedTick = Environment.TickCount64;

        long durMs = VideoThumbnailService.GetVideoDurationMs(videoPath);
        string durText = VideoMetadataParser.FormatDuration(durMs);
        VideoDurationMs = durMs;
        VideoDurationText = durText;

        RefreshCurrentVideoBookmarks();

        // Tự động khôi phục vị trí xem dở từ Video History nếu không truyền vị trí cụ thể
        long resumePosMs = startPositionMs >= 0 ? startPositionMs : VideoHistoryStore.Instance.GetLastPosition(videoPath);
        if (resumePosMs > 0 && durMs > 0 && resumePosMs >= durMs - 2000)
        {
            resumePosMs = 0;
        }

        VideoCurrentPlaybackMs = resumePosMs;
        VideoCurrentTimeText = VideoMetadataParser.FormatDuration(resumePosMs);
        VideoSeekPosition = durMs > 0 ? (double)resumePosMs / durMs * 100.0 : 0;
        VideoSeekTimeText = durMs > 0 ? $"{VideoCurrentTimeText} / {durText}" : "00:00";
        _lastSavedHistoryMs = resumePosMs;

        // Lưu lịch sử xem
        VideoHistoryStore.Instance.AddOrUpdate(videoPath, PlayingVideoTitle, resumePosMs, durMs);

        // Nạp poster ban đầu
        try
        {
            var poster = VideoThumbnailService.GetVideoThumbnail(videoPath, 640, 640, out _, out _);
            if (poster != null)
            {
                VideoFrameBitmap = poster;
            }
        }
        catch { }

        // Khởi động phát qua Single Source Engine (SharedVideoPlaybackEngine)
        _ = SharedVideoPlaybackEngine.Instance.StartPlaybackAsync(
            videoPath,
            onFrameRendered: bmp =>
            {
                if (IsPlayerVisible)
                {
                    VideoFrameBitmap = bmp;
                }
            },
            onPositionChanged: (curMs, durationMs, pct) =>
            {
                if (!_isInternalSeekUpdating && !IsScrubbingDragging)
                {
                    _isInternalSeekUpdating = true;
                    try
                    {
                        VideoCurrentPlaybackMs = curMs;
                        VideoCurrentTimeText = VideoMetadataParser.FormatDuration(curMs);
                        VideoSeekPosition = pct;
                        VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
                    }
                    finally
                    {
                        _isInternalSeekUpdating = false;
                    }
                }

                // Định kỳ lưu tiến độ xem video mỗi 4 giây
                if (Math.Abs(curMs - _lastSavedHistoryMs) >= 4000)
                {
                    _lastSavedHistoryMs = curMs;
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
            startPositionMs: resumePosMs,
            looperPointAMs: LooperPointAMs,
            looperPointBMs: LooperPointBMs);

        await Task.CompletedTask;
    }

    public void StopVideo()
    {
        _autoHideCts?.Cancel();
        _autoHideCts?.Dispose();
        _autoHideCts = null;

        if (!string.IsNullOrWhiteSpace(PlayingVideoPath))
        {
            VideoHistoryStore.Instance.AddOrUpdate(PlayingVideoPath, PlayingVideoTitle, VideoCurrentPlaybackMs, VideoDurationMs);
        }

        // Tự động giải phóng hướng màn hình về cảm biến hệ thống khi tắt video
        CurrentOrientationText = "🔄 Auto";
        try
        {
            if (OperatingSystem.IsAndroid())
            {
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(0);
                AndroidScreenControlService.SetOrientationMode?.Invoke(0);
            }
        }
        catch { }

        SharedVideoPlaybackEngine.Instance.Stop();

        VideoFrameBitmap = null;
        IsPlayerVisible = false;
        IsVideoPlaying = false;
        IsVideoTrueFullScreen = false;
        IsQuickActionsExpanded = false;
        IsBookmarkListPopupOpen = false;
        PlayingVideoPath = string.Empty;
        PlayingVideoTitle = string.Empty;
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

        targetMs = Math.Clamp(targetMs, 0, effectiveDuration);
        VideoCurrentPlaybackMs = targetMs;

        SharedVideoPlaybackEngine.Instance.SeekToMs(targetMs);

        _isInternalSeekUpdating = true;
        try
        {
            VideoSeekPosition = (double)targetMs / effectiveDuration * 100.0;
            VideoCurrentTimeText = VideoMetadataParser.FormatDuration(targetMs);
            VideoSeekTimeText = $"{VideoCurrentTimeText} / {VideoDurationText}";
        }
        finally
        {
            _isInternalSeekUpdating = false;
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
    public void ToggleLooperPoint()
    {
        if (!LooperPointAMs.HasValue)
        {
            LooperPointAMs = VideoCurrentPlaybackMs;
            LooperPointBMs = null;
            ShowVideoGestureHud("🔁", $"Điểm A: {VideoMetadataParser.FormatDuration(LooperPointAMs.Value)}", 0.5, showProgress: false);
        }
        else if (!LooperPointBMs.HasValue)
        {
            if (VideoCurrentPlaybackMs > LooperPointAMs.Value)
            {
                LooperPointBMs = VideoCurrentPlaybackMs;
                SharedVideoPlaybackEngine.Instance.SetLooper(LooperPointAMs, LooperPointBMs);
                ShowVideoGestureHud("🔁", $"Lặp A-B: {VideoMetadataParser.FormatDuration(LooperPointAMs.Value)} - {VideoMetadataParser.FormatDuration(LooperPointBMs.Value)}", 1.0, showProgress: false);
            }
            else
            {
                LooperPointAMs = VideoCurrentPlaybackMs;
                ShowVideoGestureHud("🔁", $"Đặt lại A: {VideoMetadataParser.FormatDuration(LooperPointAMs.Value)}", 0.5, showProgress: false);
            }
        }
        else
        {
            LooperPointAMs = null;
            LooperPointBMs = null;
            SharedVideoPlaybackEngine.Instance.SetLooper(null, null);
            ShowVideoGestureHud("🔁", "Tắt lặp A-B", 0.0, showProgress: false);
        }

        OnPropertyChanged(nameof(LooperIcon));
        OnPropertyChanged(nameof(LooperStatusText));
    }

    [RelayCommand]
    public void ClearLooper()
    {
        LooperPointAMs = null;
        LooperPointBMs = null;
        SharedVideoPlaybackEngine.Instance.SetLooper(null, null);
        OnPropertyChanged(nameof(LooperIcon));
        OnPropertyChanged(nameof(LooperStatusText));
        ShowVideoGestureHud("🔁", "Đã xóa lặp A-B", 0.0, showProgress: false);
    }

    [RelayCommand]
    public void ToggleVideoTrueFullScreen()
    {
        IsVideoTrueFullScreen = !IsVideoTrueFullScreen;
        OnPropertyChanged(nameof(IsVideoTrueFullScreen));
        OnPropertyChanged(nameof(VideoTrueFullScreenIcon));
        OnPropertyChanged(nameof(VideoTrueFullScreenTooltip));
        OnPropertyChanged(nameof(IsVideoTopControlsVisible));

        RequestFullScreenChanged?.Invoke(IsVideoTrueFullScreen);

        if (IsVideoTrueFullScreen)
        {
            ResetVideoAutoHideTimer();
        }
        else
        {
            // Khi thoát Toàn màn hình (True FullScreen) -> Tự động trả hướng màn hình về cảm biến hệ thống
            CurrentOrientationText = "🔄 Auto";
            try
            {
                if (OperatingSystem.IsAndroid())
                {
                    SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(0);
                    AndroidScreenControlService.SetOrientationMode?.Invoke(0);
                }
            }
            catch { }
        }
    }

    [RelayCommand]
    public void ToggleVideoControlsOverlay()
    {
        IsVideoControlsVisible = !IsVideoControlsVisible;
        OnPropertyChanged(nameof(IsVideoControlsVisible));
        OnPropertyChanged(nameof(IsVideoTopControlsVisible));
        OnPropertyChanged(nameof(IsControlsAvailable));

        if (IsVideoControlsVisible)
        {
            ResetVideoAutoHideTimer();
        }
    }

    [RelayCommand]
    public void PlayPreviousVideo()
    {
        RequestPreviousVideo?.Invoke();
    }

    [RelayCommand]
    public void PlayNextVideo()
    {
        RequestNextVideo?.Invoke();
    }

    [RelayCommand]
    public void ClosePlayer()
    {
        StopVideo();

        SharedVideoPlaybackEngine.Instance.IsBackgroundPlayActive = IsBackgroundPlayActive;
        RequestClose?.Invoke();
    }

    [RelayCommand]
    public void SetVideoOrientationLandscape()
    {
        try
        {
            if (OperatingSystem.IsAndroid())
            {
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(1);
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
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(2);
                AndroidScreenControlService.SetOrientationMode?.Invoke(2);
            }
        }
        catch { }
    }

    public Avalonia.Media.IBrush VideoGestureHudBarBrush => VideoVolume > 100.0 && VideoGestureHudIcon.Contains("🔊")
        ? Avalonia.Media.Brushes.OrangeRed
        : Avalonia.Media.Brush.Parse("#38BDF8");

    public void SeekRelative10s(bool forward)
    {
        long delta = forward ? 10000 : -10000;
        long dur = VideoDurationMs > 0 ? VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
        if (dur <= 0) return;
        long target = Math.Clamp(VideoCurrentPlaybackMs + delta, 0, dur);
        SeekVideoToMs(target);
        string icon = forward ? "⏩" : "⏪";
        string text = forward ? "+10s" : "-10s";
        ShowVideoGestureHud(icon, $"{text} ({VideoMetadataParser.FormatDuration(target)})", (double)target / Math.Max(1, dur));
    }

    public void SetVideoVolume(double volume)
    {
        volume = Math.Clamp(volume, 0.0, 200.0);
        VideoVolume = volume;
        if (volume > 0 && IsVideoMuted)
        {
            IsVideoMuted = false;
        }
        SharedVideoPlaybackEngine.Instance.SetVolume(volume);
        SharedVideoPlaybackEngine.Instance.SetMute(IsVideoMuted);
        OnPropertyChanged(nameof(VideoVolumeIcon));
        OnPropertyChanged(nameof(VideoVolumePercentText));
        OnPropertyChanged(nameof(VideoGestureHudBarBrush));
    }

    public void ResetVideoAutoHideTimer()
    {
        _autoHideCts?.Cancel();
        _autoHideCts = new CancellationTokenSource();
        var ct = _autoHideCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(4200, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested && IsVideoControlsVisible && IsVideoPlaying)
                    {
                        IsVideoControlsVisible = false;
                        OnPropertyChanged(nameof(IsVideoControlsVisible));
                        OnPropertyChanged(nameof(IsVideoTopControlsVisible));
                        OnPropertyChanged(nameof(IsControlsAvailable));
                    }
                });
            }
            catch { }
        });
    }

    public void ShowVideoGestureHud(string icon, string text, double progress, bool showProgress = true)
    {
        VideoGestureHudIcon = icon;
        VideoGestureHudText = text;
        VideoGestureHudProgress = Math.Clamp(progress, 0.0, 1.0);
        IsVideoGestureHudProgressVisible = showProgress;
        IsVideoGestureHudVisible = true;

        _gestureHudCts?.Cancel();
        _gestureHudCts = new CancellationTokenSource();
        var ct = _gestureHudCts.Token;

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

    // ==========================================
    // CÁC LỆNH ĐIỀU KHIỂN TRACK (AUDIO & SUBTITLE)
    // ==========================================

    [RelayCommand]
    public void SelectAudioTrack(VideoTrackInfo? track)
    {
        if (track == null) return;
        SharedVideoPlaybackEngine.Instance.SelectAudioTrack(track.Id);
        ShowVideoGestureHud("🎵", $"ÂM THANH: {track.DisplayName}", 0, showProgress: false);
    }

    [RelayCommand]
    public void SelectSubtitleTrack(VideoTrackInfo? track)
    {
        int sid = track?.Id ?? 0;
        SharedVideoPlaybackEngine.Instance.SelectSubtitleTrack(sid);
        string text = sid > 0 ? $"PHỤ ĐỀ: {track!.DisplayName}" : "ĐÃ TẮT PHỤ ĐỀ";
        ShowVideoGestureHud("💬", text, 0, showProgress: false);
    }

    [RelayCommand]
    public void DisableSubtitle()
    {
        SharedVideoPlaybackEngine.Instance.SelectSubtitleTrack(0);
        ShowVideoGestureHud("💬", "ĐÃ TẮT PHỤ ĐỀ", 0, showProgress: false);
    }

    [RelayCommand]
    public async Task PickExternalSubtitleAsync()
    {
        try
        {
            var topLevel = Avalonia.Application.Current?.ApplicationLifetime switch
            {
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop => desktop.MainWindow,
                Avalonia.Controls.ApplicationLifetimes.ISingleViewApplicationLifetime singleView => Avalonia.Controls.TopLevel.GetTopLevel(singleView.MainView),
                _ => null
            };

            if (topLevel?.StorageProvider != null)
            {
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
                {
                    Title = "Chọn tệp phụ đề rời cho video",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new Avalonia.Platform.Storage.FilePickerFileType("Phụ đề Video (*.srt, *.ass, *.ssa, *.vtt)")
                        {
                            Patterns = new[] { "*.srt", "*.ass", "*.ssa", "*.vtt" }
                        },
                        new Avalonia.Platform.Storage.FilePickerFileType("Tất cả tệp (*.*)")
                        {
                            Patterns = new[] { "*.*" }
                        }
                    }
                });

                if (files != null && files.Count > 0)
                {
                    string localPath = files[0].Path.LocalPath;
                    if (File.Exists(localPath))
                    {
                        bool ok = SharedVideoPlaybackEngine.Instance.AddExternalSubtitle(localPath);
                        ShowVideoGestureHud("💬", ok ? "ĐÃ NẠP PHỤ ĐỀ MỚI" : "LỖI NẠP PHỤ ĐỀ", 0, showProgress: false);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PickExternalSubtitle Error]: {ex.Message}");
        }
    }
}
