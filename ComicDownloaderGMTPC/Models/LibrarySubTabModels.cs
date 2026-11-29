using System;
using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ComicDownloaderGMTPC.Models;

public enum StorageItemType
{
    Recent,
    Device,
    SDCard,
    PinnedFolder
}

public partial class StorageItemModel : ObservableObject
{
    public StorageItemType Type { get; set; } = StorageItemType.Device;

    public string Title { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string Subtitle => Path;

    public string IconText { get; set; } = "📁";

    public string IconColor { get; set; } = "#38BDF8";

    public bool IsPinned => Type == StorageItemType.PinnedFolder;
}

public partial class DirectoryItemModel : ObservableObject
{
    public bool IsFolder { get; set; }

    public bool IsImageFile { get; set; }

    public bool IsVideoFile { get; set; }

    public bool CanReadDirectly { get; set; }

    public string Name { get; set; } = string.Empty;

    public string FullPath { get; set; } = string.Empty;

    public string ItemCountOrSize { get; set; } = string.Empty;

    public string VideoDurationText { get; set; } = string.Empty;

    public long VideoDurationMs { get; set; }

    public string VideoBadge => "▶ " + (string.IsNullOrWhiteSpace(Extension) ? "VIDEO" : Extension.TrimStart('.').ToUpperInvariant());

    public string IconText { get; set; } = "📁";

    public string IconColor { get; set; } = "#A78BFA";

    public string Extension { get; set; } = string.Empty;

    public DateTime LastModified { get; set; }

    public long FileSizeBytes { get; set; }

    public int ImageIndexInFolder { get; set; }

    public bool HasItemCountOrSize => !string.IsNullOrWhiteSpace(ItemCountOrSize);

    public bool ShowDirectReadButton => CanReadDirectly && IsFolder && !IsImageFile && !IsVideoFile;

    public bool IsNormalFolder => IsFolder && !ShowDirectReadButton;

    public bool IsArchiveOrPdfFile => !IsFolder && !IsImageFile && !IsVideoFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover))]
    private Bitmap? _cover;

    public bool HasCover => Cover != null;

    public string LastModifiedDateText => LastModified != DateTime.MinValue ? LastModified.ToString("yyyy-MM-dd") : string.Empty;

    public string FileSizeText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReadingProgress))]
    private string _readingProgressText = string.Empty;

    public bool HasReadingProgress => !string.IsNullOrWhiteSpace(ReadingProgressText);

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ItemBackground))]
    [NotifyPropertyChangedFor(nameof(ItemBorderBrush))]
    private bool _isSelected;

    public IBrush ItemBackground => IsSelected
        ? new SolidColorBrush(Color.Parse("#1E3A8A")) // Xanh dương đậm chuẩn chọn Windows Explorer
        : new SolidColorBrush(Color.Parse("#131C31"));

    public IBrush ItemBorderBrush => IsSelected
        ? new SolidColorBrush(Color.Parse("#38BDF8"))
        : new SolidColorBrush(Color.Parse("#1E293B"));
}

public partial class HistoryItemModel : ObservableObject
{
    public string Path { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string ChapterOrSubTitle { get; set; } = string.Empty;

    public bool HasChapterOrSubTitle => !string.IsNullOrWhiteSpace(ChapterOrSubTitle);

    public string FileSizeText { get; set; } = string.Empty;

    public string LastReadDateText { get; set; } = string.Empty;

    public int CurrentPage { get; set; }

    public int TotalPages { get; set; }

    public string ProgressText { get; set; } = string.Empty;

    public double ProgressPercent { get; set; }

    public string ProgressBarColor { get; set; } = "#E91E63"; // Hồng rực chuẩn ComicScreen

    [ObservableProperty]
    private Bitmap? _cover;

    public bool IsVideoHistory { get; set; } = false;

    public string VideoDurationText { get; set; } = string.Empty;

    public long VideoCurrentPlaybackMs { get; set; } = 0;

    public bool IsCloudSynced { get; set; }

    public string CloudDeviceName { get; set; } = string.Empty;

    public bool HasLocalPath => !string.IsNullOrWhiteSpace(Path) && (System.IO.File.Exists(Path) || System.IO.Directory.Exists(Path));
}

public partial class BookmarkGroupModel : ObservableObject
{
    public string ComicTitle { get; set; } = string.Empty;

    public string ComicRootPath { get; set; } = string.Empty;

    public ObservableCollection<BookmarkItemDisplayModel> Bookmarks { get; set; } = new();
}

public partial class BookmarkItemDisplayModel : ObservableObject
{
    public ReaderBookmarkItem Bookmark { get; set; } = new();

    public string ChapterTitle { get; set; } = string.Empty;

    public string PageProgressText { get; set; } = string.Empty;

    public string PercentText { get; set; } = string.Empty;

    public string DateText { get; set; } = string.Empty;

    public string Memo { get; set; } = string.Empty;

    public bool HasMemo => !string.IsNullOrWhiteSpace(Memo);
}

public partial class VideoBookmarkGroupModel : ObservableObject
{
    public string VideoTitle { get; set; } = string.Empty;

    public string VideoPath { get; set; } = string.Empty;

    public ObservableCollection<VideoBookmarkItemDisplayModel> Bookmarks { get; set; } = new();

    public int TotalBookmarks => Bookmarks.Count;
}

public partial class VideoBookmarkItemDisplayModel : ObservableObject
{
    public VideoBookmarkItem Bookmark { get; set; } = new();

    public string VideoTitle { get; set; } = string.Empty;

    public string VideoPath { get; set; } = string.Empty;

    public string FormattedTimeWithMs { get; set; } = string.Empty;

    public string TimeProgressText { get; set; } = string.Empty;

    public string PercentText { get; set; } = string.Empty;

    public string DateText { get; set; } = string.Empty;

    public string Memo { get; set; } = string.Empty;

    public bool HasMemo => !string.IsNullOrWhiteSpace(Memo);
}

public partial class VideoHistoryItemModel : ObservableObject
{
    public string FilePath { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public long LastPositionMs { get; set; }

    public long DurationMs { get; set; }

    public DateTime LastWatchedUtc { get; set; } = DateTime.UtcNow;

    public string LastWatchedDateText => LastWatchedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public double ProgressPercent => DurationMs > 0 ? Math.Clamp((double)LastPositionMs / DurationMs * 100.0, 0.0, 100.0) : 0.0;

    public string ProgressText
    {
        get
        {
            string pos = Services.VideoMetadataParser.FormatDuration(LastPositionMs);
            string dur = Services.VideoMetadataParser.FormatDuration(DurationMs);
            return $"{pos} / {dur} ({(int)ProgressPercent}%)";
        }
    }

    [ObservableProperty]
    private Bitmap? _poster;

    public bool HasLocalPath => !string.IsNullOrWhiteSpace(FilePath) && System.IO.File.Exists(FilePath);
}


