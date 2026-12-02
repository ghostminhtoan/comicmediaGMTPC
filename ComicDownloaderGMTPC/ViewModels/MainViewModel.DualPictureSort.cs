// ====================================================================================================
// FILE SUMMARY: MainViewModel.DualPictureSort.cs
// ----------------------------------------------------------------------------------------------------
// VAI TRÒ & MỤC ĐÍCH:
//   Partial ViewModel quản lý công cụ Lọc & Phân Loại Ảnh Song Song (Dual Picture Sort) trên 2 bảng
//   thư mục độc lập, tối ưu hóa quy trình lọc ảnh rác, ảnh bìa và phân loại truyện.
//
// CÁC TÍNH NĂNG & THÀNH PHẦN CHÍNH:
//   - Bố cục song song: 2 khung duyệt ảnh độc lập (Parent & Child folders), hỗ trợ chuyển đổi nhanh.
//   - Hỗ trợ ảnh động: Hiển thị mượt mà cả ảnh tĩnh (.jpg, .png, .webp) và ảnh động (Animated GIF/WebP).
//   - Thanh công cụ nổi (Floating Batch Toolbar): 9 nút hành động nhanh cho thao tác chuột và cảm ứng.
//   - Thùng rác hệ điều hành: Tích hợp Recycle Bin (Windows) và Freedesktop Trash (Linux) để xóa ảnh an toàn.
//
// LƯU Ý KỸ THUẬT & QUY TẮC BẢO TRÌ:
//   - Tối ưu hóa bộ nhớ RAM với SkiaSharp SKCodec streaming, tránh giữ Bitmap kích thước lớn trong bộ nhớ.
// ====================================================================================================

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ComicDownloaderGMTPC.Models;
using ComicDownloaderGMTPC.Services;
using SkiaSharp;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace ComicDownloaderGMTPC.ViewModels;

public record PictureSortHistoryEntry(
    string SourceFilePath,
    string DestinationFilePath,
    bool IsMove,
    bool WasFromSourceToSorted,
    Bitmap? Thumbnail = null,
    int Width = 0,
    int Height = 0,
    string ResolutionText = ""
);

