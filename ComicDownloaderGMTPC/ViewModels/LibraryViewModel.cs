// ====================================================================================================
// FILE SUMMARY: LibraryViewModel.cs
// ----------------------------------------------------------------------------------------------------
// VAI TRÒ & MỤC ĐÍCH:
//   ViewModel quản lý Thư Viện Truyện (Library & Bookshelf), Quản lý Tiến độ Đọc Dở, Dấu Trang
//   (Bookmarks) và Lịch Sử Đọc (History) đa nền tảng.
//
// CÁC TÍNH NĂNG & THÀNH PHẦN CHÍNH:
//   - Quét tự động thư mục truyện trên đĩa: Nhận diện truyện theo thư mục, tập tin nén, ảnh bìa thumbnail.
//   - Lưu & Phục hồi tiến độ đọc dở: Quản lý tệp resume.md chuẩn Markdown và cơ sở dữ liệu tiến độ cục bộ.
//   - Đồng bộ đám mây đa tầng: Tích hợp sao lưu và phục hồi 2 chiều với Google Drive (thư mục \GMTPC\...).
//   - Phân loại & Tìm kiếm: Lọc theo tên truyện, tác giả, trạng thái đọc dở, đánh dấu yêu thích.
//
// LƯU Ý KỸ THUẬT & QUY TẮC BẢO TRÌ:
//   - Sử dụng cơ chế Smart 2-Way Merge khi đồng bộ file resume.md để không ghi đè mất tiến độ mới hơn.
//   - Tự động kiểm soát hạn mức Google Drive API với cơ chế Exponential Backoff khi gặp lỗi Rate Limit.
// ====================================================================================================

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ComicDownloaderGMTPC.Models;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.Views;

namespace ComicDownloaderGMTPC.ViewModels;

