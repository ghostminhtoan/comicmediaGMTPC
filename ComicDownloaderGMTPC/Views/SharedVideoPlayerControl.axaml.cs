using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.ViewModels;

namespace ComicDownloaderGMTPC.Views;

/// <summary>
/// USERCONTROL TRÌNH PHÁT VIDEO DÙNG CHUNG CHUẨN MX PLAYER (Single Source of Truth cho Video UI)
/// Tự động xử lý cử chỉ: Swipe Seek / Volume Boost 200% / Brightness, Double Tap 10s, Long-Press 2x, Screen Lock, Aspect Ratio.
/// </summary>
public partial class SharedVideoPlayerControl : UserControl
{
    private enum VideoSwipeType { None, Volume, Brightness, Seek }
    private bool _isSwiping = false;
    private bool _isSwipeThresholdReached = false;
    private VideoSwipeType _swipeType = VideoSwipeType.None;
    private Point _touchStartPos;
    private double _swipeInitialValue = 0.0;
    private long _swipeInitialMs = 0;
    private long _swipeTargetMs = 0;
    private bool _justFinishedSwipe = false;
    private CancellationTokenSource? _tapDebounceCts;
    private CancellationTokenSource? _longPressCts;
    private bool _isLongPressTriggered = false;

    // Quản lý đa điểm chạm (Pinch to Zoom & Pan 2 ngón tay)
    private readonly System.Collections.Generic.Dictionary<int, Point> _activePointers = new();
    private double _lastPinchDistance = 0.0;
    private Point _lastPinchMidpoint;

    public SharedVideoPlayerControl()
    {
        InitializeComponent();
        Focusable = true;
        AddHandler(KeyDownEvent, OnControlKeyDown, RoutingStrategies.Tunnel);
    }

    private int _colorBrightness, _colorContrast, _colorSaturation, _colorHue;
    private int _savedBrightness, _savedContrast, _savedSaturation, _savedHue;
    private bool _colorControlsDisabled = false;

