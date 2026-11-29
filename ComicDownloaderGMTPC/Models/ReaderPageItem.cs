using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using ComicDownloaderGMTPC.Services;

namespace ComicDownloaderGMTPC.Models;

public enum ImageFitMode
{
    FitWidth = 0,    // Khớp chiều ngang (Fit Width)
    FitHeight = 1,   // Khớp chiều dọc (Fit Height)
    FitScreen = 2,   // Khớp trọn vẹn màn hình (Fit Screen / Best Fit)
    StretchFull = 3, // Kéo giãn tràn màn hình (Stretch Full)
    Original = 4     // Kích thước gốc 1:1 (Original)
}

public enum PageSplitMode
{
    None = 0,
    LeftHalf = 1,
    RightHalf = 2
}

public partial class ReaderPageItem : ObservableObject
{
    public int Index { get; set; }

    public int DisplayPageNumber => Index + 1;

    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Đường dẫn file ảnh trên đĩa hoặc đường dẫn tới file nén .cbz/.zip/.pdf.
    /// </summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>
    /// Tên entry bên trong file .cbz/.zip/.rar/.cbr (rỗng nếu là file ảnh rời trên đĩa).
    /// </summary>
    public string ArchiveEntryFullName { get; set; } = string.Empty;

    public bool IsArchiveEntry => !string.IsNullOrEmpty(ArchiveEntryFullName);

    public bool IsRarEntry { get; set; }

    public bool IsPdfEntry { get; set; }

    public int PdfPageIndex { get; set; }

    public bool IsMobiEntry { get; set; }

    public int MobiPageIndex { get; set; }

    public long FileSizeBytes { get; set; }

    private int _aspectWidth = 900;
    private int _aspectHeight = 1350;

    public int AspectWidth => SplitMode != PageSplitMode.None ? Math.Max(32, _aspectWidth / 2) : _aspectWidth;
    public int AspectHeight => _aspectHeight;

    [ObservableProperty]
    private double _displayWidth = 900;

    [ObservableProperty]
    private double _displayHeight = 1350;

    [ObservableProperty]
    private Stretch _imageStretch = Stretch.Uniform;

    [ObservableProperty]
    private Thickness _pageMargin = new(0);

    private ImageFitMode _lastFitMode = ImageFitMode.FitWidth;
    private double _lastVw = 0;
    private double _lastVh = 0;
    private double _lastZoom = 1.0;

    public void RecalculateDimensions(ImageFitMode fitMode, double viewportWidth, double viewportHeight, double zoomLevel)
    {
        if (_lastFitMode == fitMode &&
            Math.Abs(_lastVw - viewportWidth) < 0.5 &&
            Math.Abs(_lastVh - viewportHeight) < 0.5 &&
            Math.Abs(_lastZoom - zoomLevel) < 0.001)
        {
            return;
        }

        _lastFitMode = fitMode;
        _lastVw = viewportWidth;
        _lastVh = viewportHeight;
        _lastZoom = zoomLevel;

        double effectiveZoom = Math.Max(0.2, zoomLevel);
        double vw = Math.Max(240, viewportWidth);
        double vh = Math.Max(240, viewportHeight);
        int aw = _aspectWidth > 0 ? _aspectWidth : 900;
        int ah = _aspectHeight > 0 ? _aspectHeight : 1350;

        double targetW = DisplayWidth;
        double targetH = DisplayHeight;
        Stretch targetStretch = ImageStretch;

        switch (fitMode)
        {
            case ImageFitMode.FitWidth:
                targetW = Math.Round(vw * effectiveZoom);
                targetH = Math.Max(1, Math.Round(targetW * ah / aw));
                targetStretch = Stretch.Uniform;
                break;

            case ImageFitMode.FitHeight:
                targetH = Math.Round(vh * effectiveZoom);
                targetW = Math.Max(1, Math.Round(targetH * aw / ah));
                targetStretch = Stretch.Uniform;
                break;

            case ImageFitMode.FitScreen:
                double scaleW = vw / aw;
                double scaleH = vh / ah;
                double scale = Math.Min(scaleW, scaleH) * effectiveZoom;
                targetW = Math.Round(aw * scale);
                targetH = Math.Round(ah * scale);
                targetStretch = Stretch.Uniform;
                break;

            case ImageFitMode.StretchFull:
                targetW = Math.Round(vw * effectiveZoom);
                targetH = Math.Round(vh * effectiveZoom);
                targetStretch = Stretch.Fill;
                break;

            case ImageFitMode.Original:
                targetW = Math.Round(aw * effectiveZoom);
                targetH = Math.Round(ah * effectiveZoom);
                targetStretch = Stretch.Uniform;
                break;
        }

        if (Math.Abs(DisplayWidth - targetW) > 0.5) DisplayWidth = targetW;
        if (Math.Abs(DisplayHeight - targetH) > 0.5) DisplayHeight = targetH;
        if (ImageStretch != targetStretch) ImageStretch = targetStretch;
    }

    public void SetKnownDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        bool changed = _aspectWidth != width || _aspectHeight != height;
        _aspectWidth = width;
        _aspectHeight = height;
        if (changed)
        {
            OnPropertyChanged(nameof(AspectWidth));
            OnPropertyChanged(nameof(AspectHeight));
            if (_lastVw > 0 && _lastVh > 0)
            {
                RecalculateDimensions(_lastFitMode, _lastVw, _lastVh, _lastZoom);
            }
        }
    }

    public void SetKnownDimensionsFast(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        _aspectWidth = width;
        _aspectHeight = height;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    private Bitmap? _image;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isLoaded;

    [ObservableProperty]
    private bool _isLoadFailed;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private PageSplitMode _splitMode = PageSplitMode.None;

    [ObservableProperty]
    private bool _isAnimated;

    public AnimatedPagePlayer? AnimationPlayer { get; set; }

    public void SetAnimationSpeed(double speed)
    {
        if (AnimationPlayer != null)
        {
            AnimationPlayer.Speed = speed;
        }
    }

    public bool HasImage => Image != null;

    /// <summary>
    /// Giải phóng toàn bộ bộ nhớ và dừng phát hoạt ảnh (nếu có) khi trang cuộn ra xa khỏi tầm nhìn.
    /// </summary>
    public void Unload()
    {
        try
        {
            AnimationPlayer?.Dispose();
        }
        catch { }
        AnimationPlayer = null;

        var old = Image;
        // Gỡ bỏ tham chiếu Bitmap trên UI thread để Image control ngắt binding an toàn.
        // Tuyệt đối KHÔNG tự ý gọi old.Dispose() trên Android/Skia vì GPU Render Thread có thể đang bind/vẽ texture (gây crash SIGSEGV).
        // Trên Windows: Trì hoãn Dispose() an toàn 300ms sau khi frame vẽ kết thúc để giải phóng ngay unmanaged memory của Skia.
        Image = null;
        IsLoaded = false;
        IsLoading = false;
        IsLoadFailed = false;
        ErrorMessage = null;

        if (old != null && !OperatingSystem.IsAndroid())
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(300);
                    old.Dispose();
                }
                catch { }
            });
        }
    }
}
