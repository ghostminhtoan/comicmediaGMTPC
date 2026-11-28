using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.ViewModels;

namespace ComicDownloaderGMTPC.Views;

public partial class VideoPlayerWindow : Window
{
    private LibraryViewModel? _subscribedVm;

    // Gesture swipe tracking
    private enum VideoSwipeType { None, Volume, Brightness, Seek }
    private bool _isSwiping = false;
    private bool _isSwipeThresholdReached = false;
    private VideoSwipeType _swipeType = VideoSwipeType.None;
    private Point _touchStartPos;
    private double _swipeInitialValue = 0.0;
    private long _swipeInitialMs = 0;
    private long _swipeTargetMs = 0;
    private bool _justFinishedSwipe = false;
    private System.Threading.CancellationTokenSource? _tapDebounceCts;
    private readonly long _windowOpenedTick = Environment.TickCount64;

    public VideoPlayerWindow()
    {
        InitializeComponent();

        Focusable = true;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);

        DataContextChanged += OnWindowDataContextChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    private void OnWindowDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }

        if (DataContext is LibraryViewModel vm)
        {
            _subscribedVm = vm;
            vm.PropertyChanged += OnVmPropertyChanged;
        }
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.IsVideoTrueFullScreen))
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (DataContext is LibraryViewModel vm)
                {
                    WindowState = vm.IsVideoTrueFullScreen ? WindowState.FullScreen : WindowState.Normal;
                }
            });
        }
        else if (e.PropertyName == nameof(LibraryViewModel.IsInlineVideoPlayerVisible))
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (DataContext is LibraryViewModel vm && !vm.IsInlineVideoPlayerVisible)
                {
                    Close();
                }
            });
        }
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try
        {
            SharedVideoPlaybackEngine.Instance.Stop();
            if (_subscribedVm != null)
            {
                _subscribedVm.CloseInlineVideoPlayerInternal();
            }
        }
        catch { }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        try
        {
            SharedVideoPlaybackEngine.Instance.Stop();
            if (_subscribedVm != null)
            {
                _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
                _subscribedVm.CloseInlineVideoPlayerInternal();
                _subscribedVm = null;
            }
        }
        catch { }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm) return;

        if (e.Key == Key.Space)
        {
            vm.ToggleVideoPlayPauseCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.M)
        {
            vm.ToggleVideoMuteCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Left)
        {
            vm.SeekVideoBackward5sCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Right)
        {
            vm.SeekVideoForward5sCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.F || e.Key == Key.F11)
        {
            vm.ToggleVideoTrueFullScreenCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (vm.IsVideoTrueFullScreen)
            {
                vm.ToggleVideoTrueFullScreenCommand.Execute(null);
            }
            else
            {
                Close();
            }
            e.Handled = true;
        }
    }

    // --- Pointer & Gestures ---

    private void OnVideoPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm) return;
        vm.ResetVideoAutoHideTimer();

        if (sender is Control control)
        {
            e.Pointer.Capture(control);
            _touchStartPos = e.GetPosition(control);
            _isSwiping = true;
            _isSwipeThresholdReached = false;
            _swipeType = VideoSwipeType.None;
            _justFinishedSwipe = false;
        }
    }

    private void OnVideoPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is LibraryViewModel vmGeneral)
        {
            if (!vmGeneral.IsVideoControlsVisible)
            {
                vmGeneral.IsVideoControlsVisible = true;
            }
            vmGeneral.ResetVideoAutoHideTimer();
        }

        if (!_isSwiping || sender is not Visual visual || DataContext is not LibraryViewModel vm) return;
        vm.ResetVideoAutoHideTimer();

        var currentPos = e.GetPosition(visual);
        double dx = currentPos.X - _touchStartPos.X;
        double dy = currentPos.Y - _touchStartPos.Y;
        double width = visual.Bounds.Width;
        double height = visual.Bounds.Height;
        if (width <= 0 || height <= 0) return;

        if (!_isSwipeThresholdReached)
        {
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 12.0) return;

            _isSwipeThresholdReached = true;
            if (Math.Abs(dx) > Math.Abs(dy))
            {
                _swipeType = VideoSwipeType.Seek;
                _swipeInitialMs = vm.VideoCurrentPlaybackMs;
                _swipeTargetMs = _swipeInitialMs;
            }
            else
            {
                if (_touchStartPos.X < width * 0.5)
                {
                    _swipeType = VideoSwipeType.Brightness;
                    _swipeInitialValue = vm.VideoBrightness;
                }
                else
                {
                    _swipeType = VideoSwipeType.Volume;
                    _swipeInitialValue = vm.VideoVolume;
                }
            }
        }

        if (_swipeType == VideoSwipeType.Brightness)
        {
            double deltaPct = -dy / (height * 0.7) * 100.0;
            double targetBrightness = Math.Clamp(_swipeInitialValue + deltaPct, 15.0, 100.0);
            vm.VideoBrightness = targetBrightness;
            vm.ShowVideoGestureHud("☀️", $"{(int)targetBrightness}%", targetBrightness / 100.0);
            e.Handled = true;
        }
        else if (_swipeType == VideoSwipeType.Volume)
        {
            double deltaPct = -dy / (height * 0.7) * 100.0;
            double targetVol = Math.Clamp(_swipeInitialValue + deltaPct, 0.0, 100.0);
            vm.SetVideoVolume(targetVol);
            string volIcon = targetVol <= 0 || vm.IsVideoMuted ? "🔇" : (targetVol > 50 ? "🔊" : "🔉");
            vm.ShowVideoGestureHud(volIcon, $"{(int)targetVol}%", targetVol / 100.0);
            e.Handled = true;
        }
        else if (_swipeType == VideoSwipeType.Seek)
        {
            double seekFactor = Math.Max(45.0, Math.Min(300.0, vm.VideoDurationMs / 1000.0 * 0.25));
            double deltaSec = (dx / (width * 0.75)) * seekFactor;
            long targetMs = Math.Clamp(_swipeInitialMs + (long)(deltaSec * 1000.0), 0, vm.VideoDurationMs);
            _swipeTargetMs = targetMs;

            string icon = deltaSec >= 0 ? "⏩" : "⏪";
            string sign = deltaSec >= 0 ? "+" : "";
            vm.ShowVideoGestureHud(icon, $"{sign}{deltaSec:0}s ({VideoMetadataParser.FormatDuration(targetMs)})", (double)targetMs / Math.Max(1, vm.VideoDurationMs));
            e.Handled = true;
        }
    }

    private void OnVideoPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Visual) e.Pointer.Capture(null);
        if (!_isSwiping) return;

        bool wasThresholdReached = _isSwipeThresholdReached;
        var swipeType = _swipeType;
        long targetMs = _swipeTargetMs;

        _isSwiping = false;
        _isSwipeThresholdReached = false;
        _swipeType = VideoSwipeType.None;

        if (DataContext is not LibraryViewModel vm) return;

        if (wasThresholdReached)
        {
            _justFinishedSwipe = true;
            if (swipeType == VideoSwipeType.Seek)
            {
                vm.SeekVideoToMs(targetMs);
            }
            e.Handled = true;
        }
    }

    private void OnVideoPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isSwiping = false;
        _isSwipeThresholdReached = false;
        _swipeType = VideoSwipeType.None;
        _justFinishedSwipe = false;
    }

    private void OnVideoPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm) return;
        vm.ResetVideoAutoHideTimer();

        double step = e.Delta.Y > 0 ? 5.0 : -5.0;
        double targetVol = Math.Clamp(vm.VideoVolume + step, 0.0, 100.0);
        vm.SetVideoVolume(targetVol);
        string volIcon = targetVol <= 0 || vm.IsVideoMuted ? "🔇" : (targetVol > 50 ? "🔊" : "🔉");
        vm.ShowVideoGestureHud(volIcon, $"{(int)targetVol}%", targetVol / 100.0);
        e.Handled = true;
    }

    private void OnVideoTapped(object? sender, TappedEventArgs e)
    {
        if (_justFinishedSwipe)
        {
            _justFinishedSwipe = false;
            return;
        }

        if (DataContext is LibraryViewModel vm)
        {
            _tapDebounceCts?.Cancel();
            _tapDebounceCts = new System.Threading.CancellationTokenSource();
            var ct = _tapDebounceCts.Token;

            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await System.Threading.Tasks.Task.Delay(240, ct);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            vm.ToggleVideoControlsOverlay();
                        }
                    });
                }
                catch { }
            });
            e.Handled = true;
        }
    }

    private void OnVideoDoubleTapped(object? sender, TappedEventArgs e)
    {
        _tapDebounceCts?.Cancel();
        _justFinishedSwipe = false;

        if (DataContext is LibraryViewModel vm)
        {
            // Bỏ qua nếu vừa mở video trong vòng 1000ms để tránh việc click đúp mở từ danh sách thư viện làm pause video ngay lập tức!
            if (Environment.TickCount64 - vm.LastVideoOpenedTick < 1000)
            {
                e.Handled = true;
                return;
            }

            vm.ToggleVideoPlayPauseCommand.Execute(null);
            e.Handled = true;
        }
    }

    // --- Slider Tua Video ---

    private void OnVideoSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel vm)
        {
            long durMs = vm.VideoDurationMs > 0 ? vm.VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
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

    private void OnVideoSliderPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel vm && vm.IsScrubbingDragging)
        {
            long durMs = vm.VideoDurationMs > 0 ? vm.VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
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

    private void OnVideoSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel vm)
        {
            e.Pointer.Capture(null);
            long durMs = vm.VideoDurationMs > 0 ? vm.VideoDurationMs : SharedVideoPlaybackEngine.Instance.DurationMs;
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

    private void OnVideoSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (DataContext is LibraryViewModel vm)
        {
            vm.IsScrubbingDragging = false;
            vm.ResetVideoAutoHideTimer();
        }
    }
}