    private void OnControlKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not SharedVideoPlayerViewModel vm) return;
        if (vm.IsScreenLocked && e.Key != Key.Escape) return;

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl && e.Key == Key.O)
        {
            _ = OpenVideoFileFromPickerAsync(vm);
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.Delete)
        {
            if (vm.CurrentPlaylistIndex >= 0 && vm.CurrentPlaylistIndex < vm.Playlist.Count)
            {
                vm.RequestDeleteVideoFileCommand.Execute(vm.Playlist[vm.CurrentPlaylistIndex]);
            }
            e.Handled = true;
            return;
        }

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
        else if (e.Key == Key.F6)
        {
            vm.TogglePlaylistPopupCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.A && !ctrl)
        {
            SharedVideoPlaybackEngine.Instance.CycleMpvTrack("aid");
            vm.ShowVideoGestureHud("🔊", "Audio Track", 0.5, showProgress: false);
            e.Handled = true;
        }
        else if (e.Key == Key.L && !ctrl)
        {
            SharedVideoPlaybackEngine.Instance.CycleMpvTrack("sid");
            vm.ShowVideoGestureHud("💬", "Subtitle Track", 0.5, showProgress: false);
            e.Handled = true;
        }
        else if (e.Key == Key.PageUp)
        {
            if (vm.CurrentPlaylistIndex > 0)
            {
                _ = vm.PlayPlaylistItemAsync(vm.Playlist[vm.CurrentPlaylistIndex - 1]);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.PageDown)
        {
            if (vm.CurrentPlaylistIndex >= 0 && vm.CurrentPlaylistIndex + 1 < vm.Playlist.Count)
            {
                _ = vm.PlayPlaylistItemAsync(vm.Playlist[vm.CurrentPlaylistIndex + 1]);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Left || e.Key == Key.Right)
        {
            int seconds = (ctrl && shift) ? 30 : (ctrl ? 20 : 10);
            long deltaMs = (e.Key == Key.Right ? 1 : -1) * seconds * 1000L;
            SharedVideoPlaybackEngine.Instance.SeekRelativeMs(deltaMs);
            vm.ShowVideoGestureHud(e.Key == Key.Right ? "⏩" : "⏪", $"{(e.Key == Key.Right ? "+" : "-")}{seconds}s", 0.5, showProgress: false);
            e.Handled = true;
        }
        else if (e.Key == Key.F2)
        {
            _ = ShowRenameVideoDialogAsync(vm);
            e.Handled = true;
        }
        else if (e.Key == Key.G && !ctrl)
        {
            _ = ShowTimeJumpDialogAsync(vm);
            e.Handled = true;
        }
        else if (e.Key is Key.W or Key.E or Key.R or Key.T or Key.Y or Key.U or Key.I or Key.O && !ctrl)
        {
            _colorControlsDisabled = false;
            switch (e.Key)
            {
                case Key.W: _colorBrightness = Math.Clamp(_colorBrightness - 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("brightness", _colorBrightness); vm.ShowVideoGestureHud("☀️", $"Brightness: {_colorBrightness}", (_colorBrightness + 100) / 200.0); break;
                case Key.E: _colorBrightness = Math.Clamp(_colorBrightness + 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("brightness", _colorBrightness); vm.ShowVideoGestureHud("☀️", $"Brightness: {_colorBrightness}", (_colorBrightness + 100) / 200.0); break;
                case Key.R: _colorContrast = Math.Clamp(_colorContrast - 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("contrast", _colorContrast); vm.ShowVideoGestureHud("◐", $"Contrast: {_colorContrast}", (_colorContrast + 100) / 200.0); break;
                case Key.T: _colorContrast = Math.Clamp(_colorContrast + 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("contrast", _colorContrast); vm.ShowVideoGestureHud("◐", $"Contrast: {_colorContrast}", (_colorContrast + 100) / 200.0); break;
                case Key.Y: _colorSaturation = Math.Clamp(_colorSaturation - 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("saturation", _colorSaturation); vm.ShowVideoGestureHud("🎨", $"Saturation: {_colorSaturation}", (_colorSaturation + 100) / 200.0); break;
                case Key.U: _colorSaturation = Math.Clamp(_colorSaturation + 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("saturation", _colorSaturation); vm.ShowVideoGestureHud("🎨", $"Saturation: {_colorSaturation}", (_colorSaturation + 100) / 200.0); break;
                case Key.I: _colorHue = Math.Clamp(_colorHue - 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("hue", _colorHue); vm.ShowVideoGestureHud("🌈", $"Hue: {_colorHue}", (_colorHue + 100) / 200.0); break;
                case Key.O: _colorHue = Math.Clamp(_colorHue + 5, -100, 100); SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("hue", _colorHue); vm.ShowVideoGestureHud("🌈", $"Hue: {_colorHue}", (_colorHue + 100) / 200.0); break;
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Q && !ctrl)
        {
            if (!_colorControlsDisabled)
            {
                _savedBrightness = _colorBrightness; _savedContrast = _colorContrast; _savedSaturation = _colorSaturation; _savedHue = _colorHue;
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("brightness", 0);
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("contrast", 0);
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("saturation", 0);
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("hue", 0);
                _colorControlsDisabled = true;
                vm.ShowVideoGestureHud("🎨", "Color Controls: OFF", 0, showProgress: false);
            }
            else
            {
                _colorBrightness = _savedBrightness; _colorContrast = _savedContrast; _colorSaturation = _savedSaturation; _colorHue = _savedHue;
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("brightness", _colorBrightness);
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("contrast", _colorContrast);
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("saturation", _colorSaturation);
                SharedVideoPlaybackEngine.Instance.SetMpvColorProperty("hue", _colorHue);
                _colorControlsDisabled = false;
                vm.ShowVideoGestureHud("🎨", "Color Controls: ON", 1, showProgress: false);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.F || e.Key == Key.F11)
        {
            vm.ToggleVideoTrueFullScreenCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (vm.IsScreenLocked)
            {
                vm.ToggleScreenLockCommand.Execute(null);
            }
            else if (vm.IsVideoTrueFullScreen)
            {
                vm.ToggleVideoTrueFullScreenCommand.Execute(null);
            }
            else
            {
                vm.ClosePlayerCommand.Execute(null);
            }
            e.Handled = true;
        }
    }

    private async Task OpenVideoFileFromPickerAsync(SharedVideoPlayerViewModel vm)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Mở Video / Âm thanh",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new Avalonia.Platform.Storage.FilePickerFileType("Media Files")
                {
                    Patterns = new[] { "*.mp4", "*.mkv", "*.webm", "*.ts", "*.avi", "*.mov", "*.flv", "*.wmv", "*.m4v", "*.mp3", "*.aac", "*.ac3" }
                }
            }
        });
        if (files.Count > 0)
        {
            string? path = files[0].Path.LocalPath;
            if (!string.IsNullOrWhiteSpace(path) && topLevel.DataContext is ViewModels.MainViewModel mainVm)
            {
                await mainVm.PlayVideoInPopupAsync(path, System.IO.Path.GetFileName(path));
            }
        }
    }

    private async Task ShowTimeJumpDialogAsync(SharedVideoPlayerViewModel vm)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var tb = new TextBox { PlaceholderText = "00:05:10:327", Text = "00:00:00:000" };
        var btnOk = new Button { Content = "Nhảy tới (Go)", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        var win = new Window
        {
            Title = "Time Jump (HH:mm:ss:fff)",
            Width = 300,
            Height = 130,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(12), Spacing = 10, Children = { tb, btnOk } }
        };
        btnOk.Click += (_, _) =>
        {
            var parts = (tb.Text ?? "").Trim().Split(':');
            if (parts.Length == 4 &&
                int.TryParse(parts[0], out int h) && int.TryParse(parts[1], out int m) &&
                int.TryParse(parts[2], out int s) && int.TryParse(parts[3], out int ms))
            {
                long targetMs = ((h * 3600L + m * 60L + s) * 1000L) + ms;
                SharedVideoPlaybackEngine.Instance.SeekRelativeMs(Math.Max(0, targetMs) - vm.VideoCurrentPlaybackMs);
            }
            win.Close();
        };
        await win.ShowDialog(owner);
    }

    private async Task ShowRenameVideoDialogAsync(SharedVideoPlayerViewModel vm)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        string? currentPath = (vm.CurrentPlaylistIndex >= 0 && vm.CurrentPlaylistIndex < vm.Playlist.Count)
            ? vm.Playlist[vm.CurrentPlaylistIndex].FilePath
            : null;
        if (string.IsNullOrWhiteSpace(currentPath) || !System.IO.File.Exists(currentPath)) return;

        var tb = new TextBox { Text = System.IO.Path.GetFileNameWithoutExtension(currentPath) };
        var btnOk = new Button { Content = "Đổi tên (Rename)", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        var win = new Window
        {
            Title = "Đổi tên Video",
            Width = 340,
            Height = 130,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(12), Spacing = 10, Children = { tb, btnOk } }
        };
        btnOk.Click += (_, _) =>
        {
            string newName = (tb.Text ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(newName))
            {
                string dir = System.IO.Path.GetDirectoryName(currentPath) ?? "";
                string ext = System.IO.Path.GetExtension(currentPath);
                string newPath = System.IO.Path.Combine(dir, newName + ext);
                try
                {
                    if (!System.IO.File.Exists(newPath))
                    {
                        System.IO.File.Move(currentPath, newPath);
                        if (vm.CurrentPlaylistIndex >= 0 && vm.CurrentPlaylistIndex < vm.Playlist.Count)
                        {
                            vm.Playlist[vm.CurrentPlaylistIndex].FilePath = newPath;
                            vm.Playlist[vm.CurrentPlaylistIndex].Title = newName + ext;
                        }
                    }
                }
                catch { }
            }
            win.Close();
        };
        await win.ShowDialog(owner);
    }

    // --- Cử chỉ chạm / Vuốt trên khung Video chuẩn MX Player ---

    private void OnVideoPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not SharedVideoPlayerViewModel vm) return;
        if (vm.IsScreenLocked) return;

        vm.ResetVideoAutoHideTimer();

        if (sender is Control control)
        {
            e.Pointer.Capture(control);
            var pos = e.GetPosition(control);
            _touchStartPos = pos;
            _activePointers[e.Pointer.Id] = pos;

            // Khi chạm 2 ngón tay -> Bật chế độ Pinch to Zoom & Pan
            if (_activePointers.Count >= 2)
            {
                _isSwiping = false;
                _isSwipeThresholdReached = false;
                _longPressCts?.Cancel();
                var pList = new System.Collections.Generic.List<Point>(_activePointers.Values);
                _lastPinchDistance = Math.Sqrt(Math.Pow(pList[0].X - pList[1].X, 2) + Math.Pow(pList[0].Y - pList[1].Y, 2));
                _lastPinchMidpoint = new Point((pList[0].X + pList[1].X) * 0.5, (pList[0].Y + pList[1].Y) * 0.5);
                e.Handled = true;
                return;
            }

            _isSwiping = true;
            _isSwipeThresholdReached = false;
            _swipeType = VideoSwipeType.None;
            _justFinishedSwipe = false;
            _isLongPressTriggered = false;

            // Long-press timer: Sau 380ms không di chuyển thì kích hoạt Tua Nhanh 2.0x (Long-Press 2x)
            _longPressCts?.Cancel();
            _longPressCts = new CancellationTokenSource();
            var ct = _longPressCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(380, ct);
                    if (!ct.IsCancellationRequested && _isSwiping && !_isSwipeThresholdReached)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (_isSwiping && !_isSwipeThresholdReached && DataContext is SharedVideoPlayerViewModel vmActive)
                            {
                                _isLongPressTriggered = true;
                                vmActive.StartFastForward2x();
                            }
                        });
                    }
                }
                catch { }
            });
        }
    }

    private void OnVideoPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is SharedVideoPlayerViewModel vmGeneral)
        {
            if (vmGeneral.IsVideoControlsVisible)
            {
                vmGeneral.ResetVideoAutoHideTimer();
            }
        }

        if (sender is not Visual visual || DataContext is not SharedVideoPlayerViewModel vm) return;
        if (vm.IsScreenLocked) return;

        var currentPos = e.GetPosition(visual);
        if (_activePointers.ContainsKey(e.Pointer.Id))
        {
            _activePointers[e.Pointer.Id] = currentPos;
        }

        // Xử lý cử chỉ 2 ngón tay Pinch to Zoom & Pan
        if (_activePointers.Count >= 2)
        {
            var pList = new System.Collections.Generic.List<Point>(_activePointers.Values);
            double curDist = Math.Sqrt(Math.Pow(pList[0].X - pList[1].X, 2) + Math.Pow(pList[0].Y - pList[1].Y, 2));
            var curMid = new Point((pList[0].X + pList[1].X) * 0.5, (pList[0].Y + pList[1].Y) * 0.5);

            if (_lastPinchDistance > 10.0 && curDist > 10.0)
            {
                double factor = curDist / _lastPinchDistance;
                vm.ApplyZoomDelta(factor);
                vm.ApplyPanDelta(curMid.X - _lastPinchMidpoint.X, curMid.Y - _lastPinchMidpoint.Y);
            }

            _lastPinchDistance = curDist;
            _lastPinchMidpoint = curMid;
            _justFinishedSwipe = true;
            e.Handled = true;
            return;
        }

        // Khi đang Zoom > 1.0, kéo 1 ngón tay sẽ dịch chuyển khung hình (Pan) thay vì tua/âm lượng
        if (_activePointers.Count == 1 && vm.IsVideoZoomed && !_isSwipeThresholdReached)
        {
            double panDx = currentPos.X - _touchStartPos.X;
            double panDy = currentPos.Y - _touchStartPos.Y;
            if (Math.Sqrt(panDx * panDx + panDy * panDy) > 6.0)
            {
                vm.ApplyPanDelta(panDx, panDy);
                _touchStartPos = currentPos;
                _justFinishedSwipe = true;
                e.Handled = true;
                return;
            }
        }

        if (!_isSwiping) return;

        double dx = currentPos.X - _touchStartPos.X;
        double dy = currentPos.Y - _touchStartPos.Y;
        double width = visual.Bounds.Width;
        double height = visual.Bounds.Height;
        if (width <= 0 || height <= 0) return;

        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > 10.0)
        {
            _longPressCts?.Cancel();
        }

        if (_isLongPressTriggered) return;

        if (!_isSwipeThresholdReached)
        {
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
            // Vuốt âm lượng hỗ trợ Volume Boost lên đến 200%
            double deltaPct = -dy / (height * 0.7) * 200.0;
            double targetVol = Math.Clamp(_swipeInitialValue + deltaPct, 0.0, 200.0);
            vm.SetVideoVolume(targetVol);
            string volIcon = targetVol <= 0 || vm.IsVideoMuted ? "🔇" : (targetVol > 100 ? "🔊+" : (targetVol > 50 ? "🔊" : "🔉"));
            string volText = targetVol > 100 ? $"{(int)targetVol}% [BOOST]" : $"{(int)targetVol}%";
            vm.ShowVideoGestureHud(volIcon, volText, targetVol / 200.0);
            e.Handled = true;
        }
        else if (_swipeType == VideoSwipeType.Seek)
        {
            double durSec = vm.VideoDurationMs / 1000.0;
            double seekFactor = Math.Max(45.0, Math.Min(300.0, durSec > 0 ? durSec * 0.25 : 60.0));
            double deltaSec = (dx / (width * 0.75)) * seekFactor;
            long targetMs = Math.Clamp(_swipeInitialMs + (long)(deltaSec * 1000.0), 0, vm.VideoDurationMs > 0 ? vm.VideoDurationMs : _swipeInitialMs + 60000);
            _swipeTargetMs = targetMs;

            string icon = deltaSec >= 0 ? "⏩" : "⏪";
            string sign = deltaSec >= 0 ? "+" : "";
            double durSafe = Math.Max(1, vm.VideoDurationMs);
            vm.ShowVideoGestureHud(icon, $"{sign}{deltaSec:0}s ({VideoMetadataParser.FormatDuration(targetMs)})", (double)targetMs / durSafe);
            e.Handled = true;
        }
    }

    private void OnVideoPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Visual) e.Pointer.Capture(null);
        _longPressCts?.Cancel();
        _activePointers.Remove(e.Pointer.Id);
        if (_activePointers.Count < 2)
        {
            _lastPinchDistance = 0.0;
        }

        if (DataContext is SharedVideoPlayerViewModel vm)
        {
            if (_isLongPressTriggered)
            {
                _isLongPressTriggered = false;
                vm.StopFastForward();
                _justFinishedSwipe = true;
                _isSwiping = false;
                e.Handled = true;
                return;
            }

            if (_isSwiping && _isSwipeThresholdReached)
            {
                _justFinishedSwipe = true;
                if (_swipeType == VideoSwipeType.Seek && _swipeTargetMs >= 0)
                {
                    vm.SeekVideoToMs(_swipeTargetMs);
                }
                e.Handled = true;
            }
        }

        _isSwiping = false;
        _isSwipeThresholdReached = false;
        _swipeType = VideoSwipeType.None;
    }

    private void OnVideoPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _longPressCts?.Cancel();
        _activePointers.Remove(e.Pointer.Id);
        if (_activePointers.Count < 2)
        {
            _lastPinchDistance = 0.0;
        }

        if (DataContext is SharedVideoPlayerViewModel vm)
        {
            if (_isLongPressTriggered)
            {
                _isLongPressTriggered = false;
                vm.StopFastForward();
            }
            if (_isSwiping && _isSwipeThresholdReached && _swipeType == VideoSwipeType.Seek && _swipeTargetMs >= 0)
            {
                vm.SeekVideoToMs(_swipeTargetMs);
            }
        }

        _isSwiping = false;
        _isSwipeThresholdReached = false;
        _swipeType = VideoSwipeType.None;
        _justFinishedSwipe = false;
    }

    private void OnVideoPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not SharedVideoPlayerViewModel vm) return;
        if (vm.IsScreenLocked) return;

        vm.ResetVideoAutoHideTimer();

        // Giữ phím Ctrl + Lăn chuột -> Thu phóng (Zoom in / Zoom out)
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            double factor = e.Delta.Y > 0 ? 1.15 : 0.87;
            vm.ApplyZoomDelta(factor);
            e.Handled = true;
            return;
        }

        double step = e.Delta.Y > 0 ? 5.0 : -5.0;
        double targetVol = Math.Clamp(vm.VideoVolume + step, 0.0, 200.0);
        vm.SetVideoVolume(targetVol);
        string volIcon = targetVol <= 0 || vm.IsVideoMuted ? "🔇" : (targetVol > 100 ? "🔊+" : (targetVol > 50 ? "🔊" : "🔉"));
        string volText = targetVol > 100 ? $"{(int)targetVol}% [BOOST]" : $"{(int)targetVol}%";
        vm.ShowVideoGestureHud(volIcon, volText, targetVol / 200.0);
        e.Handled = true;
    }

    private void OnVideoTapped(object? sender, TappedEventArgs e)
    {
        if (_justFinishedSwipe)
        {
            _justFinishedSwipe = false;
            return;
        }

        if (DataContext is SharedVideoPlayerViewModel vm)
        {
            if (vm.IsScreenLocked)
            {
                vm.ShowVideoGestureHud("🔒", "MÀN HÌNH ĐANG KHÓA", 0, showProgress: false);
                e.Handled = true;
                return;
            }

            _tapDebounceCts?.Cancel();
            _tapDebounceCts = new CancellationTokenSource();
            var ct = _tapDebounceCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(240, ct);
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
        _longPressCts?.Cancel();
        _justFinishedSwipe = false;

        if (DataContext is SharedVideoPlayerViewModel vm)
        {
            if (vm.IsScreenLocked) return;

            // Nếu đang trong trạng thái Thu phóng (Zoom > 1.0) -> Nhấp đúp chuột/màn hình để đặt lại Zoom 100%
            if (vm.IsVideoZoomed)
            {
                vm.ResetZoomCommand.Execute(null);
                e.Handled = true;
                return;
            }

            // Bỏ qua nếu vừa mở video trong vòng 1000ms để tránh việc click đúp mở từ danh sách làm pause video ngay lập tức
            if (Environment.TickCount64 - vm.LastVideoOpenedTick < 1000)
            {
                e.Handled = true;
                return;
            }

            // Nhấn đúp chia 3 vùng chuẩn MX Player:
            // - Trái (< 35%): Tua lùi 10s
            // - Phải (> 65%): Tua tới 10s
            // - Giữa (35% - 65%): Play/Pause
            if (sender is Visual visual)
            {
                var pos = e.GetPosition(visual);
                double w = visual.Bounds.Width;
                if (w > 0)
                {
                    double ratio = pos.X / w;
                    if (ratio < 0.35)
                    {
                        vm.SeekRelative10s(false);
                        e.Handled = true;
                        return;
                    }
                    else if (ratio > 0.65)
                    {
                        vm.SeekRelative10s(true);
                        e.Handled = true;
                        return;
                    }
                }
            }

            vm.ToggleVideoPlayPauseCommand.Execute(null);
            e.Handled = true;
        }
    }

    // --- Slider Tua Video (Scrubbing / Dragging) ---

    private void OnVideoSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Slider slider && DataContext is SharedVideoPlayerViewModel vm)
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
        if (sender is Slider slider && DataContext is SharedVideoPlayerViewModel vm && vm.IsScrubbingDragging)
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
        if (sender is Slider slider && DataContext is SharedVideoPlayerViewModel vm)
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
        else if (DataContext is SharedVideoPlayerViewModel vmFallback)
        {
            vmFallback.IsScrubbingDragging = false;
        }
    }

    private void OnVideoSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (DataContext is SharedVideoPlayerViewModel vm)
        {
            vm.IsScrubbingDragging = false;
            vm.ResetVideoAutoHideTimer();
        }
    }
}