public partial class MainViewModel
{
    private CancellationTokenSource? _dualSortThumbCts;
    private readonly Stack<List<PictureSortHistoryEntry>> _dualSortUndoBatches = new();
    private readonly Stack<List<PictureSortHistoryEntry>> _dualSortRedoBatches = new();
    private static readonly HashSet<string> _validImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".avif", ".jfif", ".webm", ".mkv", ".ts", ".mp4"
    };

    // ==========================================
    // CHỌN ẢNH BATCH THEO PART X
    // ==========================================
    [ObservableProperty]
    private bool _isBatchModeActive = false;

    [ObservableProperty]
    private int _batchPartNumber = 1;

    [ObservableProperty]
    private PictureSortItem? _batchStartItem;

    private bool _batchInitialStartWasSelected = false;

    [ObservableProperty]
    private bool _isDualSortSelectAllActive = false;

        [ObservableProperty]
    private bool _canRedoSort = false;

    // ==========================================
    // CHỌN GRID CỘT (1-6 TRÊN DESKTOP, 1-3 TRÊN ANDROID) & LANDSCAPE ASPECT
    // ==========================================
    public int[] DualSortGridOptions => OperatingSystem.IsAndroid()
        ? new[] { 1, 2, 3 }
        : new[] { 1, 2, 3, 4, 5, 6 };

    [ObservableProperty]
    private int _dualSortGridColumns = 2; // Mặc định 2 cột cân đối

    public double DualSortThumbHeight => IsPortraitMode
        ? (DualSortGridColumns switch
        {
            1 => 210,
            2 => 120,
            3 => 85,
            _ => 120
        })
        : (DualSortGridColumns switch
        {
            1 => 420,
            2 => 260,
            3 => 190,
            4 => 150,
            5 => 125,
            6 => 110,
            _ => 180
        });

    partial void OnDualSortGridColumnsChanged(int value)
    {
        OnPropertyChanged(nameof(DualSortThumbHeight));
    }
    // ==========================================
    // FLOATING BATCH TOOLBAR ẨN / HIỆN
    // ==========================================
    [ObservableProperty]
    private bool _isDualSortBatchToolbarVisible = true;

    public bool IsDualSortBatchToolbarRealVisible =>
        SelectedRootTabIndex == 2 && SelectedToolsTabIndex == 7 && IsDualSortBatchToolbarVisible;

    public string DualSortBatchToggleBtnText => IsDualSortBatchToolbarVisible ? (_langService.CurrentLanguage == "VI" ? "⚡ BATCH TOOL: BẬT" : "⚡ BATCH TOOL: ON") : (_langService.CurrentLanguage == "VI" ? "⚡ BATCH TOOL: TẮT" : "⚡ BATCH TOOL: OFF");
    public string DualSortBatchToggleBtnBg => IsDualSortBatchToolbarVisible ? "#0284C7" : "#1E293B";
    public string DualSortBatchToggleBtnBorder => IsDualSortBatchToolbarVisible ? "#38BDF8" : "#475569";
    public string DualSortBatchToggleBtnFg => IsDualSortBatchToolbarVisible ? "#FFFFFF" : "#94A3B8";

    partial void OnIsDualSortBatchToolbarVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(IsDualSortBatchToolbarRealVisible));
        OnPropertyChanged(nameof(DualSortBatchToggleBtnText));
        OnPropertyChanged(nameof(DualSortBatchToggleBtnBg));
        OnPropertyChanged(nameof(DualSortBatchToggleBtnBorder));
        OnPropertyChanged(nameof(DualSortBatchToggleBtnFg));
    }

    [RelayCommand]
    public void ToggleDualSortBatchToolbarVisible()
    {
        IsDualSortBatchToolbarVisible = !IsDualSortBatchToolbarVisible;
    }

    public string DualSortBatchButtonText
    {
        get
        {
            bool isVi = _langService.CurrentLanguage == "VI";
            if (!IsBatchModeActive)
                return $"⚡ Start (Part {BatchPartNumber})";
            if (BatchStartItem == null)
                return isVi ? $"📍 Part {BatchPartNumber}: Đầu" : $"📍 Part {BatchPartNumber}: Start";
            return isVi ? $"🏁 Part {BatchPartNumber}: Cuối" : $"🏁 Part {BatchPartNumber}: End";
        }
    }

    public string DualSortBatchButtonBg => IsBatchModeActive ? "#D97706" : "#1E293B";
    public string DualSortBatchButtonBorder => IsBatchModeActive ? "#F59E0B" : "#475569";
    public string DualSortBatchButtonFg => IsBatchModeActive ? "#FFFFFF" : "#38BDF8";
    public string DualSortPreviewButtonShortText => IsDualSortPreviewEnabled ? (_langService.CurrentLanguage == "VI" ? "👁️ PREVIEW: BẬT" : "👁️ PREVIEW: ON") : (_langService.CurrentLanguage == "VI" ? "👁️ PREVIEW: TẮT" : "👁️ PREVIEW: OFF");

    public void RefreshBatchProperties()
    {
        OnPropertyChanged(nameof(DualSortBatchButtonText));
        OnPropertyChanged(nameof(DualSortBatchButtonBg));
        OnPropertyChanged(nameof(DualSortBatchButtonBorder));
        OnPropertyChanged(nameof(DualSortBatchButtonFg));
    }

    [RelayCommand]
    public void ToggleBatchSelectMode()
    {
        if (IsBatchModeActive)
        {
            // Bấm lại khi đang chờ -> Hủy part dở dang, khôi phục lại ảnh bắt đầu nếu có
            if (BatchStartItem != null)
            {
                BatchStartItem.IsSelected = _batchInitialStartWasSelected;
            }
            IsBatchModeActive = false;
            BatchStartItem = null;
            DualSortStatusText = $"Đã hủy Part {BatchPartNumber}. Giữ nguyên các ảnh đã chọn trước đó.";
        }
        else
        {
            IsBatchModeActive = true;
            BatchStartItem = null;
            DualSortStatusText = $"Bắt đầu Part {BatchPartNumber}: Hãy chạm/click vào ảnh BẮT ĐẦU.";
        }
        RefreshBatchProperties();
    }

    [RelayCommand]
    public void ToggleSelectAll()
    {
        ObservableCollection<PictureSortItem> targetCollection = DualSortActiveTab == 0 ? DualSortSourceItems : DualSortSortedItems;

        if (targetCollection.Count == 0) return;

        bool allSelected = targetCollection.All(x => x.IsSelected);
        bool newState = !allSelected;

        foreach (var it in targetCollection)
        {
            it.IsSelected = newState;
        }

        IsDualSortSelectAllActive = newState;
        DualSortStatusText = newState ? $"Đã chọn tất cả {targetCollection.Count} ảnh." : "Đã bỏ chọn tất cả ảnh.";
    }

    public void HandleBatchItemClick(PictureSortItem item, bool isSource)
    {
        if (!IsBatchModeActive) return;

        if (BatchStartItem == null)
        {
            // Chạm lần 1: Ghi nhận trạng thái gốc và chọn ảnh bắt đầu Part X
            _batchInitialStartWasSelected = item.IsSelected;
            BatchStartItem = item;
            item.IsSelected = !_batchInitialStartWasSelected; // Phản hồi thị giác tức thì
            string actionGoal = _batchInitialStartWasSelected ? "BỎ CHỌN" : "CHỌN";
            DualSortStatusText = $"Part {BatchPartNumber} ({actionGoal}): Đã chọn ảnh ĐẦU ('{item.FileName}'). Hãy chọn ảnh CUỐI.";
            RefreshBatchProperties();
        }
        else
        {
            // Chạm lần 2: Chọn ảnh kết thúc Part X
            var targetList = isSource ? DualSortSourceItems : DualSortSortedItems;
            int idxStart = targetList.IndexOf(BatchStartItem);
            int idxEnd = targetList.IndexOf(item);

            if (idxStart >= 0 && idxEnd >= 0)
            {
                int minIdx = Math.Min(idxStart, idxEnd);
                int maxIdx = Math.Max(idxStart, idxEnd);

                // Nếu ảnh bắt đầu vốn đã tick sẵn, HOẶC toàn bộ dải từ min đến max đều đã tick sẵn -> UNTICK (IsSelected = false)
                // Ngược lại -> TICK (IsSelected = true)
                bool allCurrentlySelected = true;
                for (int i = minIdx; i <= maxIdx; i++)
                {
                    if (targetList[i] != BatchStartItem && !targetList[i].IsSelected)
                    {
                        allCurrentlySelected = false;
                        break;
                    }
                }

                bool targetState = !(_batchInitialStartWasSelected || allCurrentlySelected);

                for (int i = minIdx; i <= maxIdx; i++)
                {
                    targetList[i].IsSelected = targetState;
                }

                int countChanged = maxIdx - minIdx + 1;
                string actionText = targetState ? "chọn" : "bỏ chọn";
                DualSortStatusText = $"Part {BatchPartNumber} xong! Đã {actionText} dải {countChanged} ảnh (hiện có {targetList.Count(x => x.IsSelected)} ảnh đang chọn).";

                // Kết thúc Part X: tăng Part, quay lại single mode
                BatchPartNumber++;
                BatchStartItem = null;
                IsBatchModeActive = false;
                RefreshBatchProperties();
            }
            else
            {
                // Đổi panel: bắt đầu lại với ảnh mới
                _batchInitialStartWasSelected = item.IsSelected;
                BatchStartItem = item;
                item.IsSelected = !_batchInitialStartWasSelected;
                DualSortStatusText = $"Đã đổi panel. Đã chọn ảnh ĐẦU ('{item.FileName}'). Hãy chọn ảnh CUỐI.";
                RefreshBatchProperties();
            }
        }
    }

    // ==========================================
    // TIẾN ĐỘ THAO TÁC ẢNH (CIRCULAR PROGRESS & PHẦN TRĂM)
    // ==========================================
    [ObservableProperty]
    private bool _isDualSortBusy = false;

    [ObservableProperty]
    private double _dualSortProgressPercent = 0.0;

    [ObservableProperty]
    private string _dualSortProgressStatusText = string.Empty;

    [ObservableProperty]
    private string _dualSortProgressDetailText = string.Empty;

    public double DualSortProgressAngle => Math.Clamp(DualSortProgressPercent * 3.6, 0.0, 360.0);
    public string DualSortProgressPercentText => $"{Math.Round(DualSortProgressPercent)}%";

    partial void OnDualSortProgressPercentChanged(double value)
    {
        OnPropertyChanged(nameof(DualSortProgressAngle));
        OnPropertyChanged(nameof(DualSortProgressPercentText));
    }

    public void StartDualSortProgress(string status, string detail = "")
    {
        Dispatcher.UIThread.Post(() =>
        {
            IsDualSortBusy = true;
            DualSortProgressPercent = 0;
            DualSortProgressStatusText = status;
            DualSortProgressDetailText = detail;
            OnPropertyChanged(nameof(DualSortProgressAngle));
            OnPropertyChanged(nameof(DualSortProgressPercentText));
        });
    }

    public void UpdateDualSortProgress(double percent, string? status = null, string? detail = null)
    {
        Dispatcher.UIThread.Post(() =>
        {
            DualSortProgressPercent = Math.Clamp(percent, 0, 100);
            if (status != null) DualSortProgressStatusText = status;
            if (detail != null) DualSortProgressDetailText = detail;
            OnPropertyChanged(nameof(DualSortProgressAngle));
            OnPropertyChanged(nameof(DualSortProgressPercentText));
        });
    }

    public void FinishDualSortProgress()
    {
        Dispatcher.UIThread.Post(() =>
        {
            IsDualSortBusy = false;
            DualSortProgressPercent = 100;
            OnPropertyChanged(nameof(DualSortProgressAngle));
            OnPropertyChanged(nameof(DualSortProgressPercentText));
        });
    }

    // ==========================================
    // CẤU HÌNH THƯ MỤC
    // ==========================================
    [ObservableProperty]
    private string _dualSortSourcePath = string.Empty;

    [ObservableProperty]
    private string _dualSortSortedPath = string.Empty;

    [ObservableProperty]
    private string _dualSortFinishPath = string.Empty;

    [ObservableProperty]
    private bool _isAutoCreateSortedFolder = true;

    [ObservableProperty]
    private bool _isSortMoveMode = true; // Di chuyển ảnh (Move)

    [ObservableProperty]
    private bool _isSortCopyMode = false; // Sao chép ảnh (Copy)

    [ObservableProperty]
    private bool _isOneClickFastSort = false; // Chuyển ngay khi Click

    // ==========================================
    // THƯ MỤC GẦN ĐÂY (RECENT FOLDERS)
    // ==========================================
    [ObservableProperty]
    private ObservableCollection<string> _dualSortRecentFolders = new();

    // ==========================================
    // XÁC NHẬN XÓA THƯ MỤC (CONFIRM DELETE FOLDER)
    // ==========================================
    [ObservableProperty]
    private bool _isConfirmDeleteFolderDialogOpen = false;

    [ObservableProperty]
    private string _confirmDeleteFolderTarget = string.Empty;

    [ObservableProperty]
    private string _confirmDeleteFolderName = string.Empty;

    // ==========================================
    // QUẢN LÝ THÙNG RÁC ỨNG DỤNG (APP RECYCLE BIN MODAL)
    // ==========================================
    [ObservableProperty]
    private bool _isRecycleBinModalOpen = false;

    [ObservableProperty]
    private ObservableCollection<TrashItemModel> _appTrashItems = new();

    [ObservableProperty]
    private bool _isAppRecycleBinEnabled = true;

    // ==========================================
    // TÌM KIẾM & BỘ LỌC
    // ==========================================
    [ObservableProperty]
    private string _dualSortSearchSource = string.Empty;

    [ObservableProperty]
    private string _dualSortSearchSorted = string.Empty;

    // ==========================================
    // DANH SÁCH ẢNH 2 BÊN
    // ==========================================
    [ObservableProperty]
    private ObservableCollection<PictureSortItem> _dualSortSourceItems = new();

    [ObservableProperty]
    private ObservableCollection<PictureSortItem> _dualSortSortedItems = new();

    [ObservableProperty]
    private int _dualSortSourceCount = 0;

    [ObservableProperty]
    private int _dualSortSortedCount = 0;

    [ObservableProperty]
    private string _dualSortStatusText = "Sẵn sàng. Hãy chọn thư mục nguồn để bắt đầu lọc ảnh.";

    [ObservableProperty]
    private bool _canUndoSort = false;

    // ==========================================
    // XEM TRƯỚC CHI TIẾT (PANEL PHẢI)
    // ==========================================
    [ObservableProperty]
    private PictureSortItem? _dualSortSelectedPreview;

    [ObservableProperty]
    private Bitmap? _dualSortPreviewBitmap;

    [ObservableProperty]
    private bool _isDualSortPreviewEnabled = true;

    [ObservableProperty]
    private bool _isDualSortPreviewVisible = false;

    [ObservableProperty]
    private PictureSortItem? _dualSortPreviewItem;

    private CancellationTokenSource? _dualSortAnimationCts;

    [ObservableProperty]
    private bool _isDualSortPreviewAnimated = false;

    [ObservableProperty]
    private string _dualSortPreviewAnimatedBadge = string.Empty;

    [ObservableProperty]
    private bool _isDualSortVideoSeekable = false;

    [ObservableProperty]
    private bool _isDualSortVideoPaused = false;

    [ObservableProperty]
    private double _dualSortVideoSeekPosition = 0;

    [ObservableProperty]
    private string _dualSortVideoSeekTimeText = "00:00 / 00:00";

    [ObservableProperty]
    private long _dualSortVideoDurationMs = 0;

    [ObservableProperty]
    private string _dualSortVideoDurationText = "00:00";

    [ObservableProperty]
    private string _dualSortVideoCurrentTimeText = "00:00";

    public string DualSortVideoPlayPauseIcon => IsDualSortVideoPaused ? "▶" : "⏸";

    [ObservableProperty]
    private bool _isDualSortVideoMuted = false;

    [ObservableProperty]
    private double _dualSortVideoVolume = 100;

    public string DualSortVideoVolumeIcon => IsDualSortVideoMuted || DualSortVideoVolume <= 0 ? "🔇" : (DualSortVideoVolume > 50 ? "🔊" : "🔉");

    /// <summary>
    /// ViewModel Trình phát Video dùng chung trong Dual Picture Sort (Single Source of Truth cho Video UI Context)
    /// Bật nút True Full Screen để người dùng có thể mở rộng video che bảng dual sort khi cần.
    /// </summary>
    public SharedVideoPlayerViewModel DualSortVideoPlayer { get; } = new() { IsTrueFullScreenButtonVisible = true };

    [ObservableProperty]
    private bool _isDualSortPreviewVideo = false;

    [ObservableProperty]
    private bool _isDualSortPreviewMaximized = false;

    public string DualSortPreviewMaximizeIcon => IsDualSortPreviewMaximized ? "🗗" : "⛶";
    public string DualSortPreviewMaximizeTooltip => IsDualSortPreviewMaximized ? "Thu nhỏ cửa sổ xem trước (Phím F hoặc Esc)" : "Phóng to toàn vùng xem trước (Phím F)";

    [ObservableProperty]
    private bool _isDualSortTrueFullScreen = false;

    public string DualSortTrueFullScreenIcon => IsDualSortTrueFullScreen ? "🗗" : "⛶";
    public string DualSortTrueFullScreenTooltip => IsDualSortTrueFullScreen ? "Thoát toàn màn hình (Hiển thị lại thanh công cụ)" : "Toàn màn hình thực sự (Ẩn toàn bộ thanh công cụ để video tràn viền)";

    [RelayCommand]
    public void ToggleDualSortTrueFullScreen()
    {
        IsDualSortTrueFullScreen = !IsDualSortTrueFullScreen;
        // Khi bật True Full Screen: Mặc định ẩn toàn bộ công cụ ngay từ đầu theo yêu cầu người dùng, khi tap / hold thì mới show
        IsDualSortControlsOverlayVisible = !IsDualSortTrueFullScreen;
        if (IsDualSortTrueFullScreen)
        {
            if (!IsDualSortPreviewMaximized)
            {
                ToggleDualSortPreviewMaximize();
            }
            if (IsDualSortControlsOverlayVisible)
            {
                ResetAutoHideControlsTimer();
            }
        }
        else
        {
            if (IsDualSortPreviewMaximized)
            {
                ToggleDualSortPreviewMaximize();
            }
            if (OperatingSystem.IsAndroid())
            {
                try
                {
                    AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(false);
                    AndroidScreenControlService.SetOrientationMode?.Invoke(0);
                }
                catch { }
            }
        }
        OnPropertyChanged(nameof(DualSortTrueFullScreenIcon));
        OnPropertyChanged(nameof(DualSortTrueFullScreenTooltip));
        OnPropertyChanged(nameof(IsDualSortControlsVisible));
        OnPropertyChanged(nameof(IsDualSortTopOverlayVisible));
    }

    [RelayCommand]
    public void SelectPreviousDualSortItem()
    {
        var list = DualSortActiveTab == 0 ? DualSortSourceItems : DualSortSortedItems;
        if (list == null || list.Count == 0) return;
        if (DualSortPreviewItem == null)
        {
            ShowDualSortPreview(list[0]);
            return;
        }
        int idx = list.IndexOf(DualSortPreviewItem);
        if (idx > 0)
        {
            ShowDualSortPreview(list[idx - 1]);
        }
    }

    [RelayCommand]
    public void SelectNextDualSortItem()
    {
        var list = DualSortActiveTab == 0 ? DualSortSourceItems : DualSortSortedItems;
        if (list == null || list.Count == 0) return;
        if (DualSortPreviewItem == null)
        {
            ShowDualSortPreview(list[0]);
            return;
        }
        int idx = list.IndexOf(DualSortPreviewItem);
        if (idx >= 0 && idx < list.Count - 1)
        {
            ShowDualSortPreview(list[idx + 1]);
        }
    }

    public void SelectAutoNextDualSortItem()
    {
        var list = DualSortActiveTab == 0 ? DualSortSourceItems : DualSortSortedItems;
        if (list == null || list.Count == 0) return;
        if (DualSortPreviewItem == null)
        {
            ShowDualSortPreview(list[0]);
            return;
        }
        int idx = list.IndexOf(DualSortPreviewItem);
        if (DualSortVideoPlayer.LoopMode == 0) // Tắt loop
        {
            if (idx >= 0 && idx < list.Count - 1)
            {
                ShowDualSortPreview(list[idx + 1]);
            }
            else
            {
                SharedVideoPlaybackEngine.Instance.Pause();
                DualSortVideoPlayer.IsVideoPlaying = false;
            }
        }
        else if (DualSortVideoPlayer.LoopMode == 2) // Loop all
        {
            int nextIdx = (idx >= 0 && idx < list.Count - 1) ? idx + 1 : 0;
            ShowDualSortPreview(list[nextIdx]);
        }
    }

    [ObservableProperty]
    private double _dualSortPlaybackSpeed = 1.0;

    public string DualSortPlaybackSpeedText => $"{DualSortPlaybackSpeed:0.0#}x";

    [ObservableProperty]
    private long? _dualSortLooperPointAMs = null;

    [ObservableProperty]
    private long? _dualSortLooperPointBMs = null;

    public bool IsDualSortLooperActive => DualSortLooperPointAMs.HasValue && DualSortLooperPointBMs.HasValue;

    public string DualSortLooperText
    {
        get
        {
            if (!DualSortLooperPointAMs.HasValue) return "[A-B]";
            if (!DualSortLooperPointBMs.HasValue) return $"[A: {VideoMetadataParser.FormatDuration(DualSortLooperPointAMs.Value)} ➔ B?]";
            return $"[⟲ {VideoMetadataParser.FormatDuration(DualSortLooperPointAMs.Value)} - {VideoMetadataParser.FormatDuration(DualSortLooperPointBMs.Value)}]";
        }
    }

    [ObservableProperty]
    private bool _isDualSortScrubbingVisible = false;

    [ObservableProperty]
    private double _dualSortScrubbingLeft = 0;

    [ObservableProperty]
    private string _dualSortScrubbingTimeText = "00:00";

    [ObservableProperty]
    private Bitmap? _dualSortScrubbingBitmap = null;

    [ObservableProperty]
    private string _dualSortVolumeHudText = string.Empty;

    [ObservableProperty]
    private bool _isDualSortVolumeHudVisible = false;

    [ObservableProperty]
    private bool _isScrubbingDragging = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDualSortControlsVisible))]
    [NotifyPropertyChangedFor(nameof(IsDualSortTopOverlayVisible))]
    private bool _isDualSortControlsOverlayVisible = true;

    public bool IsDualSortControlsVisible
    {
        get
        {
            if (!IsDualSortVideoSeekable) return false;
            return IsDualSortControlsOverlayVisible;
        }
    }

    public bool IsDualSortTopOverlayVisible => IsDualSortTrueFullScreen && IsDualSortControlsOverlayVisible;

    [ObservableProperty]
    private double _dualSortControlsOpacity = 1.0;

    [ObservableProperty]
    private double _dualSortBrightness = 100.0;

    partial void OnDualSortBrightnessChanged(double value)
    {
        OnPropertyChanged(nameof(DualSortBrightnessOverlayOpacity));
    }

    public double DualSortBrightnessOverlayOpacity => Math.Clamp((100.0 - DualSortBrightness) / 100.0 * 0.85, 0.0, 0.85);

    [ObservableProperty]
    private bool _isDualSortGestureHudVisible = false;

    [ObservableProperty]
    private string _dualSortGestureHudIcon = "🔊";

    [ObservableProperty]
    private string _dualSortGestureHudText = string.Empty;

    [ObservableProperty]
    private double _dualSortGestureHudProgress = 0.5;

    [ObservableProperty]
    private bool _isDualSortGestureHudProgressVisible = true;

    private System.Threading.CancellationTokenSource? _dualSortGestureHudCts;
    private System.Threading.CancellationTokenSource? _autoHideControlsCts;

    public void ShowDualSortGestureHud(string icon, string text, double progress, bool showProgress = true)
    {
        _dualSortGestureHudCts?.Cancel();
        _dualSortGestureHudCts = new System.Threading.CancellationTokenSource();
        var ct = _dualSortGestureHudCts.Token;

        DualSortGestureHudIcon = icon;
        DualSortGestureHudText = text;
        DualSortGestureHudProgress = Math.Clamp(progress, 0.0, 1.0);
        IsDualSortGestureHudProgressVisible = showProgress;
        IsDualSortGestureHudVisible = true;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1100, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        IsDualSortGestureHudVisible = false;
                    }
                });
            }
            catch { }
        });
    }

    public long DualSortVideoCurrentPlaybackMs => _dualSortVideoCurrentPlaybackMs;

    public void SetDualSortVideoVolume(double volume)
    {
        DualSortVideoVolume = Math.Clamp(volume, 0.0, 100.0);
        if (DualSortVideoVolume > 0 && IsDualSortVideoMuted)
        {
            IsDualSortVideoMuted = false;
            OnPropertyChanged(nameof(IsDualSortVideoMuted));
        }
        SharedVideoPlaybackEngine.Instance.SetVolume(DualSortVideoVolume);
        SharedVideoPlaybackEngine.Instance.SetMute(IsDualSortVideoMuted);
        OnPropertyChanged(nameof(DualSortVideoVolumeIcon));
    }

    public void SeekDualSortVideoToMs(long targetMs)
    {
        if (DualSortVideoDurationMs <= 0) return;
        targetMs = Math.Clamp(targetMs, 0, DualSortVideoDurationMs);
        _dualSortVideoCurrentPlaybackMs = targetMs;
        _dualSortLastSeekMs = targetMs;
        _dualSortLastSeekTicks = System.Diagnostics.Stopwatch.GetTimestamp();

        SharedVideoPlaybackEngine.Instance.SeekToMs(targetMs);

        double pct = (double)targetMs / DualSortVideoDurationMs * 100.0;
        _isInternalDualSortSeekUpdating = true;
        try
        {
            DualSortVideoSeekPosition = pct;
            UpdateDualSortVideoTimeText(targetMs);
        }
        finally
        {
            _isInternalDualSortSeekUpdating = false;
        }
    }

    public void ToggleDualSortControlsOverlay()
    {
        IsDualSortControlsOverlayVisible = !IsDualSortControlsOverlayVisible;
        OnPropertyChanged(nameof(IsDualSortControlsVisible));

        _autoHideControlsCts?.Cancel();
        if (IsDualSortControlsOverlayVisible && IsDualSortTrueFullScreen)
        {
            ResetAutoHideControlsTimer();
        }
    }

    public void ResetAutoHideControlsTimer()
    {
        if (!IsDualSortTrueFullScreen || !IsDualSortControlsOverlayVisible) return;
        _autoHideControlsCts?.Cancel();
        _autoHideControlsCts = new System.Threading.CancellationTokenSource();
        var ct = _autoHideControlsCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(3500, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested && IsDualSortTrueFullScreen && IsDualSortControlsOverlayVisible)
                    {
                        IsDualSortControlsOverlayVisible = false;
                        OnPropertyChanged(nameof(IsDualSortControlsVisible));
                    }
                });
            }
            catch { }
        });
    }

    [ObservableProperty]
    private bool _showRemainingTime = false;

    private System.Threading.CancellationTokenSource? _dualSortVolumeHudCts;

    private List<Bitmap>? _dualSortVideoCachedFrames;
    private bool _isInternalDualSortSeekUpdating = false;
    private long _dualSortVideoCurrentPlaybackMs = 0;
    private long _dualSortLastSeekMs = -1;
    private long _dualSortLastSeekTicks = 0;

    public void ShowVideoVolumeHud(string text)
    {
        _dualSortVolumeHudCts?.Cancel();
        _dualSortVolumeHudCts = new System.Threading.CancellationTokenSource();
        var ct = _dualSortVolumeHudCts.Token;
        DualSortVolumeHudText = text;
        IsDualSortVolumeHudVisible = true;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1300, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        IsDualSortVolumeHudVisible = false;
                    }
                });
            }
            catch { }
        });
    }

    [RelayCommand]
    public void ToggleDualSortVideoMute()
    {
        IsDualSortVideoMuted = !IsDualSortVideoMuted;
        SharedVideoPlaybackEngine.Instance.SetMute(IsDualSortVideoMuted);
        OnPropertyChanged(nameof(DualSortVideoVolumeIcon));
        ShowVideoVolumeHud(IsDualSortVideoMuted ? "ĐÃ TẮT TIẾNG 🔇" : $"ÂM LƯỢNG: {Math.Round(DualSortVideoVolume)}% 🔊");
    }

    public void AdjustDualSortVideoVolume(double delta)
    {
        double newVol = Math.Clamp(DualSortVideoVolume + delta, 0, 100);
        if (newVol > 0 && IsDualSortVideoMuted)
        {
            IsDualSortVideoMuted = false;
        }
        DualSortVideoVolume = newVol;
        SharedVideoPlaybackEngine.Instance.SetVolume(newVol);
        SharedVideoPlaybackEngine.Instance.SetMute(IsDualSortVideoMuted);
        OnPropertyChanged(nameof(DualSortVideoVolumeIcon));
        ShowVideoVolumeHud($"ÂM LƯỢNG: {Math.Round(newVol)}% {(newVol <= 0 ? "🔇" : "🔊")}");
    }

    partial void OnDualSortVideoVolumeChanged(double value)
    {
        if (value > 0 && IsDualSortVideoMuted)
        {
            IsDualSortVideoMuted = false;
        }
        SharedVideoPlaybackEngine.Instance.SetVolume(value);
        SharedVideoPlaybackEngine.Instance.SetMute(IsDualSortVideoMuted);
        OnPropertyChanged(nameof(DualSortVideoVolumeIcon));
    }

    private int _dualSortAndroidOrientationToggleState = 0;

    [RelayCommand]
    public void ToggleDualSortPreviewMaximize()
    {
        IsDualSortPreviewMaximized = !IsDualSortPreviewMaximized;
        OnPropertyChanged(nameof(DualSortPreviewMaximizeIcon));
        OnPropertyChanged(nameof(DualSortPreviewMaximizeTooltip));

        if (OperatingSystem.IsAndroid())
        {
            AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(IsDualSortPreviewMaximized);
            if (IsDualSortPreviewMaximized)
            {
                bool isLandscape = true;
                if (DualSortPreviewItem != null && DualSortPreviewItem.Width > 0 && DualSortPreviewItem.Height > 0)
                {
                    isLandscape = DualSortPreviewItem.Width >= DualSortPreviewItem.Height;
                }
                else if (DualSortPreviewBitmap != null)
                {
                    isLandscape = DualSortPreviewBitmap.PixelSize.Width >= DualSortPreviewBitmap.PixelSize.Height;
                }
                AndroidScreenControlService.SetOrientationMode?.Invoke(isLandscape ? 1 : 2);
            }
            else
            {
                AndroidScreenControlService.SetOrientationMode?.Invoke(0);
            }
        }
        else if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null)
        {
            desktop.MainWindow.WindowState = IsDualSortPreviewMaximized ? Avalonia.Controls.WindowState.FullScreen : Avalonia.Controls.WindowState.Normal;
        }

        if (IsDualSortPreviewVideo)
        {
            DualSortVideoPlayer.IsVideoTrueFullScreen = IsDualSortPreviewMaximized;
        }
    }

    [RelayCommand]
    public void SetDualSortPreviewOrientationLandscape()
    {
        if (OperatingSystem.IsAndroid())
        {
            AndroidScreenControlService.SetOrientationMode?.Invoke(1);
        }
    }

    [RelayCommand]
    public void SetDualSortPreviewOrientationPortrait()
    {
        if (OperatingSystem.IsAndroid())
        {
            AndroidScreenControlService.SetOrientationMode?.Invoke(2);
        }
    }

    [RelayCommand]
    public void ToggleDualSortPreviewOrientation()
    {
        if (OperatingSystem.IsAndroid())
        {
            _dualSortAndroidOrientationToggleState = (_dualSortAndroidOrientationToggleState + 1) % 3;
            AndroidScreenControlService.SetOrientationMode?.Invoke(_dualSortAndroidOrientationToggleState);
        }
    }

    [RelayCommand]
    public void CycleDualSortPlaybackSpeed()
    {
        double current = DualSortPlaybackSpeed;
        double next = current switch
        {
            <= 0.55 => 1.0,
            <= 1.05 => 1.25,
            <= 1.30 => 1.5,
            <= 1.60 => 2.0,
            _ => 0.5
        };
        DualSortPlaybackSpeed = next;
        SharedVideoPlaybackEngine.Instance.SetPlaybackSpeed(next);
        OnPropertyChanged(nameof(DualSortPlaybackSpeedText));
        ShowVideoVolumeHud($"TỐC ĐỘ PHÁT: {DualSortPlaybackSpeedText} ⚡");
    }

    [RelayCommand]
    public void ToggleDualSortLooper()
    {
        if (!DualSortLooperPointAMs.HasValue)
        {
            DualSortLooperPointAMs = Math.Max(0, _dualSortVideoCurrentPlaybackMs);
            ShowVideoVolumeHud($"ĐÃ ĐẶT ĐIỂM [A]: {VideoMetadataParser.FormatDuration(DualSortLooperPointAMs.Value)}");
        }
        else if (!DualSortLooperPointBMs.HasValue)
        {
            long cur = Math.Max(0, _dualSortVideoCurrentPlaybackMs);
            if (cur > DualSortLooperPointAMs.Value)
            {
                DualSortLooperPointBMs = cur;
            }
            else
            {
                DualSortLooperPointBMs = DualSortLooperPointAMs.Value;
                DualSortLooperPointAMs = cur;
            }
            ShowVideoVolumeHud($"LẶP [A-B]: {VideoMetadataParser.FormatDuration(DualSortLooperPointAMs.Value)} - {VideoMetadataParser.FormatDuration(DualSortLooperPointBMs.Value)} 🔁");
        }
        else
        {
            DualSortLooperPointAMs = null;
            DualSortLooperPointBMs = null;
            ShowVideoVolumeHud("ĐÃ TẮT LẶP ĐOẠN [A-B]");
        }
        SharedVideoPlaybackEngine.Instance.SetLooper(DualSortLooperPointAMs, DualSortLooperPointBMs);
        OnPropertyChanged(nameof(DualSortLooperText));
        OnPropertyChanged(nameof(IsDualSortLooperActive));
    }

    public void UpdateDualSortScrubbing(double relativeX, double totalWidth)
    {
        if (totalWidth <= 0 || DualSortVideoDurationMs <= 0) return;
        double pct = Math.Clamp(relativeX / totalWidth, 0.0, 1.0);
        long targetMs = (long)(pct * DualSortVideoDurationMs);
        DualSortScrubbingTimeText = VideoMetadataParser.FormatDuration(targetMs);
        DualSortScrubbingLeft = Math.Clamp(relativeX - 50, 0, Math.Max(0, totalWidth - 100));

        if (_dualSortVideoCachedFrames != null && _dualSortVideoCachedFrames.Count > 0)
        {
            int idx = (int)Math.Clamp(Math.Round(pct * (_dualSortVideoCachedFrames.Count - 1)), 0, _dualSortVideoCachedFrames.Count - 1);
            DualSortScrubbingBitmap = _dualSortVideoCachedFrames[idx];
        }

        IsDualSortScrubbingVisible = true;
    }

    public void HideDualSortScrubbing()
    {
        IsDualSortScrubbingVisible = false;
    }

    [RelayCommand]
    public void ToggleTimeDisplayMode()
    {
        ShowRemainingTime = !ShowRemainingTime;
        UpdateDualSortVideoTimeText(_dualSortVideoCurrentPlaybackMs);
    }

    public void UpdateDualSortVideoTimeText(long curMs)
    {
        string curTimeStr = VideoMetadataParser.FormatDuration(curMs);
        DualSortVideoCurrentTimeText = curTimeStr;
        if (DualSortVideoDurationMs > 0)
        {
            if (ShowRemainingTime)
            {
                long remain = Math.Max(0, DualSortVideoDurationMs - curMs);
                DualSortVideoSeekTimeText = $"{curTimeStr} / -{VideoMetadataParser.FormatDuration(remain)}";
            }
            else
            {
                DualSortVideoSeekTimeText = $"{curTimeStr} / {DualSortVideoDurationText}";
            }
        }
        else
        {
            DualSortVideoSeekTimeText = curTimeStr;
        }
    }

    public void EndScrubbingDrag()
    {
        IsScrubbingDragging = false;
        long targetMs = _dualSortVideoCurrentPlaybackMs;
        SharedVideoPlaybackEngine.Instance.SeekToMs(targetMs);
        if (!IsDualSortVideoPaused)
        {
            SharedVideoPlaybackEngine.Instance.Resume();
        }

        // Tự động ẩn thông báo thời gian scrubbing preview sau 1.2s
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1200);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!IsScrubbingDragging)
                    {
                        IsDualSortScrubbingVisible = false;
                    }
                });
            }
            catch { }
        });
    }

    [RelayCommand]
    public void SeekDualSortVideoBackward5s()
    {
        SeekDualSortVideoRelative(-5.0);
    }

    [RelayCommand]
    public void SeekDualSortVideoForward5s()
    {
        SeekDualSortVideoRelative(5.0);
    }

    [RelayCommand]
    public void ToggleDualSortVideoPlayPause()
    {
        IsDualSortVideoPaused = !IsDualSortVideoPaused;
        if (IsDualSortVideoPaused)
        {
            SharedVideoPlaybackEngine.Instance.Pause();
        }
        else
        {
            SharedVideoPlaybackEngine.Instance.Resume();
        }
        OnPropertyChanged(nameof(DualSortVideoPlayPauseIcon));
    }

    partial void OnDualSortVideoSeekPositionChanged(double value)
    {
        if (_isInternalDualSortSeekUpdating) return;
        long targetMs = DualSortVideoDurationMs > 0 ? (long)Math.Round(value / 100.0 * DualSortVideoDurationMs) : 0;
        _dualSortVideoCurrentPlaybackMs = targetMs;
        _dualSortLastSeekMs = targetMs;
        _dualSortLastSeekTicks = System.Diagnostics.Stopwatch.GetTimestamp();

        UpdateDualSortVideoTimeText(targetMs);
        SharedVideoPlaybackEngine.Instance.SeekToMs(targetMs);
    }

    /// <summary>
    /// Tua video tương đối: mũi tên trái/phải tua 5s, Ctrl + trái/phải tua 10s
    /// </summary>
    public void SeekDualSortVideoRelative(double deltaSeconds)
    {
        if (!IsDualSortPreviewVisible || DualSortVideoDurationMs <= 0) return;
        SharedVideoPlaybackEngine.Instance.SeekRelative(deltaSeconds);
    }

    public string DualSortPreviewButtonText => IsDualSortPreviewEnabled ? (_langService.CurrentLanguage == "VI" ? "👁️ PREVIEW: BẬT" : "👁️ PREVIEW: ON") : (_langService.CurrentLanguage == "VI" ? "👁️ PREVIEW: TẮT" : "👁️ PREVIEW: OFF");
    public string DualSortPreviewButtonBg => IsDualSortPreviewEnabled ? "#064E3B" : "#1E293B";
    public string DualSortPreviewButtonBorder => IsDualSortPreviewEnabled ? "#10B981" : "#475569";
    public string DualSortPreviewButtonFg => IsDualSortPreviewEnabled ? "#FDE047" : "#94A3B8";

    [RelayCommand]
    public void ToggleDualSortPreviewEnabled()
    {
        IsDualSortPreviewEnabled = !IsDualSortPreviewEnabled;
        if (!IsDualSortPreviewEnabled)
        {
            CloseDualSortPreview();
        }
        OnPropertyChanged(nameof(DualSortPreviewButtonText));
        OnPropertyChanged(nameof(DualSortPreviewButtonBg));
        OnPropertyChanged(nameof(DualSortPreviewButtonBorder));
        OnPropertyChanged(nameof(DualSortPreviewButtonFg));
    }

    [ObservableProperty]
    private bool _isDualSortLoading = false;

    // ==========================================
    // QUẢN LÝ TAB DUAL PICTURE SORT (MỖI PANEL LÀ 1 TAB TRÊN CẢ DESKTOP & ANDROID)
    // ==========================================
    [ObservableProperty]
    private int _dualSortActiveTab = 0; // 0: Gốc, 1: Đã lọc

    partial void OnDualSortActiveTabChanged(int value)
    {
        DualSortMobileActiveTab = value;
        OnPropertyChanged(nameof(SourceTabBg));
        OnPropertyChanged(nameof(SortedTabBg));
        OnPropertyChanged(nameof(SourceTabBorder));
        OnPropertyChanged(nameof(SortedTabBorder));
        OnPropertyChanged(nameof(IsSourceTabVisible));
        OnPropertyChanged(nameof(IsSortedTabVisible));
        OnPropertyChanged(nameof(MobileSourceTabBg));
        OnPropertyChanged(nameof(MobileSortedTabBg));
        OnPropertyChanged(nameof(IsMobileSourceTabVisible));
        OnPropertyChanged(nameof(IsMobileSortedTabVisible));
    }

    public string SourceTabBg => DualSortActiveTab == 0 ? "#0284C7" : "#1E293B";
    public string SortedTabBg => DualSortActiveTab == 1 ? "#059669" : "#1E293B";
    public string SourceTabBorder => DualSortActiveTab == 0 ? "#38BDF8" : "#334155";
    public string SortedTabBorder => DualSortActiveTab == 1 ? "#34D399" : "#334155";
    public bool IsSourceTabVisible => DualSortActiveTab == 0;
    public bool IsSortedTabVisible => DualSortActiveTab == 1;

    [ObservableProperty]
    private int _dualSortMobileActiveTab = 0; // 0: Gốc, 1: Đã lọc

    partial void OnDualSortMobileActiveTabChanged(int value)
    {
        if (_dualSortActiveTab != value)
        {
            DualSortActiveTab = value;
        }
        OnPropertyChanged(nameof(MobileSourceTabBg));
        OnPropertyChanged(nameof(MobileSortedTabBg));
        OnPropertyChanged(nameof(IsMobileSourceTabVisible));
        OnPropertyChanged(nameof(IsMobileSortedTabVisible));
    }

    public string MobileSourceTabBg => SourceTabBg;
    public string MobileSortedTabBg => SortedTabBg;
    public bool IsMobileSourceTabVisible => IsSourceTabVisible;
    public bool IsMobileSortedTabVisible => IsSortedTabVisible;

    [ObservableProperty]
    private bool _isDualSortMobilePreviewExpanded = false;

    partial void OnDualSortSearchSourceChanged(string value)
    {
        OnPropertyChanged(nameof(FilteredDualSortSourceItems));
    }

    partial void OnDualSortSearchSortedChanged(string value)
    {
        OnPropertyChanged(nameof(FilteredDualSortSortedItems));
    }

    partial void OnIsSortMoveModeChanged(bool value)
    {
        if (value)
            IsSortCopyMode = false;
    }

    partial void OnIsSortCopyModeChanged(bool value)
    {
        if (value)
            IsSortMoveMode = false;
    }

    public IEnumerable<PictureSortItem> FilteredDualSortSourceItems
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DualSortSearchSource))
                return DualSortSourceItems;
            return DualSortSourceItems.Where(x => x.FileName.Contains(DualSortSearchSource, StringComparison.OrdinalIgnoreCase));
        }
    }

    public IEnumerable<PictureSortItem> FilteredDualSortSortedItems
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DualSortSearchSorted))
                return DualSortSortedItems;
            return DualSortSortedItems.Where(x => x.FileName.Contains(DualSortSearchSorted, StringComparison.OrdinalIgnoreCase));
        }
    }

    // ==========================================
    // BROWSE & OPEN FOLDER COMMANDS
    // ==========================================
    [RelayCommand]
    public async Task BrowseDualSortSourceFolderAsync()
    {
        try
        {
            var topLevel = GetTopLevel();

            // Sử dụng FolderOrFilePickerService: Trên Windows và Linux vừa hiển thị danh sách file ảnh trực quan,
            // vừa chọn folder được (chọn folder hoặc chọn 1 file ảnh bất kỳ thì đều sẽ lấy folder đang chọn).
            string? chosenFolder = await FolderOrFilePickerService.PickFolderWithFileViewAsync(
                topLevel,
                DualSortSourcePath,
                _langService.CurrentLanguage);

            if (!string.IsNullOrWhiteSpace(chosenFolder) && Directory.Exists(chosenFolder))
            {
                DualSortSourcePath = chosenFolder;
                if (IsAutoCreateSortedFolder)
                {
                    string dirName = Path.GetFileName(chosenFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    DualSortSortedPath = Path.Combine(chosenFolder, $"{dirName}-sorted");
                    try
                    {
                        if (!Directory.Exists(DualSortSortedPath))
                        {
                            Directory.CreateDirectory(DualSortSortedPath);
                        }
                    }
                    catch { }
                }
                await LoadBothSortFoldersAsync();
                AddToDualSortRecentFolders(chosenFolder);
            }
        }
        catch (Exception ex)
        {
            AddLog("WARN", $"[DualSort] Lỗi khi chọn thư mục gốc: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task BrowseDualSortFinishFolderAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            string title = _langService.CurrentLanguage == "VI" ? "Chọn thư mục hoàn thành (Finish folder)" : "Select Finish Picture Folder";
            string? chosenFolder = await FolderOrFilePickerService.PickFolderAsync(
                topLevel,
                DualSortFinishPath,
                title,
                _langService.CurrentLanguage);

            if (!string.IsNullOrWhiteSpace(chosenFolder) && Directory.Exists(chosenFolder))
            {
                DualSortFinishPath = chosenFolder;
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? $"Đã chọn Finish folder: {Path.GetFileName(chosenFolder)}"
                    : $"Selected Finish folder: {Path.GetFileName(chosenFolder)}";
            }
        }
        catch (Exception ex)
        {
            AddLog("WARN", $"[DualSort] Lỗi khi chọn thư mục hoàn thành: {ex.Message}");
        }
    }

    [RelayCommand]
    public void OpenDualSortFinishFolder()
    {
        if (!string.IsNullOrWhiteSpace(DualSortFinishPath))
        {
            _downloadEngine.OpenDirectoryInExplorer(DualSortFinishPath);
        }
    }

    [RelayCommand]
    public void ClearDualSortFinishFolder()
    {
        DualSortFinishPath = string.Empty;
        DualSortStatusText = _langService.CurrentLanguage == "VI"
            ? "Đã xóa sạch đường dẫn Thư mục hoàn thành (Finish folder)."
            : "Cleared Finish folder path.";
    }

    // ==========================================
    // CÁC HÀM XỬ LÝ RECENT FOLDERS, CONFIRM DELETE & RECYCLE BIN
    // ==========================================

    public void InitDualPictureSortRecentFolders()
    {
        LoadDualSortRecentFolders();
        IsAppRecycleBinEnabled = RecycleBinService.IsRecycleBinEnabled;
        RecycleBinService.TrashUpdated += () =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (IsRecycleBinModalOpen)
                {
                    RefreshAppTrashItems();
                }
            });
        };
    }

    public void AddToDualSortRecentFolders(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
        try
        {
            string clean = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Dispatcher.UIThread.Post(() =>
            {
                var existing = DualSortRecentFolders.FirstOrDefault(f => string.Equals(f, clean, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    DualSortRecentFolders.Remove(existing);
                }
                DualSortRecentFolders.Insert(0, clean);
                while (DualSortRecentFolders.Count > 20)
                {
                    DualSortRecentFolders.RemoveAt(DualSortRecentFolders.Count - 1);
                }
                SaveDualSortRecentFolders();
            });
        }
        catch { }
    }

    private void LoadDualSortRecentFolders()
    {
        try
        {
            string baseDir = QueueBackupService.GetAutoSaveDirectory();
            string path = Path.Combine(baseDir, "dualsort_recent_folders.json");
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json);
                if (list != null)
                {
                    DualSortRecentFolders = new ObservableCollection<string>(list.Where(Directory.Exists));
                }
            }
        }
        catch { }
    }

    private void SaveDualSortRecentFolders()
    {
        try
        {
            string baseDir = QueueBackupService.GetAutoSaveDirectory();
            string path = Path.Combine(baseDir, "dualsort_recent_folders.json");
            string json = System.Text.Json.JsonSerializer.Serialize(DualSortRecentFolders.ToList(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
        catch { }
    }

    [RelayCommand]
    public async Task SelectRecentDualSortFolderAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
        DualSortSourcePath = folderPath;
        if (IsAutoCreateSortedFolder)
        {
            string dirName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            DualSortSortedPath = Path.Combine(folderPath, $"{dirName}-sorted");
            try
            {
                if (!Directory.Exists(DualSortSortedPath)) Directory.CreateDirectory(DualSortSortedPath);
            }
            catch { }
        }
        AddToDualSortRecentFolders(folderPath);
        await LoadBothSortFoldersAsync();
    }

    [RelayCommand]
    public void ClearRecentDualSortFolders()
    {
        DualSortRecentFolders.Clear();
        SaveDualSortRecentFolders();
    }

    // --- XÁC NHẬN XÓA THƯ MỤC TRƯỚC KHI XÓA (CONFIRM DIALOG) ---
    [RelayCommand]
    public void DualSortDeleteFolder()
    {
        if (string.IsNullOrWhiteSpace(DualSortSourcePath) || !Directory.Exists(DualSortSourcePath))
        {
            DualSortStatusText = _langService.CurrentLanguage == "VI"
                ? "Chưa chọn Thư mục gốc cần xóa hoặc thư mục không tồn tại!"
                : "No source folder selected to delete or folder does not exist!";
            return;
        }

        string cleanSource = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        ConfirmDeleteFolderTarget = cleanSource;
        ConfirmDeleteFolderName = Path.GetFileName(cleanSource);
        IsConfirmDeleteFolderDialogOpen = true;
    }

    [RelayCommand]
    public void CancelDeleteFolder()
    {
        IsConfirmDeleteFolderDialogOpen = false;
    }

    [RelayCommand]
    public async Task ConfirmExecuteDeleteFolderAsync()
    {
        IsConfirmDeleteFolderDialogOpen = false;
        await ExecuteDualSortDeleteFolderAsync();
    }

    // --- MODAL QUẢN LÝ THÙNG RÁC (RECYCLE BIN MANAGER) ---
    public string DualSortRecycleBinPath => RecycleBinService.GetDualSortRecycleBinDirectory();

    [RelayCommand]
    public void OpenDualSortRecycleBinFolder()
    {
        RecycleBinService.OpenDualSortRecycleBinFolder();
    }

    [RelayCommand]
    public void OpenRecycleBinModal()
    {
        IsAppRecycleBinEnabled = RecycleBinService.IsRecycleBinEnabled;
        RefreshAppTrashItems();
        IsRecycleBinModalOpen = true;
    }

    [RelayCommand]
    public void CloseRecycleBinModal()
    {
        IsRecycleBinModalOpen = false;
    }

    [RelayCommand]
    public void ToggleAppRecycleBinEnabled()
    {
        RecycleBinService.IsRecycleBinEnabled = !RecycleBinService.IsRecycleBinEnabled;
        IsAppRecycleBinEnabled = RecycleBinService.IsRecycleBinEnabled;
    }

    public void RefreshAppTrashItems()
    {
        var items = RecycleBinService.GetTrashItems();
        AppTrashItems = new ObservableCollection<TrashItemModel>(items);
    }

    [RelayCommand]
    public void RestoreTrashItem(TrashItemModel? item)
    {
        if (item == null) return;
        bool ok = RecycleBinService.RestoreItem(item.Id);
        RefreshAppTrashItems();
        if (ok)
        {
            DualSortStatusText = $"✓ Đã khôi phục: {item.FileName} về {item.OriginalPath}";
            AddLog("INFO", $"[Thùng Rác] Đã khôi phục '{item.FileName}' về '{item.OriginalPath}'");
        }
    }

    [RelayCommand]
    public void DeletePermanentlyTrashItem(TrashItemModel? item)
    {
        if (item == null) return;
        RecycleBinService.DeletePermanently(item.Id);
        RefreshAppTrashItems();
        AddLog("INFO", $"[Thùng Rác] Đã xóa vĩnh viễn '{item.FileName}'");
    }

    [RelayCommand]
    public void EmptyAllTrash()
    {
        RecycleBinService.EmptyTrash();
        RefreshAppTrashItems();
        DualSortStatusText = "✓ Đã dọn sạch toàn bộ Thùng rác!";
        AddLog("INFO", "[Thùng Rác] Đã dọn sạch toàn bộ Thùng rác");
    }

    private async Task ExecuteDualSortDeleteFolderAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DualSortSourcePath) || !Directory.Exists(DualSortSourcePath))
            {
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? "Chưa chọn Thư mục gốc cần xóa hoặc thư mục không tồn tại!"
                    : "No source folder selected to delete or folder does not exist!";
                return;
            }

            string cleanSource = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string folderName = Path.GetFileName(cleanSource);

            // Tìm trước thư mục anh em tiếp theo để nạp sau khi xóa
            var dirs = GetDualSortSiblingFolders();
            int currentIndex = dirs.FindIndex(d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), cleanSource, StringComparison.OrdinalIgnoreCase));
            string? nextDir = null;
            if (dirs.Count > 1)
            {
                if (currentIndex >= 0 && currentIndex < dirs.Count - 1)
                {
                    nextDir = dirs[currentIndex + 1];
                }
                else if (currentIndex > 0)
                {
                    nextDir = dirs[currentIndex - 1];
                }
            }

            CloseDualSortPreview();

            StartDualSortProgress(
                _langService.CurrentLanguage == "VI" ? $"Đang chuyển '{folderName}' vào Thùng rác..." : $"Moving '{folderName}' to Recycle Bin/Trash...",
                _langService.CurrentLanguage == "VI" ? "Chuyển an toàn vào Thùng rác (downloads\\recycle bin\\)" : "Safe move to Recycle Bin (downloads\\recycle bin\\)");

            await Task.Run(() =>
            {
                // 1. Chuyển thư mục nguồn vào thùng rác chuyên biệt Dual Sort (downloads\recycle bin\)
                RecycleBinService.DeleteDualSortToRecycleBin(cleanSource);

                // 2. Nếu có thư mục child đã lọc (sorted) nằm riêng bên ngoài, xóa kèm theo
                if (!string.IsNullOrWhiteSpace(DualSortSortedPath) && Directory.Exists(DualSortSortedPath))
                {
                    string cleanSorted = Path.GetFullPath(DualSortSortedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (!cleanSorted.StartsWith(cleanSource, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            RecycleBinService.DeleteDualSortToRecycleBin(cleanSorted);
                        }
                        catch { }
                    }
                }
            });

            AddLog("INFO", $"[DualSort] Đã chuyển thư mục '{folderName}' vào Thùng rác (Recycle Bin / Trash)");

            // Xóa Undo / Redo
            _dualSortUndoBatches.Clear();
            _dualSortRedoBatches.Clear();
            CanUndoSort = false;
            CanRedoSort = false;

            if (!string.IsNullOrWhiteSpace(nextDir) && Directory.Exists(nextDir))
            {
                var newDirs = GetDualSortSiblingFolders();
                int newIdx = newDirs.FindIndex(d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), Path.GetFullPath(nextDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase));
                int humanIdx = newIdx >= 0 ? newIdx + 1 : 1;
                await SwitchDualSortSourceFolderAsync(nextDir, humanIdx, Math.Max(newDirs.Count, 1));
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? $"Đã chuyển '{folderName}' vào Thùng rác! Đã chuyển sang: {Path.GetFileName(nextDir)}"
                    : $"Moved '{folderName}' to Recycle Bin/Trash! Switched to: {Path.GetFileName(nextDir)}";
            }
            else
            {
                DualSortSourcePath = string.Empty;
                DualSortSortedPath = string.Empty;
                DualSortSourceItems.Clear();
                DualSortSortedItems.Clear();
                DualSortSourceCount = 0;
                DualSortSortedCount = 0;
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? $"Đã chuyển '{folderName}' vào Thùng rác! Đã hết thư mục cần lọc."
                    : $"Moved '{folderName}' to Recycle Bin/Trash! No more folders.";
            }
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"[DualSort] Lỗi khi chuyển thư mục vào Thùng rác: {ex.Message}";
            AddLog("WARN", $"[DualSort] Lỗi khi chuyển thư mục vào Thùng rác: {ex.Message}");
        }
        finally
        {
            FinishDualSortProgress();
        }
    }

    [RelayCommand]
    public async Task DualSortFinishFolderAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DualSortSourcePath) || !Directory.Exists(DualSortSourcePath))
            {
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? "Chưa chọn Thư mục gốc cần hoàn thành hoặc thư mục không tồn tại!"
                    : "No source folder selected to finish or folder does not exist!";
                return;
            }

            if (string.IsNullOrWhiteSpace(DualSortFinishPath))
            {
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? "Vui lòng chọn Thư mục hoàn thành (Finish folder) trước!"
                    : "Please select Finish folder first!";
                await BrowseDualSortFinishFolderAsync();
                if (string.IsNullOrWhiteSpace(DualSortFinishPath)) return;
            }

            CloseDualSortPreview();

            string cleanCurrent = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string folderName = Path.GetFileName(cleanCurrent);

            StartDualSortProgress(
                _langService.CurrentLanguage == "VI" ? $"Đang chuyển '{folderName}' sang Finish folder..." : $"Moving '{folderName}' to Finish folder...",
                _langService.CurrentLanguage == "VI" ? "Hoàn thành phân loại thư mục" : "Finishing folder sort");

            // Tìm trước thư mục anh em tiếp theo để nạp tự động sau khi di chuyển
            var dirs = GetDualSortSiblingFolders();
            int currentIndex = dirs.FindIndex(d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), cleanCurrent, StringComparison.OrdinalIgnoreCase));
            string? nextDir = null;
            if (dirs.Count > 1)
            {
                if (currentIndex >= 0 && currentIndex < dirs.Count - 1)
                {
                    nextDir = dirs[currentIndex + 1];
                }
                else if (currentIndex > 0)
                {
                    nextDir = dirs[currentIndex - 1];
                }
            }

            if (!Directory.Exists(DualSortFinishPath))
            {
                Directory.CreateDirectory(DualSortFinishPath);
            }

            string targetDest = Path.Combine(DualSortFinishPath, folderName);
            int counter = 1;
            while (Directory.Exists(targetDest))
            {
                targetDest = Path.Combine(DualSortFinishPath, $"{folderName} ({counter++})");
            }

            UpdateDualSortProgress(50);
            // Di chuyển toàn bộ folder hiện tại (bao gồm cả thư mục con nếu có) sang Finish Folder
            Directory.Move(cleanCurrent, targetDest);
            UpdateDualSortProgress(90);

            AddLog("INFO", $"[DualSort] Đã chuyển thư mục '{folderName}' vào Finish folder: {targetDest}");

            // Đặt lại Undo / Redo
            _dualSortUndoBatches.Clear();
            _dualSortRedoBatches.Clear();
            CanUndoSort = false;
            CanRedoSort = false;

            if (!string.IsNullOrWhiteSpace(nextDir) && Directory.Exists(nextDir))
            {
                // Tìm lại danh sách dirs mới
                var newDirs = GetDualSortSiblingFolders();
                int newIdx = newDirs.FindIndex(d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), Path.GetFullPath(nextDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase));
                int humanIdx = newIdx >= 0 ? newIdx + 1 : 1;
                await SwitchDualSortSourceFolderAsync(nextDir, humanIdx, Math.Max(newDirs.Count, 1));
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? $"Đã hoàn thành '{folderName}' -> Finish! Tự chuyển sang: {Path.GetFileName(nextDir)}"
                    : $"Finished '{folderName}' -> Moved to Finish! Switched to: {Path.GetFileName(nextDir)}";
            }
            else
            {
                DualSortSourcePath = string.Empty;
                DualSortSortedPath = string.Empty;
                DualSortSourceItems.Clear();
                DualSortSortedItems.Clear();
                DualSortSourceCount = 0;
                DualSortSortedCount = 0;
                DualSortStatusText = _langService.CurrentLanguage == "VI"
                    ? $"Đã hoàn thành '{folderName}' -> Finish! Đã hết thư mục cần lọc."
                    : $"Finished '{folderName}' -> Moved to Finish! No more folders to sort.";
            }
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"[DualSort] Lỗi khi chuyển vào Finish folder: {ex.Message}";
            AddLog("WARN", $"[DualSort] Lỗi khi chuyển vào Finish folder: {ex.Message}");
        }
        finally
        {
            FinishDualSortProgress();
        }
    }

    [RelayCommand]
    public void OpenDualSortSourceFolder()
    {
        if (!string.IsNullOrWhiteSpace(DualSortSourcePath))
        {
            _downloadEngine.OpenDirectoryInExplorer(DualSortSourcePath);
        }
    }

    [RelayCommand]
    public async Task BrowseDualSortSortedFolderAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            string title = _langService.CurrentLanguage == "VI" ? "Chọn thư mục lưu ảnh đã lọc" : "Select Sorted Picture Folder";
            string? chosenFolder = await FolderOrFilePickerService.PickFolderAsync(
                topLevel,
                DualSortSortedPath,
                title,
                _langService.CurrentLanguage);

            if (!string.IsNullOrWhiteSpace(chosenFolder) && Directory.Exists(chosenFolder))
            {
                DualSortSortedPath = chosenFolder;
                await LoadSortedFolderOnlyAsync();
            }
        }
        catch (Exception ex)
        {
            AddLog("WARN", $"[DualSort] Lỗi khi chọn thư mục đã lọc: {ex.Message}");
        }
    }

    [RelayCommand]
    public void OpenDualSortSortedFolder()
    {
        if (!string.IsNullOrWhiteSpace(DualSortSortedPath))
        {
            _downloadEngine.OpenDirectoryInExplorer(DualSortSortedPath);
        }
    }

    // ==========================================
    // ĐIỀU HƯỚNG THƯ MỤC ANH EM (PREVIOUS / NEXT FOLDER)
    // ==========================================
    private List<string> GetDualSortSiblingFolders()
    {
        if (string.IsNullOrWhiteSpace(DualSortSourcePath))
            return new List<string>();

        try
        {
            string cleanSource = DualSortSourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(cleanSource))
                return new List<string>();

            string? parent = Path.GetDirectoryName(cleanSource);
            if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
                return new List<string>();

            // Lấy toàn bộ thư mục con, bỏ qua thư mục ẩn, thư mục hệ thống và thư mục output "-sorted"
            var dirs = Directory.GetDirectories(parent)
                .Where(d =>
                {
                    string name = Path.GetFileName(d.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (string.IsNullOrWhiteSpace(name)) return false;
                    if (name.StartsWith(".") || name.StartsWith("$")) return false;
                    if (name.EndsWith("-sorted", StringComparison.OrdinalIgnoreCase)) return false;
                    return true;
                })
                .OrderBy(d => d, NaturalSortComparer.Instance)
                .ToList();

            return dirs;
        }
        catch (Exception ex)
        {
            AddLog("WARN", $"[DualSort] Lỗi khi quét thư mục anh em: {ex.Message}");
            return new List<string>();
        }
    }

    [RelayCommand]
    public async Task DualSortPreviousFolderAsync()
    {
        if (string.IsNullOrWhiteSpace(DualSortSourcePath))
        {
            DualSortStatusText = "Chưa chọn Thư mục gốc!";
            return;
        }

        var dirs = GetDualSortSiblingFolders();
        if (dirs.Count == 0)
        {
            DualSortStatusText = "Không tìm thấy thư mục nào trong thư mục cha!";
            return;
        }

        string cleanCurrent = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        int currentIndex = dirs.FindIndex(d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), cleanCurrent, StringComparison.OrdinalIgnoreCase));

        if (currentIndex < 0)
        {
            // Nếu folder hiện tại không nằm trong danh sách (hoặc vừa tạo mới), nạp folder đầu tiên
            await SwitchDualSortSourceFolderAsync(dirs[0], 1, dirs.Count);
            return;
        }

        if (currentIndex == 0)
        {
            DualSortStatusText = $"Đã ở thư mục đầu tiên! (1/{dirs.Count})";
            return;
        }

        string targetDir = dirs[currentIndex - 1];
        await SwitchDualSortSourceFolderAsync(targetDir, currentIndex, dirs.Count);
    }

    [RelayCommand]
    public async Task DualSortNextFolderAsync()
    {
        if (string.IsNullOrWhiteSpace(DualSortSourcePath))
        {
            DualSortStatusText = "Chưa chọn Thư mục gốc!";
            return;
        }

        var dirs = GetDualSortSiblingFolders();
        if (dirs.Count == 0)
        {
            DualSortStatusText = "Không tìm thấy thư mục nào trong thư mục cha!";
            return;
        }

        string cleanCurrent = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        int currentIndex = dirs.FindIndex(d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), cleanCurrent, StringComparison.OrdinalIgnoreCase));

        if (currentIndex < 0)
        {
            // Nếu folder hiện tại không nằm trong danh sách, nạp folder đầu tiên
            await SwitchDualSortSourceFolderAsync(dirs[0], 1, dirs.Count);
            return;
        }

        if (currentIndex >= dirs.Count - 1)
        {
            DualSortStatusText = $"Đã ở thư mục cuối cùng! ({dirs.Count}/{dirs.Count})";
            return;
        }

        string targetDir = dirs[currentIndex + 1];
        await SwitchDualSortSourceFolderAsync(targetDir, currentIndex + 2, dirs.Count);
    }

    private async Task SwitchDualSortSourceFolderAsync(string targetDir, int humanIndex, int totalCount)
    {
        try
        {
            CloseDualSortPreview();

            DualSortSourcePath = targetDir;
            if (IsAutoCreateSortedFolder)
            {
                string dirName = Path.GetFileName(targetDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                DualSortSortedPath = Path.Combine(targetDir, $"{dirName}-sorted");
                try
                {
                    if (!Directory.Exists(DualSortSortedPath))
                    {
                        Directory.CreateDirectory(DualSortSortedPath);
                    }
                }
                catch { }
            }

            // Xóa Undo / Redo để bảo toàn an toàn dữ liệu file giữa các folder
            _dualSortUndoBatches.Clear();
            _dualSortRedoBatches.Clear();
            CanUndoSort = false;
            CanRedoSort = false;

            // Đặt lại chế độ Batch Part
            IsBatchModeActive = false;
            BatchStartItem = null;
            BatchPartNumber = 1;
            RefreshBatchProperties();

            await LoadBothSortFoldersAsync();

            string folderName = Path.GetFileName(targetDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            DualSortStatusText = $"[{humanIndex}/{totalCount}] Đã chuyển sang: {folderName}";
            AddLog("INFO", $"[DualSort] Chuyển thư mục ({humanIndex}/{totalCount}): {targetDir}");
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi chuyển thư mục: {ex.Message}";
            AddLog("WARN", $"[DualSort] Lỗi khi chuyển thư mục: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task RefreshDualSortFoldersAsync()
    {
        await LoadBothSortFoldersAsync();
    }

    // ==========================================
    // TẢI ẢNH VÀ THUMBNAIL TỪ 2 THƯ MỤC
    // ==========================================
    public async Task LoadBothSortFoldersAsync()
    {
        _dualSortThumbCts?.Cancel();
        _dualSortThumbCts = new CancellationTokenSource();
        var ct = _dualSortThumbCts.Token;

        IsDualSortLoading = true;
        DualSortStatusText = "Đang quét danh sách ảnh...";

        try
        {
            // 1. Quét thư mục gốc
            var sourceFiles = new List<string>();
            if (!string.IsNullOrWhiteSpace(DualSortSourcePath) && Directory.Exists(DualSortSourcePath))
            {
                sourceFiles = Directory.EnumerateFiles(DualSortSourcePath, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => _validImageExtensions.Contains(Path.GetExtension(f)))
                    .OrderBy(f => f, NaturalSortComparer.Instance)
                    .ToList();
            }

            // 2. Quét thư mục đã lọc
            var sortedFiles = new List<string>();
            if (!string.IsNullOrWhiteSpace(DualSortSortedPath) && Directory.Exists(DualSortSortedPath))
            {
                sortedFiles = Directory.EnumerateFiles(DualSortSortedPath, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => _validImageExtensions.Contains(Path.GetExtension(f)))
                    .OrderBy(f => f, NaturalSortComparer.Instance)
                    .ToList();
            }

            var srcItems = sourceFiles.Select(f => new PictureSortItem(f)).ToList();
            var srtItems = sortedFiles.Select(f => new PictureSortItem(f)).ToList();

            DualSortSourceItems = new ObservableCollection<PictureSortItem>(srcItems);
            DualSortSortedItems = new ObservableCollection<PictureSortItem>(srtItems);
            DualSortSourceCount = srcItems.Count;
            DualSortSortedCount = srtItems.Count;

            UpdateDualSortStatusText();
            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            // Tự động xem trước ảnh đầu tiên nếu có (không tự động tick checkbox IsSelected)
            if (srcItems.Count > 0)
            {
                LoadPreviewItem(srcItems[0]);
            }
            else if (srtItems.Count > 0)
            {
                LoadPreviewItem(srtItems[0]);
            }
            else
            {
                DualSortSelectedPreview = null;
                DualSortPreviewBitmap = null;
            }

            // 3. Khởi chạy luồng background giải mã thumbnail mượt mà
            _ = Task.Run(() => LoadThumbnailsBackgroundAsync(srcItems.Concat(srtItems).ToList(), ct), ct);
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi nạp ảnh: {ex.Message}";
        }
        finally
        {
            IsDualSortLoading = false;
        }
    }

    private async Task LoadSortedFolderOnlyAsync()
    {
        try
        {
            var sortedFiles = new List<string>();
            if (!string.IsNullOrWhiteSpace(DualSortSortedPath) && Directory.Exists(DualSortSortedPath))
            {
                sortedFiles = Directory.EnumerateFiles(DualSortSortedPath, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => _validImageExtensions.Contains(Path.GetExtension(f)))
                    .OrderBy(f => f, NaturalSortComparer.Instance)
                    .ToList();
            }

            var srtItems = sortedFiles.Select(f => new PictureSortItem(f)).ToList();
            DualSortSortedItems = new ObservableCollection<PictureSortItem>(srtItems);
            DualSortSortedCount = srtItems.Count;
            UpdateDualSortStatusText();
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            _dualSortThumbCts?.Cancel();
            _dualSortThumbCts = new CancellationTokenSource();
            var ct = _dualSortThumbCts.Token;
            _ = Task.Run(() => LoadThumbnailsBackgroundAsync(srtItems, ct), ct);
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi nạp thư mục đã lọc: {ex.Message}";
        }
    }

    private async Task LoadThumbnailsBackgroundAsync(List<PictureSortItem> items, CancellationToken ct)
    {
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = OperatingSystem.IsAndroid() ? 2 : 4,
            CancellationToken = ct
        };

        try
        {
            await Parallel.ForEachAsync(items, parallelOptions, async (item, token) =>
            {
                if (token.IsCancellationRequested || !File.Exists(item.FilePath)) return;

                try
                {
                    int origW = 0;
                    int origH = 0;
                    Bitmap? thumbBmp = null;

                    if (VideoThumbnailService.IsVideoFile(item.FilePath))
                    {
                        // 1. Phân tích kích thước video gốc thật từ container (720x1280, 1920x1080...)
                        try
                        {
                            if (VideoMetadataParser.GetVideoDimensions(item.FilePath, out int vw, out int vh) && vw > 0 && vh > 0)
                            {
                                origW = vw;
                                origH = vh;
                            }
                        }
                        catch { }

                        // 2. Trích xuất frame thumbnail video (.mp4, .webm, .mkv, .ts)
                        thumbBmp = VideoThumbnailService.GetVideoThumbnail(item.FilePath, 480, 480, out int tw, out int th);
                        if (origW <= 0 || origH <= 0)
                        {
                            origW = tw;
                            origH = th;
                        }
                    }
                    else
                    {
                        // 1. Đọc metadata kích thước ảnh gốc siêu tốc bằng SKCodec (chỉ đọc header, không nạp toàn bộ ảnh)
                        try
                        {
                            using var headerStream = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            using var codec = SKCodec.Create(headerStream);
                            if (codec != null)
                            {
                                origW = codec.Info.Width;
                                origH = codec.Info.Height;
                            }
                        }
                        catch { }

                        // 2. Tạo thumbnail trực tiếp bằng Avalonia Bitmap.DecodeToWidth (chuẩn 100% mọi định dạng JPG, PNG, WEBP, GIF, BMP)
                        try
                        {
                            using var imgStream = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            thumbBmp = Bitmap.DecodeToWidth(imgStream, 480);
                        }
                        catch
                        {
                            try
                            {
                                using var fallbackStream = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                                thumbBmp = new Bitmap(fallbackStream);
                            }
                            catch { }
                        }
                    }

                    if (thumbBmp != null)
                    {
                        if (origW <= 0 || origH <= 0)
                        {
                            origW = thumbBmp.PixelSize.Width;
                            origH = thumbBmp.PixelSize.Height;
                        }

                        Dispatcher.UIThread.Post(() =>
                        {
                            item.UpdateDimensions(origW, origH);
                            item.Thumbnail = thumbBmp;
                        }, DispatcherPriority.Background);
                    }
                }
                catch { }
            });
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private void RestoreItemThumbnailIfNeeded(PictureSortItem item)
    {
        if (item.Thumbnail != null) return;
        _ = Task.Run(() => LoadThumbnailsBackgroundAsync(new List<PictureSortItem> { item }, CancellationToken.None));
    }

    private void UpdateDualSortStatusText()
    {
        DualSortStatusText = $"Đã tải {DualSortSourceCount} ảnh gốc, {DualSortSortedCount} ảnh đã lọc.";
    }

    // ==========================================
    // CHỌN ITEM & XEM TRƯỚC CHI TIẾT
    // ==========================================
    public void LoadPreviewItem(PictureSortItem? item)
    {
        if (item == null) return;
        DualSortSelectedPreview = item;

        // Tải ảnh xem trước chi tiết (Full size)
        Task.Run(() =>
        {
            try
            {
                if (File.Exists(item.FilePath))
                {
                    Bitmap? fullBmp = null;
                    if (VideoThumbnailService.IsVideoFile(item.FilePath))
                    {
                        fullBmp = VideoThumbnailService.GetVideoThumbnail(item.FilePath, 1280, 1280, out _, out _);
                    }
                    else
                    {
                        using var fs = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        fullBmp = new Bitmap(fs);
                    }

                    if (fullBmp != null)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (DualSortSelectedPreview == item)
                            {
                                DualSortPreviewBitmap = fullBmp;
                            }
                            else
                            {
                                fullBmp.Dispose();
                            }
                        });
                    }
                }
            }
            catch { }
        });
    }

    [RelayCommand]
    public void SelectDualSortItem(PictureSortItem? item)
    {
        if (item == null) return;

        item.IsSelected = true;
        DualSortSelectedPreview = item;

        // Tải ảnh xem trước chi tiết (Full size)
        Task.Run(() =>
        {
            try
            {
                if (File.Exists(item.FilePath))
                {
                    Bitmap? fullBmp = null;
                    if (VideoThumbnailService.IsVideoFile(item.FilePath))
                    {
                        fullBmp = VideoThumbnailService.GetVideoThumbnail(item.FilePath, 1280, 1280, out _, out _);
                    }
                    else
                    {
                        using var fs = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        fullBmp = new Bitmap(fs);
                    }

                    if (fullBmp != null)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (DualSortSelectedPreview == item)
                            {
                                DualSortPreviewBitmap = fullBmp;
                            }
                            else
                            {
                                fullBmp.Dispose();
                            }
                        });
                    }
                }
            }
            catch { }
        });
    }

    // ==========================================
    // CLICK & DOUBLE CLICK INTERACTIONS
    // ==========================================
    [RelayCommand]
    public void OnSourceItemClicked(PictureSortItem? item)
    {
        if (item == null) return;

        if (IsBatchModeActive)
        {
            HandleBatchItemClick(item, isSource: true);
            return;
        }

        // Single Mode: Đổi trạng thái chọn (giữ nguyên các ảnh đã chọn khác)
        item.IsSelected = !item.IsSelected;
        DualSortSelectedPreview = item;

        if (IsOneClickFastSort)
        {
            SortItemForward(item);
        }
    }

    [RelayCommand]
    public void OnSortedItemClicked(PictureSortItem? item)
    {
        if (item == null) return;

        if (IsBatchModeActive)
        {
            HandleBatchItemClick(item, isSource: false);
            return;
        }

        item.IsSelected = !item.IsSelected;
        DualSortSelectedPreview = item;

        if (IsOneClickFastSort)
        {
            SortItemBackward(item);
        }
    }

    [RelayCommand]
    public void OnSourceItemDoubleClicked(PictureSortItem? item)
    {
        if (item == null) return;
        SortItemForward(item);
    }

    [RelayCommand]
    public void OnSortedItemDoubleClicked(PictureSortItem? item)
    {
        if (item == null) return;
        SortItemBackward(item);
    }

    // ==========================================
    // CHUYỂN ẢNH SANG SORTED & TRẢ LẠI GỐC (HỖ TRỢ CẢ SINGLE & BATCH)
    // ==========================================
    [RelayCommand]
    public void SortSelectedForward()
    {
        var selectedList = DualSortSourceItems.Where(x => x.IsSelected).ToList();
        if (selectedList.Count == 0 && DualSortSelectedPreview != null && DualSortSourceItems.Contains(DualSortSelectedPreview))
        {
            selectedList.Add(DualSortSelectedPreview);
        }

        if (selectedList.Count == 0)
        {
            DualSortStatusText = "Chưa chọn ảnh nào bên Thư mục gốc để chuyển!";
            return;
        }

        if (string.IsNullOrWhiteSpace(DualSortSortedPath))
        {
            DualSortStatusText = "Vui lòng chọn Thư mục đã lọc trước!";
            return;
        }

        try
        {
            if (selectedList.Count > 1)
            {
                StartDualSortProgress(
                    _langService.CurrentLanguage == "VI" ? $"Đang chuyển {selectedList.Count} ảnh sang Thư mục đã lọc..." : $"Moving {selectedList.Count} images...",
                    selectedList[0].FileName);
            }

            if (!Directory.Exists(DualSortSortedPath))
            {
                Directory.CreateDirectory(DualSortSortedPath);
            }

            var batchHistory = new List<PictureSortHistoryEntry>();
            int total = selectedList.Count;

            for (int i = 0; i < total; i++)
            {
                var item = selectedList[i];
                if (total > 1)
                {
                    UpdateDualSortProgress((i + 1) * 100.0 / total, detail: item.FileName);
                }

                try
                {
                    string sourceFile = item.FilePath;
                    string destFile = Path.Combine(DualSortSortedPath, item.FileName);
                    destFile = GetUniqueFilePath(destFile);

                    if (IsSortMoveMode)
                    {
                        File.Move(sourceFile, destFile, overwrite: true);
                        batchHistory.Add(new PictureSortHistoryEntry(sourceFile, destFile, IsMove: true, WasFromSourceToSorted: true, item.Thumbnail, item.Width, item.Height, item.ResolutionText));
                    }
                    else
                    {
                        File.Copy(sourceFile, destFile, overwrite: true);
                        batchHistory.Add(new PictureSortHistoryEntry(sourceFile, destFile, IsMove: false, WasFromSourceToSorted: true, item.Thumbnail, item.Width, item.Height, item.ResolutionText));
                    }

                    DualSortSourceItems.Remove(item);

                    var newItem = new PictureSortItem(destFile)
                    {
                        Thumbnail = item.Thumbnail,
                        Width = item.Width,
                        Height = item.Height,
                        ResolutionText = item.ResolutionText,
                        IsSelected = false
                    };
                    DualSortSortedItems.Insert(0, newItem);
                }
                catch (Exception ex)
                {
                    DualSortStatusText = $"Lỗi khi chuyển '{item.FileName}': {ex.Message}";
                }
            }

            if (batchHistory.Count > 0)
            {
                _dualSortUndoBatches.Push(batchHistory);
                _dualSortRedoBatches.Clear();
                CanUndoSort = true;
                CanRedoSort = false;
            }

            DualSortSourceCount = DualSortSourceItems.Count;
            DualSortSortedCount = DualSortSortedItems.Count;
            UpdateDualSortStatusText();

            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            DualSortStatusText = $"Đã chuyển {batchHistory.Count} ảnh sang Thư mục đã lọc.";
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi chuyển hàng loạt: {ex.Message}";
        }
        finally
        {
            if (selectedList.Count > 1)
            {
                FinishDualSortProgress();
            }
        }
    }

    [RelayCommand]
    public void SortSelectedBackward()
    {
        var selectedList = DualSortSortedItems.Where(x => x.IsSelected).ToList();
        if (selectedList.Count == 0 && DualSortSelectedPreview != null && DualSortSortedItems.Contains(DualSortSelectedPreview))
        {
            selectedList.Add(DualSortSelectedPreview);
        }

        if (selectedList.Count == 0)
        {
            DualSortStatusText = "Chưa chọn ảnh nào bên Thư mục đã lọc để trả lại!";
            return;
        }

        if (string.IsNullOrWhiteSpace(DualSortSourcePath))
        {
            DualSortStatusText = "Vui lòng chọn Thư mục gốc trước!";
            return;
        }

        try
        {
            if (selectedList.Count > 1)
            {
                StartDualSortProgress(
                    _langService.CurrentLanguage == "VI" ? $"Đang trả {selectedList.Count} ảnh về Thư mục gốc..." : $"Returning {selectedList.Count} images...",
                    selectedList[0].FileName);
            }

            if (!Directory.Exists(DualSortSourcePath))
            {
                Directory.CreateDirectory(DualSortSourcePath);
            }

            var batchHistory = new List<PictureSortHistoryEntry>();
            int total = selectedList.Count;

            for (int i = 0; i < total; i++)
            {
                var item = selectedList[i];
                if (total > 1)
                {
                    UpdateDualSortProgress((i + 1) * 100.0 / total, detail: item.FileName);
                }

                try
                {
                    string sourceFile = item.FilePath;
                    string destFile = Path.Combine(DualSortSourcePath, item.FileName);
                    destFile = GetUniqueFilePath(destFile);

                    if (IsSortMoveMode)
                    {
                        File.Move(sourceFile, destFile, overwrite: true);
                        batchHistory.Add(new PictureSortHistoryEntry(sourceFile, destFile, IsMove: true, WasFromSourceToSorted: false, item.Thumbnail, item.Width, item.Height, item.ResolutionText));
                    }
                    else
                    {
                        RecycleBinService.DeleteDualSortToRecycleBin(sourceFile);
                        batchHistory.Add(new PictureSortHistoryEntry(destFile, sourceFile, IsMove: false, WasFromSourceToSorted: false, item.Thumbnail, item.Width, item.Height, item.ResolutionText));
                    }

                    DualSortSortedItems.Remove(item);

                    var newItem = new PictureSortItem(destFile)
                    {
                        Thumbnail = item.Thumbnail,
                        Width = item.Width,
                        Height = item.Height,
                        ResolutionText = item.ResolutionText,
                        IsSelected = false
                    };
                    DualSortSourceItems.Add(newItem);
                }
                catch (Exception ex)
                {
                    DualSortStatusText = $"Lỗi khi trả '{item.FileName}': {ex.Message}";
                }
            }

            if (batchHistory.Count > 0)
            {
                _dualSortUndoBatches.Push(batchHistory);
                _dualSortRedoBatches.Clear();
                CanUndoSort = true;
                CanRedoSort = false;
            }

            DualSortSourceCount = DualSortSourceItems.Count;
            DualSortSortedCount = DualSortSortedItems.Count;
            UpdateDualSortStatusText();

            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            DualSortStatusText = $"Đã trả {batchHistory.Count} ảnh về Thư mục gốc.";
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi trả hàng loạt: {ex.Message}";
        }
        finally
        {
            if (selectedList.Count > 1)
            {
                FinishDualSortProgress();
            }
        }
    }

    public void SortItemForward(PictureSortItem item)
    {
        if (string.IsNullOrWhiteSpace(DualSortSortedPath))
        {
            DualSortStatusText = "Vui lòng chọn Thư mục đã lọc trước!";
            return;
        }

        try
        {
            if (!Directory.Exists(DualSortSortedPath))
            {
                Directory.CreateDirectory(DualSortSortedPath);
            }

            string sourceFile = item.FilePath;
            string destFile = Path.Combine(DualSortSortedPath, item.FileName);
            destFile = GetUniqueFilePath(destFile);

            PictureSortHistoryEntry historyEntry;
            if (IsSortMoveMode)
            {
                File.Move(sourceFile, destFile, overwrite: true);
                historyEntry = new PictureSortHistoryEntry(sourceFile, destFile, IsMove: true, WasFromSourceToSorted: true, item.Thumbnail, item.Width, item.Height, item.ResolutionText);
            }
            else
            {
                File.Copy(sourceFile, destFile, overwrite: true);
                historyEntry = new PictureSortHistoryEntry(sourceFile, destFile, IsMove: false, WasFromSourceToSorted: true, item.Thumbnail, item.Width, item.Height, item.ResolutionText);
            }

            _dualSortUndoBatches.Push(new List<PictureSortHistoryEntry> { historyEntry });
            _dualSortRedoBatches.Clear();
            CanUndoSort = true;
            CanRedoSort = false;

            int oldIndex = DualSortSourceItems.IndexOf(item);
            DualSortSourceItems.Remove(item);

            var newItem = new PictureSortItem(destFile)
            {
                Thumbnail = item.Thumbnail,
                Width = item.Width,
                Height = item.Height,
                ResolutionText = item.ResolutionText
            };
            DualSortSortedItems.Insert(0, newItem);

            DualSortSourceCount = DualSortSourceItems.Count;
            DualSortSortedCount = DualSortSortedItems.Count;
            UpdateDualSortStatusText();

            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            if (DualSortSourceItems.Count > 0)
            {
                int nextIndex = Math.Clamp(oldIndex, 0, DualSortSourceItems.Count - 1);
                SelectDualSortItem(DualSortSourceItems[nextIndex]);
            }
            else
            {
                SelectDualSortItem(newItem);
            }
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi chuyển ảnh '{item.FileName}': {ex.Message}";
        }
    }

    public void SortItemBackward(PictureSortItem item)
    {
        if (string.IsNullOrWhiteSpace(DualSortSourcePath))
        {
            DualSortStatusText = "Vui lòng chọn Thư mục gốc trước!";
            return;
        }

        try
        {
            if (!Directory.Exists(DualSortSourcePath))
            {
                Directory.CreateDirectory(DualSortSourcePath);
            }

            string sourceFile = item.FilePath;
            string destFile = Path.Combine(DualSortSourcePath, item.FileName);
            destFile = GetUniqueFilePath(destFile);

            PictureSortHistoryEntry historyEntry;
            if (IsSortMoveMode)
            {
                File.Move(sourceFile, destFile, overwrite: true);
                historyEntry = new PictureSortHistoryEntry(sourceFile, destFile, IsMove: true, WasFromSourceToSorted: false, item.Thumbnail, item.Width, item.Height, item.ResolutionText);
            }
            else
            {
                RecycleBinService.DeleteDualSortToRecycleBin(sourceFile);
                historyEntry = new PictureSortHistoryEntry(destFile, sourceFile, IsMove: false, WasFromSourceToSorted: false, item.Thumbnail, item.Width, item.Height, item.ResolutionText);
            }

            _dualSortUndoBatches.Push(new List<PictureSortHistoryEntry> { historyEntry });
            _dualSortRedoBatches.Clear();
            CanUndoSort = true;
            CanRedoSort = false;

            int oldIndex = DualSortSortedItems.IndexOf(item);
            DualSortSortedItems.Remove(item);

            var newItem = new PictureSortItem(destFile)
            {
                Thumbnail = item.Thumbnail,
                Width = item.Width,
                Height = item.Height,
                ResolutionText = item.ResolutionText
            };
            DualSortSourceItems.Add(newItem);

            DualSortSourceCount = DualSortSourceItems.Count;
            DualSortSortedCount = DualSortSortedItems.Count;
            UpdateDualSortStatusText();

            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            if (DualSortSortedItems.Count > 0)
            {
                int nextIndex = Math.Clamp(oldIndex, 0, DualSortSortedItems.Count - 1);
                SelectDualSortItem(DualSortSortedItems[nextIndex]);
            }
            else
            {
                SelectDualSortItem(newItem);
            }
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi trả ảnh '{item.FileName}': {ex.Message}";
        }
    }

    // ==========================================
    // HOÀN TÁC (UNDO) & LÀM LẠI (REDO) HỖ TRỢ BATCH
    // ==========================================
    [RelayCommand]
    public void UndoLastSort()
    {
        if (_dualSortUndoBatches.Count == 0) return;

        var batch = _dualSortUndoBatches.Pop();
        CanUndoSort = _dualSortUndoBatches.Count > 0;

        var redoList = new List<PictureSortHistoryEntry>();

        try
        {
            foreach (var entry in batch)
            {
                if (entry.WasFromSourceToSorted)
                {
                    // Hành động trước: Gốc -> Sorted (dest)
                    if (entry.IsMove)
                    {
                        if (File.Exists(entry.DestinationFilePath))
                        {
                            File.Move(entry.DestinationFilePath, entry.SourceFilePath, overwrite: true);
                        }
                    }
                    else
                    {
                        if (File.Exists(entry.DestinationFilePath))
                        {
                            File.Delete(entry.DestinationFilePath);
                        }
                    }

                    var itemInSorted = DualSortSortedItems.FirstOrDefault(x => x.FilePath.Equals(entry.DestinationFilePath, StringComparison.OrdinalIgnoreCase));
                    if (itemInSorted != null)
                    {
                        DualSortSortedItems.Remove(itemInSorted);
                    }

                    var restoredItem = new PictureSortItem(entry.SourceFilePath)
                    {
                        Thumbnail = entry.Thumbnail,
                        Width = entry.Width,
                        Height = entry.Height,
                        ResolutionText = entry.ResolutionText
                    };
                    DualSortSourceItems.Add(restoredItem);
                    RestoreItemThumbnailIfNeeded(restoredItem);
                }
                else
                {
                    // Hành động trước: Sorted -> Gốc (dest)
                    if (entry.IsMove)
                    {
                        if (File.Exists(entry.DestinationFilePath))
                        {
                            File.Move(entry.DestinationFilePath, entry.SourceFilePath, overwrite: true);
                        }
                    }

                    var itemInSource = DualSortSourceItems.FirstOrDefault(x => x.FilePath.Equals(entry.DestinationFilePath, StringComparison.OrdinalIgnoreCase));
                    if (itemInSource != null)
                    {
                        DualSortSourceItems.Remove(itemInSource);
                    }

                    var restoredItem = new PictureSortItem(entry.SourceFilePath)
                    {
                        Thumbnail = entry.Thumbnail,
                        Width = entry.Width,
                        Height = entry.Height,
                        ResolutionText = entry.ResolutionText
                    };
                    DualSortSortedItems.Add(restoredItem);
                    RestoreItemThumbnailIfNeeded(restoredItem);
                }

                redoList.Add(entry);
            }

            _dualSortRedoBatches.Push(redoList);
            CanRedoSort = true;

            DualSortSourceCount = DualSortSourceItems.Count;
            DualSortSortedCount = DualSortSortedItems.Count;
            UpdateDualSortStatusText();

            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            DualSortStatusText = $"Đã hoàn tác (Undo) {batch.Count} ảnh thành công.";
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi hoàn tác: {ex.Message}";
        }
    }

    [RelayCommand]
    public void RedoLastSort()
    {
        if (_dualSortRedoBatches.Count == 0) return;

        var batch = _dualSortRedoBatches.Pop();
        CanRedoSort = _dualSortRedoBatches.Count > 0;

        var undoList = new List<PictureSortHistoryEntry>();

        try
        {
            foreach (var entry in batch)
            {
                if (entry.WasFromSourceToSorted)
                {
                    // Làm lại: Gốc -> Sorted
                    if (entry.IsMove)
                    {
                        if (File.Exists(entry.SourceFilePath))
                        {
                            File.Move(entry.SourceFilePath, entry.DestinationFilePath, overwrite: true);
                        }
                    }
                    else
                    {
                        if (File.Exists(entry.SourceFilePath))
                        {
                            File.Copy(entry.SourceFilePath, entry.DestinationFilePath, overwrite: true);
                        }
                    }

                    var itemInSource = DualSortSourceItems.FirstOrDefault(x => x.FilePath.Equals(entry.SourceFilePath, StringComparison.OrdinalIgnoreCase));
                    if (itemInSource != null)
                    {
                        DualSortSourceItems.Remove(itemInSource);
                    }

                    var newItem = new PictureSortItem(entry.DestinationFilePath)
                    {
                        Thumbnail = entry.Thumbnail,
                        Width = entry.Width,
                        Height = entry.Height,
                        ResolutionText = entry.ResolutionText
                    };
                    DualSortSortedItems.Insert(0, newItem);
                    RestoreItemThumbnailIfNeeded(newItem);
                }
                else
                {
                    // Làm lại: Sorted -> Gốc
                    if (entry.IsMove)
                    {
                        if (File.Exists(entry.SourceFilePath))
                        {
                            File.Move(entry.SourceFilePath, entry.DestinationFilePath, overwrite: true);
                        }
                    }
                    else
                    {
                        if (File.Exists(entry.SourceFilePath))
                        {
                            File.Delete(entry.SourceFilePath);
                        }
                    }

                    var itemInSorted = DualSortSortedItems.FirstOrDefault(x => x.FilePath.Equals(entry.SourceFilePath, StringComparison.OrdinalIgnoreCase));
                    if (itemInSorted != null)
                    {
                        DualSortSortedItems.Remove(itemInSorted);
                    }

                    var newItem = new PictureSortItem(entry.DestinationFilePath)
                    {
                        Thumbnail = entry.Thumbnail,
                        Width = entry.Width,
                        Height = entry.Height,
                        ResolutionText = entry.ResolutionText
                    };
                    DualSortSourceItems.Add(newItem);
                    RestoreItemThumbnailIfNeeded(newItem);
                }

                undoList.Add(entry);
            }

            _dualSortUndoBatches.Push(undoList);
            CanUndoSort = true;

            DualSortSourceCount = DualSortSourceItems.Count;
            DualSortSortedCount = DualSortSortedItems.Count;
            UpdateDualSortStatusText();

            OnPropertyChanged(nameof(FilteredDualSortSourceItems));
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            DualSortStatusText = $"Đã làm lại (Redo) {batch.Count} ảnh thành công.";
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi khi làm lại (Redo): {ex.Message}";
        }
    }

    [RelayCommand]
    public void ToggleDualSortMobilePreview()
    {
        IsDualSortMobilePreviewExpanded = !IsDualSortMobilePreviewExpanded;
    }

    [RelayCommand]
    public void SelectDualSortSourceTab()
    {
        DualSortActiveTab = 0;
    }

    [RelayCommand]
    public void SelectDualSortSortedTab()
    {
        DualSortActiveTab = 1;
    }

    [RelayCommand]
    public void SelectDualSortMobileSourceTab()
    {
        SelectDualSortSourceTab();
    }

    [RelayCommand]
    public void SelectDualSortMobileSortedTab()
    {
        SelectDualSortSortedTab();
    }

    // ==========================================
    // POPUP PREVIEW TRÊN DESKTOP & ANDROID (HỖ TRỢ ẢNH ĐỘNG GIF & WEBP ANIMATED)
    // ==========================================
    public void ShowDualSortPreview(PictureSortItem? item)
    {
        if (!IsDualSortPreviewEnabled || item == null) return;

        // 1. Huỷ luồng animation trước đó nếu đang chạy
        _dualSortAnimationCts?.Cancel();
        _dualSortAnimationCts?.Dispose();
        _dualSortAnimationCts = null;

        DualSortPreviewItem = item;
        IsDualSortPreviewVisible = true;
        // 0ms Zero-Latency Poster: Nạp ngay lập tức hình ảnh có sẵn từ item để người dùng thấy ngay hình ảnh tức thì
        DualSortPreviewBitmap = item.Thumbnail;
        _dualSortVideoCachedFrames = null;

        bool isVideo = VideoThumbnailService.IsVideoFile(item.FilePath);
        if (isVideo)
        {
            string vExt = Path.GetExtension(item.FilePath).TrimStart('.').ToUpperInvariant();
            long durMs = VideoThumbnailService.GetVideoDurationMs(item.FilePath);
            string durText = VideoMetadataParser.FormatDuration(durMs);

            IsDualSortPreviewAnimated = true;
            DualSortPreviewAnimatedBadge = $"▶ VIDEO ({vExt} • TỰ PHÁT)";
            DualSortVideoDurationMs = durMs;
            DualSortVideoDurationText = durText;
            DualSortVideoCurrentTimeText = "00:00";
            DualSortVideoSeekTimeText = durMs > 0 ? $"00:00 / {durText}" : "00:00";
            IsDualSortVideoSeekable = true;
            IsDualSortVideoPaused = false;
            DualSortVideoSeekPosition = 0;

            // Mặc định khi mới mở video thì luôn luôn show tool (các nút điều khiển ở bottom)
            IsDualSortControlsOverlayVisible = true;
            OnPropertyChanged(nameof(IsDualSortControlsOverlayVisible));
            OnPropertyChanged(nameof(IsDualSortControlsVisible));

            if (IsDualSortTrueFullScreen)
            {
                ResetAutoHideControlsTimer();
            }
        }
        else
        {
            IsDualSortPreviewAnimated = false;
            DualSortPreviewAnimatedBadge = string.Empty;
            IsDualSortVideoSeekable = false;
            IsDualSortVideoPaused = false;
            DualSortVideoSeekPosition = 0;
            DualSortVideoSeekTimeText = string.Empty;
        }

        var cts = new CancellationTokenSource();
        _dualSortAnimationCts = cts;

        Task.Run(async () =>
        {
            try
            {
                if (!VideoThumbnailService.IsValidVideoPath(item.FilePath)) return;

                // 0. Xử lý xem trước Video (.webm, .mp4, .mkv, .ts) - DÙNG CHUNG BỘ KHUNG GIAO DIỆN & SERVICE
                if (isVideo)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        IsDualSortPreviewVideo = true;
                        DualSortVideoPlayer.RequestPreviousVideo = () => SelectPreviousDualSortItem();
                        DualSortVideoPlayer.RequestNextVideo = () => SelectNextDualSortItem();
                        DualSortVideoPlayer.RequestAutoNextVideo = () => SelectAutoNextDualSortItem();
                        DualSortVideoPlayer.RequestClose = () => CloseDualSortPreview();
                        DualSortVideoPlayer.RequestFullScreenChanged = isFs =>
                        {
                            IsDualSortTrueFullScreen = isFs;
                            IsDualSortPreviewMaximized = isFs;
                            OnPropertyChanged(nameof(DualSortPreviewMaximizeIcon));
                            OnPropertyChanged(nameof(DualSortPreviewMaximizeTooltip));

                            if (OperatingSystem.IsAndroid())
                            {
                                try
                                {
                                    AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(isFs);
                                    DualSortVideoPlayer.ApplyOrientationBasedOnResolution(isFs);
                                }
                                catch { }
                            }
                            else if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null)
                            {
                                desktop.MainWindow.WindowState = isFs ? Avalonia.Controls.WindowState.FullScreen : Avalonia.Controls.WindowState.Normal;
                            }
                        };
                    });

                    _ = DualSortVideoPlayer.PlayVideoAsync(item.FilePath, item.FileName);
                    return;
                }
                else
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        IsDualSortPreviewVideo = false;
                        DualSortVideoPlayer.StopVideo();
                    });
                }

                // 1. Nạp nhanh ảnh gốc tĩnh ban đầu để người dùng xem ngay lập tức (0ms latency)
                try
                {
                    using var fs = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var initialBmp = new Bitmap(fs);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (DualSortPreviewItem == item && IsDualSortPreviewVisible && !cts.IsCancellationRequested)
                        {
                            DualSortPreviewBitmap = initialBmp;
                        }
                        else
                        {
                            initialBmp.Dispose();
                        }
                    });
                }
                catch { }

                if (cts.IsCancellationRequested || !IsDualSortPreviewVisible || DualSortPreviewItem != item)
                    return;

                string ext = Path.GetExtension(item.FilePath).ToLowerInvariant();
                if (ext != ".gif" && ext != ".webp") return;

                // 2. Mở SKCodec C++ native siêu tốc để kiểm tra frame động (hỗ trợ 100% cả GIF lẫn WebP Animation)
                using var codecStream = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var codec = SKCodec.Create(codecStream);
                if (codec == null || codec.FrameCount <= 1) return;

                int totalFrames = codec.FrameCount;
                int origW = codec.Info.Width;
                int origH = codec.Info.Height;
                if (origW <= 0 || origH <= 0) return;

                // 3. Hiển thị badge 🎞️ GIF / 🎞️ WEBP
                string badge = ext == ".gif" ? $"🎞️ GIF ({totalFrames}f)" : $"🎞️ WEBP ({totalFrames}f)";
                Dispatcher.UIThread.Post(() =>
                {
                    if (DualSortPreviewItem == item && IsDualSortPreviewVisible && !cts.IsCancellationRequested)
                    {
                        IsDualSortPreviewAnimated = true;
                        DualSortPreviewAnimatedBadge = badge;
                    }
                });

                // 4. Tính kích thước render tối ưu (Max 640px để cực kỳ nhẹ RAM và siêu mượt 60fps)
                int targetW = origW;
                int targetH = origH;
                if (targetW > 640 || targetH > 640)
                {
                    float scale = Math.Min(640f / targetW, 640f / targetH);
                    targetW = Math.Max(1, (int)(targetW * scale));
                    targetH = Math.Max(1, (int)(targetH * scale));
                }

                // 5. Đọc danh sách thời gian trễ của từng frame
                var frameInfos = codec.FrameInfo;
                var durations = new int[totalFrames];
                for (int i = 0; i < totalFrames; i++)
                {
                    int d = frameInfos != null && i < frameInfos.Length ? frameInfos[i].Duration : 100;
                    if (d <= 15) d = 100; // Tránh delay = 0 hoặc quá thấp gây nghẽn CPU
                    durations[i] = d;
                }

                // 6. Khởi tạo Double Buffering WriteableBitmap để streaming render mượt mà, không tốn RAM
                var wbA = new WriteableBitmap(new PixelSize(targetW, targetH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                var wbB = new WriteableBitmap(new PixelSize(targetW, targetH), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);

                var origInfo = new SKImageInfo(origW, origH, SKColorType.Bgra8888, SKAlphaType.Premul);
                var targetInfo = new SKImageInfo(targetW, targetH, SKColorType.Bgra8888, SKAlphaType.Premul);
                using var baseBitmap = new SKBitmap(origInfo);
                IntPtr pixelsPtr = baseBitmap.GetPixels();

                try
                {
                    int currentFrame = 0;
                    bool useA = true;

                    // 7. Vòng lặp phát animation thời gian thực (Streaming Realtime Decode) với O(N) priorFrame
                    while (!cts.IsCancellationRequested && IsDualSortPreviewVisible && DualSortPreviewItem == item)
                    {
                        var codecOptions = currentFrame == 0 ? new SKCodecOptions(0) : new SKCodecOptions(currentFrame, currentFrame - 1);
                        var res = codec.GetPixels(origInfo, pixelsPtr, codecOptions);
                        if (res == SKCodecResult.Success)
                        {
                            var curWb = useA ? wbA : wbB;
                            using (var locked = curWb.Lock())
                            {
                                using var surface = SKSurface.Create(targetInfo, locked.Address, locked.RowBytes);
                                var canvas = surface.Canvas;
                                canvas.Clear(SKColors.Transparent);
                                canvas.DrawBitmap(baseBitmap, new SKRect(0, 0, targetW, targetH));
                            }

                            Dispatcher.UIThread.Post(() =>
                            {
                                if (!cts.IsCancellationRequested && IsDualSortPreviewVisible && DualSortPreviewItem == item)
                                {
                                    DualSortPreviewBitmap = curWb;
                                }
                            }, DispatcherPriority.Render);

                            useA = !useA;
                        }

                        int delay = Math.Max(33, durations[currentFrame]);
                        await Task.Delay(delay, cts.Token);
                        currentFrame = (currentFrame + 1) % totalFrames;
                    }
                }
                finally
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (DualSortPreviewBitmap == wbA || DualSortPreviewBitmap == wbB)
                        {
                            DualSortPreviewBitmap = null;
                        }
                        wbA.Dispose();
                        wbB.Dispose();
                    });
                }
            }
            catch (OperationCanceledException) { }
            catch { }
        }, cts.Token);
    }

    [RelayCommand]
    public void CloseDualSortPreview()
    {
        _dualSortAnimationCts?.Cancel();
        _dualSortAnimationCts?.Dispose();
        _dualSortAnimationCts = null;

        DualSortVideoPlayer.StopVideo();
        IsDualSortPreviewVideo = false;
        SharedVideoPlaybackEngine.Instance.Stop();

        DualSortPreviewBitmap = null;
        IsDualSortPreviewVisible = false;
        IsDualSortPreviewMaximized = false;
        IsDualSortTrueFullScreen = false;
        IsDualSortControlsOverlayVisible = true;
        _autoHideControlsCts?.Cancel();
        DualSortBrightness = 100.0;
        IsDualSortGestureHudVisible = false;
        OnPropertyChanged(nameof(DualSortTrueFullScreenIcon));
        OnPropertyChanged(nameof(IsDualSortControlsVisible));
        OnPropertyChanged(nameof(DualSortBrightnessOverlayOpacity));
        DualSortLooperPointAMs = null;
        DualSortLooperPointBMs = null;
        SharedVideoPlaybackEngine.Instance.SetLooper(null, null);
        DualSortLooperPointBMs = null;
        IsDualSortScrubbingVisible = false;
        IsDualSortVolumeHudVisible = false;
        DualSortPreviewItem = null;
        IsDualSortPreviewAnimated = false;
        DualSortPreviewAnimatedBadge = string.Empty;
        IsDualSortVideoSeekable = false;
        IsDualSortVideoPaused = false;
        _dualSortVideoCachedFrames = null;
        DualSortVideoSeekPosition = 0;
        DualSortVideoDurationMs = 0;
        DualSortVideoDurationText = "00:00";
        DualSortVideoCurrentTimeText = "00:00";
        DualSortVideoSeekTimeText = "00:00 / 00:00";

        if (OperatingSystem.IsAndroid())
        {
            try
            {
                AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(false);
                AndroidScreenControlService.SetOrientationMode?.Invoke(0);
            }
            catch { }
        }
    }

    // ==========================================
    // KEEP PARENT & KEEP CHILD ACTIONS
    // ==========================================
    [RelayCommand]
    public async Task KeepParentAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DualSortSortedPath) || !Directory.Exists(DualSortSortedPath))
            {
                DualSortStatusText = "Không tìm thấy thư mục Đã Lọc (Child) để thực hiện Keep Parent.";
                return;
            }

            string fullSource = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullSorted = Path.GetFullPath(DualSortSortedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(fullSource, fullSorted, StringComparison.OrdinalIgnoreCase))
            {
                DualSortStatusText = "Lỗi an toàn: Thư mục Gốc và Thư mục Đã Lọc trùng nhau!";
                return;
            }

            if (fullSource.StartsWith(fullSorted + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                DualSortStatusText = "Lỗi an toàn: Thư mục Đã Lọc không được là thư mục cha của Thư mục Gốc!";
                return;
            }

            IsDualSortLoading = true;
            DualSortStatusText = "Đang thực hiện Keep Parent (Chuyển thư mục child vào Thùng rác)...";

            StartDualSortProgress(
                _langService.CurrentLanguage == "VI" ? "Đang thực hiện Keep Parent..." : "Executing Keep Parent...",
                _langService.CurrentLanguage == "VI" ? "Chuyển thư mục child vào Thùng rác" : "Moving child folder to Trash");
            UpdateDualSortProgress(40);

            await Task.Run(() =>
            {
                try
                {
                    // Chuyển vào thùng rác (Recycle Bin / Trash) an toàn cho Windows & Linux
                    RecycleBinService.DeleteToRecycleBin(fullSorted);
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        DualSortStatusText = $"Lỗi khi chuyển thư mục child vào Thùng rác: {ex.Message}";
                    });
                }
            });
            UpdateDualSortProgress(90);

            DualSortSortedItems.Clear();
            DualSortSortedCount = 0;
            OnPropertyChanged(nameof(FilteredDualSortSortedItems));

            DualSortStatusText = "✅ Keep Parent hoàn tất: Đã giữ lại thư mục Gốc và chuyển thư mục Đã Lọc (Child) vào Thùng rác.";
            AddLog("INFO", $"[DualSort] Keep Parent: Đã chuyển thư mục child '{fullSorted}' vào Thùng rác.");
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi Keep Parent: {ex.Message}";
        }
        finally
        {
            IsDualSortLoading = false;
            FinishDualSortProgress();
        }
    }

    [RelayCommand]
    public async Task KeepChildAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DualSortSourcePath) || !Directory.Exists(DualSortSourcePath))
            {
                DualSortStatusText = "Không tìm thấy thư mục Gốc (Parent).";
                return;
            }

            if (string.IsNullOrWhiteSpace(DualSortSortedPath) || !Directory.Exists(DualSortSortedPath))
            {
                DualSortStatusText = "Không tìm thấy thư mục Đã Lọc (Child).";
                return;
            }

            string fullSource = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullSorted = Path.GetFullPath(DualSortSortedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(fullSource, fullSorted, StringComparison.OrdinalIgnoreCase))
            {
                DualSortStatusText = "Lỗi an toàn: Thư mục Gốc và Thư mục Đã Lọc trùng nhau!";
                return;
            }

            if (fullSource.StartsWith(fullSorted + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                DualSortStatusText = "Lỗi an toàn: Thư mục Đã Lọc không được là thư mục cha của Thư mục Gốc!";
                return;
            }

            IsDualSortLoading = true;
            DualSortStatusText = "Đang thực hiện Keep Child (Chuyển file gốc vào Thùng rác, chuyển ảnh lọc về gốc và dọn child)...";

            StartDualSortProgress(
                _langService.CurrentLanguage == "VI" ? "Đang thực hiện Keep Child..." : "Executing Keep Child...",
                _langService.CurrentLanguage == "VI" ? "Dọn ảnh cũ và nạp ảnh lọc" : "Cleaning old pictures and moving sorted");

            await Task.Run(() =>
            {
                var sourceFiles = Directory.EnumerateFiles(fullSource, "*.*", SearchOption.TopDirectoryOnly).ToList();
                var childFiles = Directory.Exists(fullSorted) ? Directory.EnumerateFiles(fullSorted, "*.*", SearchOption.TopDirectoryOnly).ToList() : new List<string>();
                int totalSteps = sourceFiles.Count + childFiles.Count + 1;
                int currentStep = 0;

                // 1. Chuyển toàn bộ file ảnh cũ ở parent vào Thùng rác (downloads\recycle bin\)
                foreach (var file in sourceFiles)
                {
                    try
                    {
                        RecycleBinService.DeleteDualSortToRecycleBin(file);
                    }
                    catch { }
                    currentStep++;
                    UpdateDualSortProgress(currentStep * 100.0 / Math.Max(totalSteps, 1), detail: Path.GetFileName(file));
                }

                // 2. Move toàn bộ file ở child vào parent
                if (Directory.Exists(fullSorted))
                {
                    foreach (var file in childFiles)
                    {
                        try
                        {
                            string fileName = Path.GetFileName(file);
                            string destPath = Path.Combine(fullSource, fileName);
                            if (File.Exists(destPath))
                            {
                                RecycleBinService.DeleteDualSortToRecycleBin(destPath);
                            }
                            File.Move(file, destPath);
                        }
                        catch { }
                        currentStep++;
                        UpdateDualSortProgress(currentStep * 100.0 / Math.Max(totalSteps, 1), detail: Path.GetFileName(file));
                    }

                    // 3. Chuyển thư mục child vào Thùng rác (downloads\recycle bin\)
                    try
                    {
                        RecycleBinService.DeleteDualSortToRecycleBin(fullSorted);
                    }
                    catch { }
                    currentStep++;
                    UpdateDualSortProgress(100);
                }
            });

            // Nạp lại danh sách parent, child sẽ trống
            await LoadBothSortFoldersAsync();

            DualSortStatusText = "✅ Keep Child hoàn tất: Đã chuyển file gốc cũ vào Thùng rác, chuyển toàn bộ ảnh lọc vào thư mục gốc và dọn thư mục child.";
            AddLog("INFO", $"[DualSort] Keep Child: Đã dọn '{fullSource}', chuyển file từ child sang và dọn child '{fullSorted}' vào Thùng rác.");
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi Keep Child: {ex.Message}";
        }
        finally
        {
            IsDualSortLoading = false;
            FinishDualSortProgress();
        }
    }

    [RelayCommand]
    public async Task KeepSelectedOnlyAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DualSortSourcePath) || !Directory.Exists(DualSortSourcePath))
            {
                DualSortStatusText = "Không tìm thấy thư mục Gốc (Parent).";
                return;
            }

            string fullSource = Path.GetFullPath(DualSortSourcePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? fullSorted = (!string.IsNullOrWhiteSpace(DualSortSortedPath) && Directory.Exists(DualSortSortedPath))
                ? Path.GetFullPath(DualSortSortedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                : null;

            if (fullSorted != null && string.Equals(fullSource, fullSorted, StringComparison.OrdinalIgnoreCase))
            {
                DualSortStatusText = "Lỗi an toàn: Thư mục Gốc và Thư mục Đã Lọc trùng nhau!";
                return;
            }

            if (fullSorted != null && fullSource.StartsWith(fullSorted + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                DualSortStatusText = "Lỗi an toàn: Thư mục Đã Lọc không được là thư mục cha của Thư mục Gốc!";
                return;
            }

            // Lấy danh sách ảnh được chọn ở cả Thư mục Gốc và Thư mục Đã Lọc
            var selectedSourceFiles = DualSortSourceItems.Where(x => x.IsSelected).Select(x => x.FilePath).Where(File.Exists).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selectedSortedFiles = DualSortSortedItems.Where(x => x.IsSelected).Select(x => x.FilePath).Where(File.Exists).ToList();

            int totalSelected = selectedSourceFiles.Count + selectedSortedFiles.Count;
            if (totalSelected == 0)
            {
                DualSortStatusText = "⚠️ Chưa có ảnh nào được chọn! Hãy tick chọn ít nhất một ảnh muốn giữ lại.";
                return;
            }

            IsDualSortLoading = true;
            DualSortStatusText = $"Đang thực hiện 'Chỉ giữ đã chọn' (Giữ {totalSelected} ảnh, chuyển các ảnh không chọn và thư mục child vào Thùng rác)...";

            StartDualSortProgress(
                _langService.CurrentLanguage == "VI" ? "Đang thực hiện Chỉ giữ đã chọn..." : "Executing Keep Selected Only...",
                _langService.CurrentLanguage == "VI" ? $"Giữ {totalSelected} ảnh, dọn các ảnh còn lại" : $"Keeping {totalSelected} pictures");

            await Task.Run(() =>
            {
                var allSourceDiskFiles = Directory.EnumerateFiles(fullSource, "*.*", SearchOption.TopDirectoryOnly).ToList();
                int totalSteps = allSourceDiskFiles.Count + selectedSortedFiles.Count + 1;
                int currentStep = 0;

                // 1. Chuyển các file ở Thư mục Gốc KHÔNG ĐƯỢC CHỌN vào Thùng rác (downloads\recycle bin\)
                foreach (var file in allSourceDiskFiles)
                {
                    if (!selectedSourceFiles.Contains(file))
                    {
                        try
                        {
                            RecycleBinService.DeleteDualSortToRecycleBin(file);
                        }
                        catch { }
                    }
                    currentStep++;
                    UpdateDualSortProgress(currentStep * 100.0 / Math.Max(totalSteps, 1), detail: Path.GetFileName(file));
                }

                // 2. Chuyển các file ĐƯỢC CHỌN ở Child Folder về Gốc (Parent)
                foreach (var file in selectedSortedFiles)
                {
                    try
                    {
                        string fileName = Path.GetFileName(file);
                        string destPath = Path.Combine(fullSource, fileName);
                        if (File.Exists(destPath))
                        {
                            RecycleBinService.DeleteDualSortToRecycleBin(destPath);
                        }
                        File.Move(file, destPath);
                    }
                    catch { }
                    currentStep++;
                    UpdateDualSortProgress(currentStep * 100.0 / Math.Max(totalSteps, 1), detail: Path.GetFileName(file));
                }

                // 3. Xóa luôn cả child folder sort (chuyển vào Thùng rác downloads\recycle bin\)
                if (fullSorted != null && Directory.Exists(fullSorted))
                {
                    try
                    {
                        RecycleBinService.DeleteDualSortToRecycleBin(fullSorted);
                    }
                    catch { }
                    currentStep++;
                    UpdateDualSortProgress(100);
                }
            });

            // 4. Xóa undo/redo stack vì cấu trúc thư mục đã thay đổi triệt để
            _dualSortUndoBatches.Clear();
            _dualSortRedoBatches.Clear();
            CanUndoSort = false;
            CanRedoSort = false;

            // 5. Nạp lại cả 2 thư mục (parent sẽ chỉ có các file được giữ, child đã biến mất)
            await LoadBothSortFoldersAsync();

            DualSortStatusText = $"✅ Hoàn tất 'Chỉ giữ đã chọn': Đã giữ lại {totalSelected} ảnh tại thư mục gốc, xóa các file không chọn và dọn sạch thư mục Đã Lọc.";
            AddLog("INFO", $"[DualSort] Chỉ Giữ Đã Chọn: Đã giữ lại {totalSelected} ảnh trong '{fullSource}', xóa các file thừa và dọn child folder '{fullSorted}' vào Thùng rác.");
        }
        catch (Exception ex)
        {
            DualSortStatusText = $"Lỗi Chỉ Giữ Đã Chọn: {ex.Message}";
        }
        finally
        {
            IsDualSortLoading = false;
            FinishDualSortProgress();
        }
    }

    private static string GetUniqueFilePath(string filePath)
    {
        if (!File.Exists(filePath)) return filePath;

        string dir = Path.GetDirectoryName(filePath) ?? string.Empty;
        string nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);
        string ext = Path.GetExtension(filePath);
        int counter = 1;

        string candidate;
        do
        {
            candidate = Path.Combine(dir, $"{nameWithoutExt}_{counter}{ext}");
            counter++;
        } while (File.Exists(candidate));

        return candidate;
    }

    /// <summary>
    /// Phát video trực tiếp trong Popup Video Player dùng chung (Single Source of Truth, chuẩn Dual Sort)
    /// Dùng cho cả Dual Sort, Thư viện (Directory), Lịch sử video và Mở tệp từ Explorer bên ngoài.
    /// Giúp hiển thị popup trực quan, không bị nghẽn trong TabControl hay ScrollViewer, 0 lag, 0 lỗi màn hình đen.
    /// </summary>
    private Views.VideoPlayerWindow? _activeVideoPlayerWindow;

    public async Task PlayVideoInPopupAsync(string videoPath, string? title = null, long startPositionMs = -1)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

        // Trên Desktop: mở VideoPlayerWindow độc lập (có border, move, minimize, maximize, nút X close)
        if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS())
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (_activeVideoPlayerWindow == null)
                {
                    var win = new Views.VideoPlayerWindow
                    {
                        DataContext = LibraryVm
                    };
                    win.Closed += (_, _) => _activeVideoPlayerWindow = null;
                    _activeVideoPlayerWindow = win;
                    win.Show();
                    await Task.Delay(80); // Đợi OpenGlControlBase hoàn tất OnOpenGlInit
                }
                else
                {
                    if (_activeVideoPlayerWindow.WindowState == Avalonia.Controls.WindowState.Minimized)
                    {
                        _activeVideoPlayerWindow.WindowState = Avalonia.Controls.WindowState.Normal;
                    }
                    _activeVideoPlayerWindow.Activate();
                }

                try
                {
                    string? dir = Path.GetDirectoryName(videoPath);
                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    {
                        var siblingVideos = Directory.GetFiles(dir)
                            .Where(LibraryScannerService.IsVideoFile)
                            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                        if (siblingVideos.Count > 0)
                        {
                            LibraryVm.VideoPlayer.SetPlaylist(siblingVideos, videoPath);
                        }
                    }
                }
                catch { }

                await LibraryVm.VideoPlayer.PlayVideoAsync(videoPath, title, startPositionMs);
            });
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // 1. Đóng trình đọc truyện nếu đang mở
            if (LibraryVm.InlineReaderVm != null)
            {
                try { LibraryVm.InlineReaderVm.Cleanup(); } catch { }
                LibraryVm.InlineReaderVm = null;
                LibraryVm.IsInlineReaderVisible = false;
            }

            // 2. Kích hoạt Popup Preview
            IsDualSortPreviewVisible = true;
            IsDualSortPreviewVideo = true;
            IsDualSortVideoSeekable = true;

            // 3. Cài đặt các Action callback cho DualSortVideoPlayer (mở từ Thư viện/Lịch sử/Explorer: Dùng playlist thư mục nội bộ)
            DualSortVideoPlayer.RequestPreviousVideo = null;
            DualSortVideoPlayer.RequestNextVideo = null;
            DualSortVideoPlayer.RequestAutoNextVideo = null;
            DualSortVideoPlayer.RequestClose = () => CloseDualSortPreview();
            DualSortVideoPlayer.RequestFullScreenChanged = isFs =>
            {
                IsDualSortTrueFullScreen = isFs;
                IsDualSortPreviewMaximized = isFs;
                OnPropertyChanged(nameof(DualSortPreviewMaximizeIcon));
                OnPropertyChanged(nameof(DualSortPreviewMaximizeTooltip));

                if (OperatingSystem.IsAndroid())
                {
                    try
                    {
                        AndroidScreenControlService.SetImmersiveFullScreen?.Invoke(isFs);
                        DualSortVideoPlayer.ApplyOrientationBasedOnResolution(isFs);
                    }
                    catch { }
                }
                else if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null)
                {
                    desktop.MainWindow.WindowState = isFs ? Avalonia.Controls.WindowState.FullScreen : Avalonia.Controls.WindowState.Normal;
                }
            };

            // 4. Đồng bộ danh sách phát từ thư mục hiện tại của video nếu có
            try
            {
                string? dir = Path.GetDirectoryName(videoPath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    var siblingVideos = Directory.GetFiles(dir)
                        .Where(LibraryScannerService.IsVideoFile)
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    if (siblingVideos.Count > 0)
                    {
                        DualSortVideoPlayer.SetPlaylist(siblingVideos, videoPath);
                    }
                }
            }
            catch { }
        });

        // 5. Khởi động phát video qua DualSortVideoPlayer
        await DualSortVideoPlayer.PlayVideoAsync(videoPath, title, startPositionMs);
    }
}
