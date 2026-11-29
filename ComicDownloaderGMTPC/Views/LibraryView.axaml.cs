using System;
using System.Linq;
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

    // Quản lý Windows Explorer Mode (Directory Selection, Key Navigation, Type-ahead Unicode)
    private int _dirAnchorIndex = -1;
    private string _typeAheadBuffer = string.Empty;
    private long _lastTypeAheadTick = 0;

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
            // Trên Android: Tap một chạm để mở thư mục / xem truyện
            if (OperatingSystem.IsAndroid())
            {
                _ = vm.SelectDirectoryItemAsync(item);
                return;
            }

            // Trên Windows / Desktop: Single Click theo chuẩn Windows Explorer (Chỉ chọn, KHÔNG mở ngay)
            int index = vm.DirectoryItems.IndexOf(item);
            if (index < 0) return;

            bool isCtrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            bool isShift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

            if (isCtrl)
            {
                // Ctrl + Click: Đảo trạng thái chọn của item (chọn thêm hoặc bỏ chọn rời rạc)
                item.IsSelected = !item.IsSelected;
                if (item.IsSelected) _dirAnchorIndex = index;
            }
            else if (isShift)
            {
                // Shift + Click: Chọn dải liên tiếp từ anchor đến index hiện tại
                // Giữ nguyên các item đã được Ctrl chọn trước đó theo yêu cầu người dùng
                if (_dirAnchorIndex < 0) _dirAnchorIndex = 0;
                int start = Math.Min(_dirAnchorIndex, index);
                int end = Math.Max(_dirAnchorIndex, index);
                for (int i = start; i <= end; i++)
                {
                    if (i >= 0 && i < vm.DirectoryItems.Count)
                    {
                        vm.DirectoryItems[i].IsSelected = true;
                    }
                }
            }
            else
            {
                // Click thường: Bỏ chọn các mục khác, chỉ chọn duy nhất mục này
                foreach (var d in vm.DirectoryItems) d.IsSelected = false;
                item.IsSelected = true;
                _dirAnchorIndex = index;
            }
        }
    }

    private void OnDirectoryItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Border border) return;
        if (e.Source is Button || (e.Source as Visual)?.FindAncestorOfType<Button>() != null) return;

        if (border.DataContext is DirectoryItemModel item && DataContext is LibraryViewModel vm)
        {
            // Double Click: Mở thư mục / mở file đọc truyện / phát video
            _ = vm.SelectDirectoryItemAsync(item);
        }
    }

    private void OnDirectoryKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm || vm.DirectoryItems.Count == 0) return;

        if (e.Key == Key.F2)
        {
            // F2: Đổi tên file / thư mục đang chọn
            vm.RequestRenameSelectedItem();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            // Delete: Xóa các file / thư mục đang chọn
            vm.RequestDeleteSelectedItems();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            // Enter: Mở item đang chọn
            var selected = vm.DirectoryItems.FirstOrDefault(x => x.IsSelected);
            if (selected != null)
            {
                _ = vm.SelectDirectoryItemAsync(selected);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Down)
        {
            // Mũi tên Xuống: Chọn item kế tiếp
            int currentIdx = -1;
            for (int i = 0; i < vm.DirectoryItems.Count; i++)
            {
                if (vm.DirectoryItems[i].IsSelected) { currentIdx = i; break; }
            }
            int nextIdx = Math.Min(currentIdx + 1, vm.DirectoryItems.Count - 1);
            if (nextIdx >= 0 && nextIdx < vm.DirectoryItems.Count)
            {
                foreach (var d in vm.DirectoryItems) d.IsSelected = false;
                vm.DirectoryItems[nextIdx].IsSelected = true;
                _dirAnchorIndex = nextIdx;
                DirectoryListBox?.ScrollIntoView(vm.DirectoryItems[nextIdx]);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Up)
        {
            // Mũi tên Lên: Chọn item phía trước
            int currentIdx = -1;
            for (int i = 0; i < vm.DirectoryItems.Count; i++)
            {
                if (vm.DirectoryItems[i].IsSelected) { currentIdx = i; break; }
            }
            int prevIdx = Math.Max(currentIdx - 1, 0);
            if (prevIdx >= 0 && prevIdx < vm.DirectoryItems.Count)
            {
                foreach (var d in vm.DirectoryItems) d.IsSelected = false;
                vm.DirectoryItems[prevIdx].IsSelected = true;
                _dirAnchorIndex = prevIdx;
                DirectoryListBox?.ScrollIntoView(vm.DirectoryItems[prevIdx]);
                e.Handled = true;
            }
        }
    }

    private void OnDirectoryTextInput(object? sender, TextInputEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm || vm.DirectoryItems.Count == 0) return;
        if (string.IsNullOrEmpty(e.Text)) return;

        long now = Environment.TickCount64;
        if (now - _lastTypeAheadTick > 900)
        {
            _typeAheadBuffer = string.Empty;
        }
        _lastTypeAheadTick = now;
        _typeAheadBuffer += e.Text;

        string queryRaw = _typeAheadBuffer.Trim();
        string queryNorm = NormalizeForSearch(queryRaw);

        // Tìm item đầu tiên bắt đầu bằng hoặc chứa cụm từ gõ (hỗ trợ 100% Unicode tiếng Việt có dấu và không dấu)
        var matched = vm.DirectoryItems.FirstOrDefault(item =>
        {
            if (string.IsNullOrWhiteSpace(item.Name)) return false;
            if (item.Name.StartsWith(queryRaw, StringComparison.OrdinalIgnoreCase)) return true;
            string nameNorm = NormalizeForSearch(item.Name);
            return nameNorm.StartsWith(queryNorm, StringComparison.OrdinalIgnoreCase);
        });

        if (matched == null)
        {
            matched = vm.DirectoryItems.FirstOrDefault(item =>
            {
                if (string.IsNullOrWhiteSpace(item.Name)) return false;
                string nameNorm = NormalizeForSearch(item.Name);
                return nameNorm.Contains(queryNorm, StringComparison.OrdinalIgnoreCase);
            });
        }

        if (matched != null)
        {
            foreach (var d in vm.DirectoryItems) d.IsSelected = false;
            matched.IsSelected = true;
            _dirAnchorIndex = vm.DirectoryItems.IndexOf(matched);
            DirectoryListBox?.ScrollIntoView(matched);
            vm.StatusMessage = $"🔍 Gõ nhanh: '{_typeAheadBuffer}' -> Đã chọn '{matched.Name}'";
            e.Handled = true;
        }
    }

    private static string NormalizeForSearch(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string normalized = text.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (char c in normalized)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant().Replace("đ", "d");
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
}
