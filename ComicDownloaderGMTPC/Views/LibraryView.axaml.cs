using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ComicDownloaderGMTPC.Models;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.ViewModels;

namespace ComicDownloaderGMTPC.Views;

public partial class LibraryView : UserControl
{
    private bool _hasScannedOnce;

    // Quản lý cử chỉ DirectoryItem
    private Point _dirPointerStartPos;
    private long _dirPointerPressedTick;
    private bool _dirIsLongPressTriggered;
    private bool _dirIsSwipeOrScroll;

    // Quản lý cử chỉ HistoryItem
    private Point _historyPointerStartPos;
    private long _historyPointerPressedTick;
    private bool _historyIsLongPressTriggered;
    private bool _historyIsSwipeOrScroll;

    private const double TouchSlopThreshold = 12.0; // Vượt quá 12px được xác định chắc chắn là cử chỉ vuốt/cuộn

    public LibraryView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnLibraryAttachedToVisualTree;
        SizeChanged += OnLibrarySizeChanged;
    }

    private void OnLibrarySizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is LibraryViewModel vm)
        {
            vm.IsCompactWidth = e.NewSize.Width < 780;
        }
    }

    private void OnLibraryAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is LibraryViewModel vm)
        {
            if (Bounds.Width > 0)
            {
                vm.IsCompactWidth = Bounds.Width < 780;
            }
            if (!_hasScannedOnce && vm.AllComics.Count == 0 && !vm.IsScanning)
            {
                _hasScannedOnce = true;
                _ = vm.ScanLibraryAsync();
            }
        }
    }

    // --- DirectoryItem Gestures ---
    private void OnDirectoryItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dirPointerStartPos = e.GetPosition(this);
        _dirPointerPressedTick = Environment.TickCount64;
        _dirIsLongPressTriggered = false;
        _dirIsSwipeOrScroll = false;
    }

    private void OnDirectoryItemPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dirIsSwipeOrScroll) return;
        var cur = e.GetPosition(this);
        double dx = cur.X - _dirPointerStartPos.X;
        double dy = cur.Y - _dirPointerStartPos.Y;
        if (Math.Sqrt(dx * dx + dy * dy) > TouchSlopThreshold)
        {
            _dirIsSwipeOrScroll = true;
        }
    }

    private void OnDirectoryItemPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        long elapsed = Environment.TickCount64 - _dirPointerPressedTick;
        if (elapsed >= 400)
        {
            _dirIsLongPressTriggered = true;
        }
    }

    private void OnDirectoryItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Border border) return;

        // Nếu bấm vào các Button con (ví dụ nút menu ⋮), không tự động mở thư mục/file
        if (e.Source is Button || (e.Source as Visual)?.FindAncestorOfType<Button>() != null) return;

        if (_dirIsSwipeOrScroll || _dirIsLongPressTriggered || (border.ContextMenu != null && border.ContextMenu.IsOpen))
        {
            _dirIsLongPressTriggered = false;
            _dirIsSwipeOrScroll = false;
            e.Handled = true;
            return;
        }

        if (border.DataContext is DirectoryItemModel item && DataContext is LibraryViewModel vm)
        {
            _ = vm.SelectDirectoryItemAsync(item);
        }
    }

    private void OnDirectoryItemMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Visual visual)
        {
            var border = visual.FindAncestorOfType<Border>();
            if (border?.ContextMenu != null)
            {
                border.ContextMenu.Open(border);
                e.Handled = true;
            }
        }
    }

    // --- HistoryItem Gestures: Single Click/Tap để mở truyện trên Windows, Android, Linux & Swipe Guard ---
    private void OnHistoryItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _historyPointerStartPos = e.GetPosition(this);
        _historyPointerPressedTick = Environment.TickCount64;
        _historyIsLongPressTriggered = false;
        _historyIsSwipeOrScroll = false;
    }

    private void OnHistoryItemPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_historyIsSwipeOrScroll) return;
        var cur = e.GetPosition(this);
        double dx = cur.X - _historyPointerStartPos.X;
        double dy = cur.Y - _historyPointerStartPos.Y;
        if (Math.Sqrt(dx * dx + dy * dy) > TouchSlopThreshold)
        {
            _historyIsSwipeOrScroll = true;
        }
    }

    private void OnHistoryItemPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        long elapsed = Environment.TickCount64 - _historyPointerPressedTick;
        if (elapsed >= 400)
        {
            _historyIsLongPressTriggered = true;
        }
    }

    private void OnHistoryItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Border border) return;

        // Nếu người dùng bấm vào các nút điều khiển con (ví dụ nút ▶ Đọc hoặc nút ⋮ menu), để nút đó tự xử lý
        if (e.Source is Button || (e.Source as Visual)?.FindAncestorOfType<Button>() != null) return;

        // Trên Android: Nếu ngón tay vuốt/lướt danh sách (cuộn) hoặc nhấn giữ ContextMenu -> Tuyệt đối không mở truyện!
        if (_historyIsSwipeOrScroll || _historyIsLongPressTriggered || (border.ContextMenu != null && border.ContextMenu.IsOpen))
        {
            _historyIsLongPressTriggered = false;
            _historyIsSwipeOrScroll = false;
            e.Handled = true;
            return;
        }

        // Single Click (Windows, Linux) / Single Tap (Android) vào truyện -> Mở truyện đọc ngay!
        if (border.DataContext is HistoryItemModel item && DataContext is LibraryViewModel vm)
        {
            _ = vm.OpenHistoryItemAsync(item);
        }
    }

    // ==========================================
    // CỬ CHỈ VÀ ĐIỀU KHIỂN VIDEO PLAYER NỘI TUYẾN
    // ==========================================

    private bool _isLibVideoSwiping = false;
    private bool _isLibVideoSwipeThresholdReached = false;
    private bool _justFinishedLibVideoSwipe = false;
    private Point _libVideoSwipeStartPoint;
    private enum LibVideoSwipeType { None, Brightness, Volume, Seek }
    private LibVideoSwipeType _libVideoSwipeType = LibVideoSwipeType.None;
    private double _libVideoSwipeInitialBrightness = 100.0;
    private double _libVideoSwipeInitialVolume = 80.0;
    private long _libVideoSwipeInitialMs = 0;
    private long _libVideoSwipeTargetMs = 0;
    private System.Threading.CancellationTokenSource? _libVideoTapDebounceCts;

    private void OnLibraryVideoPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm || !vm.IsInlineVideoPlayerVisible) return;
        if (sender is not Border container) return;

        var point = e.GetCurrentPoint(container);
        if (point.Properties.IsLeftButtonPressed)
        {
            _libVideoSwipeStartPoint = point.Position;
            _isLibVideoSwiping = true;
            _isLibVideoSwipeThresholdReached = false;
            _libVideoSwipeType = LibVideoSwipeType.None;
            _libVideoSwipeInitialBrightness = vm.VideoBrightness;
            _libVideoSwipeInitialVolume = vm.VideoVolume;
            _libVideoSwipeInitialMs = vm.VideoCurrentPlaybackMs;
            _libVideoSwipeTargetMs = _libVideoSwipeInitialMs;
        }
    }

    private void OnLibraryVideoPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is LibraryViewModel vmGeneral)
        {
            if (!vmGeneral.IsVideoControlsVisible)
            {
                vmGeneral.IsVideoControlsVisible = true;
            }
            vmGeneral.ResetVideoAutoHideTimer();
        }

        if (!_isLibVideoSwiping || DataContext is not LibraryViewModel vm || !vm.IsInlineVideoPlayerVisible) return;
        if (sender is not Border container) return;

        var curPos = e.GetPosition(container);
        double dx = curPos.X - _libVideoSwipeStartPoint.X;
        double dy = curPos.Y - _libVideoSwipeStartPoint.Y;
        double absX = Math.Abs(dx);
        double absY = Math.Abs(dy);

        double width = container.Bounds.Width;
        double height = container.Bounds.Height;
        if (width <= 10 || height <= 10) return;

        const double THRESHOLD = 14.0;

        if (!_isLibVideoSwipeThresholdReached)
        {
            if (absX < THRESHOLD && absY < THRESHOLD) return;

            _isLibVideoSwipeThresholdReached = true;
            if (absY > absX)
            {
                // Vuốt dọc: Nửa trái = Độ sáng, Nửa phải = Âm lượng
                if (_libVideoSwipeStartPoint.X < width * 0.5)
                {
                    _libVideoSwipeType = LibVideoSwipeType.Brightness;
                }
                else
                {
                    _libVideoSwipeType = LibVideoSwipeType.Volume;
                }
            }
            else
            {
                // Vuốt ngang: Tua tới / lùi video
                if (vm.VideoDurationMs > 0)
                {
                    _libVideoSwipeType = LibVideoSwipeType.Seek;
                }
                else
                {
                    _libVideoSwipeType = LibVideoSwipeType.None;
                }
            }
        }

        if (_libVideoSwipeType == LibVideoSwipeType.Brightness)
        {
            double deltaPct = -dy / (height * 0.65) * 100.0;
            double newBrightness = Math.Clamp(_libVideoSwipeInitialBrightness + deltaPct, 10.0, 100.0);
            vm.VideoBrightness = newBrightness;
            vm.ShowVideoGestureHud("☀️", $"{Math.Round(newBrightness)}%", (newBrightness - 10.0) / 90.0);
            e.Handled = true;
        }
        else if (_libVideoSwipeType == LibVideoSwipeType.Volume)
        {
            double deltaPct = -dy / (height * 0.65) * 100.0;
            double newVolume = Math.Clamp(_libVideoSwipeInitialVolume + deltaPct, 0.0, 100.0);
            vm.SetVideoVolume(newVolume);
            string icon = newVolume <= 0 ? "🔇" : (newVolume > 50 ? "🔊" : "🔉");
            vm.ShowVideoGestureHud(icon, $"{Math.Round(newVolume)}%", newVolume / 100.0);
            e.Handled = true;
        }
        else if (_libVideoSwipeType == LibVideoSwipeType.Seek)
        {
            double seekFactor = Math.Max(45.0, Math.Min(300.0, vm.VideoDurationMs / 1000.0 * 0.25));
            double deltaSec = (dx / (width * 0.75)) * seekFactor;
            long targetMs = Math.Clamp(_libVideoSwipeInitialMs + (long)(deltaSec * 1000.0), 0, vm.VideoDurationMs);
            _libVideoSwipeTargetMs = targetMs;

            string icon = deltaSec >= 0 ? "⏩" : "⏪";
            string sign = deltaSec >= 0 ? "+" : "";
            string timeText = $"{VideoMetadataParser.FormatDuration(targetMs)} ({sign}{(int)deltaSec}s)";
            vm.ShowVideoGestureHud(icon, timeText, (double)targetMs / Math.Max(1, vm.VideoDurationMs));
            e.Handled = true;
        }
    }

    private void OnLibraryVideoPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isLibVideoSwiping) return;
        bool wasThresholdReached = _isLibVideoSwipeThresholdReached;
        var swipeType = _libVideoSwipeType;
        long targetMs = _libVideoSwipeTargetMs;

        _isLibVideoSwiping = false;
        _isLibVideoSwipeThresholdReached = false;
        _libVideoSwipeType = LibVideoSwipeType.None;

        if (DataContext is not LibraryViewModel vm || !vm.IsInlineVideoPlayerVisible) return;

        if (wasThresholdReached)
        {
            _justFinishedLibVideoSwipe = true;
            if (swipeType == LibVideoSwipeType.Seek)
            {
                vm.SeekVideoToMs(targetMs);
            }
            e.Handled = true;
        }
    }

    private void OnLibraryVideoPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isLibVideoSwiping = false;
        _isLibVideoSwipeThresholdReached = false;
        _libVideoSwipeType = LibVideoSwipeType.None;
        _justFinishedLibVideoSwipe = false;
    }

    private void OnLibraryVideoPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is LibraryViewModel vm && vm.IsInlineVideoPlayerVisible)
        {
            double delta = e.Delta.Y > 0 ? 5.0 : -5.0;
            double newVol = Math.Clamp(vm.VideoVolume + delta, 0.0, 100.0);
            vm.SetVideoVolume(newVol);
            string icon = newVol <= 0 ? "🔇" : (newVol > 50 ? "🔊" : "🔉");
            vm.ShowVideoGestureHud(icon, $"{Math.Round(newVol)}%", newVol / 100.0);
            e.Handled = true;
        }
    }

    private void OnLibraryVideoTapped(object? sender, TappedEventArgs e)
    {
        if (_justFinishedLibVideoSwipe)
        {
            _justFinishedLibVideoSwipe = false;
            return;
        }

        if (DataContext is LibraryViewModel vm && vm.IsInlineVideoPlayerVisible)
        {
            // Debounce 240ms để Double Click / Tap Play/Pause không toggle công cụ
            _libVideoTapDebounceCts?.Cancel();
            _libVideoTapDebounceCts = new System.Threading.CancellationTokenSource();
            var ct = _libVideoTapDebounceCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(240, ct);
                    if (!ct.IsCancellationRequested)
                    {
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        {
                            if (!ct.IsCancellationRequested && DataContext is LibraryViewModel currentVm && currentVm.IsInlineVideoPlayerVisible)
                            {
                                currentVm.ToggleVideoControlsOverlay();
                            }
                        });
                    }
                }
                catch { }
            });

            e.Handled = true;
        }
    }

    private void OnLibraryVideoDoubleTapped(object? sender, TappedEventArgs e)
    {
        _libVideoTapDebounceCts?.Cancel();
        _justFinishedLibVideoSwipe = false;

        if (DataContext is LibraryViewModel vm && vm.IsInlineVideoPlayerVisible)
        {
            // Bỏ qua nếu video vừa mới mở dưới 600ms để tránh việc click đúp mở từ danh sách thư viện làm pause video ngay lập tức!
            if (Environment.TickCount64 - vm.LastVideoOpenedTick < 600)
            {
                e.Handled = true;
                return;
            }

            vm.ToggleVideoPlayPauseCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnLibraryVideoSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel vm)
        {
            long durMs = vm.VideoDurationMs > 0 ? vm.VideoDurationMs : Services.SharedVideoPlaybackEngine.Instance.DurationMs;
            if (durMs <= 0) return;

            e.Pointer.Capture(slider);
            vm.IsScrubbingDragging = true;
            var pos = e.GetPosition(slider);
            double pct = Math.Clamp(pos.X / Math.Max(1, slider.Bounds.Width), 0.0, 1.0);
            long targetMs = (long)(pct * durMs);
            vm.VideoSeekPosition = pct * 100.0;
            vm.ShowVideoGestureHud("⏩", VideoMetadataParser.FormatDuration(targetMs), pct);
            vm.ResetVideoAutoHideTimer();
            e.Handled = true;
        }
    }

    private void OnLibraryVideoSliderPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel vm && vm.IsScrubbingDragging)
        {
            long durMs = vm.VideoDurationMs > 0 ? vm.VideoDurationMs : Services.SharedVideoPlaybackEngine.Instance.DurationMs;
            if (durMs <= 0) return;

            var pos = e.GetPosition(slider);
            double pct = Math.Clamp(pos.X / Math.Max(1, slider.Bounds.Width), 0.0, 1.0);
            long targetMs = (long)(pct * durMs);
            vm.VideoSeekPosition = pct * 100.0;
            vm.ShowVideoGestureHud("⏩", VideoMetadataParser.FormatDuration(targetMs), pct);
            vm.ResetVideoAutoHideTimer();
            e.Handled = true;
        }
    }

    private void OnLibraryVideoSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel vm)
        {
            e.Pointer.Capture(null);
            long durMs = vm.VideoDurationMs > 0 ? vm.VideoDurationMs : Services.SharedVideoPlaybackEngine.Instance.DurationMs;
            if (durMs > 0)
            {
                var pos = e.GetPosition(slider);
                double pct = Math.Clamp(pos.X / Math.Max(1, slider.Bounds.Width), 0.0, 1.0);
                long targetMs = (long)(pct * durMs);
                vm.SeekVideoToMs(targetMs);
                vm.ShowVideoGestureHud("⏩", VideoMetadataParser.FormatDuration(targetMs), pct);
            }
            vm.IsScrubbingDragging = false;
            vm.ResetVideoAutoHideTimer();
            e.Handled = true;
        }
        else if (DataContext is LibraryViewModel vmFallback)
        {
            vmFallback.IsScrubbingDragging = false;
        }
    }

    private void OnLibraryVideoSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (DataContext is LibraryViewModel vm)
        {
            vm.IsScrubbingDragging = false;
            vm.ResetVideoAutoHideTimer();
        }
    }
}