public partial class LibraryViewModel : ViewModelBase
{
    private readonly LibraryScannerService _scanner = LibraryScannerService.Instance;
    private CancellationTokenSource? _scanCts;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStorageTabActive))]
    [NotifyPropertyChangedFor(nameof(IsDirectoryTabActive))]
    [NotifyPropertyChangedFor(nameof(IsHistoryTabActive))]
    [NotifyPropertyChangedFor(nameof(IsVideoHistoryTabActive))]
    [NotifyPropertyChangedFor(nameof(IsBookmarkTabActive))]
    [NotifyPropertyChangedFor(nameof(StorageTabForeground))]
    [NotifyPropertyChangedFor(nameof(DirectoryTabForeground))]
    [NotifyPropertyChangedFor(nameof(HistoryTabForeground))]
    [NotifyPropertyChangedFor(nameof(VideoHistoryTabForeground))]
    [NotifyPropertyChangedFor(nameof(BookmarkTabForeground))]
    [NotifyPropertyChangedFor(nameof(StorageTabLineBackground))]
    [NotifyPropertyChangedFor(nameof(DirectoryTabLineBackground))]
    [NotifyPropertyChangedFor(nameof(HistoryTabLineBackground))]
    [NotifyPropertyChangedFor(nameof(VideoHistoryTabLineBackground))]
    [NotifyPropertyChangedFor(nameof(BookmarkTabLineBackground))]
    [NotifyPropertyChangedFor(nameof(StorageTabFontWeight))]
    [NotifyPropertyChangedFor(nameof(DirectoryTabFontWeight))]
    [NotifyPropertyChangedFor(nameof(HistoryTabFontWeight))]
    [NotifyPropertyChangedFor(nameof(VideoHistoryTabFontWeight))]
    [NotifyPropertyChangedFor(nameof(BookmarkTabFontWeight))]
    private string _activeSubTab = "Storage"; // Storage, Directory, History, VideoHistory, Bookmark

    public bool IsStorageTabActive => ActiveSubTab == "Storage";
    public bool IsDirectoryTabActive => ActiveSubTab == "Directory";
    public bool IsHistoryTabActive => ActiveSubTab == "History";
    public bool IsVideoHistoryTabActive => ActiveSubTab == "VideoHistory";
    public bool IsBookmarkTabActive => ActiveSubTab == "Bookmark";

    public string StorageTabForeground => IsStorageTabActive ? "#38BDF8" : "#94A3B8";
    public string DirectoryTabForeground => IsDirectoryTabActive ? "#38BDF8" : "#94A3B8";
    public string HistoryTabForeground => IsHistoryTabActive ? "#38BDF8" : "#94A3B8";
    public string VideoHistoryTabForeground => IsVideoHistoryTabActive ? "#38BDF8" : "#94A3B8";
    public string BookmarkTabForeground => IsBookmarkTabActive ? "#38BDF8" : "#94A3B8";

    public string StorageTabLineBackground => IsStorageTabActive ? "#38BDF8" : "Transparent";
    public string DirectoryTabLineBackground => IsDirectoryTabActive ? "#38BDF8" : "Transparent";
    public string HistoryTabLineBackground => IsHistoryTabActive ? "#38BDF8" : "Transparent";
    public string VideoHistoryTabLineBackground => IsVideoHistoryTabActive ? "#38BDF8" : "Transparent";
    public string BookmarkTabLineBackground => IsBookmarkTabActive ? "#38BDF8" : "Transparent";

    public FontWeight StorageTabFontWeight => IsStorageTabActive ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight DirectoryTabFontWeight => IsDirectoryTabActive ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight HistoryTabFontWeight => IsHistoryTabActive ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight VideoHistoryTabFontWeight => IsVideoHistoryTabActive ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight BookmarkTabFontWeight => IsBookmarkTabActive ? FontWeight.Bold : FontWeight.Normal;

    public ObservableCollection<StorageItemModel> StorageItems { get; } = new();
    public ObservableCollection<DirectoryItemModel> DirectoryItems { get; } = new();
    public ObservableCollection<HistoryItemModel> HistoryItems { get; } = new();
    public ObservableCollection<VideoHistoryItemModel> VideoHistoryItems { get; } = new();
    public ObservableCollection<BookmarkGroupModel> BookmarkGroups { get; } = new();
    public ObservableCollection<VideoBookmarkGroupModel> VideoBookmarkGroups { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllBookmarkFilterActive))]
    [NotifyPropertyChangedFor(nameof(IsComicBookmarkFilterActive))]
    [NotifyPropertyChangedFor(nameof(IsVideoBookmarkFilterActive))]
    private string _bookmarkFilterType = "All"; // "All", "Comic", "Video"

    public bool IsAllBookmarkFilterActive => BookmarkFilterType == "All";
    public bool IsComicBookmarkFilterActive => BookmarkFilterType == "Comic";
    public bool IsVideoBookmarkFilterActive => BookmarkFilterType == "Video";

    [ObservableProperty]
    private string _currentDirectoryPath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReadableCurrentDirectory))]
    private string _currentDirectoryReadableStatus = string.Empty;

    public bool HasReadableCurrentDirectory => !string.IsNullOrWhiteSpace(CurrentDirectoryReadableStatus);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DirectoryViewModeIcon))]
    [NotifyPropertyChangedFor(nameof(DirectoryViewModeText))]
    [NotifyPropertyChangedFor(nameof(IsDirectoryListView))]
    private bool _isDirectoryGridView;

    public bool IsDirectoryListView => !IsDirectoryGridView;

    [ObservableProperty]
    private int _directoryGridColumns = 3;

    public string DirectoryViewModeIcon => IsDirectoryGridView ? "📋" : "⊞";
    public string DirectoryViewModeText => IsDirectoryGridView ? "Danh sách" : "Lưới ô";

    [ObservableProperty]
    private string _directorySortMode = "NameAsc"; // NameAsc, NameDesc, DateDesc, SizeDesc

    [ObservableProperty]
    private bool _isDirectoryLoading;

    private CancellationTokenSource? _loadDirCts;

    [ObservableProperty]
    private string _libraryRootPath = string.Empty;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll))]
    [NotifyPropertyChangedFor(nameof(IsFilterCurrentFolder))]
    [NotifyPropertyChangedFor(nameof(IsFilterInProgress))]
    [NotifyPropertyChangedFor(nameof(IsFilterUnread))]
    [NotifyPropertyChangedFor(nameof(IsFilterCompleted))]
    [NotifyPropertyChangedFor(nameof(FilterAllBackground))]
    [NotifyPropertyChangedFor(nameof(FilterCurrentFolderBackground))]
    [NotifyPropertyChangedFor(nameof(FilterInProgressBackground))]
    [NotifyPropertyChangedFor(nameof(FilterUnreadBackground))]
    [NotifyPropertyChangedFor(nameof(FilterCompletedBackground))]
    private string _filterMode = "All"; // All, CurrentFolder, InProgress, Unread, Completed

    public bool IsFilterAll => FilterMode == "All";
    public bool IsFilterCurrentFolder => FilterMode == "CurrentFolder";
    public bool IsFilterInProgress => FilterMode == "InProgress";
    public bool IsFilterUnread => FilterMode == "Unread";
    public bool IsFilterCompleted => FilterMode == "Completed";

    public string FilterAllBackground => IsFilterAll ? "#0284C7" : "#1E293B";
    public string FilterCurrentFolderBackground => IsFilterCurrentFolder ? "#0284C7" : "#1E293B";
    public string FilterInProgressBackground => IsFilterInProgress ? "#D97706" : "#1E293B";
    public string FilterUnreadBackground => IsFilterUnread ? "#475569" : "#1E293B";
    public string FilterCompletedBackground => IsFilterCompleted ? "#059669" : "#1E293B";

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _statusMessage = "Nhấn 'Quét Thư Viện' để nạp danh sách truyện đã tải và lịch sử đọc.";

    public ObservableCollection<LibraryComicItem> AllComics { get; } = new();

    public ObservableCollection<LibraryComicItem> FilteredComics { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedComic))]
    private LibraryComicItem? _selectedComic;

    [ObservableProperty]
    private HistoryItemModel? _selectedHistoryItem;

    private readonly SemaphoreSlim _historyLock = new(1, 1);
    private CancellationTokenSource? _loadHistoryCts;

    public bool HasSelectedComic => SelectedComic != null;

    [ObservableProperty]
    private ObservableCollection<LibraryChapterItem> _selectedComicChapters = new();

    /// <summary>
    /// Bật/tắt chế độ mở trình đọc ở cửa sổ / Task độc lập (Mặc định BẬT trên cả Desktop và Android Đa nhiệm).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SeparateWindowModeText))]
    [NotifyPropertyChangedFor(nameof(SeparateWindowModeBackground))]
    private bool _isSeparateReaderWindowEnabled = true;

    public string SeparateWindowModeText =>
        IsSeparateReaderWindowEnabled
            ? "🗗 Cửa sổ đọc riêng (Đa nhiệm): BẬT"
            : "📌 Đọc trên màn hình chính: BẬT";

    public string SeparateWindowModeBackground =>
        IsSeparateReaderWindowEnabled ? "#059669" : "#334155";

    /// <summary>
    /// Hỗ trợ trình đọc toàn màn hình trực tiếp trên Mobile/Android SingleView (khi tắt chế độ cửa sổ độc lập).
    /// </summary>
    [ObservableProperty]
    private bool _isInlineReaderVisible;

    [ObservableProperty]
    private ComicReaderViewModel? _inlineReaderVm;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMobileLayout))]
    [NotifyPropertyChangedFor(nameof(IsDesktopLayout))]
    private bool _isCompactWidth;

    public bool IsMobileLayout => IsCompactWidth || OperatingSystem.IsAndroid();
    public bool IsDesktopLayout => !IsMobileLayout;

    /// <summary>
    /// Trên màn hình nhỏ/Android: 0 = Xem danh sách truyện (Comics), 1 = Xem danh sách chương (Chapters)
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowingComicsTab))]
    [NotifyPropertyChangedFor(nameof(IsShowingChaptersTab))]
    [NotifyPropertyChangedFor(nameof(ComicsTabBackground))]
    [NotifyPropertyChangedFor(nameof(ChaptersTabBackground))]
    private int _mobileViewTabIndex = 0;

    public bool IsShowingComicsTab => MobileViewTabIndex == 0;
    public bool IsShowingChaptersTab => MobileViewTabIndex == 1;

    public string ComicsTabBackground => IsShowingComicsTab ? "#0284C7" : "#1E293B";
    public string ChaptersTabBackground => IsShowingChaptersTab ? "#7C3AED" : "#1E293B";

    [RelayCommand]
    public void SwitchMobileTab(string? tabIndexStr)
    {
        if (int.TryParse(tabIndexStr, out int idx))
        {
            MobileViewTabIndex = Math.Clamp(idx, 0, 1);
        }
    }

    [RelayCommand]
    public void BackToComicsList()
    {
        MobileViewTabIndex = 0;
    }

    [RelayCommand]
    public void SelectComicAndOpenChapters(LibraryComicItem? comic)
    {
        if (comic == null) return;
        SelectedComic = comic;
        if (IsMobileLayout)
        {
            MobileViewTabIndex = 1;
        }
    }

    private bool _isDataLoaded = false;
    private readonly object _dataLoadLock = new();

    public async Task EnsureDataLoadedAsync()
    {
        if (_isDataLoaded) return;
        lock (_dataLoadLock)
        {
            if (_isDataLoaded) return;
            _isDataLoaded = true;
        }

        try
        {
            string? savedRoot = ReadProgressStore.Instance.GetLastLibraryRootPath();
            if (!string.IsNullOrWhiteSpace(savedRoot) && (Directory.Exists(savedRoot) || OperatingSystem.IsAndroid()))
            {
                LibraryRootPath = savedRoot;
                CurrentDirectoryPath = savedRoot;
            }

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                try { LoadStorageItems(); } catch { }
                try { LoadBookmarkGroups(); } catch { }
                try { LoadVideoBookmarkGroups(); } catch { }
            });

            if (!OperatingSystem.IsAndroid() || DownloadEngineService.CanWriteToDirectory(CurrentDirectoryPath))
            {
                try { await LoadDirectoryAsync(CurrentDirectoryPath); } catch { }
            }
            try { await LoadHistoryItemsAsync(); } catch { }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LibraryViewModel EnsureDataLoadedAsync] {ex}");
        }
    }

    public LibraryViewModel()
    {
        try
        {
            ReadProgressStore.AdditionalStorageRootsProvider = () =>
                StorageItems.Where(s => !string.IsNullOrWhiteSpace(s.Path)).Select(s => s.Path);

            LibraryRootPath = DownloadEngineService.Instance.DownloadRoot;
            CurrentDirectoryPath = LibraryRootPath;

            // Lắng nghe sự kiện cập nhật Lịch sử Đọc theo thời gian thực (Real-time Trace)
            ReadProgressStore.HistoryUpdated += OnHistoryUpdatedFromStore;

            // Lắng nghe sự kiện cập nhật Lịch sử Xem Video theo thời gian thực
            VideoHistoryStore.VideoHistoryUpdated += OnVideoHistoryUpdatedFromStore;

            // Lắng nghe sự kiện cập nhật Dấu trang Video theo thời gian thực (độ chính xác mili giây)
            VideoBookmarkStore.VideoBookmarksUpdated += OnVideoBookmarksUpdatedFromStore;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LibraryViewModel Constructor] {ex}");
        }
    }

    private System.Threading.CancellationTokenSource? _videoHistoryUpdateDebounceCts;

    private void OnVideoHistoryUpdatedFromStore()
    {
        _videoHistoryUpdateDebounceCts?.Cancel();
        _videoHistoryUpdateDebounceCts = new System.Threading.CancellationTokenSource();
        var ct = _videoHistoryUpdateDebounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(400, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested && IsVideoHistoryTabActive)
                    {
                        _ = LoadVideoHistoryItemsAsync();
                    }
                });
            }
            catch { }
        });
    }

    private System.Threading.CancellationTokenSource? _videoBookmarkUpdateDebounceCts;

    private void OnVideoBookmarksUpdatedFromStore()
    {
        _videoBookmarkUpdateDebounceCts?.Cancel();
        _videoBookmarkUpdateDebounceCts = new System.Threading.CancellationTokenSource();
        var ct = _videoBookmarkUpdateDebounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(400, ct);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested && IsBookmarkTabActive)
                    {
                        LoadVideoBookmarkGroups();
                    }
                });
            }
            catch { }
        });
    }

    private System.Threading.CancellationTokenSource? _historyUpdateDebounceCts;

    private void OnHistoryUpdatedFromStore()
    {
        _historyUpdateDebounceCts?.Cancel();
        _historyUpdateDebounceCts = new System.Threading.CancellationTokenSource();
        var ct = _historyUpdateDebounceCts.Token;

        _ = Task.Delay(400, ct).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                if (IsHistoryTabActive)
                {
                    await LoadHistoryItemsAsync();
                }
            });
        }, TaskScheduler.Default);
    }

    partial void OnActiveSubTabChanged(string value)
    {
        _ = EnsureDataLoadedAsync();
        if (string.Equals(value, "History", StringComparison.OrdinalIgnoreCase))
        {
            _ = Task.Run(() => ReadProgressStore.Instance.ReloadHistoryFromDisk())
                    .ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = LoadHistoryItemsAsync()));
        }
        else if (string.Equals(value, "Storage", StringComparison.OrdinalIgnoreCase))
        {
            LoadStorageItems();
        }
    }

    partial void OnSearchQueryChanged(string value)
    {
        ApplyFilter();
    }

    [RelayCommand]
    public void ClearSearchQuery()
    {
        SearchQuery = string.Empty;
    }

    partial void OnFilterModeChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnSelectedComicChanged(LibraryComicItem? value)
    {
        if (value != null)
        {
            value.RefreshReadStatus();
            SelectedComicChapters = new ObservableCollection<LibraryChapterItem>(value.Chapters);
        }
        else
        {
            SelectedComicChapters = new ObservableCollection<LibraryChapterItem>();
        }
    }

    [RelayCommand]
    public void SetFilterMode(string mode)
    {
        if (!string.IsNullOrWhiteSpace(mode))
        {
            FilterMode = mode;
        }
    }

    public void ApplyFilter()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(ApplyFilter);
            return;
        }

        var prevSelected = SelectedComic;
        string q = (SearchQuery ?? string.Empty).Trim();

        var matches = new List<LibraryComicItem>();
        foreach (var comic in AllComics)
        {
            comic.RefreshReadStatus();

            if (FilterMode == "CurrentFolder" && comic.IsExternalHistoryItem)
                continue;
            if (FilterMode == "InProgress" && (!comic.HasAnyReadProgress || comic.IsAllChaptersRead))
                continue;
            if (FilterMode == "Unread" && (comic.HasAnyReadProgress || comic.IsExternalHistoryItem))
                continue;
            if (FilterMode == "Completed" && !comic.IsAllChaptersRead)
                continue;

            if (!string.IsNullOrEmpty(q) &&
                comic.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                comic.CategoryName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                comic.SourceLocationLabel.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                comic.RootFolderPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            matches.Add(comic);
        }

        if (FilterMode == "InProgress" || FilterMode == "Completed")
        {
            matches = matches
                .OrderByDescending(c => c.LastReadOrder)
                .ThenBy(c => c.Title, NaturalSortComparer.Instance)
                .ToList();
        }

        FilteredComics.Clear();
        foreach (var item in matches)
        {
            FilteredComics.Add(item);
        }

        if (prevSelected != null && FilteredComics.Contains(prevSelected))
        {
            SelectedComic = prevSelected;
        }
        else
        {
            SelectedComic = FilteredComics.FirstOrDefault();
        }
    }

    [RelayCommand]
    public async Task ScanLibraryAsync()
    {
        await EnsureDataLoadedAsync();
        if (string.IsNullOrWhiteSpace(LibraryRootPath))
        {
            LibraryRootPath = ReadProgressStore.Instance.GetLastLibraryRootPath()
                              ?? DownloadEngineService.Instance.DownloadRoot;
        }

        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        IsScanning = true;
        StatusMessage = $"⏳ Đang quét thư viện & đồng bộ lịch sử đọc...";

        try
        {
            var list = await _scanner.ScanLibraryRootAsync(LibraryRootPath, ct);
            if (ct.IsCancellationRequested) return;

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                AllComics.Clear();
                foreach (var c in list)
                {
                    AllComics.Add(c);
                }
                ApplyFilter();
            });

            int totalChapters = list.Sum(c => c.TotalChapters);
            int externalHistoryCount = list.Count(c => c.IsExternalHistoryItem);
            int localCount = list.Count - externalHistoryCount;

            if (externalHistoryCount > 0)
            {
                StatusMessage = $"✅ Đã nạp {list.Count} bộ truyện ({localCount} tại thư mục đang chọn + {externalHistoryCount} từ Lịch sử đọc ở thư mục khác • {totalChapters} chương).";
            }
            else if (list.Count > 0)
            {
                StatusMessage = $"✅ Đã tìm thấy {list.Count} bộ truyện ({totalChapters} chương). Chọn chương và nhấn 'Đọc ngay'.";
            }
            else
            {
                StatusMessage = "ℹ️ Chưa có truyện trong thư mục đang chọn. Bạn có thể chọn thư mục khác hoặc mở trực tiếp file CBZ/ZIP/PDF.";
            }

            // Nạp ảnh bìa bất đồng bộ trên nền
            _ = _scanner.LoadCoversAsync(list, ct);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "⏹ Đã dừng quét thư viện.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi quét thư viện: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    public async Task BrowseLibraryFolderAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            string title = "Chọn Thư Mục Thư Viện Truyện Đã Tải";
            string? chosen = await FolderOrFilePickerService.PickFolderAsync(
                topLevel,
                LibraryRootPath,
                title);

            if (!string.IsNullOrWhiteSpace(chosen))
            {
                LibraryRootPath = chosen;
                await ScanLibraryAsync();
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Không thể chọn thư mục: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task OpenCbzFileDirectAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            string? normalized = await FolderOrFilePickerService.PickFileAsync(
                topLevel,
                null,
                "Chọn File Truyện CBZ / ZIP / CBR / RAR / PDF / MOBI Hoặc File Ảnh Để Đọc Ngay",
                new[] { ".cbz", ".zip", ".cbr", ".rar", ".pdf", ".mobi", ".prc", ".azw", ".azw3", ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif" },
                new[]
                {
                    new FilePickerFileType("Tất cả định dạng truyện & ảnh (*.cbz, *.zip, *.pdf, *.jpg, *.png...)")
                    {
                        Patterns = new[] { "*.cbz", "*.zip", "*.cbr", "*.rar", "*.pdf", "*.mobi", "*.prc", "*.azw", "*.azw3", "*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp", "*.gif" },
                        MimeTypes = new[] { "application/x-mobipocket-ebook", "application/octet-stream", "application/zip", "application/x-zip-compressed", "application/x-cbr", "application/x-rar-compressed", "application/pdf", "image/*", "*/*" }
                    },
                    new FilePickerFileType("Comic Archives (*.cbz, *.zip, *.cbr, *.rar)")
                    {
                        Patterns = new[] { "*.cbz", "*.zip", "*.cbr", "*.rar" },
                        MimeTypes = new[] { "application/zip", "application/x-zip-compressed", "application/x-cbr", "application/x-rar-compressed", "application/octet-stream" }
                    },
                    new FilePickerFileType("Hình ảnh (*.jpg, *.png, *.webp, *.bmp, *.gif)")
                    {
                        Patterns = new[] { "*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp", "*.gif" },
                        MimeTypes = new[] { "image/jpeg", "image/png", "image/webp", "image/bmp", "image/gif" }
                    },
                    new FilePickerFileType("PDF Document (*.pdf)")
                    {
                        Patterns = new[] { "*.pdf" },
                        MimeTypes = new[] { "application/pdf" }
                    },
                    new FilePickerFileType("Kindle eBook (*.mobi, *.azw, *.azw3)")
                    {
                        Patterns = new[] { "*.mobi", "*.prc", "*.azw", "*.azw3" },
                        MimeTypes = new[] { "application/x-mobipocket-ebook", "application/octet-stream", "*/*" }
                    }
                },
                "VI");

            if (!string.IsNullOrWhiteSpace(normalized) && File.Exists(normalized))
            {
                var quickComic = await Task.Run(() => _scanner.CreateQuickComicFromPath(normalized));
                if (quickComic != null && quickComic.Chapters.Count > 0)
                {
                    ReadProgressStore.Instance.RegisterReadComic(normalized, touchTimestamp: true);
                    if (!string.Equals(normalized, quickComic.RootFolderPath, StringComparison.OrdinalIgnoreCase))
                    {
                        ReadProgressStore.Instance.RegisterReadComic(quickComic.RootFolderPath, touchTimestamp: true);
                    }
                    ReadProgressStore.Instance.RegisterLocalComicPath(quickComic.Title, quickComic.RootFolderPath);
                    ReadProgressStore.Instance.RegisterLocalComicPath(Path.GetFileName(normalized), normalized);
                    ReadProgressStore.Instance.RegisterLocalComicPath(Path.GetFileNameWithoutExtension(normalized), normalized);
                    ReadProgressStore.Instance.FlushImmediately();
                    ReadProgressStore.Instance.SaveHistoryToDisk();

                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        var existing = AllComics.FirstOrDefault(c =>
                            string.Equals(c.RootFolderPath, quickComic.RootFolderPath, StringComparison.OrdinalIgnoreCase));
                        if (existing == null)
                        {
                            AllComics.Insert(0, quickComic);
                            _ = _scanner.LoadCoversAsync(new[] { quickComic }, CancellationToken.None);
                        }
                        else
                        {
                            quickComic = existing;
                        }

                        ApplyFilter();
                        SelectedComic = quickComic;
                    });

                    var targetChap = quickComic.GetBestResumeChapter() ?? quickComic.Chapters[0];
                    StatusMessage = $"📖 Đã nạp '{quickComic.Title}' ({quickComic.TotalChapters} chương). Đang mở: {targetChap.Title}";
                    await OpenChapterInternalAsync(quickComic, targetChap);
                    _ = LoadHistoryItemsAsync();
                }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi mở file truyện: {ex.Message}";
        }
    }

    /// <summary>
    /// Mở tệp truyện hoặc hình ảnh trực tiếp từ đường dẫn tệp (khi double-click hoặc mở từ Context Menu hệ điều hành).
    /// </summary>
    public async Task OpenStandaloneFileDirectlyAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        try
        {
            var quickComic = await Task.Run(() => _scanner.CreateQuickComicFromPath(filePath));
            if (quickComic != null && quickComic.Chapters.Count > 0)
            {
                ReadProgressStore.Instance.RegisterReadComic(quickComic.RootFolderPath, touchTimestamp: true);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var existing = AllComics.FirstOrDefault(c =>
                        string.Equals(c.RootFolderPath, quickComic.RootFolderPath, StringComparison.OrdinalIgnoreCase));
                    if (existing == null)
                    {
                        AllComics.Insert(0, quickComic);
                        _ = _scanner.LoadCoversAsync(new[] { quickComic }, CancellationToken.None);
                    }
                    else
                    {
                        quickComic = existing;
                    }

                    ApplyFilter();
                    SelectedComic = quickComic;
                });

                var targetChap = quickComic.GetBestResumeChapter() ?? quickComic.Chapters[0];
                StatusMessage = $"📖 Đã nạp '{quickComic.Title}' ({quickComic.TotalChapters} chương). Đang mở: {targetChap.Title}";
                await OpenChapterInternalAsync(quickComic, targetChap);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi mở file: {ex.Message}";
        }
    }

    [RelayCommand]
    public void ToggleSeparateReaderWindow()
    {
        IsSeparateReaderWindowEnabled = !IsSeparateReaderWindowEnabled;
        StatusMessage = IsSeparateReaderWindowEnabled
            ? "🗗 Đã bật chế độ mở trình đọc ở Cửa sổ / Task độc lập (tách thẻ riêng trong Đa nhiệm Android)."
            : "📌 Đã chuyển sang chế độ đọc trực tiếp ngay trên màn hình chính.";
    }

    [RelayCommand]
    public async Task ReadChapterAsync(LibraryChapterItem? chapter)
    {
        if (chapter == null) return;
        await OpenChapterInternalAsync(SelectedComic, chapter, forceSeparateWindow: false);
    }

    [RelayCommand]
    public async Task ContinueReadingSelectedComicAsync(LibraryComicItem? comic)
    {
        var targetComic = comic ?? SelectedComic;
        if (targetComic == null || targetComic.Chapters.Count == 0) return;

        SelectedComic = targetComic;

        var targetChapter = targetComic.GetBestResumeChapter() ?? targetComic.Chapters[0];
        int savedPage1Based = targetChapter.LastReadPage > 0 ? targetChapter.LastReadPage : ReadProgressStore.Instance.GetLastReadPage(targetChapter.EffectiveProgressKey);
        int initPage = savedPage1Based > 0 ? Math.Max(0, savedPage1Based - 1) : 0;

        await OpenChapterInternalAsync(targetComic, targetChapter, forceSeparateWindow: false, initialPageIndex: initPage);
    }

    [RelayCommand]
    public async Task OpenSelectedComicInSeparateWindowAsync(LibraryComicItem? comic)
    {
        var targetComic = comic ?? SelectedComic;
        if (targetComic == null || targetComic.Chapters.Count == 0) return;

        SelectedComic = targetComic;

        var targetChapter = targetComic.GetBestResumeChapter() ?? targetComic.Chapters[0];
        int savedPage1Based = targetChapter.LastReadPage > 0 ? targetChapter.LastReadPage : ReadProgressStore.Instance.GetLastReadPage(targetChapter.EffectiveProgressKey);
        int initPage = savedPage1Based > 0 ? Math.Max(0, savedPage1Based - 1) : 0;

        await OpenChapterInternalAsync(targetComic, targetChapter, forceSeparateWindow: true, initialPageIndex: initPage);
    }

    [RelayCommand]
    public void PopOutInlineReader()
    {
        var activeVm = InlineReaderVm;
        if (activeVm == null) return;

        var parentComic = activeVm.ParentComic;
        IsInlineReaderVisible = false;
        InlineReaderVm = null;

        LaunchExternalReaderForViewModel(activeVm, parentComic);
    }

    private void LaunchExternalReaderForViewModel(ComicReaderViewModel readerVm, LibraryComicItem? comic)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Tái sử dụng cửa sổ đọc truyện nếu đã có (Reuse Window), tuyệt đối không mở duplicate nhiều cửa sổ trên Task Manager
            var existingWins = desktop.Windows.OfType<ComicReaderWindow>().ToList();
            if (existingWins.Count > 0)
            {
                var firstWin = existingWins[0];
                if (firstWin.DataContext is ComicReaderViewModel oldVm && oldVm != readerVm)
                {
                    oldVm.Cleanup();
                }
                firstWin.DataContext = readerVm;
                firstWin.Activate();
                firstWin.Focus();

                for (int i = 1; i < existingWins.Count; i++)
                {
                    try
                    {
                        if (existingWins[i].DataContext is ComicReaderViewModel dupVm) dupVm.Cleanup();
                        existingWins[i].Close();
                    }
                    catch { }
                }
                return;
            }

            var win = new ComicReaderWindow
            {
                DataContext = readerVm
            };
            win.Closed += (_, _) =>
            {
                readerVm.Cleanup();
                comic?.RefreshReadStatus();
                ApplyFilter();
                _ = LoadHistoryItemsAsync();
                Task.Run(() =>
                {
                    try
                    {
                        GC.Collect(2, GCCollectionMode.Optimized, false);
                    }
                    catch { }
                });
            };
            win.Show();
        }
        else if (ComicReaderService.AndroidLaunchSeparateReaderTask != null)
        {
            ComicReaderService.Instance.ActiveExternalReaderViewModel = readerVm;
            ComicReaderService.Instance.ActiveExternalReaderClosedCallback = () =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        if (ComicReaderService.Instance.ShouldNavigateToLibraryOnClose)
                        {
                            ComicReaderService.Instance.ShouldNavigateToLibraryOnClose = false;
                            if (App.SharedMainViewModel != null)
                            {
                                App.SharedMainViewModel.SelectedRootTabIndex = 3;
                            }
                        }
                        comic?.RefreshReadStatus();
                        ApplyFilter();
                        _ = LoadHistoryItemsAsync();
                    }
                    catch { }
                });
            };
            ComicReaderService.AndroidLaunchSeparateReaderTask.Invoke(readerVm);
        }
    }

    private bool _isOpeningChapterInternal;

    private async Task OpenChapterInternalAsync(LibraryComicItem? comic, LibraryChapterItem chapter, bool forceSeparateWindow = false, int initialPageIndex = -1)
    {
        if (_isOpeningChapterInternal) return;
        _isOpeningChapterInternal = true;
        try
        {
            // 1. Dọn dẹp triệt để Reader cũ nếu đang mở để tránh rò rỉ state, timer và xung đột khi mở truyện mới
            if (InlineReaderVm != null)
            {
                try
                {
                    InlineReaderVm.Cleanup();
                }
                catch { }
                InlineReaderVm = null;
                IsInlineReaderVisible = false;
            }

        if (comic != null)
        {
            SelectedComic = comic;
        }

        if (comic != null && !string.IsNullOrWhiteSpace(comic.RootFolderPath))
        {
            ReadProgressStore.Instance.RegisterReadComic(comic.RootFolderPath, touchTimestamp: true);
        }
        else if (!string.IsNullOrWhiteSpace(chapter.LocalPath))
        {
            ReadProgressStore.Instance.RegisterReadComic(chapter.LocalPath, touchTimestamp: true);
        }

        // Tự động khôi phục chính xác 100% trang đọc dở (0-based) nếu không có chỉ định ép buộc
        int targetPage0Based = initialPageIndex;
        if (targetPage0Based < 0)
        {
            int savedPage1Based = chapter.LastReadPage > 0 ? chapter.LastReadPage : ReadProgressStore.Instance.GetLastReadPage(chapter.EffectiveProgressKey);
            if (savedPage1Based <= 0 && !string.IsNullOrWhiteSpace(chapter.LocalPath))
            {
                savedPage1Based = ReadProgressStore.Instance.GetLastReadPage(chapter.LocalPath);
            }
            if (savedPage1Based <= 0 && comic != null && !string.IsNullOrWhiteSpace(comic.RootFolderPath))
            {
                var resumeEntry = ReadProgressStore.Instance.FindResumeEntryForComic(comic.Title, comic.RootFolderPath);
                if (resumeEntry != null && resumeEntry.LastReadPage > 0)
                {
                    savedPage1Based = resumeEntry.LastReadPage;
                }
            }
            targetPage0Based = savedPage1Based > 0 ? savedPage1Based - 1 : 0;
        }

        bool useSeparateWindow = forceSeparateWindow || IsSeparateReaderWindowEnabled;

        if (useSeparateWindow && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Kiểm tra xem đã có cửa sổ đọc truyện nào đang mở chưa để tái sử dụng (Reuse Window), chống duplicate cửa sổ và ngốn RAM
            var existingWin = desktop.Windows.OfType<ComicReaderWindow>().FirstOrDefault(w => w.IsVisible);
            if (existingWin != null && existingWin.DataContext is ComicReaderViewModel currentVm)
            {
                existingWin.Activate();
                existingWin.Focus();

                // Nếu cửa sổ đó đang mở đúng chương truyện này: chỉ nhảy trang nếu cần
                if (currentVm.CurrentChapter?.EffectiveProgressKey == chapter.EffectiveProgressKey)
                {
                    if (targetPage0Based >= 0 && targetPage0Based != currentVm.CurrentPageIndex)
                    {
                        currentVm.CurrentPageIndex = targetPage0Based;
                    }
                    return;
                }

                // Nếu là chương khác: Chuyển chương trực tiếp trên chính cửa sổ hiện tại (Reuse Window 0ms),
                // vừa không nhấp nháy, vừa giải phóng RAM chương cũ, vừa tuyệt đối không duplicate 2 cửa sổ trên Task Manager!
                await currentVm.InitializeAsync(comic, chapter, targetPage0Based);
                return;
            }

            // Đóng dứt điểm mọi cửa sổ ComicReaderWindow cũ đang treo hoặc ẩn nếu có
            foreach (var oldWin in desktop.Windows.OfType<ComicReaderWindow>().ToList())
            {
                try
                {
                    if (oldWin.DataContext is ComicReaderViewModel oldVm) oldVm.Cleanup();
                    oldWin.Close();
                }
                catch { }
            }
        }

        var readerVm = new ComicReaderViewModel();

        if (useSeparateWindow && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktopStyle)
        {
            var win = new ComicReaderWindow
            {
                DataContext = readerVm
            };
            win.Closed += (_, _) =>
            {
                readerVm.Cleanup();
                comic?.RefreshReadStatus();
                ApplyFilter();
                _ = LoadHistoryItemsAsync();
                Task.Run(() =>
                {
                    try
                    {
                        GC.Collect(2, GCCollectionMode.Optimized, false);
                    }
                    catch { }
                });
            };
            win.Show();
            await readerVm.InitializeAsync(comic, chapter, targetPage0Based);
        }
        else if (useSeparateWindow && ComicReaderService.AndroidLaunchSeparateReaderTask != null)
        {
            // Android Multiple Tasks (New Task Launch Mode): Mở ComicReaderActivity ở Task độc lập (tách thành 2 thẻ riêng trong Recents)
            ComicReaderService.Instance.ActiveExternalReaderViewModel = readerVm;
            ComicReaderService.Instance.ActiveExternalReaderClosedCallback = () =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        if (ComicReaderService.Instance.ShouldNavigateToLibraryOnClose)
                        {
                            ComicReaderService.Instance.ShouldNavigateToLibraryOnClose = false;
                            if (App.SharedMainViewModel != null)
                            {
                                App.SharedMainViewModel.SelectedRootTabIndex = 3;
                            }
                        }
                        comic?.RefreshReadStatus();
                        ApplyFilter();
                        _ = LoadHistoryItemsAsync();
                    }
                    catch { }
                });
            };
            try
            {
                ComicReaderService.AndroidLaunchSeparateReaderTask.Invoke(readerVm);
                await readerVm.InitializeAsync(comic, chapter, targetPage0Based);
            }
            catch (Exception ex)
            {
                global::System.Diagnostics.Debug.WriteLine($"[Reader] Lỗi mở Task đọc truyện độc lập Android: {ex.Message}");
                // Fallback an toàn về chế độ đọc nội tuyến (Inline Reader)
                void OnInlineClose()
                {
                    readerVm.CloseRequested -= OnInlineClose;
                    readerVm.Cleanup();
                    IsInlineReaderVisible = false;
                    InlineReaderVm = null;
                    comic?.RefreshReadStatus();
                    ApplyFilter();
                    _ = LoadHistoryItemsAsync();
                    Task.Run(() =>
                    {
                        try
                        {
                            GC.Collect(2, GCCollectionMode.Optimized, false);
                            GC.WaitForPendingFinalizers();
                        }
                        catch { }
                    });
                }

                readerVm.CloseRequested += OnInlineClose;
                InlineReaderVm = readerVm;
                IsInlineReaderVisible = true;
                await readerVm.InitializeAsync(comic, chapter, targetPage0Based);
            }
        }
        else
        {
            // Chế độ đọc nội tuyến (Inline Overlay) ngay trên MainWindow / MainView
            void OnInlineClose()
            {
                readerVm.CloseRequested -= OnInlineClose;
                readerVm.Cleanup();
                IsInlineReaderVisible = false;
                InlineReaderVm = null;
                comic?.RefreshReadStatus();
                ApplyFilter();
                _ = LoadHistoryItemsAsync();
                Task.Run(() =>
                {
                    try
                    {
                        GC.Collect(2, GCCollectionMode.Optimized, false);
                        GC.WaitForPendingFinalizers();
                    }
                    catch { }
                });
            }

            readerVm.CloseRequested += OnInlineClose;
            InlineReaderVm = readerVm;
            IsInlineReaderVisible = true;
            await readerVm.InitializeAsync(comic, chapter, targetPage0Based);
        }
        }
        finally
        {
            _isOpeningChapterInternal = false;
        }
    }

    [RelayCommand]
    public void SelectSubTab(string? tab)
    {
        if (string.IsNullOrWhiteSpace(tab)) return;
        ActiveSubTab = tab;
        if (tab == "Storage")
        {
            LoadStorageItems();
        }
        else if (tab == "Directory")
        {
            if (DirectoryItems.Count == 0 || string.IsNullOrWhiteSpace(CurrentDirectoryPath))
            {
                LoadDirectory(CurrentDirectoryPath);
            }
        }
        else if (tab == "History")
        {
            _ = LoadHistoryItemsAsync();
        }
        else if (tab == "VideoHistory")
        {
            _ = LoadVideoHistoryItemsAsync();
        }
        else if (tab == "Bookmark")
        {
            LoadBookmarkGroups();
            LoadVideoBookmarkGroups();
        }
    }

    public async Task LoadVideoHistoryItemsAsync()
    {
        await Task.Run(async () =>
        {
            var rawList = VideoHistoryStore.Instance.GetAll();
            var models = rawList.Select(x => new VideoHistoryItemModel
            {
                FilePath = x.FilePath,
                Title = x.Title,
                LastPositionMs = x.LastPositionMs,
                DurationMs = x.DurationMs,
                LastWatchedUtc = x.LastWatchedUtc
            }).ToList();

            Dispatcher.UIThread.Post(() =>
            {
                VideoHistoryItems.Clear();
                foreach (var m in models)
                {
                    VideoHistoryItems.Add(m);
                }
            });

            // Nạp poster bất đồng bộ cho từng mục (nhường I/O đĩa và CPU khi video đang phát để 0 stutter)
            foreach (var item in models)
            {
                if (SharedVideoPlaybackEngine.Instance.IsPlaying)
                {
                    while (SharedVideoPlaybackEngine.Instance.IsPlaying)
                    {
                        await Task.Delay(500);
                    }
                }
                if (File.Exists(item.FilePath))
                {
                    try
                    {
                        var poster = VideoThumbnailService.GetVideoThumbnail(item.FilePath, 160, 160, out _, out _);
                        if (poster != null)
                        {
                            Dispatcher.UIThread.Post(() =>
                            {
                                item.Poster = poster;
                            }, DispatcherPriority.Background);
                        }
                    }
                    catch { }
                }
            }
        });
    }

    [RelayCommand]
    public async Task PlayVideoHistoryItem(VideoHistoryItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;
        if (!File.Exists(item.FilePath))
        {
            StatusMessage = $"⚠️ Tệp video không còn tồn tại: {item.FilePath}";
            return;
        }

        await PlayInlineVideoAsync(item.FilePath, item.Title);
    }

    [RelayCommand]
    public void RemoveVideoHistoryItem(VideoHistoryItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;
        VideoHistoryStore.Instance.Remove(item.FilePath);
        VideoHistoryItems.Remove(item);
    }

    [RelayCommand]
    public void ClearVideoHistory()
    {
        VideoHistoryStore.Instance.ClearAll();
        VideoHistoryItems.Clear();
        StatusMessage = "✓ Đã xóa toàn bộ lịch sử xem video.";
    }

    [RelayCommand]
    public void OpenVideoHistoryFolder(VideoHistoryItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;
        string? dir = Path.GetDirectoryName(item.FilePath);
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            LoadDirectory(dir);
            SelectSubTab("Directory");
        }
        else
        {
            StatusMessage = $"⚠️ Thư mục không tồn tại: {dir}";
        }
    }

    [RelayCommand]
    public void OpenVideoHistoryInExplorer(VideoHistoryItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (File.Exists(item.FilePath))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{item.FilePath}\"",
                        UseShellExecute = true
                    });
                    return;
                }
                string? dir = Path.GetDirectoryName(item.FilePath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{dir}\"",
                        UseShellExecute = true
                    });
                    return;
                }
            }
            StatusMessage = $"⚠️ Không tìm thấy tệp hoặc thư mục: {item.FilePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"⚠️ Không thể mở Explorer: {ex.Message}";
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return string.Empty;
        if (bytes >= 1024L * 1024L * 1024L)
            return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
        if (bytes >= 1024L * 1024L)
            return $"{bytes / (1024.0 * 1024.0):F0} MB";
        if (bytes >= 1024L)
            return $"{bytes / 1024.0:F0} kB";
        return $"{bytes} B";
    }

    public void LoadStorageItems()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(LoadStorageItems);
            return;
        }
        try
        {
            StorageItems.Clear();

            // 1. Recent
            var recentPath = ReadProgressStore.Instance.GetKnownReadComicPaths().FirstOrDefault(p => !LibraryScannerService.IsVideoFile(p));
            if (!string.IsNullOrWhiteSpace(recentPath) && (File.Exists(recentPath) || Directory.Exists(recentPath)))
            {
                StorageItems.Add(new StorageItemModel
                {
                    Type = StorageItemType.Recent,
                    Title = "Recent",
                    Path = recentPath,
                    IconText = "🕒",
                    IconColor = "#38BDF8"
                });
            }
            else
            {
                StorageItems.Add(new StorageItemModel
                {
                    Type = StorageItemType.Recent,
                    Title = "Recent",
                    Path = "(Chưa có lịch sử đọc gần đây)",
                    IconText = "🕒",
                    IconColor = "#64748B"
                });
            }

            // 2. Device
            string devicePath = OperatingSystem.IsAndroid()
                ? "/storage/emulated/0"
                : (DownloadEngineService.Instance.DownloadRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

            StorageItems.Add(new StorageItemModel
            {
                Type = StorageItemType.Device,
                Title = "Device",
                Path = devicePath,
                IconText = "📱",
                IconColor = "#94A3B8"
            });

            // 3. Thẻ SD / Ổ đĩa
            if (OperatingSystem.IsAndroid())
            {
                var detectedSdRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // A. Lấy từ Android Native GetExternalFilesDirs
                try
                {
                    var nativePaths = LibraryScannerService.AndroidGetExternalStoragePaths?.Invoke();
                    if (nativePaths != null)
                    {
                        foreach (var np in nativePaths)
                        {
                            if (!string.IsNullOrWhiteSpace(np) && Directory.Exists(np))
                            {
                                detectedSdRoots.Add(np);
                            }
                        }
                    }
                }
                catch { }

                // B. Quét từ /proc/mounts
                try
                {
                    if (File.Exists("/proc/mounts"))
                    {
                        var lines = File.ReadAllLines("/proc/mounts");
                        foreach (var line in lines)
                        {
                            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 2)
                            {
                                string mountPoint = parts[1];
                                if (mountPoint.StartsWith("/storage/", StringComparison.OrdinalIgnoreCase) &&
                                    !mountPoint.StartsWith("/storage/emulated", StringComparison.OrdinalIgnoreCase) &&
                                    !mountPoint.StartsWith("/storage/self", StringComparison.OrdinalIgnoreCase) &&
                                    !mountPoint.Contains("media_rw", StringComparison.OrdinalIgnoreCase) &&
                                    !mountPoint.Contains("knox", StringComparison.OrdinalIgnoreCase))
                                {
                                    string norm = mountPoint.TrimEnd('/', '\\');
                                    if (Directory.Exists(norm))
                                    {
                                        detectedSdRoots.Add(norm);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                // C. Fallback quét trực tiếp /storage (loại bỏ hoàn toàn /mnt/media_rw vì không có quyền trực tiếp)
                try
                {
                    string[] scanBases = { "/storage" };
                    var enumOpts = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false };
                    foreach (var baseDir in scanBases)
                    {
                        if (Directory.Exists(baseDir))
                        {
                            foreach (var d in Directory.EnumerateDirectories(baseDir, "*", enumOpts))
                            {
                                string name = Path.GetFileName(d);
                                if (!string.Equals(name, "emulated", StringComparison.OrdinalIgnoreCase) &&
                                    !string.Equals(name, "self", StringComparison.OrdinalIgnoreCase) &&
                                    !string.Equals(name, "rw", StringComparison.OrdinalIgnoreCase) &&
                                    !name.Contains("media_rw", StringComparison.OrdinalIgnoreCase) &&
                                    !name.StartsWith("knox", StringComparison.OrdinalIgnoreCase) &&
                                    !name.StartsWith("."))
                                {
                                    detectedSdRoots.Add(d);
                                }
                            }
                        }
                    }
                }
                catch { }

                foreach (var sdPath in detectedSdRoots)
                {
                    if (string.IsNullOrWhiteSpace(sdPath)) continue;
                    if (sdPath.Contains("media_rw", StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileName(sdPath);
                    if (string.Equals(name, "rw", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(name)) continue;

                    StorageItems.Add(new StorageItemModel
                    {
                        Type = StorageItemType.SDCard,
                        Title = $"Thẻ SD ({name})",
                        Path = sdPath,
                        IconText = "💾",
                        IconColor = "#38BDF8"
                    });
                }
            }
            else
            {
                try
                {
                    foreach (var d in DriveInfo.GetDrives())
                    {
                        if (d.IsReady)
                        {
                            string driveName = d.Name.TrimEnd('\\', '/');
                            StorageItems.Add(new StorageItemModel
                            {
                                Type = StorageItemType.SDCard,
                                Title = $"Ổ đĩa {driveName}",
                                Path = d.RootDirectory.FullName,
                                IconText = "💾",
                                IconColor = "#38BDF8"
                            });
                        }
                    }
                }
                catch { }
            }

            // 4. Pinned Folders (Mặc định luôn pin sẵn Downloads và ComicDownloads)
            var defaultPins = new List<(string Title, string Path, string IconText, string IconColor)>();

            // A. Thư mục Downloads
            string downloadsPath = OperatingSystem.IsAndroid()
                ? "/storage/emulated/0/Download"
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(downloadsPath))
            {
                defaultPins.Add(("Downloads", downloadsPath, "📥", "#38BDF8"));
            }

            // B. Thư mục ComicDownloads
            string comicDownloadsPath = !string.IsNullOrWhiteSpace(DownloadEngineService.Instance.DownloadRoot)
                ? DownloadEngineService.Instance.DownloadRoot
                : (OperatingSystem.IsAndroid()
                    ? "/storage/emulated/0/comicdownloads"
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "comicdownloads"));
            if (!string.IsNullOrWhiteSpace(comicDownloadsPath) && Directory.Exists(comicDownloadsPath) &&
                !string.Equals(comicDownloadsPath, downloadsPath, StringComparison.OrdinalIgnoreCase))
            {
                defaultPins.Add(("ComicDownloads", comicDownloadsPath, "📚", "#F59E0B"));
            }

            // Tự động ghi nhận các thư mục mặc định vào Pinned store nếu chưa có
            var existingPinned = ReadProgressStore.Instance.GetPinnedFolders();
            foreach (var dp in defaultPins)
            {
                if (!existingPinned.Any(p => string.Equals(p, dp.Path, StringComparison.OrdinalIgnoreCase)))
                {
                    ReadProgressStore.Instance.AddPinnedFolder(dp.Path);
                }
            }

            // Nạp các thư mục ghim (Pinned Folders) đa vị trí bền vững qua PinnedStorageFolderStore
            var pinned = PinnedStorageFolderStore.Instance.GetAllPinnedPaths();
            var addedPinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawPath in pinned)
            {
                if (string.IsNullOrWhiteSpace(rawPath)) continue;
                string resolvedPath = PinnedStorageFolderStore.ResolvePath(rawPath);
                if (addedPinned.Contains(resolvedPath) || addedPinned.Contains(rawPath)) continue;
                addedPinned.Add(resolvedPath);
                addedPinned.Add(rawPath);

                bool exists = Directory.Exists(resolvedPath);
                string name = Path.GetFileName(resolvedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(rawPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(name)) name = resolvedPath;

                string icon = exists ? "📌" : "📌⚠️";
                string color = exists ? "#A78BFA" : "#F59E0B";
                string displayTitle = exists ? name : $"{name} (Chưa kết nối)";

                if (string.Equals(resolvedPath, downloadsPath, StringComparison.OrdinalIgnoreCase))
                {
                    icon = "📥";
                    color = "#38BDF8";
                }
                else if (string.Equals(resolvedPath, comicDownloadsPath, StringComparison.OrdinalIgnoreCase))
                {
                    icon = "📚";
                    color = "#F59E0B";
                }

                StorageItems.Add(new StorageItemModel
                {
                    Type = StorageItemType.PinnedFolder,
                    Title = displayTitle,
                    Path = exists ? resolvedPath : rawPath,
                    IconText = icon,
                    IconColor = color
                });
            }
        }
        catch { }
    }

    [RelayCommand]
    public async Task SelectStorageItemAsync(StorageItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Path)) return;

        if (item.Type == StorageItemType.Recent)
        {
            if (File.Exists(item.Path) || Directory.Exists(item.Path))
            {
                await OpenPathToReadAsync(item.Path);
                return;
            }
            else
            {
                await OpenMostRecentComicAsync();
                return;
            }
        }

        string targetDir = item.Path;
        if (File.Exists(targetDir))
        {
            targetDir = Path.GetDirectoryName(targetDir) ?? targetDir;
        }

        // Tự động giải quyết đường dẫn thông minh
        string resolved = PinnedStorageFolderStore.ResolvePath(targetDir);
        if (Directory.Exists(resolved))
        {
            CurrentDirectoryPath = resolved;
            LoadDirectory(resolved);
            SelectSubTab("Directory");
            return;
        }

        // Nếu thư mục đã pin chưa kết nối, mở picker cho người dùng chọn lại đường dẫn mới
        StatusMessage = $"⚠️ Thư mục '{item.Title}' chưa kết nối hoặc đã đổi vị trí. Đang mở cửa sổ chọn lại thư mục...";
        try
        {
            var topLevel = GetTopLevel();
            if (topLevel?.StorageProvider != null)
            {
                var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
                {
                    Title = $"Chọn thư mục mới thay thế cho '{item.Title}'",
                    AllowMultiple = false
                });

                if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } newLocalPath && Directory.Exists(newLocalPath))
                {
                    PinnedStorageFolderStore.Instance.UpdatePin(item.Path, newLocalPath);
                    StatusMessage = $"✅ Đã cập nhật vị trí mới cho '{item.Title}'!";
                    LoadStorageItems();
                    CurrentDirectoryPath = newLocalPath;
                    LoadDirectory(newLocalPath);
                    SelectSubTab("Directory");
                    return;
                }
            }
        }
        catch { }

        StatusMessage = $"⚠️ Đường dẫn không khả dụng: {item.Path}";
    }

    [RelayCommand]
    public async Task AddStorageFolderAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            if (topLevel?.StorageProvider == null) return;

            string? normalized = await FolderOrFilePickerService.PickFolderAsync(
                topLevel,
                null,
                "Chọn Thư Mục Để Ghim Vào Storage",
                "VI");

            if (!string.IsNullOrWhiteSpace(normalized) && Directory.Exists(normalized))
            {
                ReadProgressStore.Instance.AddPinnedFolder(normalized);
                LoadStorageItems();
                StatusMessage = $"📌 Đã ghim thư mục: {normalized}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi ghim thư mục: {ex.Message}";
        }
    }

    [RelayCommand]
    public void RemovePinnedFolder(StorageItemModel? item)
    {
        if (item == null) return;
        ReadProgressStore.Instance.RemovePinnedFolder(item.Path);
        StorageItems.Remove(item);
        StatusMessage = $"🗑️ Đã bỏ ghim thư mục: {item.Title}";
    }

    private CancellationTokenSource? _directoryThumbnailCts;

    public void LoadDirectory(string? path)
    {
        _ = LoadDirectoryAsync(path);
    }

    public async Task LoadDirectoryAsync(string? path)
    {
        _loadDirCts?.Cancel();
        _loadDirCts = new CancellationTokenSource();
        var ct = _loadDirCts.Token;

        _directoryThumbnailCts?.Cancel();
        _directoryThumbnailCts = new CancellationTokenSource();
        var thumbCt = _directoryThumbnailCts.Token;

        string dir = path ?? string.Empty;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            dir = LibraryRootPath;
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                dir = DownloadEngineService.Instance.DownloadRoot;
            }
        }

        if (!Directory.Exists(dir)) return;

        CurrentDirectoryPath = dir;
        ReadProgressStore.Instance.SaveLastLibraryRootPath(dir);
        IsDirectoryLoading = true;

        try
        {
            var result = await Task.Run(() =>
            {
                var list = new List<DirectoryItemModel>();
                int directImagesCount = 0;
                int chapterFoldersCount = 0;
                int comicFilesCount = 0;
                int videoFilesCount = 0;

                var enumOptions = new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = false,
                    ReturnSpecialDirectories = false
                };

                // 1. Thư mục con (Bảo vệ tuyệt đối khỏi crash hệ thống Android & thẻ nhớ MicroSD)
                try
                {
                    foreach (var d in Directory.EnumerateDirectories(dir, "*", enumOptions))
                    {
                        if (ct.IsCancellationRequested) break;
                        try
                        {
                            string name = Path.GetFileName(d);
                            if (string.IsNullOrWhiteSpace(name)) continue;

                            // Bỏ qua các thư mục ẩn, thư mục rác hệ thống và thư mục cấm trên Android
                            if (name.StartsWith(".") || name.StartsWith("$")) continue;
                            if (name.Equals("LOST.DIR", StringComparison.OrdinalIgnoreCase) ||
                                name.Equals(".android_secure", StringComparison.OrdinalIgnoreCase) ||
                                name.Equals(".thumbnails", StringComparison.OrdinalIgnoreCase) ||
                                name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            // Thư mục "Android" (chứa data/obb bị SELinux cấm) -> hiển thị như folder thường, cấm chọc sâu
                            if (name.Equals("Android", StringComparison.OrdinalIgnoreCase))
                            {
                                list.Add(new DirectoryItemModel
                                {
                                    IsFolder = true,
                                    IsImageFile = false,
                                    CanReadDirectly = false,
                                    Name = name,
                                    FullPath = d,
                                    ItemCountOrSize = "Thư mục hệ thống",
                                    IconText = "📁",
                                    IconColor = "#64748B"
                                });
                                continue;
                            }

                            var di = new DirectoryInfo(d);
                            string label = "Thư mục";
                            string icon = "📁";
                            string iconCol = "#A78BFA";

                            // Kiểm tra siêu tốc (Non-blocking): chỉ thử tìm tối đa 1 file ảnh đầu tiên nếu không phải Android hoặc danh sách nhỏ
                            if (!OperatingSystem.IsAndroid() && list.Count < 30)
                            {
                                try
                                {
                                    bool hasDirectImages = di.EnumerateFiles("*", enumOptions)
                                        .Any(f => LibraryScannerService.IsImageFile(f.FullName));
                                    if (hasDirectImages)
                                    {
                                        label = "Chương truyện";
                                        icon = "🖼️";
                                        iconCol = "#10B981";
                                        chapterFoldersCount++;
                                    }
                                }
                                catch { }
                            }

                            list.Add(new DirectoryItemModel
                            {
                                IsFolder = true,
                                IsImageFile = false,
                                CanReadDirectly = true,
                                Name = name,
                                FullPath = d,
                                ItemCountOrSize = label,
                                IconText = icon,
                                IconColor = iconCol,
                                LastModified = di.LastWriteTime
                            });
                        }
                        catch { }
                    }
                }
                catch { }

                // 2. File truyện (.cbz, .zip, .pdf, .cbr, .rar) và FILE ẢNH ĐƠN LẺ!
                try
                {
                    int imageIdx = 0;
                    foreach (var f in Directory.EnumerateFiles(dir, "*", enumOptions))
                    {
                        if (ct.IsCancellationRequested) break;
                        try
                        {
                            string ext = Path.GetExtension(f);
                            if (string.IsNullOrEmpty(ext)) continue;

                            if (LibraryScannerService.IsVideoFile(f))
                            {
                                if (MediaFilterMode == "Comics") continue;
                                videoFilesCount++;
                                var fiv = new FileInfo(f);
                                string vSize = FormatBytes(fiv.Length);
                                long durMs = VideoThumbnailService.GetVideoDurationMs(f);
                                string durText = VideoMetadataParser.FormatDuration(durMs);
                                string summary = durMs > 0 ? $"{vSize} • {durText}" : vSize;

                                list.Add(new DirectoryItemModel
                                {
                                    IsFolder = false,
                                    IsImageFile = false,
                                    IsVideoFile = true,
                                    CanReadDirectly = true,
                                    Name = fiv.Name,
                                    FullPath = f,
                                    FileSizeText = vSize,
                                    ItemCountOrSize = summary,
                                    VideoDurationText = durText,
                                    VideoDurationMs = durMs,
                                    IconText = "🎬",
                                    IconColor = "#A855F7",
                                    Extension = ext,
                                    LastModified = fiv.LastWriteTime,
                                    FileSizeBytes = fiv.Length,
                                    ImageIndexInFolder = -1
                                });
                                continue;
                            }

                            if (MediaFilterMode == "Videos") continue;

                            bool isArchive = LibraryScannerService.IsArchiveFile(f);
                            bool isPdf = LibraryScannerService.IsPdfFile(f);
                            bool isMobi = LibraryScannerService.IsMobiFile(f);
                            bool isImg = LibraryScannerService.IsImageFile(f);
                            if (!isArchive && !isPdf && !isMobi && !isImg) continue;

                            var fi = new FileInfo(f);
                            string fileSizeText = FormatBytes(fi.Length);
                            if (isImg)
                            {
                                directImagesCount++;
                                list.Add(new DirectoryItemModel
                                {
                                    IsFolder = false,
                                    IsImageFile = true,
                                    CanReadDirectly = true,
                                    Name = fi.Name,
                                    FullPath = f,
                                    FileSizeText = fileSizeText,
                                    ItemCountOrSize = fileSizeText,
                                    IconText = "🖼️",
                                    IconColor = "#38BDF8",
                                    Extension = ext,
                                    LastModified = fi.LastWriteTime,
                                    FileSizeBytes = fi.Length,
                                    ImageIndexInFolder = imageIdx++
                                });
                            }
                            else
                            {
                                comicFilesCount++;
                                int saved = ReadProgressStore.Instance.GetLastReadPage(f);
                                int total = ReadProgressStore.Instance.GetChapterTotalPages(f);
                                string progressText = string.Empty;
                                double progressPercent = 0;
                                if (saved > 0 && total > 0)
                                {
                                    progressPercent = Math.Clamp(Math.Round((double)saved * 100.0 / total), 0, 100);
                                    progressText = $"{progressPercent:0}%\n{saved}/{total}";
                                }

                                string summary = !string.IsNullOrEmpty(progressText)
                                    ? $"{fileSizeText}  {progressPercent:0}%"
                                    : fileSizeText;

                                list.Add(new DirectoryItemModel
                                {
                                    IsFolder = false,
                                    IsImageFile = false,
                                    CanReadDirectly = true,
                                    Name = fi.Name,
                                    FullPath = f,
                                    FileSizeText = fileSizeText,
                                    ReadingProgressText = progressText,
                                    ProgressPercent = progressPercent,
                                    ItemCountOrSize = summary,
                                    IconText = isPdf ? "📄" : (isMobi ? "📙" : "📦"),
                                    IconColor = isMobi ? "#F59E0B" : "#38BDF8",
                                    Extension = ext,
                                    LastModified = fi.LastWriteTime,
                                    FileSizeBytes = fi.Length
                                });
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                SortDirectoryInternal(list, DirectorySortMode);
                return (list, directImagesCount, chapterFoldersCount, comicFilesCount, videoFilesCount);
            }, ct);

            if (!ct.IsCancellationRequested)
            {
                var (list, directImagesCount, chapterFoldersCount, comicFilesCount, videoFilesCount) = result;
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (directImagesCount > 0)
                    {
                        CurrentDirectoryReadableStatus = $"📖 ĐỌC CHƯƠNG NÀY ({directImagesCount} ảnh)";
                    }
                    else if (chapterFoldersCount > 0)
                    {
                        CurrentDirectoryReadableStatus = $"📖 ĐỌC TOÀN BỘ TRUYỆN ({chapterFoldersCount} chương)";
                    }
                    else if (comicFilesCount > 0 && videoFilesCount > 0)
                    {
                        CurrentDirectoryReadableStatus = $"📂 THƯ MỤC ({comicFilesCount} truyện • {videoFilesCount} video)";
                    }
                    else if (comicFilesCount > 0)
                    {
                        CurrentDirectoryReadableStatus = $"📖 ĐỌC THƯ MỤC TRUYỆN ({comicFilesCount} file)";
                    }
                    else if (videoFilesCount > 0)
                    {
                        CurrentDirectoryReadableStatus = $"🎬 PHÁT VIDEO THƯ MỤC ({videoFilesCount} video)";
                    }
                    else
                    {
                        CurrentDirectoryReadableStatus = string.Empty;
                    }

                    DirectoryItems.Clear();
                    foreach (var item in list)
                    {
                        DirectoryItems.Add(item);
                    }
                    IsDirectoryLoading = false;
                });

                // Tải Cover Thumbnail ngầm bất đồng bộ cho danh sách tệp/truyện (chuẩn Comic Screen)
                _ = Task.Run(async () =>
                {
                    foreach (var item in list)
                    {
                        if (thumbCt.IsCancellationRequested || ct.IsCancellationRequested) break;
                        if (item.HasCover) continue;
                        if (SharedVideoPlaybackEngine.Instance.IsPlaying)
                        {
                            // Nhường 100% băng thông I/O đĩa cơ HDD và CPU cho Video Player để 0 giật lag (zero-stutter)
                            while (SharedVideoPlaybackEngine.Instance.IsPlaying && !thumbCt.IsCancellationRequested && !ct.IsCancellationRequested)
                            {
                                await Task.Delay(500, thumbCt);
                            }
                        }
                        try
                        {
                            var bmp = _scanner.DecodeCoverThumbnailForPath(item.FullPath, 220);
                            if (bmp != null && !thumbCt.IsCancellationRequested && !ct.IsCancellationRequested)
                            {
                                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => item.Cover = bmp, Avalonia.Threading.DispatcherPriority.Background);
                            }
                        }
                        catch { }
                    }
                }, thumbCt);
            }
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                StatusMessage = $"❌ Không thể mở thư mục: {ex.Message}";
            }
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                IsDirectoryLoading = false;
            }
        }
    }

    private static void SortDirectoryInternal(List<DirectoryItemModel> list, string mode)
    {
        switch (mode)
        {
            case "NameDesc":
                list.Sort((a, b) =>
                {
                    if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
                    return NaturalSortComparer.Instance.Compare(b.Name, a.Name);
                });
                break;
            case "DateDesc":
                list.Sort((a, b) =>
                {
                    if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
                    return b.LastModified.CompareTo(a.LastModified);
                });
                break;
            case "SizeDesc":
                list.Sort((a, b) =>
                {
                    if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
                    return b.FileSizeBytes.CompareTo(a.FileSizeBytes);
                });
                break;
            default: // NameAsc
                list.Sort((a, b) =>
                {
                    if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
                    return NaturalSortComparer.Instance.Compare(a.Name, b.Name);
                });
                break;
        }
    }

    [RelayCommand]
    public void NavigateUpDirectory()
    {
        if (string.IsNullOrWhiteSpace(CurrentDirectoryPath)) return;
        try
        {
            string? parent = Path.GetDirectoryName(CurrentDirectoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
            {
                CurrentDirectoryPath = parent;
                LoadDirectory(parent);
            }
            else
            {
                SelectSubTab("Storage");
            }
        }
        catch { }
    }

    [RelayCommand]
    public async Task ReadCurrentDirectoryAsync()
    {
        if (string.IsNullOrWhiteSpace(CurrentDirectoryPath)) return;
        await ReadEntireFolderAsync(CurrentDirectoryPath);
    }

    [RelayCommand]
    public async Task ReadEntireFolderAsync(string? folderPath)
    {
        string target = folderPath ?? CurrentDirectoryPath;
        if (string.IsNullOrWhiteSpace(target) || !Directory.Exists(target)) return;

        IsDirectoryLoading = true;
        StatusMessage = "⏳ Đang chuẩn bị đọc truyện toàn bộ thư mục...";
        try
        {
            var comic = await Task.Run(() => _scanner.BuildComicFromFolderAllChapters(target));
            if (comic != null && comic.Chapters.Count > 0)
            {
                ReadProgressStore.Instance.RegisterReadComic(comic.RootFolderPath, touchTimestamp: true);
                var targetChap = comic.GetBestResumeChapter() ?? comic.Chapters[0];
                await OpenChapterInternalAsync(comic, targetChap);
                _ = LoadHistoryItemsAsync();
                LoadStorageItems();
            }
            else
            {
                await OpenPathToReadInternalAsync(target);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi khi đọc thư mục: {ex.Message}";
        }
        finally
        {
            IsDirectoryLoading = false;
        }
    }

    [RelayCommand]
    public async Task ReadDirectoryItemDirectlyAsync(DirectoryItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FullPath)) return;
        if (item.IsVideoFile)
        {
            await PlayInlineVideoAsync(item.FullPath, item.Name);
            return;
        }
        await OpenPathToReadInternalAsync(item.FullPath, item.IsImageFile ? item.ImageIndexInFolder : -1);
    }

    [RelayCommand]
    public async Task SelectDirectoryItemAsync(DirectoryItemModel? item)
    {
        if (item == null) return;
        _directoryThumbnailCts?.Cancel();
        if (item.IsFolder)
        {
            CurrentDirectoryPath = item.FullPath;
            LoadDirectory(item.FullPath);
        }
        else if (item.IsVideoFile)
        {
            await PlayInlineVideoAsync(item.FullPath, item.Name);
        }
        else if (item.IsImageFile)
        {
            await OpenPathToReadInternalAsync(item.FullPath, item.ImageIndexInFolder);
        }
        else
        {
            await OpenPathToReadInternalAsync(item.FullPath);
        }
    }

    [RelayCommand]
    public void PinCurrentDirectoryToStorage()
    {
        if (string.IsNullOrWhiteSpace(CurrentDirectoryPath) || !Directory.Exists(CurrentDirectoryPath)) return;
        ReadProgressStore.Instance.AddPinnedFolder(CurrentDirectoryPath);
        LoadStorageItems();
        StatusMessage = $"📌 Đã ghim thư mục hiện tại vào Storage: {CurrentDirectoryPath}";
    }

    [RelayCommand]
    public void SetCurrentDirectoryAsLibraryRoot()
    {
        if (string.IsNullOrWhiteSpace(CurrentDirectoryPath) || !Directory.Exists(CurrentDirectoryPath)) return;
        LibraryRootPath = CurrentDirectoryPath;
        ReadProgressStore.Instance.SaveLastLibraryRootPath(CurrentDirectoryPath);
        StatusMessage = $"📁 Đã đặt thư mục Thư viện mặc định: {CurrentDirectoryPath}";
    }

    [RelayCommand]
    public void ToggleDirectoryViewMode()
    {
        IsDirectoryGridView = !IsDirectoryGridView;
    }

    // --- Windows Explorer Mode: Rename (F2) & Delete (Del) ---
    [ObservableProperty]
    private bool _isRenamePopupOpen;

    [ObservableProperty]
    private string _renameItemOldName = string.Empty;

    [ObservableProperty]
    private string _renameItemNewName = string.Empty;

    [ObservableProperty]
    private string _renameItemFullPath = string.Empty;

    [ObservableProperty]
    private bool _isDeleteConfirmPopupOpen;

    [ObservableProperty]
    private string _deleteConfirmMessage = string.Empty;

    private List<DirectoryItemModel> _itemsPendingDelete = new();

    public void RequestRenameSelectedItem()
    {
        var selected = DirectoryItems.FirstOrDefault(x => x.IsSelected);
        if (selected == null)
        {
            StatusMessage = "⚠️ Vui lòng chọn một mục để đổi tên (F2).";
            return;
        }

        RenameItemFullPath = selected.FullPath;
        RenameItemOldName = selected.Name;
        RenameItemNewName = selected.Name;
        IsRenamePopupOpen = true;
    }

    [RelayCommand]
    public void ConfirmRename()
    {
        IsRenamePopupOpen = false;
        if (string.IsNullOrWhiteSpace(RenameItemNewName) || string.Equals(RenameItemOldName, RenameItemNewName, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            string? parentDir = Path.GetDirectoryName(RenameItemFullPath);
            if (string.IsNullOrEmpty(parentDir)) return;
            string newPath = Path.Combine(parentDir, RenameItemNewName.Trim());

            if (File.Exists(RenameItemFullPath))
            {
                File.Move(RenameItemFullPath, newPath);
            }
            else if (Directory.Exists(RenameItemFullPath))
            {
                Directory.Move(RenameItemFullPath, newPath);
            }

            StatusMessage = $"✅ Đã đổi tên thành công: '{RenameItemNewName}'";
            LoadDirectory(CurrentDirectoryPath);
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi khi đổi tên: {ex.Message}";
        }
    }

    [RelayCommand]
    public void CancelRename()
    {
        IsRenamePopupOpen = false;
    }

    public void RequestDeleteSelectedItems()
    {
        var selectedList = DirectoryItems.Where(x => x.IsSelected).ToList();
        if (selectedList.Count == 0)
        {
            StatusMessage = "⚠️ Vui lòng chọn mục cần xóa (phím Del).";
            return;
        }

        _itemsPendingDelete = selectedList;
        if (selectedList.Count == 1)
        {
            DeleteConfirmMessage = $"Bạn có chắc chắn muốn xóa '{selectedList[0].Name}' không?";
        }
        else
        {
            DeleteConfirmMessage = $"Bạn có chắc chắn muốn xóa {selectedList.Count} mục đã chọn không?";
        }
        IsDeleteConfirmPopupOpen = true;
    }

    [RelayCommand]
    public void ConfirmDeleteSelected()
    {
        IsDeleteConfirmPopupOpen = false;
        if (_itemsPendingDelete.Count == 0) return;

        int successCount = 0;
        foreach (var item in _itemsPendingDelete)
        {
            try
            {
                if (item.IsFolder && Directory.Exists(item.FullPath))
                {
                    Directory.Delete(item.FullPath, recursive: true);
                    successCount++;
                }
                else if (File.Exists(item.FullPath))
                {
                    File.Delete(item.FullPath);
                    successCount++;
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"⚠️ Lỗi xóa '{item.Name}': {ex.Message}";
            }
        }

        StatusMessage = $"🗑️ Đã xóa thành công {successCount} mục.";
        _itemsPendingDelete.Clear();
        LoadDirectory(CurrentDirectoryPath);
    }

    [RelayCommand]
    public void CancelDeleteSelected()
    {
        IsDeleteConfirmPopupOpen = false;
        _itemsPendingDelete.Clear();
    }

    [RelayCommand]
    public void SortDirectory(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return;
        DirectorySortMode = mode;
        var currentList = DirectoryItems.ToList();
        SortDirectoryInternal(currentList, DirectorySortMode);
        DirectoryItems.Clear();
        foreach (var item in currentList)
        {
            DirectoryItems.Add(item);
        }
    }

    [RelayCommand]
    public void RefreshCurrentDirectory()
    {
        LoadDirectory(CurrentDirectoryPath);
        StatusMessage = $"🔄 Đã làm mới thư mục: {CurrentDirectoryPath}";
    }

    [RelayCommand]
    public void RefreshAllReadStatuses()
    {
        foreach (var comic in AllComics)
        {
            foreach (var ch in comic.Chapters)
            {
                ch.LastReadPage = ReadProgressStore.Instance.GetLastReadPage(ch.EffectiveProgressKey);
            }
            comic.RefreshReadStatus();
        }
        ApplyFilter();
    }

    [RelayCommand]
    public async Task RefreshHistoryAsync()
    {
        ReadProgressStore.Instance.ReloadHistoryFromDisk();
        await LoadHistoryItemsAsync();
        StatusMessage = "✓ Đã làm mới danh sách lịch sử đọc theo thời gian thực";
    }

    public async Task LoadHistoryItemsAsync()
    {
        _loadHistoryCts?.Cancel();
        var cts = new CancellationTokenSource();
        _loadHistoryCts = cts;

        await _historyLock.WaitAsync();
        try
        {
            if (cts.Token.IsCancellationRequested) return;

            if (OperatingSystem.IsAndroid())
            {
                try { LibraryScannerService.AndroidGetExternalStoragePaths?.Invoke(); } catch { }
            }

            var unifiedList = await Task.Run(() => ReadProgressStore.Instance.GetUnifiedHistoryItems(), cts.Token);
            if (cts.Token.IsCancellationRequested) return;
            var items = new List<HistoryItemModel>();

            foreach (var u in unifiedList)
            {
                string sizeText = string.Empty;
                string dateText = string.Empty;

                if (u.HasLocalPath)
                {
                    try
                    {
                        if (File.Exists(u.Path))
                        {
                            var fi = new FileInfo(u.Path);
                            sizeText = FormatBytes(fi.Length);
                            dateText = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
                        }
                        else if (Directory.Exists(u.Path))
                        {
                            var di = new DirectoryInfo(u.Path);
                            dateText = di.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
                        }
                    }
                    catch { }
                }
                else
                {
                    sizeText = "☁️ Đồng bộ đám mây";
                    if (u.OrderStamp > 0)
                    {
                        try
                        {
                            dateText = DateTimeOffset.FromUnixTimeSeconds(u.OrderStamp + 1700000000L).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                        }
                        catch { }
                    }
                }

                int lastPage = u.LastReadPage;
                int totalPages = u.TotalPages;
                int percent = totalPages > 0 ? Math.Clamp((int)Math.Round((double)lastPage / totalPages * 100), 0, 100) : 0;
                string progressText = totalPages > 0 ? $"{lastPage}/{totalPages}    {percent}%" : (lastPage > 0 ? $"Trang {lastPage}" : "0%");

                items.Add(new HistoryItemModel
                {
                    Path = u.Path,
                    Title = u.Title,
                    ChapterOrSubTitle = u.ChapterOrSubTitle,
                    FileSizeText = sizeText,
                    LastReadDateText = dateText,
                    CurrentPage = lastPage,
                    TotalPages = totalPages,
                    ProgressPercent = percent,
                    ProgressText = progressText,
                    ProgressBarColor = percent >= 100 ? "#10B981" : "#E91E63",
                    IsCloudSynced = !string.IsNullOrWhiteSpace(u.DeviceName),
                    CloudDeviceName = u.DeviceName
                });
            }

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                // Kiểm tra xem danh sách có thực sự thay đổi không để tránh flicker UI & mất select
                if (HistoryItems.Count == items.Count)
                {
                    bool isIdentical = true;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var cur = HistoryItems[i];
                        var next = items[i];
                        if (cur.Path != next.Path || cur.Title != next.Title ||
                            cur.CurrentPage != next.CurrentPage || cur.TotalPages != next.TotalPages ||
                            cur.ChapterOrSubTitle != next.ChapterOrSubTitle)
                        {
                            isIdentical = false;
                            break;
                        }
                    }
                    if (isIdentical) return; // Dữ liệu không đổi: giữ nguyên 100% UI và Selection, triệt tiêu hiện tượng chớp nháy!
                }

                string? selectedPath = SelectedHistoryItem?.Path;

                // Cập nhật thông minh (In-Place Diff): giữ nguyên control trong ListBox để không mất Select
                for (int i = 0; i < items.Count; i++)
                {
                    if (i < HistoryItems.Count)
                    {
                        var cur = HistoryItems[i];
                        var next = items[i];
                        if (cur.Path == next.Path)
                        {
                            cur.Title = next.Title;
                            cur.ChapterOrSubTitle = next.ChapterOrSubTitle;
                            cur.CurrentPage = next.CurrentPage;
                            cur.TotalPages = next.TotalPages;
                            cur.ProgressPercent = next.ProgressPercent;
                            cur.ProgressText = next.ProgressText;
                            cur.ProgressBarColor = next.ProgressBarColor;
                            cur.FileSizeText = next.FileSizeText;
                            cur.LastReadDateText = next.LastReadDateText;
                            cur.IsCloudSynced = next.IsCloudSynced;
                            cur.CloudDeviceName = next.CloudDeviceName;
                            continue;
                        }
                        HistoryItems[i] = next;
                    }
                    else
                    {
                        HistoryItems.Add(items[i]);
                    }
                }

                while (HistoryItems.Count > items.Count)
                {
                    HistoryItems.RemoveAt(HistoryItems.Count - 1);
                }

                if (!string.IsNullOrEmpty(selectedPath))
                {
                    var match = HistoryItems.FirstOrDefault(h => h.Path == selectedPath);
                    if (match != null)
                    {
                        SelectedHistoryItem = match;
                    }
                }
            });

            var itemsSnapshot = items.ToList();
            // Tải ảnh bìa ngầm trên task nền cho các truyện có đường dẫn cục bộ
            _ = Task.Run(() =>
            {
                foreach (var h in itemsSnapshot)
                {
                    if (h.Cover != null || !h.HasLocalPath || LibraryScannerService.IsVideoFile(h.Path)) continue;
                    try
                    {
                        var bmp = _scanner.DecodeCoverThumbnailForPath(h.Path, 200);
                        if (bmp != null)
                        {
                            Avalonia.Threading.Dispatcher.UIThread.Post(() => h.Cover = bmp);
                        }
                    }
                    catch { }
                }
            });
        }
        catch { }
        finally
        {
            _historyLock.Release();
        }
    }

    [RelayCommand]
    public async Task OpenHistoryItemAsync(HistoryItemModel? item)
    {
        if (item == null) return;

        int prefIndex = item.CurrentPage > 0 ? item.CurrentPage - 1 : -1;
        string? prefChapter = !string.IsNullOrWhiteSpace(item.ChapterOrSubTitle) ? item.ChapterOrSubTitle : null;

        // BƯỚC 1: Kiểm tra trực tiếp đường dẫn lưu trong item.Path
        if (!string.IsNullOrWhiteSpace(item.Path))
        {
            if (File.Exists(item.Path) || Directory.Exists(item.Path))
            {
                ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, item.Path);
                await OpenPathToReadInternalAsync(item.Path, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                return;
            }

            // Nếu path cũ là file ảnh mà bị di chuyển nhẹ hoặc path là thư mục cha bị đổi
            string? dir = Path.GetDirectoryName(item.Path);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                var siblingImgs = Directory.EnumerateFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(LibraryScannerService.IsImageFile)
                    .ToList();
                if (siblingImgs.Count > 0)
                {
                    item.Path = dir;
                    
                    item.IsCloudSynced = false;
                    ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, dir);
                    await OpenPathToReadInternalAsync(dir, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                    _ = LoadHistoryItemsAsync();
                    return;
                }
            }
        }

        // BƯỚC 2: Tự động giải quyết đường dẫn theo TÊN FILE / TÊN TRUYỆN (Filename-based Self-Healing Resolver)
        string? resolved = ReadProgressStore.Instance.ResolvePathByFileName(item.Title);
        if (string.IsNullOrEmpty(resolved) && !string.IsNullOrWhiteSpace(item.Path))
        {
            string fName = Path.GetFileName(item.Path);
            if (!string.IsNullOrEmpty(fName)) resolved = ReadProgressStore.Instance.ResolvePathByFileName(fName);
            if (string.IsNullOrEmpty(resolved))
            {
                string fBase = Path.GetFileNameWithoutExtension(item.Path);
                if (!string.IsNullOrEmpty(fBase)) resolved = ReadProgressStore.Instance.ResolvePathByFileName(fBase);
            }
        }
        if (string.IsNullOrEmpty(resolved))
        {
            string titleNoExt = Path.GetFileNameWithoutExtension(item.Title.Trim());
            if (!string.IsNullOrEmpty(titleNoExt))
            {
                resolved = ReadProgressStore.Instance.ResolvePathByFileName(titleNoExt);
            }
        }

        if (!string.IsNullOrWhiteSpace(resolved) && (File.Exists(resolved) || Directory.Exists(resolved)))
        {
            item.Path = resolved;
            item.IsCloudSynced = false;
            item.CloudDeviceName = string.Empty;
            ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, resolved);
            ReadProgressStore.Instance.RegisterReadComic(resolved, touchTimestamp: true);
            await OpenPathToReadInternalAsync(resolved, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
            _ = LoadHistoryItemsAsync();
            return;
        }

        // BƯỚC 3: Thử tìm kiếm sâu theo Title & File Base trong các Storage Folders đã nạp trong thư viện
        string cleanTitle = item.Title.Trim();
        string cleanTitleNoExt = Path.GetFileNameWithoutExtension(cleanTitle);

        foreach (var storageItem in StorageItems)
        {
            if (string.IsNullOrWhiteSpace(storageItem.Path) || !Directory.Exists(storageItem.Path)) continue;

            try
            {
                // 1. Thư mục hoặc file trùng tên
                string candidateDir = Path.Combine(storageItem.Path, cleanTitle);
                if (Directory.Exists(candidateDir) || File.Exists(candidateDir))
                {
                    item.Path = candidateDir;
                    
                    item.IsCloudSynced = false;
                    ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, candidateDir);
                    await OpenPathToReadInternalAsync(candidateDir, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                    _ = LoadHistoryItemsAsync();
                    return;
                }

                if (!string.IsNullOrEmpty(cleanTitleNoExt))
                {
                    string candidateNoExt = Path.Combine(storageItem.Path, cleanTitleNoExt);
                    if (Directory.Exists(candidateNoExt) || File.Exists(candidateNoExt))
                    {
                        item.Path = candidateNoExt;
                        
                        item.IsCloudSynced = false;
                        ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, candidateNoExt);
                        await OpenPathToReadInternalAsync(candidateNoExt, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                        _ = LoadHistoryItemsAsync();
                        return;
                    }
                }

                // 2. Quét file nén và thư mục con cấp 1 & 2 trong Storage Folder này
                var sFiles = Directory.GetFiles(storageItem.Path);
                foreach (var f in sFiles)
                {
                    string fn = Path.GetFileName(f);
                    string fb = Path.GetFileNameWithoutExtension(f);
                    if (string.Equals(fn, cleanTitle, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fb, cleanTitle, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(cleanTitleNoExt) && (string.Equals(fn, cleanTitleNoExt, StringComparison.OrdinalIgnoreCase) || string.Equals(fb, cleanTitleNoExt, StringComparison.OrdinalIgnoreCase))))
                    {
                        item.Path = f;
                        
                        item.IsCloudSynced = false;
                        ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, f);
                        await OpenPathToReadInternalAsync(f, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                        _ = LoadHistoryItemsAsync();
                        return;
                    }
                }

                var sSubDirs = Directory.GetDirectories(storageItem.Path);
                foreach (var sd in sSubDirs)
                {
                    string sdn = Path.GetFileName(sd);
                    if (string.Equals(sdn, cleanTitle, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(cleanTitleNoExt) && string.Equals(sdn, cleanTitleNoExt, StringComparison.OrdinalIgnoreCase)))
                    {
                        item.Path = sd;
                        
                        item.IsCloudSynced = false;
                        ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, sd);
                        await OpenPathToReadInternalAsync(sd, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                        _ = LoadHistoryItemsAsync();
                        return;
                    }

                    string subNested = Path.Combine(sd, cleanTitle);
                    if (Directory.Exists(subNested) || File.Exists(subNested))
                    {
                        item.Path = subNested;
                        
                        item.IsCloudSynced = false;
                        ReadProgressStore.Instance.RegisterLocalComicPath(item.Title, subNested);
                        await OpenPathToReadInternalAsync(subNested, targetPageIndex: prefIndex, preferredChapterTitle: prefChapter);
                        _ = LoadHistoryItemsAsync();
                        return;
                    }
                }
            }
            catch { }
        }

        // BƯỚC 4: Nếu hoàn toàn không tìm thấy tệp cục bộ trên máy
        string devMsg = !string.IsNullOrWhiteSpace(item.CloudDeviceName) ? $" từ [{item.CloudDeviceName}]" : string.Empty;
        StatusMessage = $"⚠️ Bộ truyện '{item.Title}' được đồng bộ{devMsg} nhưng chưa tìm thấy trên thiết bị này.";
        App.TryGetSharedMainViewModel()?.ShowCenterToast(
            "CHƯA TÌM THẤY FILE TRUYỆN",
            $"Bộ truyện '{item.Title}' được đọc{devMsg} nhưng chưa có tệp trên máy này. Vui lòng đặt file/thư mục truyện vào bộ nhớ để tiếp tục đọc.",
            "☁️",
            "LỊCH SỬ ĐỒNG BỘ",
            3500);
    }

    [RelayCommand]
    public void OpenHistoryItemFolder(HistoryItemModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Path)) return;
        string targetDir = item.Path;
        if (File.Exists(targetDir))
        {
            targetDir = Path.GetDirectoryName(targetDir) ?? targetDir;
        }

        if (Directory.Exists(targetDir))
        {
            CurrentDirectoryPath = targetDir;
            LoadDirectory(targetDir);
            SelectSubTab("Directory");
        }
    }

    /// <summary>
    /// Mở thư mục chứa truyện/tệp ra File Explorer (Windows) hoặc Trình quản lý tệp tin (Android / Linux).
    /// </summary>
    [RelayCommand]
    public void OpenInExplorer(object? param)
    {
        string? path = null;
        if (param is string s && !string.IsNullOrWhiteSpace(s))
        {
            path = s;
        }
        else if (param is DirectoryItemModel dirItem)
        {
            path = dirItem.FullPath;
        }
        else if (param is HistoryItemModel histItem)
        {
            path = histItem.Path;
        }
        else if (param is StorageItemModel storageItem)
        {
            path = storageItem.Path;
        }
        else if (param is BookmarkGroupModel bmGroup)
        {
            path = bmGroup.ComicRootPath;
        }
        else if (param is BookmarkItemDisplayModel bmItem)
        {
            path = !string.IsNullOrWhiteSpace(bmItem.Bookmark?.ChapterLocalPath)
                ? bmItem.Bookmark.ChapterLocalPath
                : bmItem.Bookmark?.ComicRootPath;
        }
        else if (param is LibraryComicItem comicItem)
        {
            path = comicItem.RootFolderPath;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            path = CurrentDirectoryPath;
        }

        if (string.IsNullOrWhiteSpace(path)) return;

        if (File.Exists(path))
        {
            path = Path.GetDirectoryName(path) ?? path;
        }

        if (Directory.Exists(path))
        {
            DownloadEngineService.Instance.OpenDirectoryInExplorer(path);
            StatusMessage = $"📂 Đã mở thư mục trong hệ thống: {path}";
        }
        else
        {
            StatusMessage = $"⚠️ Thư mục không tồn tại: {path}";
        }
    }

    /// <summary>
    /// Xóa lịch sử đọc và tiến độ của riêng một bộ truyện hoặc tệp tin cụ thể (Clean Single Comic History).
    /// Hỗ trợ tham số đa năng: HistoryItemModel, DirectoryItemModel, LibraryComicItem hoặc chuỗi đường dẫn.
    /// </summary>
    [RelayCommand]
    public void RemoveSingleComicHistory(object? param)
    {
        string? path = null;
        string? title = null;
        HistoryItemModel? historyModel = null;

        if (param is HistoryItemModel h)
        {
            historyModel = h;
            path = h.Path;
            title = h.Title;
        }
        else if (param is DirectoryItemModel d)
        {
            path = d.FullPath;
            title = d.Name;
            d.ReadingProgressText = string.Empty;
            d.ProgressPercent = 0;
        }
        else if (param is LibraryComicItem c)
        {
            path = c.RootFolderPath;
            title = c.Title;
        }
        else if (param is string s)
        {
            path = s;
            title = Path.GetFileName(s.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        if (string.IsNullOrWhiteSpace(path) && string.IsNullOrWhiteSpace(title)) return;

        string targetKey = !string.IsNullOrWhiteSpace(path) ? path : title!;

        // 1. Xóa trong ReadProgressStore (bao gồm cập nhật history.md và resume.md trên đĩa)
        ReadProgressStore.Instance.RemoveHistory(targetKey, alsoClearResumeProgress: true);

        // 2. Xóa khỏi danh sách HistoryItems hiển thị trên UI
        if (historyModel != null)
        {
            HistoryItems.Remove(historyModel);
        }
        else
        {
            var matchedItems = HistoryItems.Where(item =>
                (!string.IsNullOrWhiteSpace(path) && string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(title) && string.Equals(item.Title, title, StringComparison.OrdinalIgnoreCase))).ToList();
            foreach (var item in matchedItems)
            {
                HistoryItems.Remove(item);
            }
        }

        // 3. Reset trạng thái trong bộ nhớ RAM của AllComics
        var matchedComic = AllComics.FirstOrDefault(c =>
            (!string.IsNullOrWhiteSpace(path) && string.Equals(c.RootFolderPath, path, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(title) && string.Equals(c.Title, title, StringComparison.OrdinalIgnoreCase)));

        if (matchedComic != null)
        {
            matchedComic.LastReadOrder = 0;
            foreach (var ch in matchedComic.Chapters)
            {
                ch.LastReadPage = 0;
            }
            matchedComic.RefreshReadStatus();
        }

        // 4. Đồng bộ lại bộ lọc và hiển thị Storage
        ApplyFilter();
        LoadStorageItems();

        StatusMessage = $"🗑️ Đã xóa lịch sử đọc của truyện '{title ?? Path.GetFileName(path)}'.";
    }

    [RelayCommand]
    public void RemoveHistoryItem(HistoryItemModel? item)
    {
        RemoveSingleComicHistory(item);
    }

    [RelayCommand]
    public void ClearAllHistory()
    {
        ReadProgressStore.Instance.ClearAllHistory();
        HistoryItems.Clear();
        SelectedHistoryItem = null;

        // Reset toàn bộ LastReadPage của các chương trong bộ nhớ RAM và cập nhật lại trạng thái hiển thị
        foreach (var comic in AllComics)
        {
            foreach (var ch in comic.Chapters)
            {
                ch.LastReadPage = 0;
            }
            comic.RefreshReadStatus();
        }

        LoadStorageItems();
        StatusMessage = "🗑️ Đã xóa toàn bộ Lịch sử đọc.";
    }

    [RelayCommand]
    public void ClearComicResume(object? param)
    {
        string? path = null;
        string? title = null;

        if (param is HistoryItemModel h)
        {
            path = h.Path;
            title = h.Title;
            h.CurrentPage = 0;
            h.ProgressPercent = 0;
            h.ProgressText = h.TotalPages > 0 ? $"0/{h.TotalPages}    0%" : "0%";
        }
        else if (param is LibraryComicItem c)
        {
            path = c.RootFolderPath;
            title = c.Title;
        }
        else if (param is DirectoryItemModel d)
        {
            path = d.FullPath;
            title = d.Name;
            d.ReadingProgressText = string.Empty;
            d.ProgressPercent = 0;
        }
        else if (param is string s)
        {
            path = s;
            title = Path.GetFileName(s.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        if (string.IsNullOrWhiteSpace(path)) return;

        ReadProgressStore.Instance.ClearProgressForComic(path);

        if (param is LibraryComicItem comicItem)
        {
            comicItem.RefreshReadStatus();
            ApplyFilter();
        }
        else
        {
            var existing = AllComics.FirstOrDefault(ci => string.Equals(ci.RootFolderPath, path, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.RefreshReadStatus();
                ApplyFilter();
            }
        }

        StatusMessage = $"🔄 Đã xóa vị trí đọc dở của '{title ?? path}'.";
    }

    [RelayCommand]
    public void ClearComicBookmarks(object? param)
    {
        string? path = null;
        string? title = null;

        if (param is HistoryItemModel h)
        {
            path = h.Path;
            title = h.Title;
        }
        else if (param is LibraryComicItem c)
        {
            path = c.RootFolderPath;
            title = c.Title;
        }
        else if (param is BookmarkGroupModel bg)
        {
            path = bg.ComicRootPath;
            title = bg.ComicTitle;
        }
        else if (param is DirectoryItemModel d)
        {
            path = d.FullPath;
            title = d.Name;
        }
        else if (param is string s)
        {
            path = s;
            title = Path.GetFileName(s.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        if (string.IsNullOrWhiteSpace(path) && string.IsNullOrWhiteSpace(title)) return;

        int count = ReadProgressStore.Instance.ClearBookmarksForComic(path ?? string.Empty, title);
        LoadBookmarkGroups();

        StatusMessage = count > 0
            ? $"📑 Đã xóa toàn bộ {count} dấu trang của '{title ?? path}'."
            : $"📑 Truyện '{title ?? path}' không có dấu trang nào.";
    }

    public void LoadBookmarkGroups()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(LoadBookmarkGroups);
            return;
        }
        try
        {
            var rawBookmarks = ReadProgressStore.Instance.GetBookmarks(null);
            BookmarkGroups.Clear();

            var groups = rawBookmarks
                .GroupBy(b => !string.IsNullOrWhiteSpace(b.ComicTitle) ? b.ComicTitle : Path.GetFileName(b.ComicRootPath))
                .OrderBy(g => g.Key, NaturalSortComparer.Instance);

            foreach (var g in groups)
            {
                var grpModel = new BookmarkGroupModel
                {
                    ComicTitle = g.Key,
                    ComicRootPath = g.FirstOrDefault()?.ComicRootPath ?? string.Empty
                };

                foreach (var bm in g.OrderByDescending(b => b.CreatedAtUnixSeconds))
                {
                    int dispPage = bm.DisplayPageNumber;
                    int tot = bm.TotalPages;
                    string pageText = tot > 0 ? $"Trang {dispPage} / {tot}" : $"Trang {dispPage}";
                    string pctText = tot > 0 ? $"{(dispPage * 100 / tot)}%" : string.Empty;
                    string dateStr = DateTimeOffset.FromUnixTimeSeconds(bm.CreatedAtUnixSeconds).ToLocalTime().ToString("yyyy-MM-dd HH:mm");

                    grpModel.Bookmarks.Add(new BookmarkItemDisplayModel
                    {
                        Bookmark = bm,
                        ChapterTitle = !string.IsNullOrWhiteSpace(bm.ChapterTitle) ? bm.ChapterTitle : bm.ComicTitle,
                        PageProgressText = pageText,
                        PercentText = pctText,
                        DateText = dateStr,
                        Memo = bm.Memo
                    });
                }

                BookmarkGroups.Add(grpModel);
            }
        }
        catch { }
    }

    [RelayCommand]
    public async Task OpenBookmarkAsync(BookmarkItemDisplayModel? item)
    {
        if (item?.Bookmark == null) return;
        var bm = item.Bookmark;

        string comicPath = bm.ComicRootPath;
        if (string.IsNullOrWhiteSpace(comicPath) || (!File.Exists(comicPath) && !Directory.Exists(comicPath)))
        {
            comicPath = bm.ChapterLocalPath;
        }
        if (string.IsNullOrWhiteSpace(comicPath)) return;

        var comic = await Task.Run(() => _scanner.CreateQuickComicFromPath(comicPath));
        if (comic == null || comic.Chapters.Count == 0) return;

        LibraryChapterItem? targetChapter = null;
        if (!string.IsNullOrWhiteSpace(bm.ChapterProgressKey))
        {
            targetChapter = comic.Chapters.FirstOrDefault(c => string.Equals(c.EffectiveProgressKey, bm.ChapterProgressKey, StringComparison.OrdinalIgnoreCase));
        }
        if (targetChapter == null && !string.IsNullOrWhiteSpace(bm.ChapterLocalPath))
        {
            targetChapter = comic.Chapters.FirstOrDefault(c => string.Equals(c.LocalPath, bm.ChapterLocalPath, StringComparison.OrdinalIgnoreCase));
        }
        if (targetChapter == null && !string.IsNullOrWhiteSpace(bm.ChapterTitle))
        {
            targetChapter = comic.Chapters.FirstOrDefault(c => string.Equals(c.Title, bm.ChapterTitle, StringComparison.OrdinalIgnoreCase));
        }
        if (targetChapter == null)
        {
            int idx = Math.Clamp(bm.ChapterIndex - 1, 0, comic.Chapters.Count - 1);
            targetChapter = comic.Chapters[idx];
        }

        ReadProgressStore.Instance.SaveProgress(targetChapter.EffectiveProgressKey, bm.PageIndex);
        await OpenChapterInternalAsync(comic, targetChapter, forceSeparateWindow: false, initialPageIndex: bm.PageIndex);
    }

    [RelayCommand]
    public void RemoveBookmark(BookmarkItemDisplayModel? item)
    {
        if (item?.Bookmark == null) return;
        ReadProgressStore.Instance.RemoveBookmark(item.Bookmark.Id);
        LoadBookmarkGroups();
        StatusMessage = $"🗑️ Đã xóa bookmark trang {item.PageProgressText}.";
    }

    [RelayCommand]
    public void ClearAllBookmarks()
    {
        ReadProgressStore.Instance.ClearAllBookmarks();
        BookmarkGroups.Clear();
        StatusMessage = "🗑️ Đã xóa toàn bộ Bookmark.";
    }

    [RelayCommand]
    public void SetBookmarkFilter(string? filter)
    {
        if (!string.IsNullOrWhiteSpace(filter))
        {
            BookmarkFilterType = filter;
        }
    }

    public void LoadVideoBookmarkGroups()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(LoadVideoBookmarkGroups);
            return;
        }
        try
        {
            var rawBookmarks = VideoBookmarkStore.Instance.GetAllBookmarks();
            VideoBookmarkGroups.Clear();

            var groups = rawBookmarks
                .GroupBy(b => !string.IsNullOrWhiteSpace(b.VideoTitle) ? b.VideoTitle : Path.GetFileName(b.VideoPath))
                .OrderBy(g => g.Key, NaturalSortComparer.Instance);

            foreach (var g in groups)
            {
                var grpModel = new VideoBookmarkGroupModel
                {
                    VideoTitle = g.Key,
                    VideoPath = g.FirstOrDefault()?.VideoPath ?? string.Empty
                };

                foreach (var bm in g.OrderByDescending(b => b.CreatedAtUnixSeconds))
                {
                    grpModel.Bookmarks.Add(new VideoBookmarkItemDisplayModel
                    {
                        Bookmark = bm,
                        VideoTitle = bm.VideoTitle,
                        VideoPath = bm.VideoPath,
                        FormattedTimeWithMs = bm.FormattedTimeWithMs,
                        PercentText = bm.PercentText,
                        TimeProgressText = bm.TimeProgressText,
                        DateText = DateTimeOffset.FromUnixTimeSeconds(bm.CreatedAtUnixSeconds).ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        Memo = bm.Memo
                    });
                }

                VideoBookmarkGroups.Add(grpModel);
            }
        }
        catch { }
    }

    [RelayCommand]
    public async Task PlayVideoBookmarkAsync(VideoBookmarkItemDisplayModel? item)
    {
        if (item?.Bookmark == null || string.IsNullOrWhiteSpace(item.VideoPath)) return;
        if (!File.Exists(item.VideoPath))
        {
            StatusMessage = $"⚠️ Tệp video không còn tồn tại: {item.VideoPath}";
            return;
        }
        await PlayInlineVideoAsync(item.VideoPath, item.VideoTitle, item.Bookmark.PositionMs);
    }

    [RelayCommand]
    public void RemoveVideoBookmark(VideoBookmarkItemDisplayModel? item)
    {
        if (item?.Bookmark == null) return;
        VideoBookmarkStore.Instance.RemoveBookmark(item.Bookmark.Id);
        LoadVideoBookmarkGroups();
        StatusMessage = $"🗑️ Đã xóa dấu trang video mốc {item.FormattedTimeWithMs}.";
    }

    [RelayCommand]
    public void ClearVideoGroupBookmarks(VideoBookmarkGroupModel? grp)
    {
        if (grp == null || string.IsNullOrWhiteSpace(grp.VideoPath)) return;
        VideoBookmarkStore.Instance.ClearBookmarksForVideo(grp.VideoPath);
        LoadVideoBookmarkGroups();
        StatusMessage = $"🗑️ Đã xóa toàn bộ dấu trang video của '{grp.VideoTitle}'.";
    }

    [RelayCommand]
    public void ClearAllVideoBookmarks()
    {
        VideoBookmarkStore.Instance.ClearAllBookmarks();
        VideoBookmarkGroups.Clear();
        StatusMessage = "🗑️ Đã xóa toàn bộ dấu trang video.";
    }

    [RelayCommand]
    public async Task BackupReaderDataAsync()
    {
        int bmCount = ReadProgressStore.Instance.GetBookmarkCount();
        int histCount = ReadProgressStore.Instance.GetAllHistoryPaths(checkPathExists: false).Count;

        if (bmCount == 0 && histCount == 0)
        {
            StatusMessage = "⚠️ Chưa có Dấu trang hoặc Lịch sử đọc nào để sao lưu.";
            return;
        }

        try
        {
            var topLevel = GetTopLevel();
            if (topLevel?.StorageProvider != null && topLevel.StorageProvider.CanSave)
            {
                IStorageFolder? suggestedFolder = null;
                try
                {
                    string autoDir = QueueBackupService.GetAutoSaveDirectory();
                    if (Directory.Exists(autoDir))
                    {
                        suggestedFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(autoDir);
                    }
                }
                catch { }

                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Chọn nơi lưu file sao lưu Dấu trang & Lịch sử đọc (.md)",
                    SuggestedFileName = ReadProgressStore.SavedReaderFileName,
                    DefaultExtension = "md",
                    ShowOverwritePrompt = true,
                    SuggestedStartLocation = suggestedFolder,
                    FileTypeChoices = new List<FilePickerFileType>
                    {
                        new("Markdown Reader Backup (*.md)") { Patterns = new[] { "*.md" } },
                        new("All Files (*.*)") { Patterns = new[] { "*" } }
                    }
                });

                if (file == null)
                {
                    StatusMessage = "Đã hủy chọn nơi lưu file sao lưu (.md).";
                    return;
                }

                string? localPath = file.TryGetLocalPath();
                if (!string.IsNullOrWhiteSpace(localPath))
                {
                    string savedPath = await ReadProgressStore.Instance.SaveReaderToMarkdownAsync(localPath);
                    StatusMessage = $"💾 Đã sao lưu thành công {bmCount} dấu trang và {histCount} lịch sử ra file Markdown: {Path.GetFileName(savedPath)}";
                }
                else
                {
                    string content = ReadProgressStore.Instance.BuildReaderMarkdownContent();
                    await using var stream = await file.OpenWriteAsync();
                    stream.SetLength(0);
                    await using var writer = new StreamWriter(stream, System.Text.Encoding.UTF8);
                    await writer.WriteAsync(content);
                    await writer.FlushAsync();
                    StatusMessage = $"💾 Đã sao lưu thành công {bmCount} dấu trang và {histCount} lịch sử ra file Markdown: {file.Name}";
                }
                return;
            }

            string path = await ReadProgressStore.Instance.SaveReaderToMarkdownAsync();
            StatusMessage = $"💾 Đã sao lưu thành công ra file Markdown: {path}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi khi sao lưu Dấu trang & Lịch sử: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task RestoreReaderDataAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            string autoDir = QueueBackupService.GetAutoSaveDirectory();
            string? localPath = await FolderOrFilePickerService.PickFileAsync(
                topLevel,
                autoDir,
                "Chọn file Markdown (.md) để phục hồi Dấu trang & Lịch sử đọc",
                new[] { ".md", ".txt" },
                new List<FilePickerFileType>
                {
                    new("Markdown Reader Backup (*.md)") { Patterns = new[] { "*.md", "*.txt" } },
                    new("All Files (*.*)") { Patterns = new[] { "*" } }
                },
                "VI");

            if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath))
            {
                StatusMessage = "Đã hủy chọn file phục hồi Markdown (.md).";
                return;
            }

            ReaderRestoreResult res = await ReadProgressStore.Instance.LoadReaderFromMarkdownAsync(localPath, mergeWithExisting: true);

            if (res.HasValidStructure)
            {
                _ = LoadHistoryItemsAsync();
                LoadBookmarkGroups();
                LoadStorageItems();
                RefreshAllReadStatuses();
                StatusMessage = $"✅ Đã phục hồi thành công {res.RestoredBookmarks} dấu trang và {res.RestoredHistory} mục lịch sử từ file Markdown!";
            }
            else
            {
                StatusMessage = "⚠️ File Markdown không đúng định dạng sao lưu của Comic Downloader GMTPC.";
            }
            return;
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi khi phục hồi Dấu trang & Lịch sử: {ex.Message}";
        }
    }

    public Action? OpenGoogleDriveAction { get; set; }

    [RelayCommand]
    public void OpenGoogleDrive()
    {
        OpenGoogleDriveAction?.Invoke();
    }

    public async Task ReloadAllLibraryStateAsync()
    {
        await LoadHistoryItemsAsync();
        LoadBookmarkGroups();
        LoadStorageItems();
        RefreshAllReadStatuses();
    }

    [RelayCommand]
    public async Task BackupReaderToGoogleDriveAsync()
    {
        if (!GoogleDriveSyncService.Instance.IsConnected)
        {
            StatusMessage = "⚠️ Vui lòng đăng nhập Google Drive trước khi sao lưu.";
            OpenGoogleDrive();
            return;
        }

        StatusMessage = "⏳ Đang tải bookmarks.md và history.md lên Google Drive...";
        try
        {
            var (ok, msg) = await GoogleDriveSyncService.Instance.BackupReaderToCloudAsync();
            StatusMessage = ok ? "✅ " + msg : "❌ " + msg;
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi sao lưu Reader lên Google Drive: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task RestoreReaderFromGoogleDriveAsync()
    {
        if (!GoogleDriveSyncService.Instance.IsConnected)
        {
            StatusMessage = "⚠️ Vui lòng đăng nhập Google Drive trước khi phục hồi.";
            OpenGoogleDrive();
            return;
        }

        StatusMessage = "⏳ Đang tải bookmarks.md và history.md từ Google Drive...";
        try
        {
            var (ok, res, msg) = await GoogleDriveSyncService.Instance.RestoreReaderFromCloudAsync();
            if (ok && res != null)
            {
                await ReloadAllLibraryStateAsync();
                StatusMessage = $"✅ {msg}";
            }
            else
            {
                StatusMessage = "❌ " + msg;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi phục hồi Reader từ Google Drive: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task BackupResumeDataAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            if (topLevel?.StorageProvider != null && topLevel.StorageProvider.CanSave)
            {
                IStorageFolder? suggestedFolder = null;
                try
                {
                    string autoDir = QueueBackupService.GetAutoSaveDirectory();
                    if (Directory.Exists(autoDir))
                    {
                        suggestedFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(autoDir);
                    }
                }
                catch { }

                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Chọn nơi lưu file sao lưu tiến độ đọc dùng chung (resume.md)",
                    SuggestedFileName = ReadProgressStore.ResumeFileName,
                    DefaultExtension = "md",
                    ShowOverwritePrompt = true,
                    SuggestedStartLocation = suggestedFolder,
                    FileTypeChoices = new List<FilePickerFileType>
                    {
                        new("Markdown Resume Backup (*.md)") { Patterns = new[] { "*.md" } },
                        new("All Files (*.*)") { Patterns = new[] { "*" } }
                    }
                });

                if (file == null)
                {
                    StatusMessage = "Đã hủy chọn nơi lưu file resume.md.";
                    return;
                }

                string? localPath = file.TryGetLocalPath();
                if (!string.IsNullOrWhiteSpace(localPath))
                {
                    string savedPath = await ReadProgressStore.Instance.SaveResumeToMarkdownAsync(localPath);
                    StatusMessage = $"💾 Đã sao lưu thành công tiến độ đọc dùng chung ra: {Path.GetFileName(savedPath)}";
                }
                else
                {
                    string deviceName = GoogleDriveSyncService.Instance.CurrentDeviceName;
                    string content = ReadProgressStore.Instance.BuildResumeMarkdownContent(deviceName);
                    await using var stream = await file.OpenWriteAsync();
                    stream.SetLength(0);
                    await using var writer = new StreamWriter(stream, System.Text.Encoding.UTF8);
                    await writer.WriteAsync(content);
                    await writer.FlushAsync();
                    StatusMessage = $"💾 Đã sao lưu thành công tiến độ đọc dùng chung ra: {file.Name}";
                }
                return;
            }

            string path = await ReadProgressStore.Instance.SaveResumeToMarkdownAsync();
            StatusMessage = $"💾 Đã sao lưu tiến độ đọc dùng chung ra file: {path}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi khi sao lưu tiến độ đọc (resume.md): {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task RestoreResumeDataAsync()
    {
        try
        {
            var topLevel = GetTopLevel();
            string autoDir = QueueBackupService.GetAutoSaveDirectory();
            string? localPath = await FolderOrFilePickerService.PickFileAsync(
                topLevel,
                autoDir,
                "Chọn file Markdown (resume.md) để phục hồi tiến độ đọc dùng chung",
                new[] { ".md", ".txt" },
                new List<FilePickerFileType>
                {
                    new("Markdown Resume Backup (*.md)") { Patterns = new[] { "*.md", "*.txt" } },
                    new("All Files (*.*)") { Patterns = new[] { "*" } }
                },
                "VI");

            if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath))
            {
                StatusMessage = "Đã hủy chọn file phục hồi resume.md.";
                return;
            }

            ResumeRestoreResult res = await ReadProgressStore.Instance.LoadResumeFromMarkdownAsync(localPath, mergeWithExisting: true);

            if (res.HasValidStructure)
            {
                await ReloadAllLibraryStateAsync();
                string detail = res.RestoredCrossDeviceComics > 0
                    ? $"{res.RestoredCrossDeviceComics} bộ truyện và {res.RestoredProgressEntries} tiến trình"
                    : $"{res.RestoredProgressEntries} tiến trình";
                StatusMessage = $"✅ Đã phục hồi thành công {detail} từ tệp resume.md!";
            }
            else
            {
                StatusMessage = "⚠️ File Markdown không đúng định dạng của resume.md.";
            }
            return;
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi khi phục hồi tiến độ đọc (resume.md): {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task BackupResumeToGoogleDriveAsync()
    {
        if (!GoogleDriveSyncService.Instance.IsConnected)
        {
            StatusMessage = "⚠️ Vui lòng đăng nhập Google Drive trước khi sao lưu.";
            OpenGoogleDrive();
            return;
        }

        StatusMessage = "⏳ Đang sao lưu tiến độ đọc dùng chung (resume.md) lên thư mục gốc Google Drive...";
        try
        {
            var (ok, msg) = await GoogleDriveSyncService.Instance.BackupResumeToCloudAsync();
            StatusMessage = ok ? "✅ " + msg : "❌ " + msg;
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi sao lưu resume.md lên Google Drive: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task RestoreResumeFromGoogleDriveAsync()
    {
        if (!GoogleDriveSyncService.Instance.IsConnected)
        {
            StatusMessage = "⚠️ Vui lòng đăng nhập Google Drive trước khi phục hồi.";
            OpenGoogleDrive();
            return;
        }

        StatusMessage = "⏳ Đang tải và hợp nhất tiến độ đọc dùng chung (resume.md) từ Google Drive...";
        try
        {
            var (ok, res, msg) = await GoogleDriveSyncService.Instance.RestoreResumeFromCloudAsync();
            if (ok && res != null)
            {
                await ReloadAllLibraryStateAsync();
                StatusMessage = $"✅ {msg}";
            }
            else
            {
                StatusMessage = "❌ " + msg;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi phục hồi resume.md từ Google Drive: {ex.Message}";
        }
    }

    private static string? _cachedLatestReadComicPath = null;
    private static long _cachedLatestReadComicPathTick = 0;

    [RelayCommand]
    public async Task OpenMostRecentComicAsync()
    {
        try
        {
            StatusMessage = "⏳ Đang mở truyện đọc gần đây...";

            // Kiểm tra cache nhanh trong 15s nếu path còn tồn tại
            long nowTick = Environment.TickCount64;
            if (!string.IsNullOrWhiteSpace(_cachedLatestReadComicPath) && (nowTick - _cachedLatestReadComicPathTick < 15000))
            {
                string cached = _cachedLatestReadComicPath;
                bool valid = await Task.Run(() => File.Exists(cached) || Directory.Exists(cached));
                if (valid)
                {
                    await OpenPathToReadInternalAsync(cached);
                    return;
                }
            }

            // Chạy toàn bộ I/O quét kiểm tra đường dẫn trên Background Thread (Task.Run) để không làm đơ UI trên Android
            string? latestPath = await Task.Run(() =>
            {
                var recentPaths = ReadProgressStore.Instance.GetKnownReadComicPaths();
                string? pFound = recentPaths.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)));

                if (string.IsNullOrWhiteSpace(pFound))
                {
                    var history = ReadProgressStore.Instance.GetUnifiedHistoryItems();
                    pFound = history.FirstOrDefault(h => h.HasLocalPath && !string.IsNullOrWhiteSpace(h.Path) && (File.Exists(h.Path) || Directory.Exists(h.Path)))?.Path;
                }

                if (string.IsNullOrWhiteSpace(pFound) && OperatingSystem.IsAndroid())
                {
                    try { LibraryScannerService.AndroidGetExternalStoragePaths?.Invoke(); } catch { }
                    recentPaths = ReadProgressStore.Instance.GetKnownReadComicPaths();
                    pFound = recentPaths.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)));
                    if (string.IsNullOrWhiteSpace(pFound))
                    {
                        var history = ReadProgressStore.Instance.GetUnifiedHistoryItems();
                        pFound = history.FirstOrDefault(h => h.HasLocalPath && !string.IsNullOrWhiteSpace(h.Path) && (File.Exists(h.Path) || Directory.Exists(h.Path)))?.Path;
                    }
                }

                return pFound;
            });

            if (string.IsNullOrWhiteSpace(latestPath))
            {
                var comic = AllComics.OrderByDescending(c => c.LastReadOrder).FirstOrDefault(c => c.LastReadOrder > 0)
                            ?? AllComics.FirstOrDefault();
                if (comic != null && !string.IsNullOrWhiteSpace(comic.RootFolderPath))
                {
                    latestPath = comic.RootFolderPath;
                }
            }

            if (!string.IsNullOrWhiteSpace(latestPath))
            {
                _cachedLatestReadComicPath = latestPath;
                _cachedLatestReadComicPathTick = Environment.TickCount64;
                await OpenPathToReadInternalAsync(latestPath);
            }
            else
            {
                StatusMessage = "ℹ️ Chưa có truyện đọc gần đây.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Lỗi mở truyện gần đây: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task OpenPathToReadAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        await OpenPathToReadInternalAsync(path);
    }

    private async Task OpenPathToReadInternalAsync(string path, int targetPageIndex = -1, string? preferredChapterTitle = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (LibraryScannerService.IsVideoFile(path))
        {
            await PlayInlineVideoAsync(path);
            return;
        }
        _directoryThumbnailCts?.Cancel();

        // Dọn dẹp và ẩn Reader cũ nếu đang mở để tránh chớp giật hoặc hiển thị lại truyện cũ trong lúc load truyện mới
        if (InlineReaderVm != null)
        {
            try { InlineReaderVm.Cleanup(); } catch { }
            InlineReaderVm = null;
            IsInlineReaderVisible = false;
        }

        try
        {
            string actualComicPath = path;

            var quickComic = await Task.Run(() => _scanner.CreateQuickComicFromPath(actualComicPath));
            if ((quickComic == null || quickComic.Chapters.Count == 0) && OperatingSystem.IsAndroid() && actualComicPath.Contains("/storage/"))
            {
                try { LibraryScannerService.AndroidGetExternalStoragePaths?.Invoke(); } catch { }
                await Task.Delay(150);
                quickComic = await Task.Run(() => _scanner.CreateQuickComicFromPath(actualComicPath));
            }

            if (quickComic != null && quickComic.Chapters.Count > 0)
            {
                ReadProgressStore.Instance.RegisterReadComic(path, touchTimestamp: true);
                if (!string.Equals(path, quickComic.RootFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    ReadProgressStore.Instance.RegisterReadComic(quickComic.RootFolderPath, touchTimestamp: true);
                }
                ReadProgressStore.Instance.RegisterLocalComicPath(quickComic.Title, quickComic.RootFolderPath);
                if (File.Exists(path))
                {
                    ReadProgressStore.Instance.RegisterLocalComicPath(Path.GetFileName(path), path);
                    ReadProgressStore.Instance.RegisterLocalComicPath(Path.GetFileNameWithoutExtension(path), path);
                }
                ReadProgressStore.Instance.FlushImmediately();
                ReadProgressStore.Instance.SaveHistoryToDisk();

                LibraryChapterItem? targetChap = null;

                // 1. Ưu tiên 1: Tìm theo preferredChapterTitle nếu được truyền từ History
                if (!string.IsNullOrWhiteSpace(preferredChapterTitle))
                {
                    string normPref = ReadProgressStore.NormalizeChapterName(preferredChapterTitle);
                    targetChap = quickComic.Chapters.FirstOrDefault(c =>
                        string.Equals(ReadProgressStore.NormalizeChapterName(c.Title), normPref, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(c.Title, preferredChapterTitle, StringComparison.OrdinalIgnoreCase) ||
                        c.Title.Contains(preferredChapterTitle, StringComparison.OrdinalIgnoreCase));
                }

                // 2. Ưu tiên 2: Khôi phục chính xác chương đang xem gần nhất (Best Resume Chapter) nếu không chỉ định ảnh lẻ cụ thể
                if (targetChap == null && targetPageIndex < 0)
                {
                    targetChap = quickComic.GetBestResumeChapter();
                }

                // 3. Ưu tiên 3: Nếu mở lần đầu chưa từng đọc, hoặc người dùng chỉ định click file ảnh cụ thể trong folder
                if (targetChap == null)
                {
                    string chDir = Directory.Exists(path) ? path : (Path.GetDirectoryName(path) ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(chDir))
                    {
                        targetChap = quickComic.Chapters.FirstOrDefault(c =>
                            string.Equals(c.LocalPath.TrimEnd('\\', '/'), chDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(c.Title, Path.GetFileName(chDir), StringComparison.OrdinalIgnoreCase));
                    }
                }

                // 4. Fallback cuối cùng: Chương đầu tiên
                targetChap ??= quickComic.GetBestResumeChapter() ?? quickComic.Chapters[0];

                // Xác định chính xác vị trí trang cần mở (0-based)
                int pageToOpen0Based = -1;
                if (targetPageIndex >= 0)
                {
                    pageToOpen0Based = targetPageIndex;
                }
                else
                {
                    int savedPage1Based = targetChap.LastReadPage;
                    if (savedPage1Based <= 0)
                    {
                        savedPage1Based = ReadProgressStore.Instance.GetLastReadPage(targetChap.EffectiveProgressKey);
                    }
                    if (savedPage1Based <= 0 && !string.IsNullOrWhiteSpace(targetChap.LocalPath))
                    {
                        savedPage1Based = ReadProgressStore.Instance.GetLastReadPage(targetChap.LocalPath);
                    }
                    if (savedPage1Based <= 0 && !string.IsNullOrWhiteSpace(quickComic.RootFolderPath))
                    {
                        var resumeEntry = ReadProgressStore.Instance.FindResumeEntryForComic(quickComic.Title, quickComic.RootFolderPath);
                        if (resumeEntry != null && resumeEntry.LastReadPage > 0)
                        {
                            savedPage1Based = resumeEntry.LastReadPage;
                        }
                    }

                    if (savedPage1Based > 0)
                    {
                        pageToOpen0Based = Math.Max(0, savedPage1Based - 1);
                    }
                }

                if (pageToOpen0Based >= 0)
                {
                    targetChap.LastReadPage = pageToOpen0Based + 1;
                    ReadProgressStore.Instance.SaveProgress(targetChap.EffectiveProgressKey, pageToOpen0Based);
                }

                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    await OpenChapterInternalAsync(quickComic, targetChap, forceSeparateWindow: false, initialPageIndex: pageToOpen0Based);
                    _ = LoadHistoryItemsAsync();
                    LoadStorageItems();
                });
            }
            else
            {
                StatusMessage = $"⚠️ Không tìm thấy ảnh hoặc chương trong: {path}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Không thể mở đọc: {ex.Message}";
        }
    }

    private static TopLevel? GetTopLevel()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null)
        {
            return desktop.MainWindow;
        }
        if (MainView.Instance != null)
        {
            return TopLevel.GetTopLevel(MainView.Instance);
        }
        return null;
    }

    // =========================================================================
    // MODAL QUẢN LÝ BỘ NHỚ ĐỆM (CACHE DATA) CHUẨN COMIC SCREEN
    // =========================================================================
    [ObservableProperty]
    private bool _isCacheDataModalOpen = false;

    [ObservableProperty]
    private string _thumbnailStorageSummaryText = "Thumbnails 0 B / 1.0 GB";

    [ObservableProperty]
    private string _archiveCacheSummaryText = "0 B";

    [ObservableProperty]
    private string _retentionPeriodSummaryText = "4 days";

    [ObservableProperty]
    private string _totalCacheSummaryText = "0 B";

    [ObservableProperty]
    private string _zipCacheStorageSummaryText = string.Empty;

    [ObservableProperty]
    private bool _isThumbnailQuotaDialogOpen = false;

    [ObservableProperty]
    private int _selectedThumbnailQuotaMb = 1000;

    [ObservableProperty]
    private bool _isZipQuotaDialogOpen = false;

    [ObservableProperty]
    private int _selectedZipQuotaMb = 1000;

    [ObservableProperty]
    private bool _isRetentionDialogOpen = false;

    [ObservableProperty]
    private int _selectedRetentionDays = 4;

    public void RefreshCacheSummary()
    {
        ThumbnailStorageSummaryText = ComicDiskCacheService.Instance.GetThumbnailsStorageSummaryText();
        ZipCacheStorageSummaryText = ComicDiskCacheService.Instance.GetZipCacheStorageSummaryText();
        ArchiveCacheSummaryText = ComicDiskCacheService.Instance.GetArchiveCacheSummaryText();
        RetentionPeriodSummaryText = ComicDiskCacheService.Instance.GetRetentionPeriodSummaryText();
        TotalCacheSummaryText = ComicDiskCacheService.FormatBytes(ComicDiskCacheService.Instance.GetTotalCacheSizeBytes());
        SelectedThumbnailQuotaMb = ComicDiskCacheService.Instance.ThumbnailQuotaMb;
        SelectedZipQuotaMb = ComicDiskCacheService.Instance.ZipCacheQuotaMb;
        SelectedRetentionDays = ComicDiskCacheService.Instance.RetentionDays;
    }

    [RelayCommand]
    public void OpenCacheDataModal()
    {
        RefreshCacheSummary();
        IsCacheDataModalOpen = true;
    }

    [RelayCommand]
    public void CloseCacheDataModal()
    {
        IsCacheDataModalOpen = false;
        IsThumbnailQuotaDialogOpen = false;
        IsZipQuotaDialogOpen = false;
        IsRetentionDialogOpen = false;
    }

    [RelayCommand]
    public void OpenZipQuotaDialog()
    {
        SelectedZipQuotaMb = ComicDiskCacheService.Instance.ZipCacheQuotaMb;
        IsZipQuotaDialogOpen = true;
    }

    [RelayCommand]
    public void CloseZipQuotaDialog()
    {
        IsZipQuotaDialogOpen = false;
    }

    [RelayCommand]
    public void SelectZipQuota(object? quotaObj)
    {
        if (quotaObj != null && int.TryParse(quotaObj.ToString(), out int mb))
        {
            SelectedZipQuotaMb = mb;
        }
    }

    [RelayCommand]
    public void ConfirmZipQuota()
    {
        ComicDiskCacheService.Instance.ZipCacheQuotaMb = SelectedZipQuotaMb;
        IsZipQuotaDialogOpen = false;
        RefreshCacheSummary();
        StatusMessage = $"✓ Đã lưu dung lượng zip cache: {SelectedZipQuotaMb} MB";
    }

    [RelayCommand]
    public void OpenThumbnailQuotaDialog()
    {
        SelectedThumbnailQuotaMb = ComicDiskCacheService.Instance.ThumbnailQuotaMb;
        IsThumbnailQuotaDialogOpen = true;
    }

    [RelayCommand]
    public void CloseThumbnailQuotaDialog()
    {
        IsThumbnailQuotaDialogOpen = false;
    }

    [RelayCommand]
    public void SelectThumbnailQuota(object? quotaObj)
    {
        if (quotaObj != null && int.TryParse(quotaObj.ToString(), out int mb))
        {
            SelectedThumbnailQuotaMb = mb;
        }
    }

    [RelayCommand]
    public void ConfirmThumbnailQuota()
    {
        ComicDiskCacheService.Instance.ThumbnailQuotaMb = SelectedThumbnailQuotaMb;
        IsThumbnailQuotaDialogOpen = false;
        RefreshCacheSummary();
        StatusMessage = $"✓ Đã lưu hạn mức bộ nhớ ảnh bìa: {SelectedThumbnailQuotaMb} MB";
    }

    [RelayCommand]
    public void OpenRetentionDialog()
    {
        SelectedRetentionDays = ComicDiskCacheService.Instance.RetentionDays;
        IsRetentionDialogOpen = true;
    }

    [RelayCommand]
    public void CloseRetentionDialog()
    {
        IsRetentionDialogOpen = false;
    }

    [RelayCommand]
    public void SelectRetentionDays(object? daysObj)
    {
        if (daysObj != null && int.TryParse(daysObj.ToString(), out int days))
        {
            SelectedRetentionDays = days;
        }
    }

    [RelayCommand]
    public void ConfirmRetentionDays()
    {
        ComicDiskCacheService.Instance.RetentionDays = SelectedRetentionDays;
        IsRetentionDialogOpen = false;
        RefreshCacheSummary();
        string text = SelectedRetentionDays <= 0 ? "Vĩnh viễn (Không bao giờ xóa)" : $"{SelectedRetentionDays} ngày";
        StatusMessage = $"✓ Đã lưu thời hạn lưu trữ tệp nén: {text}";
    }

    [RelayCommand]
    public void ClearThumbnails()
    {
        ComicDiskCacheService.Instance.ClearThumbnails();
        RefreshCacheSummary();
        StatusMessage = "✓ Đã dọn dẹp sạch bộ nhớ đệm ảnh bìa (Thumbnails)";
    }

    [RelayCommand]
    public void ClearArchiveCache()
    {
        ComicDiskCacheService.Instance.ClearArchiveCache();
        RefreshCacheSummary();
        StatusMessage = "✓ Đã dọn dẹp bộ nhớ đệm tệp nén & tài liệu (.zip, .cbz, .rar, .cbr, .pdf, .mobi)";
    }

    [RelayCommand]
    public void ClearResumeCache()
    {
        ComicDiskCacheService.Instance.ClearResumeCache();
        RefreshCacheSummary();
        StatusMessage = "✓ Đã xóa dữ liệu vị trí trang đang đọc dở (Resume cache)";
    }

    [RelayCommand]
    public void ClearBookmarks()
    {
        ComicDiskCacheService.Instance.ClearBookmarks();
        RefreshCacheSummary();
        LoadBookmarkGroups();
        LoadVideoBookmarkGroups();
        StatusMessage = "✓ Đã xóa toàn bộ dấu trang (Bookmarks)";
    }

    [RelayCommand]
    public void ClearHistory()
    {
        ClearAllHistory();
        ComicDiskCacheService.Instance.ClearHistory();
        RefreshCacheSummary();
        StatusMessage = "✓ Đã xóa toàn bộ lịch sử đọc truyện (History)";
    }

    [RelayCommand]
    public void ClearAllCache()
    {
        ComicDiskCacheService.Instance.ClearAllCache();
        RefreshCacheSummary();
        LoadBookmarkGroups();
        LoadVideoBookmarkGroups();
        _ = LoadHistoryItemsAsync();
        StatusMessage = "✓ Đã dọn dẹp toàn bộ 100% bộ nhớ đệm và dữ liệu đọc";
    }
}

