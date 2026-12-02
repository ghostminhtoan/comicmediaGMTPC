using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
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
    // TRẠNG THÁI HIỂN THỊ CƠ BẢN & MARGIN NEO HỆ THỐNG
    // ==========================================

    [ObservableProperty]
    private bool _isPlayerVisible = false;

    [ObservableProperty]
    private string _playingVideoPath = string.Empty;

    [ObservableProperty]
    private string _playingVideoTitle = string.Empty;

    [ObservableProperty]
    private Bitmap? _videoFrameBitmap;

    public bool IsOpenGlActive => SharedVideoPlaybackEngine.Instance.IsOpenGlActive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoPlayPauseIcon))]
    private bool _isVideoPlaying = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVideoTopControlsVisible))]
    [NotifyPropertyChangedFor(nameof(IsControlsAvailable))]
    private bool _isVideoControlsVisible = true;

    /// <summary>
    /// Hiển thị nút True Full Screen (Toàn màn hình thực sự - Ẩn toàn bộ thanh tiêu đề và thanh điều hướng).
    /// Bật true mặc định để người dùng luôn có nút toàn màn hình ở mọi chế độ phát (Thư viện, Ngoài explorer, Lọc ảnh).
    /// </summary>
    [ObservableProperty]
    private bool _isTrueFullScreenButtonVisible = true;

    /// <summary>
    /// Độ phân giải gốc của video (Chiều rộng và Chiều cao pixel).
    /// Dùng để nhận diện tỷ lệ khung hình và tự động xoay màn hình Ngang / Dọc khi bật Toàn màn hình.
    /// </summary>
    [ObservableProperty]
    private int _videoPixelWidth = 0;

    [ObservableProperty]
    private int _videoPixelHeight = 0;

    /// <summary>
    /// Callback đồng bộ trạng thái ẩn/hiện Controls sang Android Native Activity
    /// Giúp ẩn/hiện Status Bar (giờ, pin, wifi) chuẩn xác như MX Player.
    /// </summary>
    public static Action<bool>? AndroidControlsVisibilityChanged;

    partial void OnIsVideoControlsVisibleChanged(bool value)
    {
        AndroidControlsVisibilityChanged?.Invoke(value);
    }

    public bool IsVideoTopControlsVisible => !IsVideoTrueFullScreen || IsVideoControlsVisible;

    // --- Dynamic System Insets (Margin Top & Bottom tự động neo theo Android Window Insets, tối thiểu dời 40px tránh che nút) ---

    [ObservableProperty]
    private Thickness _topControlsMargin = OperatingSystem.IsAndroid() ? new Thickness(0, 64, 0, 0) : new Thickness(0, 0, 0, 0);

    [ObservableProperty]
    private Thickness _bottomControlsMargin = OperatingSystem.IsAndroid() ? new Thickness(0, 0, 0, 80) : new Thickness(0, 0, 0, 10);

    [ObservableProperty]
    private bool _isLandscape = false;

    /// <summary>
    /// Cập nhật Insets từ hệ thống Android (đã quy đổi sang Device Independent Pixels DIP).
    /// Giúp thanh điều khiển neo sát viền màn hình nhưng không bị che bởi Navigation Bar (Recent/Home/Back) hay Status Bar.
    /// Dời Top xuống thêm 40px và Bottom lên thêm 40px trên Android theo đúng yêu cầu người dùng.
    /// </summary>
    public void UpdateSystemInsets(double topDip, double bottomDip, double leftDip, double rightDip, bool isLandscape)
    {
        IsLandscape = isLandscape;
        double minTop = OperatingSystem.IsAndroid() ? 50.0 : 0.0;
        double minBottom = OperatingSystem.IsAndroid() ? 60.0 : 10.0;

        // Dời top xuống thêm 40 pixel và bottom lên thêm 40 pixel trên Android để không bị che bởi Status Bar và Navigation Bar
        double extraTop = OperatingSystem.IsAndroid() ? 40.0 : 0.0;
        double extraBottom = OperatingSystem.IsAndroid() ? 40.0 : 0.0;

        double finalTop = Math.Max(topDip + extraTop, minTop);
        double finalBottom = Math.Max(bottomDip + extraBottom, minBottom);

        if (isLandscape)
        {
            double safeHorizontal = OperatingSystem.IsAndroid() ? 24.0 : 0.0;
            double finalLeft = Math.Max(leftDip, safeHorizontal);
            double finalRight = Math.Max(rightDip, safeHorizontal);
            TopControlsMargin = new Thickness(finalLeft, finalTop, finalRight, 0);
            BottomControlsMargin = new Thickness(finalLeft, 0, finalRight, finalBottom);
        }
        else
        {
            TopControlsMargin = new Thickness(0, finalTop, 0, 0);
            BottomControlsMargin = new Thickness(0, 0, 0, finalBottom);
        }
        OnPropertyChanged(nameof(TopControlsMargin));
        OnPropertyChanged(nameof(BottomControlsMargin));
        OnPropertyChanged(nameof(IsLandscape));
    }

    // ==========================================
    // TÍNH NĂNG THU PHÓNG VIDEO (PINCH TO ZOOM & PAN)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVideoZoomed))]
    [NotifyPropertyChangedFor(nameof(VideoZoomPercentText))]
    private double _videoZoomScale = 1.0;

    [ObservableProperty]
    private double _videoPanOffsetX = 0.0;

    [ObservableProperty]
    private double _videoPanOffsetY = 0.0;

    public bool IsVideoZoomed => VideoZoomScale > 1.02;
    public string VideoZoomPercentText => $"{(int)Math.Round(VideoZoomScale * 100)}%";

    [RelayCommand]
    public void ResetZoom()
    {
        VideoZoomScale = 1.0;
        VideoPanOffsetX = 0.0;
        VideoPanOffsetY = 0.0;
        OnPropertyChanged(nameof(VideoZoomScale));
        OnPropertyChanged(nameof(VideoPanOffsetX));
        OnPropertyChanged(nameof(VideoPanOffsetY));
        OnPropertyChanged(nameof(IsVideoZoomed));
        OnPropertyChanged(nameof(VideoZoomPercentText));
        ShowVideoGestureHud("🔍", "100% (Thu phóng gốc)", 0, showProgress: false);
    }

    public void ApplyZoomDelta(double scaleFactor)
    {
        double newScale = Math.Clamp(VideoZoomScale * scaleFactor, 1.0, 5.0);
        if (Math.Abs(newScale - VideoZoomScale) < 0.001) return;

        VideoZoomScale = newScale;
        if (newScale <= 1.02)
        {
            VideoPanOffsetX = 0;
            VideoPanOffsetY = 0;
        }
        OnPropertyChanged(nameof(VideoZoomScale));
        OnPropertyChanged(nameof(IsVideoZoomed));
        OnPropertyChanged(nameof(VideoZoomPercentText));
        ShowVideoGestureHud("🔍", VideoZoomPercentText, (newScale - 1.0) / 4.0, showProgress: true);
    }

    public void ApplyPanDelta(double dx, double dy)
    {
        if (VideoZoomScale <= 1.02) return;
        VideoPanOffsetX += dx;
        VideoPanOffsetY += dy;
        OnPropertyChanged(nameof(VideoPanOffsetX));
        OnPropertyChanged(nameof(VideoPanOffsetY));
    }

    // ==========================================
    // CẤU HÌNH BỘ GIẢI MÃ & BỘ LỌC HÌNH ẢNH (DECODER & VIDEO FILTERS)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DecoderModeText))]
    [NotifyPropertyChangedFor(nameof(DecoderModeForeground))]
    [NotifyPropertyChangedFor(nameof(DecoderModeTooltip))]
    private string _decoderMode = "Auto"; // "Auto", "HW+", "HW", "SW"

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DecoderModeText))]
    [NotifyPropertyChangedFor(nameof(DecoderModeForeground))]
    [NotifyPropertyChangedFor(nameof(DecoderModeTooltip))]
    private string _activeDecoderMode = "HW"; // "HW+", "HW", "SW"

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GpuPowerSaverText))]
    [NotifyPropertyChangedFor(nameof(GpuPowerSaverIcon))]
    private bool _isGpuPowerSaverActive = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DebandFilterText))]
    [NotifyPropertyChangedFor(nameof(DebandFilterIcon))]
    private bool _isDebandFilterActive = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SharpenFilterText))]
    [NotifyPropertyChangedFor(nameof(SharpenFilterIcon))]
    private bool _isSharpenFilterActive = false;

    public string DecoderModeText => ActiveDecoderMode;

    public string DecoderModeForeground => ActiveDecoderMode switch
    {
        "HW+" => "#38BDF8", // Xanh ngọc nổi bật
        "HW" => "#10B981",  // Xanh lục an toàn
        "SW" => "#F59E0B",  // Vàng cam CPU mượt mà
        _ => "#E2E8F0"
    };

    public string DecoderModeTooltip => $"Chế độ giải mã hiện tại: {ActiveDecoderMode} (Cấu hình: {DecoderMode})\nNhấp chuột để đổi chế độ SW / HW / HW+ (Tự động nhớ cấu hình và Fallback nếu thiếu GPU Driver)";

    public string GpuPowerSaverText => IsGpuPowerSaverActive ? "Tiết kiệm GPU: Bật (Mượt 4K, 7% GPU)" : "Tiết kiệm GPU: Tắt (Gốc)";
    public string GpuPowerSaverIcon => IsGpuPowerSaverActive ? "⚡" : "🔋";

    public string DebandFilterText => IsDebandFilterActive ? "Khử nhiễu làm mịn: Bật" : "Khử nhiễu làm mịn: Tắt";
    public string DebandFilterIcon => IsDebandFilterActive ? "✨" : "🌫️";

    public string SharpenFilterText => IsSharpenFilterActive ? "Tăng sắc nét: Bật" : "Tăng sắc nét: Tắt";
    public string SharpenFilterIcon => IsSharpenFilterActive ? "🔪" : "🔍";

    [RelayCommand]
    public async Task CycleDecoderModeAsync()
    {
        string next = DecoderMode switch
        {
            "Auto" => "HW+",
            "HW+" => "HW",
            "HW" => "SW",
            "SW" => "Auto",
            _ => "Auto"
        };
        await SetDecoderModeAsync(next);
    }

    [RelayCommand]
    public async Task SetDecoderModeAsync(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) mode = "Auto";
        DecoderMode = mode;
        VideoPlayerSettingsStore.Instance.SaveDecoderMode(mode);

        await ApplyDecoderAndFilterSettingsAsync();
    }

    [RelayCommand]
    public async Task ToggleGpuPowerSaverAsync()
    {
        IsGpuPowerSaverActive = !IsGpuPowerSaverActive;
        SaveVideoFiltersToStore();
        await ApplyDecoderAndFilterSettingsAsync();
    }

    [RelayCommand]
    public async Task ToggleDebandFilterAsync()
    {
        IsDebandFilterActive = !IsDebandFilterActive;
        SaveVideoFiltersToStore();
        await ApplyDecoderAndFilterSettingsAsync();
    }

    [RelayCommand]
    public async Task ToggleSharpenFilterAsync()
    {
        IsSharpenFilterActive = !IsSharpenFilterActive;
        SaveVideoFiltersToStore();
        await ApplyDecoderAndFilterSettingsAsync();
    }

    private void SaveVideoFiltersToStore()
    {
        VideoPlayerSettingsStore.Instance.SaveVideoFilters(IsGpuPowerSaverActive, IsDebandFilterActive, IsSharpenFilterActive);
    }

    private async Task ApplyDecoderAndFilterSettingsAsync()
    {
        if (IsPlayerVisible && !string.IsNullOrWhiteSpace(PlayingVideoPath))
        {
            await SharedVideoPlaybackEngine.Instance.ChangeDecoderSettingsAsync(
                DecoderMode,
                IsGpuPowerSaverActive,
                IsDebandFilterActive,
                IsSharpenFilterActive);

            ActiveDecoderMode = SharedVideoPlaybackEngine.Instance.ResolvedDecoderMode;
            ShowVideoGestureHud("⚙️", $"Giải mã: {ActiveDecoderMode} (Cấu hình: {DecoderMode})", 0, showProgress: false);
        }
    }

    // ==========================================
    // MENU BA CHẤM DỌC ⋮ (MORE OPTIONS OVERLAY MENU)
    // ==========================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWindowsNativeD3d11))]
    private bool _isMoreMenuPopupOpen = false;

    // Giữ NativeHost luôn sống cố định theo nền tảng (tránh DestroyWindow giữa chừng gây crash 0xc0000005 khi mở/đóng popup)
    public bool IsWindowsNativeD3d11 =>
        OperatingSystem.IsWindows() ||
        (OperatingSystem.IsAndroid() && SharedVideoPlaybackEngine.AndroidCreateNativeSurfaceHost != null);

    [RelayCommand]
    public void ToggleMoreMenuPopup()
    {
        IsMoreMenuPopupOpen = !IsMoreMenuPopupOpen;
        if (IsMoreMenuPopupOpen)
        {
            IsPlaylistPopupOpen = false;
            IsBookmarkListPopupOpen = false;
            ResetVideoAutoHideTimer();
        }
    }

    [RelayCommand]
    public void CloseMoreMenuPopup()
    {
        IsMoreMenuPopupOpen = false;
    }

    // ==========================================
    // DANH SÁCH PHÁT VIDEO (PLAYLIST / QUEUE)
    // ==========================================

    public ObservableCollection<VideoPlaylistItemModel> Playlist { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlaylistCount))]
    [NotifyPropertyChangedFor(nameof(HasPlaylist))]
    private int _currentPlaylistIndex = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWindowsNativeD3d11))]
    private bool _isPlaylistPopupOpen = false;

    public int PlaylistCount => Playlist.Count;
    public bool HasPlaylist => Playlist.Count > 0;

    [RelayCommand]
    public void TogglePlaylistPopup()
    {
        IsPlaylistPopupOpen = !IsPlaylistPopupOpen;
        if (IsPlaylistPopupOpen)
        {
            IsMoreMenuPopupOpen = false;
            IsBookmarkListPopupOpen = false;
            ResetVideoAutoHideTimer();
        }
    }

    [RelayCommand]
    public void ClosePlaylistPopup()
    {
        IsPlaylistPopupOpen = false;
    }

    [RelayCommand]
    public async Task PlayPlaylistItemAsync(VideoPlaylistItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath) || !File.Exists(item.FilePath)) return;
        IsPlaylistPopupOpen = false;
        await PlayVideoAsync(item.FilePath, item.DisplayTitle);
    }

    [RelayCommand]
    public void MovePlaylistItemUp(VideoPlaylistItemModel? item)
    {
        if (item == null) return;
        int idx = Playlist.IndexOf(item);
        if (idx > 0)
        {
            Playlist.Move(idx, idx - 1);
            UpdateCurrentPlaylistIndex();
        }
    }

    [RelayCommand]
    public void MovePlaylistItemDown(VideoPlaylistItemModel? item)
    {
        if (item == null) return;
        int idx = Playlist.IndexOf(item);
        if (idx >= 0 && idx < Playlist.Count - 1)
        {
            Playlist.Move(idx, idx + 1);
            UpdateCurrentPlaylistIndex();
        }
    }

    [RelayCommand]
    public void RemoveFromPlaylist(VideoPlaylistItemModel? item)
    {
        if (item == null) return;
        int idx = Playlist.IndexOf(item);
        if (idx >= 0)
        {
            Playlist.RemoveAt(idx);
            UpdateCurrentPlaylistIndex();
            OnPropertyChanged(nameof(PlaylistCount));
            OnPropertyChanged(nameof(HasPlaylist));
            ShowVideoGestureHud("📋", "ĐÃ XÓA KHỎI DANH SÁCH", 0, showProgress: false);
        }
    }

    [ObservableProperty]
    private bool _isDeleteFileConfirmOpen = false;

    [ObservableProperty]
    private VideoPlaylistItemModel? _pendingDeleteVideoItem;

    [RelayCommand]
    public void RequestDeleteVideoFile(VideoPlaylistItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;
        PendingDeleteVideoItem = item;
        IsDeleteFileConfirmOpen = true;
    }

    [RelayCommand]
    public void CancelDeleteVideoFile()
    {
        IsDeleteFileConfirmOpen = false;
        PendingDeleteVideoItem = null;
    }

    [RelayCommand]
    public async Task ConfirmDeleteVideoFileAsync()
    {
        var item = PendingDeleteVideoItem;
        IsDeleteFileConfirmOpen = false;
        PendingDeleteVideoItem = null;

        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;

        string targetPath = item.FilePath;
        bool isCurrentPlaying = string.Equals(PlayingVideoPath, targetPath, StringComparison.OrdinalIgnoreCase);

        try
        {
            if (File.Exists(targetPath))
            {
                File.Delete(targetPath);
            }
        }
        catch (Exception ex)
        {
            ShowVideoGestureHud("❌", $"LỖI XÓA TỆP: {ex.Message}", 0, showProgress: false);
            return;
        }

        // Xóa khỏi playlist
        Playlist.Remove(item);
        UpdateCurrentPlaylistIndex();
        OnPropertyChanged(nameof(PlaylistCount));
        OnPropertyChanged(nameof(HasPlaylist));

        ShowVideoGestureHud("🗑️", "ĐÃ XÓA TỆP VIDEO VĨNH VIỄN", 0, showProgress: false);

        // Nếu file bị xóa chính là video đang phát, chuyển sang video tiếp theo hoặc đóng player
        if (isCurrentPlaying)
        {
            if (Playlist.Count > 0)
            {
                int nextIdx = Math.Clamp(CurrentPlaylistIndex, 0, Playlist.Count - 1);
                var nextItem = Playlist[nextIdx];
                await PlayVideoAsync(nextItem.FilePath, nextItem.DisplayTitle);
            }
            else
            {
                ClosePlayer();
            }
        }
    }

    /// <summary>
    /// Tự động quét toàn bộ các video cùng thư mục cha và nạp vào Danh sách phát (Playlist).
    /// Áp dụng Natural Sort để sắp xếp danh sách các tập chuẩn tự nhiên.
    /// </summary>
    public void EnsurePlaylistForVideo(string videoPath)
    {
        if (string.IsNullOrWhiteSpace(videoPath)) return;

        try
        {
            string? dir = Path.GetDirectoryName(videoPath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                string[] validExtensions = { ".mp4", ".mkv", ".webm", ".ts", ".avi", ".mov", ".flv", ".wmv", ".m4v", ".3gp" };
                var files = Directory.GetFiles(dir)
                    .Where(f => validExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f => f, NaturalSortComparer.Instance)
                    .ToList();

                if (files.Count > 0)
                {
                    Playlist.Clear();
                    int foundIdx = -1;
                    for (int i = 0; i < files.Count; i++)
                    {
                        string f = files[i];
                        bool isMatch = string.Equals(f, videoPath, StringComparison.OrdinalIgnoreCase);
                        if (isMatch) foundIdx = i;

                        Playlist.Add(new VideoPlaylistItemModel
                        {
                            FilePath = f,
                            Title = Path.GetFileName(f),
                            IsPlaying = isMatch
                        });
                    }

                    CurrentPlaylistIndex = foundIdx >= 0 ? foundIdx : 0;
                    OnPropertyChanged(nameof(PlaylistCount));
                    OnPropertyChanged(nameof(HasPlaylist));
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[EnsurePlaylistForVideo Error]: {ex.Message}");
        }

        // Fallback nếu không quét được thư mục cha: nạp 1 video hiện tại
        Playlist.Clear();
        Playlist.Add(new VideoPlaylistItemModel
        {
            FilePath = videoPath,
            Title = Path.GetFileName(videoPath),
            IsPlaying = true
        });
        CurrentPlaylistIndex = 0;
        OnPropertyChanged(nameof(PlaylistCount));
        OnPropertyChanged(nameof(HasPlaylist));
    }

    private void UpdateCurrentPlaylistIndex()
    {
        int idx = -1;
        for (int i = 0; i < Playlist.Count; i++)
        {
            if (string.Equals(Playlist[i].FilePath, PlayingVideoPath, StringComparison.OrdinalIgnoreCase))
            {
                Playlist[i].IsPlaying = true;
                idx = i;
            }
            else
            {
                Playlist[i].IsPlaying = false;
            }
        }
        CurrentPlaylistIndex = idx;
    }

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
        var settings = VideoPlayerSettingsStore.Instance.Settings;
        _loopMode = settings.LoopMode;
        _isBackgroundPlayActive = settings.IsBackgroundPlayActive;
        _decoderMode = settings.DecoderMode ?? "Auto";
        _isGpuPowerSaverActive = settings.IsGpuPowerSaverActive;
        _isDebandFilterActive = settings.IsDebandFilterActive;
        _isSharpenFilterActive = settings.IsSharpenFilterActive;
        _activeDecoderMode = MpvVideoPlayerService.ResolveEffectiveDecoderMode(_decoderMode, out _);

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
            if (RequestAutoNextVideo != null)
            {
                RequestAutoNextVideo.Invoke();
            }
            else if (Playlist.Count > 0)
            {
                PlayNextVideo();
            }
        }
        else // LoopMode == 0 (Tắt loop): đến video cuối danh sách thì dừng
        {
            if (RequestAutoNextVideo != null)
            {
                RequestAutoNextVideo.Invoke();
            }
            else if (Playlist.Count > 0 && CurrentPlaylistIndex >= 0 && CurrentPlaylistIndex < Playlist.Count - 1)
            {
                PlayNextVideo();
            }
            else
            {
                SharedVideoPlaybackEngine.Instance.Pause();
                IsVideoPlaying = false;
            }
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

    /// <summary>
    /// Tự động điều chỉnh hướng màn hình (Ngang hoặc Dọc) dựa theo tỷ lệ độ phân giải của video
    /// Khi bật Toàn màn hình (True Full Screen):
    /// - Video ngang (width >= height hoặc chưa xác định): Tự động xoay sang Ngang (SensorLandscape - mode 1)
    /// - Video dọc (height > width: Shorts, TikTok, Reels): Tự động xoay sang Dọc (SensorPortrait - mode 2)
    /// Khi tắt Toàn màn hình: Tự động trả về cảm biến tự động hệ thống (Sensor/Auto - mode 0).
    /// </summary>
    public void ApplyOrientationBasedOnResolution(bool isFullScreen)
    {
        if (!OperatingSystem.IsAndroid()) return;

        try
        {
            if (isFullScreen)
            {
                int w = VideoPixelWidth > 0 ? VideoPixelWidth : SharedVideoPlaybackEngine.Instance.OriginalWidth;
                int h = VideoPixelHeight > 0 ? VideoPixelHeight : SharedVideoPlaybackEngine.Instance.OriginalHeight;
                if (w <= 0 || h <= 0)
                {
                    if (VideoFrameBitmap != null)
                    {
                        w = VideoFrameBitmap.PixelSize.Width;
                        h = VideoFrameBitmap.PixelSize.Height;
                    }
                }

                // Nếu width >= height hoặc chưa có kích thước: Video Ngang (mode 1)
                // Nếu height > width: Video Dọc (mode 2)
                bool isLandscape = w <= 0 || h <= 0 || w >= h;
                int mode = isLandscape ? 1 : 2;
                CurrentOrientationText = isLandscape ? "📲 Ngang" : "📱 Dọc";
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(mode);
                AndroidScreenControlService.SetOrientationMode?.Invoke(mode);
            }
            else
            {
                CurrentOrientationText = "🔄 Auto";
                SharedVideoPlayerService.AndroidSetOrientationMode?.Invoke(0);
                AndroidScreenControlService.SetOrientationMode?.Invoke(0);
            }
        }
        catch { }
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

    public string VideoPlaybackSpeedText => $"{VideoPlaybackSpeed:0.##}x";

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

    public string QuickActionsExpandIcon => IsQuickActionsExpanded ? "❮" : "❯";
    public string QuickActionsExpandTooltip => IsQuickActionsExpanded ? "Thu gọn thanh công cụ" : "Mở rộng tính năng (xuống hàng dưới, không cần vuốt)";

    [RelayCommand]
    public void ToggleQuickActionsExpand()
    {
        IsQuickActionsExpanded = !IsQuickActionsExpanded;
        OnPropertyChanged(nameof(QuickActionsExpandIcon));
        OnPropertyChanged(nameof(QuickActionsExpandTooltip));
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
        VideoPlayerSettingsStore.Instance.SaveBackgroundPlay(IsBackgroundPlayActive);
        string msg = IsBackgroundPlayActive ? "Phát nền: BẬT" : "Phát nền: TẮT";
        ShowVideoGestureHud("🎧", msg, 0, showProgress: false);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoopModeIcon))]
    private int _loopMode = 2; // Mặc định: 2 (Loop All)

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
        VideoPlayerSettingsStore.Instance.SaveLoopMode(LoopMode);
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
    [NotifyPropertyChangedFor(nameof(IsWindowsNativeD3d11))]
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

        PlayingVideoPath = videoPath;
        PlayingVideoTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(videoPath) : title;

        // Tự động đảm bảo danh sách phát nạp toàn bộ video cùng thư mục cha trong nền để không nghẽn luồng khởi động
        if (Playlist.Count == 0 || !Playlist.Any(p => string.Equals(p.FilePath, videoPath, StringComparison.OrdinalIgnoreCase)))
        {
            _ = Task.Run(() =>
            {
                Dispatcher.UIThread.Post(() => EnsurePlaylistForVideo(videoPath));
            });
        }
        else
        {
            UpdateCurrentPlaylistIndex();
        }

        SharedVideoPlaybackEngine.Instance.IsBackgroundPlayActive = IsBackgroundPlayActive;

        IsPlayerVisible = true;
        IsVideoControlsVisible = true;
        IsVideoTrueFullScreen = false;
        VideoBrightness = 100.0;
        IsNightModeActive = false;
        IsQuickActionsExpanded = false;
        IsVideoGestureHudVisible = false;
        IsScreenLocked = false;
        LastVideoOpenedTick = Environment.TickCount64;

        OnPropertyChanged(nameof(IsVideoControlsVisible));
        OnPropertyChanged(nameof(IsVideoTopControlsVisible));
        OnPropertyChanged(nameof(IsControlsAvailable));
        ResetVideoAutoHideTimer();

        // Đọc trước kích thước video (Width & Height) để nhận diện tỷ lệ khung hình chuẩn xác
        try
        {
            if (VideoMetadataParser.GetVideoDimensions(videoPath, out int parsedW, out int parsedH) && parsedW > 0 && parsedH > 0)
            {
                VideoPixelWidth = parsedW;
                VideoPixelHeight = parsedH;
            }
        }
        catch { }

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

        // Lưu lịch sử xem trong nền
        _ = Task.Run(() =>
        {
            VideoHistoryStore.Instance.AddOrUpdate(videoPath, PlayingVideoTitle, resumePosMs, durMs);
        });

        // Khởi động phát qua Single Source Engine (SharedVideoPlaybackEngine)
        _ = SharedVideoPlaybackEngine.Instance.StartPlaybackAsync(
            videoPath,
            onFrameRendered: bmp =>
            {
                if (IsPlayerVisible)
                {
                    if (VideoPixelWidth <= 0 || VideoPixelHeight <= 0)
                    {
                        VideoPixelWidth = bmp.PixelSize.Width;
                        VideoPixelHeight = bmp.PixelSize.Height;
                    }
                    if (ReferenceEquals(VideoFrameBitmap, bmp))
                    {
                        OnPropertyChanged(nameof(VideoFrameBitmap));
                    }
                    else
                    {
                        VideoFrameBitmap = bmp;
                    }
                }
            },
            onDimensionsResolved: (w, h) =>
            {
                if (w > 0 && h > 0)
                {
                    VideoPixelWidth = w;
                    VideoPixelHeight = h;
                }
            },
            onPositionChanged: (curMs, durationMs, pct) =>
            {
                if (durationMs > 0 && Math.Abs(durationMs - VideoDurationMs) > 1000)
                {
                    VideoDurationMs = durationMs;
                    VideoDurationText = VideoMetadataParser.FormatDuration(durationMs);
                }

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
            looperPointBMs: LooperPointBMs,
            decoderMode: DecoderMode,
            gpuPowerSaver: IsGpuPowerSaverActive,
            deband: IsDebandFilterActive,
            sharpen: IsSharpenFilterActive);

        ActiveDecoderMode = SharedVideoPlaybackEngine.Instance.ResolvedDecoderMode;

        await Task.CompletedTask;
    }

    public void StopVideo()
    {
        _autoHideCts?.Cancel();
        _autoHideCts?.Dispose();
        _autoHideCts = null;

        if (!string.IsNullOrWhiteSpace(PlayingVideoPath))
        {
            VideoHistoryStore.Instance.AddOrUpdate(PlayingVideoPath, PlayingVideoTitle, VideoCurrentPlaybackMs, VideoDurationMs, flushSync: true);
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
            0.25 => 0.5,
            0.5 => 0.75,
            0.75 => 1.0,
            1.0 => 1.25,
            1.25 => 1.5,
            1.5 => 2.0,
            _ => 0.25
        };
        VideoPlaybackSpeed = next;
        SharedVideoPlaybackEngine.Instance.SetPlaybackSpeed(next);
        ShowVideoGestureHud("⏩", $"{next:0.##}x", next / 2.0, showProgress: false);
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

        ApplyOrientationBasedOnResolution(IsVideoTrueFullScreen);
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

    /// <summary>
    /// Kích hoạt cập nhật giao diện các thanh điều khiển (Top Bar & Bottom Bar Toolbar)
    /// </summary>
    public void RefreshControlsVisibility()
    {
        OnPropertyChanged(nameof(IsVideoControlsVisible));
        OnPropertyChanged(nameof(IsVideoTopControlsVisible));
        OnPropertyChanged(nameof(IsControlsAvailable));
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

    /// <summary>
    /// Đồng bộ hoá danh sách phát với thư mục bên ngoài (Library hoặc Dual Sort).
    /// </summary>
    public void SetPlaylist(IEnumerable<string> videoPaths, string currentVideoPath)
    {
        Playlist.Clear();
        int idx = 0;
        int foundIdx = -1;
        foreach (var p in videoPaths)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            bool isCurrent = string.Equals(p, currentVideoPath, StringComparison.OrdinalIgnoreCase);
            if (isCurrent) foundIdx = idx;
            Playlist.Add(new VideoPlaylistItemModel
            {
                FilePath = p,
                Title = Path.GetFileName(p),
                IsPlaying = isCurrent
            });
            idx++;
        }
        CurrentPlaylistIndex = foundIdx >= 0 ? foundIdx : 0;
        OnPropertyChanged(nameof(PlaylistCount));
        OnPropertyChanged(nameof(HasPlaylist));
    }

    [RelayCommand]
    public void PlayPreviousVideo()
    {
        if (RequestPreviousVideo != null)
        {
            RequestPreviousVideo.Invoke();
            return;
        }

        if (Playlist.Count > 1)
        {
            int curIdx = -1;
            for (int i = 0; i < Playlist.Count; i++)
            {
                if (string.Equals(Playlist[i].FilePath, PlayingVideoPath, StringComparison.OrdinalIgnoreCase))
                {
                    curIdx = i;
                    break;
                }
            }
            if (curIdx < 0) curIdx = CurrentPlaylistIndex >= 0 ? CurrentPlaylistIndex : 0;
            int prevIdx = curIdx > 0 ? curIdx - 1 : Playlist.Count - 1;
            var target = Playlist[prevIdx];
            _ = PlayVideoAsync(target.FilePath, target.DisplayTitle);
            return;
        }
    }

    [RelayCommand]
    public void PlayNextVideo()
    {
        if (RequestNextVideo != null)
        {
            RequestNextVideo.Invoke();
            return;
        }

        if (Playlist.Count > 1)
        {
            int curIdx = -1;
            for (int i = 0; i < Playlist.Count; i++)
            {
                if (string.Equals(Playlist[i].FilePath, PlayingVideoPath, StringComparison.OrdinalIgnoreCase))
                {
                    curIdx = i;
                    break;
                }
            }
            if (curIdx < 0) curIdx = CurrentPlaylistIndex >= 0 ? CurrentPlaylistIndex : 0;
            int nextIdx = (curIdx >= 0 && curIdx < Playlist.Count - 1) ? curIdx + 1 : 0;
            var target = Playlist[nextIdx];
            _ = PlayVideoAsync(target.FilePath, target.DisplayTitle);
            return;
        }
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
