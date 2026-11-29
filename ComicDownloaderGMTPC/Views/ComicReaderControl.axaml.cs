using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ComicDownloaderGMTPC.Models;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.ViewModels;

namespace ComicDownloaderGMTPC.Views;

public partial class ComicReaderControl : UserControl
{
    private ComicReaderViewModel? _subscribedVm;
    private Point _pointerPressPoint;
    private long _pointerPressTick;
    private bool _isPointerTapCandidate;
    private bool _isProgrammaticScroll;
    private bool _isUserDraggingScrubber;
    private bool _isDoubleTapZooming;
    private int _scrollRequestVersion;
    private long _lastUserScrollInputTick;
    private long _suppressScrollChangedUntilTick;
    private int? _targetRequestedPageIndex;
    private long _lastTargetRequestedTick;

    // Trạng thái Hold & Drag để Scroll (Pan-Drag Engine mượt mà mọi vùng)
    private Point _panStartPoint;
    private Point _panLastPoint;
    private long _panStartTick;
    private long _lastPanMoveTick;
    private bool _isPanHolding;
    private bool _isPanDragging;
    private double _panVelocityX;
    private double _panVelocityY;
    private double _kineticVelocityX;
    private double _kineticVelocityY;
    private readonly DispatcherTimer _kineticTimer;
    private readonly System.Diagnostics.Stopwatch _kineticStopwatch = new();


    // Trạng thái kéo vượt biên để chuyển chương liền mạch (Continuous Chapters Mode)
    private double _cumulativeOverscrollY = 0;
    private double _cumulativeOverscrollX = 0;
    private long _lastAutoChapterTransitionTick = 0;
    private bool _isWaitingForChapterLoadAfterAutoScroll = false;

    private ScrollViewer? _cachedFlipScrollViewer;

    // Trạng thái vuốt ngang (Swipe) trên thanh công cụ Button 1-5 ↔ Button 6-10
    private Point _toolbarSwipeStartPoint;
    private bool _isToolbarSwipeTracking;
    private bool _toolbarSwipeTriggered;

    // Trạng thái kéo trực tiếp khung cắt lề Margin Crop (Button 4)
    private Point _cropDragLastPoint;
    private bool _isCropDragging;
    private double _cropStartXRatio;
    private double _cropStartYRatio;

    // Trạng thái gõ đúp (Double-Tap Smart Zoom) và Single-Tap delay
    private Point _lastTapPoint;
    private long _lastTapTick;
    private readonly DispatcherTimer _singleTapTimer;

    // =========================================================================
    // HỆ THỐNG AUTO-SCROLL / PAN-SCROLL HELPER (CHUẨN ẢNH 1 & ẢNH 2)
    // - Android: Hold tap vào giữa 2 giây để hiển thị button (1), swipe lên/xuống hoặc trái/phải đổi mũi tên (2)/(3)
    // - Windows: Single middle click (chuột giữa) để bật/tắt autoscroll, di chuột để điều chỉnh hướng/tốc độ
    // =========================================================================
    private readonly DispatcherTimer _holdScrollTimer;
    private readonly DispatcherTimer _autoScrollLoopTimer;
    private readonly DispatcherTimer _autoScrollFadeTimer;
    private bool _isAutoScrollActive = false;
    private Point _autoScrollAnchor = new(-9999, -9999);
    private Point _holdScrollCandidatePoint = new(-9999, -9999);
    private double _autoScrollVx = 0.0;
    private double _autoScrollVy = 0.0;
    private bool _isAutoScrollInteracting = false;

    // Hệ thống Tự cuộn 60-120 FPS Siêu Mượt (Ultra-Smooth Auto-Scroll Render Engine):
    private readonly DispatcherTimer _autoScrollRenderTimer;
    private readonly System.Diagnostics.Stopwatch _autoScrollStopwatch = new();
    private readonly System.Diagnostics.Stopwatch _autoScrollHelperStopwatch = new();
    private double _subpixelScrollOffsetY;
    private double _subpixelScrollOffsetX;
    private double _helperSubpixelX;
    private double _helperSubpixelY;
    private ScrollViewer? _cachedVerticalScrollViewer;
    private ScrollViewer? _cachedHorizontalScrollViewer;
    private long _lastAutoScrollPageUpdateTick;
    private bool _hasPreloadedNextInCurrentChapter = false;
    private bool _hasPreloadedPrevInCurrentChapter = false;

    // Hệ thống Cuộn chuột giữa kiểu Web (Web-Style Middle Scroll Panning cho Windows/Desktop)
    private bool _isWebScrollActive = false;
    private Point _webScrollAnchor = new(-9999, -9999);
    private double _webScrollVelocityY = 0.0;
    private double _webScrollVelocityX = 0.0;
    private DispatcherTimer? _webScrollTimer;
    private readonly System.Diagnostics.Stopwatch _webScrollStopwatch = new();

    // Theo dõi con trỏ đa điểm chạm (Multi-touch Tracking) cho Pinch-to-zoom chuẩn ComicScreen / MX Player
    // Theo dõi con trỏ đa điểm chạm (Multi-touch Tracking) cho Pinch-to-zoom chuẩn ComicScreen / MX Player
    private readonly System.Collections.Generic.Dictionary<int, Point> _activePointers = new();
    private readonly System.Collections.Generic.Dictionary<int, long> _pointerLastSeenTicks = new();
    private bool _isPinching;
    private double _pinchStartDistance;
    private double _pinchStartZoom;
    private Vector _pinchStartOffset;
    private Point _pinchStartPivot;
    private Point _pinchPivotInLb;
    private long _lastPinchEndTick;
    private long _pinchCooldownUntilTick;
    private int _pinchTargetPageIndex = -1;
    private double _pinchTargetNormX = 0.5;
    private double _pinchTargetNormY = 0.5;
    public int PinchTargetPageIndex => _pinchTargetPageIndex;
    public double PinchTargetNormX => _pinchTargetNormX;
    public double PinchTargetNormY => _pinchTargetNormY;
    public double PinchTargetOffsetY => _pinchTargetOffsetY;
    public bool IsPanDragging => _isPanDragging;
    public bool IsPanHolding => _isPanHolding;
    public int ActivePointersCount => _activePointers.Count;
    private double _pinchTargetOffsetX;
    private double _pinchTargetOffsetY;
    private double _pinchStartRelX;
    private double _pinchStartRelY;
    private double _pinchStartPageHeight;
    private double _pinchStartPageWidth;
    private double _lastAppliedPinchZoom;
    private long _lastPinchLayoutTick;
    private double _smoothedPinchDistance;
    private readonly DispatcherTimer _floatingZoomBadgeTimer;
    private bool _isOneFingerZoomCandidate;
    private bool _isOneFingerZooming;
    private Point _oneFingerZoomStartPoint;
    private double _oneFingerZoomStartZoom;

    // TÍNH TOÁN ĐIỂM TỰA NEO CHO CỤM 4 TRANG XUNG QUANH TRANG ĐANG ZOOM
    private double _pinchStartAnchorX;
    private double _pinchStartAnchorY;
    private double _pinchStartDocX;
    private double _pinchStartDocY;

    // GPU RENDER TRANSFORM CHO PINCH & ZOOM (TRIỆT TIÊU 100% SHAKE DỌC VÀ CO GIÃN LAYOUT):
    private Point _pinchStartPivotInTarget;
    private Point _pinchStartPivotInThis;
    private Point _lastPinchPivotInSv;

    private Control? GetActiveReaderTransformTarget()
    {
        if (DataContext is not ComicReaderViewModel vm) return null;
        return vm.IsScrollMode ? (Control?)GetActiveReaderListBox() : (Control?)GetFlipScrollViewer();
    }

    public void ResetIsolatedZoom(bool animated = false)
    {
        HideFloatingZoomBadge();
        var target = GetActiveReaderTransformTarget();
        if (target != null)
        {
            target.RenderTransform = null;
        }
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.IsPinchInteracting = false;
        }
    }

    private void HideFloatingZoomBadge()
    {
        _floatingZoomBadgeTimer?.Stop();
        var badge = this.FindControl<Border>("FloatingZoomBadgeBorder");
        if (badge != null)
        {
            badge.IsVisible = false;
        }
    }

    /// <summary>
    /// Tìm chính xác trang mà điểm chạm (ngón tay) đang nằm lên trong bất kỳ chế độ đọc nào (Cuộn dọc, Cuộn ngang, Lật trang).
    /// Giúp app nhận diện được ngón tay đang ở trang nào để focus Pinch & Zoom ở riêng trang đó và khóa cứng chống tua trang!
    /// </summary>
    public int FindPageIndexAtPoint(Point ptInLb, out double pageTopInLb, out double pageHeight)
    {
        return FindPageIndexAtPoint(ptInLb, out pageTopInLb, out pageHeight, out _, out _);
    }

    public int FindPageIndexAtPoint(Point ptInLb, out double pageTopInLb, out double pageHeight, out double pageLeftInLb, out double pageWidth)
    {
        pageTopInLb = 0;
        pageHeight = Bounds.Height > 0 ? Bounds.Height : 600.0;
        pageLeftInLb = 0;
        pageWidth = Bounds.Width > 0 ? Bounds.Width : 400.0;
        if (DataContext is not ComicReaderViewModel vm || vm.Pages.Count == 0) return -1;

        if (vm.IsScrollMode)
        {
            var lb = GetActiveReaderListBox();
            var sv = GetReaderScrollViewer();

            if (!vm.IsHorizontalScrollMode)
            {
                // A. CUỘN DỌC (VERTICAL SCROLL - LTR / RTL):
                if (lb != null)
                {
                    foreach (var child in lb.GetVisualDescendants())
                    {
                        if (child is ListBoxItem container && container.DataContext is ReaderPageItem page)
                        {
                            var pos = container.TranslatePoint(new Point(0, 0), lb);
                            if (pos.HasValue)
                            {
                                double top = pos.Value.Y;
                                double bottom = top + container.Bounds.Height;
                                if (ptInLb.Y >= top && ptInLb.Y <= bottom)
                                {
                                    pageTopInLb = top;
                                    pageHeight = Math.Max(1.0, container.Bounds.Height);
                                    pageLeftInLb = pos.Value.X;
                                    pageWidth = Math.Max(1.0, container.Bounds.Width);
                                    return page.Index;
                                }
                            }
                        }
                    }

                    // Nếu chạm mép lề giữa các trang: tìm trang có tâm Y gần nhất
                    double minDist = double.MaxValue;
                    int bestIndex = -1;
                    foreach (var child in lb.GetVisualDescendants())
                    {
                        if (child is ListBoxItem container && container.DataContext is ReaderPageItem page)
                        {
                            var pos = container.TranslatePoint(new Point(0, 0), lb);
                            if (pos.HasValue)
                            {
                                double mid = pos.Value.Y + container.Bounds.Height * 0.5;
                                double dist = Math.Abs(mid - ptInLb.Y);
                                if (dist < minDist)
                                {
                                    minDist = dist;
                                    bestIndex = page.Index;
                                    pageTopInLb = pos.Value.Y;
                                    pageHeight = Math.Max(1.0, container.Bounds.Height);
                                    pageLeftInLb = pos.Value.X;
                                    pageWidth = Math.Max(1.0, container.Bounds.Width);
                                }
                            }
                        }
                    }
                    if (bestIndex >= 0) return bestIndex;
                }

                // Fallback tính toán Document Y từ sv.Offset:
                if (sv != null)
                {
                    double docY = sv.Offset.Y + ptInLb.Y;
                    double accY = 0;
                    for (int i = 0; i < vm.Pages.Count; i++)
                    {
                        var p = vm.Pages[i];
                        double totalItemH = p.DisplayHeight + p.PageMargin.Top + p.PageMargin.Bottom;
                        if (docY >= accY && docY <= accY + totalItemH)
                        {
                            pageTopInLb = accY + p.PageMargin.Top - sv.Offset.Y;
                            pageHeight = Math.Max(1.0, p.DisplayHeight);
                            pageLeftInLb = p.PageMargin.Left;
                            pageWidth = Math.Max(1.0, p.DisplayWidth);
                            return p.Index;
                        }
                        accY += totalItemH;
                    }
                }
            }
            else
            {
                // B. CUỘN NGANG (HORIZONTAL SCROLL - LTR / RTL):
                if (lb != null)
                {
                    foreach (var child in lb.GetVisualDescendants())
                    {
                        if (child is ListBoxItem container && container.DataContext is ReaderPageItem page)
                        {
                            var pos = container.TranslatePoint(new Point(0, 0), lb);
                            if (pos.HasValue)
                            {
                                double left = pos.Value.X;
                                double right = left + container.Bounds.Width;
                                if (ptInLb.X >= left && ptInLb.X <= right)
                                {
                                    pageLeftInLb = left;
                                    pageWidth = Math.Max(1.0, container.Bounds.Width);
                                    pageTopInLb = pos.Value.Y;
                                    pageHeight = Math.Max(1.0, container.Bounds.Height);
                                    return page.Index;
                                }
                            }
                        }
                    }

                    // Nếu chạm mép lề giữa các trang: tìm trang có tâm X gần nhất
                    double minDist = double.MaxValue;
                    int bestIndex = -1;
                    foreach (var child in lb.GetVisualDescendants())
                    {
                        if (child is ListBoxItem container && container.DataContext is ReaderPageItem page)
                        {
                            var pos = container.TranslatePoint(new Point(0, 0), lb);
                            if (pos.HasValue)
                            {
                                double mid = pos.Value.X + container.Bounds.Width * 0.5;
                                double dist = Math.Abs(mid - ptInLb.X);
                                if (dist < minDist)
                                {
                                    minDist = dist;
                                    bestIndex = page.Index;
                                    pageLeftInLb = pos.Value.X;
                                    pageWidth = Math.Max(1.0, container.Bounds.Width);
                                    pageTopInLb = pos.Value.Y;
                                    pageHeight = Math.Max(1.0, container.Bounds.Height);
                                }
                            }
                        }
                    }
                    if (bestIndex >= 0) return bestIndex;
                }

                // Fallback tính toán Document X từ sv.Offset:
                if (sv != null)
                {
                    if (!vm.IsRightToLeft)
                    {
                        double docX = sv.Offset.X + ptInLb.X;
                        double accX = 0;
                        for (int i = 0; i < vm.Pages.Count; i++)
                        {
                            var p = vm.Pages[i];
                            double totalItemW = p.DisplayWidth + p.PageMargin.Left + p.PageMargin.Right;
                            if (docX >= accX && docX <= accX + totalItemW)
                            {
                                pageLeftInLb = accX + p.PageMargin.Left - sv.Offset.X;
                                pageWidth = Math.Max(1.0, p.DisplayWidth);
                                pageTopInLb = p.PageMargin.Top;
                                pageHeight = Math.Max(1.0, p.DisplayHeight);
                                return p.Index;
                            }
                            accX += totalItemW;
                        }
                    }
                    else
                    {
                        double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                        double docFromRight = (maxX - sv.Offset.X) + (sv.Viewport.Width - ptInLb.X);
                        double accX = 0;
                        for (int i = 0; i < vm.Pages.Count; i++)
                        {
                            var p = vm.Pages[i];
                            double totalItemW = p.DisplayWidth + p.PageMargin.Left + p.PageMargin.Right;
                            if (docFromRight >= accX && docFromRight <= accX + totalItemW)
                            {
                                pageLeftInLb = ptInLb.X - (docFromRight - accX);
                                pageWidth = Math.Max(1.0, p.DisplayWidth);
                                pageTopInLb = p.PageMargin.Top;
                                pageHeight = Math.Max(1.0, p.DisplayHeight);
                                return p.Index;
                            }
                            accX += totalItemW;
                        }
                    }
                }
            }
        }
        else if (vm.IsFlipMode)
        {
            // C. LẬT TRANG (FLIP MODE - 1 TRANG HOẶC 2 TRANG):
            if (vm.HasSecondaryPage)
            {
                double midX = Bounds.Width > 0 ? Bounds.Width * 0.5 : 400.0;
                if (ptInLb.X < midX)
                {
                    var pLeft = vm.LeftFlipPage ?? (vm.Pages.Count > vm.CurrentPageIndex ? vm.Pages[vm.CurrentPageIndex] : null);
                    if (pLeft != null)
                    {
                        pageLeftInLb = 0;
                        pageWidth = midX;
                        pageTopInLb = 0;
                        pageHeight = Bounds.Height;
                        return pLeft.Index;
                    }
                }
                else
                {
                    var pRight = vm.RightFlipPage ?? (vm.Pages.Count > vm.CurrentPageIndex ? vm.Pages[vm.CurrentPageIndex] : null);
                    if (pRight != null)
                    {
                        pageLeftInLb = midX;
                        pageWidth = midX;
                        pageTopInLb = 0;
                        pageHeight = Bounds.Height;
                        return pRight.Index;
                    }
                }
            }
            else
            {
                var p = vm.LeftFlipPage ?? (vm.Pages.Count > vm.CurrentPageIndex ? vm.Pages[vm.CurrentPageIndex] : null);
                if (p != null)
                {
                    pageLeftInLb = 0;
                    pageWidth = Bounds.Width;
                    pageTopInLb = 0;
                    pageHeight = Bounds.Height;
                    return p.Index;
                }
            }
        }

        return Math.Clamp(vm.CurrentPageIndex, 0, Math.Max(0, vm.Pages.Count - 1));
    }

    private void StartPinchGesture(Point p1, Point p2)
    {
        StopKineticScroll();
        if (DataContext is not ComicReaderViewModel vm) return;

        double dist = Distance(p1, p2);
        _pinchStartDistance = Math.Max(10.0, dist);
        _pinchStartZoom = vm.ZoomLevel;

        var sv = vm.IsScrollMode ? GetReaderScrollViewer() : GetFlipScrollViewer();
        _pinchStartOffset = sv?.Offset ?? Vector.Zero;
        _pinchTargetOffsetX = _pinchStartOffset.X;
        _pinchTargetOffsetY = _pinchStartOffset.Y;

        Point currentPivot = new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
        Point pivotInSv = currentPivot;
        if (sv != null)
        {
            var ptSv = this.TranslatePoint(currentPivot, sv);
            if (ptSv.HasValue) pivotInSv = ptSv.Value;
        }
        _pinchStartPivot = pivotInSv;
        _pinchStartDocX = _pinchStartOffset.X + _pinchStartPivot.X;
        _pinchStartDocY = _pinchStartOffset.Y + _pinchStartPivot.Y;
        _pinchStartPivotInThis = currentPivot;
        _lastPinchPivotInSv = pivotInSv;

        var target = GetActiveReaderTransformTarget();
        Point ptInTarget = currentPivot;
        if (target != null)
        {
            var trTarget = this.TranslatePoint(currentPivot, target);
            if (trTarget.HasValue) ptInTarget = trTarget.Value;
            target.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        }
        _pinchStartPivotInTarget = ptInTarget;

        Point inLb = currentPivot;
        var lb = GetActiveReaderListBox();
        if (lb != null)
        {
            var pt = this.TranslatePoint(currentPivot, lb);
            if (pt.HasValue) inLb = pt.Value;
        }
        _pinchPivotInLb = inLb;

        double pageTopInLb = 0;
        double pageHeight = 0;
        double pageLeftInLb = 0;
        double pageWidth = 0;

        // BẮT CHÍNH XÁC VỊ TRÍ NGÓN TAY ĐẦU TIÊN HOẶC CẢ 2 NGÓN TAY ĐANG CHẠM TRANG NÀO:
        Point pressPtInLb = _pointerPressPoint;
        if (lb != null)
        {
            var tr = this.TranslatePoint(_pointerPressPoint, lb);
            if (tr.HasValue) pressPtInLb = tr.Value;
        }

        int targetFromPivot = FindPageIndexAtPoint(_pinchPivotInLb, out double pTopPivot, out double pHPivot, out double pLeftPivot, out double pWPivot);
        int targetFromPress = FindPageIndexAtPoint(pressPtInLb, out double pTopPress, out double pHPress, out double pLeftPress, out double pWPress);

        if (targetFromPivot >= 0)
        {
            _pinchTargetPageIndex = targetFromPivot;
            pageTopInLb = pTopPivot;
            pageHeight = pHPivot;
            pageLeftInLb = pLeftPivot;
            pageWidth = pWPivot;
        }
        else if (targetFromPress >= 0)
        {
            _pinchTargetPageIndex = targetFromPress;
            pageTopInLb = pTopPress;
            pageHeight = pHPress;
            pageLeftInLb = pLeftPress;
            pageWidth = pWPress;
        }
        else
        {
            _pinchTargetPageIndex = Math.Clamp(vm.CurrentPageIndex, 0, Math.Max(0, vm.Pages.Count - 1));
        }

        _pinchStartRelY = Math.Max(0.0, _pinchPivotInLb.Y - pageTopInLb);
        _pinchStartRelX = Math.Max(0.0, _pinchPivotInLb.X - pageLeftInLb);
        _pinchStartPageHeight = Math.Max(1.0, pageHeight);
        _pinchStartPageWidth = Math.Max(1.0, pageWidth);
        _lastAppliedPinchZoom = _pinchStartZoom;
        _lastPinchLayoutTick = Environment.TickCount64;

        if (pageHeight > 1.0)
        {
            _pinchTargetNormY = Math.Clamp((_pinchPivotInLb.Y - pageTopInLb) / pageHeight, 0.0, 1.0);
        }
        else
        {
            _pinchTargetNormY = 0.5;
        }

        if (pageWidth > 1.0)
        {
            _pinchTargetNormX = Math.Clamp((_pinchPivotInLb.X - pageLeftInLb) / pageWidth, 0.0, 1.0);
        }
        else
        {
            _pinchTargetNormX = 0.5;
        }

        // TÍNH TOÁN ANCHOR BÙ TRỪ ĐỘ NỞ CỦA CÁC TRANG PHÍA TRƯỚC TRONG CỤM 4 TRANG XUNG QUANH:
        // Triệt tiêu 100% hiện tượng nhảy giật do các trang liền kề nở ra làm đẩy trôi đỉnh trang hiện tại!
        int safeCenter = Math.Clamp(_pinchTargetPageIndex, 0, Math.Max(0, vm.Pages.Count - 1));
        int startIdx = Math.Max(0, safeCenter - 2);
        double sumHeightsAbove = 0;
        double sumWidthsLeft = 0;
        for (int i = startIdx; i < safeCenter && i < vm.Pages.Count; i++)
        {
            sumHeightsAbove += vm.Pages[i].DisplayHeight + vm.Pages[i].PageMargin.Top + vm.Pages[i].PageMargin.Bottom;
            sumWidthsLeft += vm.Pages[i].DisplayWidth + vm.Pages[i].PageMargin.Left + vm.Pages[i].PageMargin.Right;
        }
        _pinchStartAnchorY = sumHeightsAbove + _pinchStartRelY;
        _pinchStartAnchorX = sumWidthsLeft + _pinchStartRelX;

        _smoothedPinchDistance = _pinchStartDistance;
        ShowFloatingZoomBadge(_pinchStartZoom);

        vm.IsPinchInteracting = true;
        _isPinching = true;
        _isPanHolding = false;
        _isPanDragging = false;
        _isPointerTapCandidate = false;
        _singleTapTimer.Stop();
        _lastTapTick = 0;
        _suppressScrollChangedUntilTick = Environment.TickCount64 + 1000;
    }

    private void UpdatePinchGesture(Point p1, Point p2)
    {
        if (DataContext is not ComicReaderViewModel vm || !_isPinching) return;

        double currentDist = Distance(p1, p2);
        if (_pinchStartDistance <= 5.0 || currentDist <= 5.0) return;

        // BỘ LỌC EMA (Exponential Moving Average): Khử hoàn toàn vi rung gân tay người dùng khi chạm 2 ngón
        _smoothedPinchDistance = (_smoothedPinchDistance > 0) ? (0.8 * currentDist + 0.2 * _smoothedPinchDistance) : currentDist;

        // Tính toán độ co giãn liên tục mở rộng biên độ 1.0x - 8.0x (chuẩn Tachiyomi/Mihon):
        double rawScale = _smoothedPinchDistance / _pinchStartDistance;
        double rawZoom = _pinchStartZoom * rawScale;

        // LỰC CẢN ĐÀN HỒI (Elastic Overscroll / Rubber-banding):
        // Khi kéo thu nhỏ dưới 1.0x sẽ có lực cản đàn hồi vật lý tối đa đến 0.85x,
        // và khi phóng to vượt quá 8.0x sẽ có lực cản tối đa đến 9.5x.
        double newZoom;
        if (rawZoom < 1.0)
        {
            newZoom = Math.Max(0.85, 1.0 - (1.0 - rawZoom) * 0.35);
        }
        else if (rawZoom > 8.0)
        {
            newZoom = Math.Min(9.5, 8.0 + (rawZoom - 8.0) * 0.35);
        }
        else
        {
            newZoom = rawZoom;
        }

        // KHẤC NẢY NAM CHÂM (Magnetic Snap): Hút nhẹ mượt mà khi tiệm cận mốc chuẩn 100% (1.0x)
        if (rawZoom >= 0.97 && rawZoom <= 1.03)
        {
            newZoom = 1.0;
        }

        _lastAppliedPinchZoom = newZoom;

        // Cập nhật huy hiệu nổi thời gian thực (Floating Zoom Badge Pill)
        ShowFloatingZoomBadge(newZoom);

        // =========================================================================
        // GPU RENDER TRANSFORM (CHUẨN COMIC SCREEN / ANDROID NATIVE):
        // Tuyệt đối không thay đổi DisplayHeight/DisplayWidth của trang trong khi pinch,
        // không gán sv.Offset liên tục -> Triệt tiêu 100% hiện tượng rung giật dọc (shake)!
        // Hình ảnh phóng to / thu nhỏ tĩnh lặng, mượt mà 60-120 FPS trên Skia GPU.
        // =========================================================================
        Point currentPivot = new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
        var sv = vm.IsScrollMode ? GetReaderScrollViewer() : GetFlipScrollViewer();
        if (sv != null)
        {
            var tr = this.TranslatePoint(currentPivot, sv);
            if (tr.HasValue) _lastPinchPivotInSv = tr.Value;
        }

        double visualScale = (_pinchStartZoom > 0.05) ? (newZoom / _pinchStartZoom) : 1.0;
        double deltaX = currentPivot.X - _pinchStartPivotInThis.X;
        double deltaY = currentPivot.Y - _pinchStartPivotInThis.Y;
        double transX = _pinchStartPivotInTarget.X * (1.0 - visualScale) + deltaX;
        double transY = _pinchStartPivotInTarget.Y * (1.0 - visualScale) + deltaY;

        var target = GetActiveReaderTransformTarget();
        if (target != null)
        {
            var tg = new TransformGroup();
            tg.Children.Add(new ScaleTransform(visualScale, visualScale));
            tg.Children.Add(new TranslateTransform(transX, transY));
            target.RenderTransform = tg;
        }

        _suppressScrollChangedUntilTick = Environment.TickCount64 + 600;
    }

    public void PerformPinchZoomStep(Point p1, Point p2)
    {
        if (!_isPinching)
        {
            StartPinchGesture(p1, p2);
        }
        else
        {
            UpdatePinchGesture(p1, p2);
        }
    }

    public bool IsPinching => _isPinching;

    public void EndPinchZoom()
    {
        _isPinching = false;
        _smoothedPinchDistance = 0;
        _lastPinchEndTick = Environment.TickCount64;
        _pinchCooldownUntilTick = 0; // Zero Cooldown chuẩn Tachiyomi/Mihon: Cho phép người dùng chạm ngón tay pinch/vuốt tiếp theo ngay lập tức (0ms)!
        _suppressScrollChangedUntilTick = Environment.TickCount64 + 150;
        
        // GIẢI THOÁT HOÀN TOÀN TẤT CẢ CON TRỎ MA KHI KẾT THÚC CỬ CHỈ PINCH:
        // Triệt tiêu 100% hiện tượng "dính ngón tay ảo" khi nhấc tay ra khỏi zoom!
        _activePointers.Clear();
        _pointerLastSeenTicks.Clear();
        _isPanHolding = false;
        _isPanDragging = false;
        _isPointerTapCandidate = false;
        _panVelocityX = 0;
        _panVelocityY = 0;
        StopKineticScroll();

        // Đếm lùi tự động ẩn huy hiệu nổi sau 1 giây
        _floatingZoomBadgeTimer?.Stop();
        _floatingZoomBadgeTimer?.Start();

        // Chốt giá trị ZoomLevel cuối cùng khi ngón tay nhấc ra khỏi màn hình
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.IsPinchInteracting = false;
            double finalZoom = Math.Clamp(_lastAppliedPinchZoom, 0.25, 8.0);
            double zoomRatio = (_pinchStartZoom > 0.05) ? (finalZoom / _pinchStartZoom) : 1.0;

            var target = GetActiveReaderTransformTarget();
            if (target != null)
            {
                target.RenderTransform = null;
            }

            var sv = vm.IsScrollMode ? GetReaderScrollViewer() : GetFlipScrollViewer();
            double targetOffsetX = 0;
            double targetOffsetY = 0;

            vm.FinishPinchZoom(finalZoom, _pinchTargetPageIndex);
            ShowFloatingZoomBadge(finalZoom);
            PreloadViewportPages(vm, _pinchTargetPageIndex);

            if (sv != null)
            {
                if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                {
                    // Cuộn dọc: Neo chính xác tuyệt đối theo _pinchTargetPageIndex và _pinchTargetNormY
                    int targetIdx = Math.Clamp(_pinchTargetPageIndex, 0, Math.Max(0, vm.Pages.Count - 1));
                    double topOfTargetPageY = 0;
                    for (int i = 0; i < targetIdx && i < vm.Pages.Count; i++)
                    {
                        var p = vm.Pages[i];
                        topOfTargetPageY += p.DisplayHeight + p.PageMargin.Top + p.PageMargin.Bottom;
                    }

                    var targetItem = (targetIdx >= 0 && targetIdx < vm.Pages.Count) ? vm.Pages[targetIdx] : null;
                    double itemH = targetItem?.DisplayHeight ?? 1350;
                    double itemW = targetItem?.DisplayWidth ?? 900;

                    double docY = topOfTargetPageY + (_pinchTargetNormY * itemH);
                    targetOffsetY = Math.Max(0, docY - _lastPinchPivotInSv.Y);

                    if (itemW > sv.Viewport.Width)
                    {
                        double docX = _pinchTargetNormX * itemW;
                        targetOffsetX = Math.Max(0, docX - _lastPinchPivotInSv.X);
                    }
                    else
                    {
                        targetOffsetX = 0;
                    }
                }
                else if (vm.IsScrollMode && vm.IsHorizontalScrollMode)
                {
                    // Cuộn ngang: Neo chính xác tuyệt đối theo _pinchTargetPageIndex và _pinchTargetNormX
                    int targetIdx = Math.Clamp(_pinchTargetPageIndex, 0, Math.Max(0, vm.Pages.Count - 1));
                    double accX = 0;
                    for (int i = 0; i < targetIdx && i < vm.Pages.Count; i++)
                    {
                        var p = vm.Pages[i];
                        accX += p.DisplayWidth + p.PageMargin.Left + p.PageMargin.Right;
                    }

                    var targetItem = (targetIdx >= 0 && targetIdx < vm.Pages.Count) ? vm.Pages[targetIdx] : null;
                    double itemW = targetItem?.DisplayWidth ?? 900;
                    double itemH = targetItem?.DisplayHeight ?? 1350;

                    double docX = accX + (_pinchTargetNormX * itemW);
                    targetOffsetX = Math.Max(0, docX - _lastPinchPivotInSv.X);

                    if (itemH > sv.Viewport.Height)
                    {
                        double docY = _pinchTargetNormY * itemH;
                        targetOffsetY = Math.Max(0, docY - _lastPinchPivotInSv.Y);
                    }
                    else
                    {
                        targetOffsetY = 0;
                    }
                }
                else
                {
                    double newDocX = _pinchStartDocX * zoomRatio;
                    double newDocY = _pinchStartDocY * zoomRatio;
                    targetOffsetX = newDocX - _lastPinchPivotInSv.X;
                    targetOffsetY = newDocY - _lastPinchPivotInSv.Y;
                }

                double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                _isProgrammaticScroll = true;
                sv.Offset = new Vector(Math.Clamp(targetOffsetX, 0, maxX), Math.Clamp(targetOffsetY, 0, maxY));
                _isProgrammaticScroll = false;

                double capturedX = targetOffsetX;
                double capturedY = targetOffsetY;
                Dispatcher.UIThread.Post(() =>
                {
                    if (sv != null)
                    {
                        double mX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                        double mY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(Math.Clamp(capturedX, 0, mX), Math.Clamp(capturedY, 0, mY));
                        _isProgrammaticScroll = false;
                    }
                }, DispatcherPriority.Render);
            }
        }
    }

    private void PreloadViewportPages(ComicReaderViewModel vm, int centerIndex)
    {
        int safeCenter = Math.Clamp(centerIndex, 0, Math.Max(0, vm.Pages.Count - 1));
        int start = Math.Max(0, safeCenter - 3);
        int end = Math.Min(vm.Pages.Count, safeCenter + 4);
        for (int i = start; i < end; i++)
        {
            if (!vm.Pages[i].IsLoaded)
            {
                _ = vm.EnsureSinglePageLoadedAsync(vm.Pages[i]);
            }
        }
        vm.TriggerPrefetch(safeCenter);
    }

    /// <summary>
    /// Thu phóng có neo vị trí đọc (Zoom with Anchor):
    /// Giữ nguyên trang và tâm màn hình hiện tại khi zoom bằng phím tắt Ctrl +/- hoặc phím tắt tùy chỉnh,
    /// loại bỏ hoàn toàn hiện tượng vừa zoom vừa bị tua trang lùi/tới.
    /// </summary>
    public void ZoomWithAnchor(bool zoomIn)
    {
        if (DataContext is not ComicReaderViewModel vm || vm.Pages.Count == 0) return;

        double oldZoom = vm.ZoomLevel;
        double newZoom = Math.Clamp(Math.Round(zoomIn ? oldZoom + 0.2 : oldZoom - 0.2, 2), 0.25, 8.0);
        if (Math.Abs(newZoom - oldZoom) < 0.005) return;

        ShowFloatingZoomBadge(newZoom);
        _floatingZoomBadgeTimer?.Stop();
        _floatingZoomBadgeTimer?.Start();

        int savedPageIndex = Math.Clamp(vm.CurrentPageIndex, 0, vm.Pages.Count - 1);
        double ratio = newZoom / Math.Max(0.1, oldZoom);

        _isProgrammaticScroll = true;
        _suppressScrollChangedUntilTick = Environment.TickCount64 + 400;

        if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
        {
            var sv = GetReaderScrollViewer();
            if (sv != null)
            {
                double anchorViewportY = sv.Viewport.Height > 0 ? sv.Viewport.Height * 0.5 : 300.0;
                double currentDocY = sv.Offset.Y + anchorViewportY;
                double targetDocY = currentDocY * ratio;
                double targetOffsetY = targetDocY - anchorViewportY;

                vm.ZoomLevel = newZoom;

                double totalDocHeight = 0;
                for (int i = 0; i < vm.Pages.Count; i++)
                {
                    var p = vm.Pages[i];
                    totalDocHeight += p.DisplayHeight + p.PageMargin.Top + p.PageMargin.Bottom;
                }
                double maxOffsetY = Math.Max(0, totalDocHeight - sv.Viewport.Height);
                sv.Offset = new Vector(sv.Offset.X, Math.Clamp(targetOffsetY, 0, maxOffsetY));
            }
            else
            {
                vm.ZoomLevel = newZoom;
            }
        }
        else if (vm.IsScrollMode && vm.IsHorizontalScrollMode)
        {
            var sv = GetReaderScrollViewer();
            if (sv != null)
            {
                double anchorViewportX = sv.Viewport.Width > 0 ? sv.Viewport.Width * 0.5 : 400.0;
                double currentDocX = sv.Offset.X + anchorViewportX;
                double targetDocX = currentDocX * ratio;
                double targetOffsetX = targetDocX - anchorViewportX;

                vm.ZoomLevel = newZoom;

                double totalDocWidth = 0;
                for (int i = 0; i < vm.Pages.Count; i++)
                {
                    var p = vm.Pages[i];
                    totalDocWidth += p.DisplayWidth + p.PageMargin.Left + p.PageMargin.Right;
                }
                double maxOffsetX = Math.Max(0, totalDocWidth - sv.Viewport.Width);
                sv.Offset = new Vector(Math.Clamp(targetOffsetX, 0, maxOffsetX), sv.Offset.Y);
            }
            else
            {
                vm.ZoomLevel = newZoom;
            }
        }
        else
        {
            var flipSv = GetFlipScrollViewer();
            if (flipSv != null)
            {
                double anchorX = flipSv.Viewport.Width * 0.5;
                double anchorY = flipSv.Viewport.Height * 0.5;
                double targetX = (flipSv.Offset.X + anchorX) * ratio - anchorX;
                double targetY = (flipSv.Offset.Y + anchorY) * ratio - anchorY;

                vm.ZoomLevel = newZoom;

                double maxX = Math.Max(0, flipSv.Extent.Width - flipSv.Viewport.Width);
                double maxY = Math.Max(0, flipSv.Extent.Height - flipSv.Viewport.Height);
                flipSv.Offset = new Vector(Math.Clamp(targetX, 0, maxX), Math.Clamp(targetY, 0, maxY));
            }
            else
            {
                vm.ZoomLevel = newZoom;
            }
        }

        if (savedPageIndex >= 0 && savedPageIndex < vm.Pages.Count)
        {
            vm.CurrentPageIndex = savedPageIndex;
        }
        _isProgrammaticScroll = false;
    }

    /// <summary>
    /// Thực hiện thao tác Hold and Drag cuộn trang mượt mà từ startPoint tới endPoint.
    /// Trả về true nếu cuộn thành công và hoàn toàn không bị kích hoạt nhầm sang Pinch Zoom.
    /// </summary>
    public bool PerformHoldAndDrag(Point startPoint, Point endPoint, int stepCount = 5)
    {
        if (DataContext is not ComicReaderViewModel vm) return false;

        // Bắt đầu Drag: đảm bảo sạch sẽ
        _activePointers.Clear();
        _pointerLastSeenTicks.Clear();
        _isPinching = false;

        int pointerId = 999;
        long now = Environment.TickCount64;
        _activePointers[pointerId] = startPoint;
        _pointerLastSeenTicks[pointerId] = now;

        _pointerPressPoint = startPoint;
        _pointerPressTick = now;
        _panStartPoint = startPoint;
        _panLastPoint = startPoint;
        _panStartTick = now;
        _lastPanMoveTick = now;
        _isPanHolding = true;
        _isPanDragging = true;
        _isPointerTapCandidate = false;

        for (int i = 1; i <= stepCount; i++)
        {
            double t = (double)i / stepCount;
            Point curPt = new Point(
                startPoint.X + (endPoint.X - startPoint.X) * t,
                startPoint.Y + (endPoint.Y - startPoint.Y) * t
            );

            double deltaX = curPt.X - _panLastPoint.X;
            double deltaY = curPt.Y - _panLastPoint.Y;

            _panLastPoint = curPt;
            _activePointers[pointerId] = curPt;
            _pointerLastSeenTicks[pointerId] = Environment.TickCount64;

            if (_isPinching)
            {
                // Nếu bị kích hoạt pinch trong lúc drag 1 ngón tay -> Lỗi!
                return false;
            }

            if (vm.IsScrollMode)
            {
                var scrollViewer = GetReaderScrollViewer();
                if (scrollViewer != null)
                {
                    double effectiveDeltaX = (vm.IsHorizontalScrollMode && vm.IsRightToLeft) ? -deltaX : deltaX;
                    double newX = scrollViewer.Offset.X - effectiveDeltaX;
                    double newY = scrollViewer.Offset.Y - deltaY;
                    double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                    double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
                    scrollViewer.Offset = new Vector(Math.Clamp(newX, 0, maxX), Math.Clamp(newY, 0, maxY));
                }
            }
        }

        // Kết thúc Drag (Release)
        _isPanHolding = false;
        _isPanDragging = false;
        _activePointers.Clear();
        _pointerLastSeenTicks.Clear();

        return !_isPinching;
    }

    private static double Distance(Point p1, Point p2)
    {
        double dx = p1.X - p2.X;
        double dy = p1.Y - p2.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private void ShowFloatingZoomBadge(double zoomLevel)
    {
        _floatingZoomBadgeTimer?.Stop();
        var badge = this.FindControl<Border>("FloatingZoomBadgeBorder");
        var textBlock = this.FindControl<TextBlock>("FloatingZoomBadgeTextBlock");
        if (badge != null && textBlock != null)
        {
            textBlock.Text = $"{Math.Round(zoomLevel * 100)}%";
            badge.IsVisible = true;
            badge.Opacity = 1.0;
        }
    }

    public ComicReaderControl()
    {
        InitializeComponent();

        _kineticTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _kineticTimer.Tick += OnKineticTimerTick;

        _singleTapTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(280) // 280ms siêu nhạy chuẩn Android Touch
        };
        _singleTapTimer.Tick += (s, e) =>
        {
            _singleTapTimer.Stop();
            if (DataContext is ComicReaderViewModel vm)
            {
                // Khi bật phím ảo Page Button Area (nút - và + ở dải dưới), hoặc khi tắt 9 Vùng Chạm (mặc định):
                // Toàn bộ màn hình đọc truyện khi tap đơn chỉ dùng để Bật/Tắt thanh công cụ (HUD),
                // triệt tiêu hoàn toàn lỗi vô tình nhảy previous / next page khi chạm dọc 2 bên mép trái/phải.
                if (vm.IsTapZonesEnabled && !vm.IsPageButtonAreaEnabled)
                {
                    Handle9ZoneTap(vm, _lastTapPoint);
                }
                else
                {
                    vm.ToggleOverlay();
                }
            }
        };

        // Khởi tạo các Timers cho tính năng Auto-Scroll / Pan-Scroll Helper
        _holdScrollTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(1750) // Chạm giữ 1750ms trên Android/Touch (đã tăng thêm 1s theo yêu cầu)
        };
        _holdScrollTimer.Tick += OnHoldScrollTimerTick;

        _autoScrollLoopTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(OperatingSystem.IsAndroid() ? 10 : 8) // Khớp tần số quét 60-120Hz mượt mà không khựng giật
        };
        _autoScrollLoopTimer.Tick += OnAutoScrollLoopTick;

        _autoScrollRenderTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(OperatingSystem.IsAndroid() ? 10 : 8) // Khớp tần số quét 60-120Hz mượt mà không khựng giật
        };
        _autoScrollRenderTimer.Tick += OnAutoScrollRenderTick;

        _autoScrollFadeTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromSeconds(2.5) // Tự động đóng hoặc thu nhỏ sau 2.5s nếu nhấc tay không chạm tiếp
        };
        _autoScrollFadeTimer.Tick += (s, e) =>
        {
            _autoScrollFadeTimer.Stop();
            var configPanel = this.FindControl<Border>("AutoScrollConfigPanel");
            if (configPanel != null && configPanel.IsVisible) return; // Đang mở bảng tùy chỉnh thì không ẩn

            bool isCurrentlyAutoScrolling = DataContext is ComicReaderViewModel vm && vm.IsAutoScrolling;
            if (isCurrentlyAutoScrolling && _showMiniFloatIconWhenAutoScrolling)
            {
                CollapseToMiniFloatIcon();
                return;
            }

            if (_isAutoScrollActive && !_isAutoScrollInteracting && (OperatingSystem.IsAndroid() || e is not null))
            {
                DeactivateAutoScrollHelper();
            }
        };

        LoadAutoScrollSettings();
        ApplyAutoScrollAppearance();

        _floatingZoomBadgeTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(1000)
        };
        _floatingZoomBadgeTimer.Tick += (s, e) =>
        {
            _floatingZoomBadgeTimer.Stop();
            var badge = this.FindControl<Border>("FloatingZoomBadgeBorder");
            if (badge != null)
            {
                badge.Opacity = 0;
                badge.IsVisible = false;
            }
        };

        DataContextChanged += OnReaderDataContextChanged;
        ComicDownloaderGMTPC.Services.ThermalAndPowerOptimizationService.Instance.ThermalThrottlingChanged += OnThermalThrottlingChanged;

        // Lắng nghe sự kiện cuộn trên ListBox để cập nhật trang đang đọc và lưu tiến độ
        AddHandler(ScrollViewer.ScrollChangedEvent, OnReaderScrollChanged, RoutingStrategies.Bubble);

        void AttachUnselect(string name)
        {
            var lb = this.FindControl<ListBox>(name);
            if (lb != null)
            {
                lb.SelectionChanged += (s, e) =>
                {
                    if (lb.SelectedItem != null) lb.SelectedItem = null;
                };
            }
        }
        AttachUnselect("VerticalReaderListBox");
        AttachUnselect("HorizontalReaderListBox");

        // Lắng nghe chạm / click / kéo trên vùng đọc truyện để Hold & Drag Scroll hoặc bật/tắt Overlay kiểu ComicScreen
        var viewport = this.FindControl<Panel>("ReaderViewportPanel");
        if (viewport != null)
        {
            viewport.AddHandler(PointerPressedEvent, OnViewportPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            viewport.AddHandler(PointerMovedEvent, OnViewportPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
            viewport.AddHandler(PointerReleasedEvent, OnViewportPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
            viewport.AddHandler(PointerCaptureLostEvent, OnViewportPointerCaptureLost, RoutingStrategies.Tunnel, handledEventsToo: true);
            viewport.AddHandler(PointerWheelChangedEvent, OnViewportPointerWheelChanged, RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        // Lắng nghe vuốt ngang (Swipe) trên thanh công cụ 10 nút (Button 1-5 ↔ Button 6-10)
        var toolbar = this.FindControl<Border>("SwipeableToolbarBorder");
        if (toolbar != null)
        {
            toolbar.AddHandler(PointerPressedEvent, OnToolbarPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            toolbar.AddHandler(PointerMovedEvent, OnToolbarPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
            toolbar.AddHandler(PointerReleasedEvent, OnToolbarPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        // Lắng nghe kéo trực tiếp trên khung cắt lề Margin Crop (Button 4)
        var cropPanel = this.FindControl<Panel>("MarginCropInteractivePanel");
        if (cropPanel != null)
        {
            cropPanel.AddHandler(PointerPressedEvent, OnCropPanelPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            cropPanel.AddHandler(PointerMovedEvent, OnCropPanelPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
            cropPanel.AddHandler(PointerReleasedEvent, OnCropPanelPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        // Lắng nghe trực tiếp thao tác kéo thanh trượt trang của người dùng (tránh vòng lặp TwoWay với ScrollViewer)
        var scrubber = this.FindControl<Slider>("PageScrubberSlider");
        if (scrubber != null)
        {
            scrubber.AddHandler(PointerPressedEvent, OnScrubberPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            scrubber.AddHandler(PointerReleasedEvent, OnScrubberPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
            scrubber.AddHandler(PointerCaptureLostEvent, OnScrubberPointerCaptureLost, RoutingStrategies.Tunnel, handledEventsToo: true);
            scrubber.PropertyChanged += OnScrubberPropertyChanged;
        }

        AddHandler(KeyDownEvent, OnControlKeyDown, RoutingStrategies.Tunnel);

        Focusable = true;
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => this.Focus(), DispatcherPriority.Input);
        Loaded += (_, _) =>
        {
            Dispatcher.UIThread.Post(() => this.Focus(), DispatcherPriority.Input);
            if (OperatingSystem.IsAndroid())
            {
                var vlb = this.FindControl<ListBox>("VerticalReaderListBox");
                vlb?.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden);
                var hlb = this.FindControl<ListBox>("HorizontalReaderListBox");
                hlb?.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden);
                var flipSv = this.FindControl<ScrollViewer>("FlipModeScrollViewer");
                if (flipSv != null) flipSv.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;
            }
        };
    }

    /// <summary>
    /// Cho phép ComicReaderWindow chuyển tiếp trực tiếp sự kiện phím tắt (Tunnel KeyDown) xuống UserControl
    /// ngay khi vừa mở FullScreen mà người dùng chưa cần click chuột.
    /// </summary>
    public void HandleKeyDownFromHost(KeyEventArgs e)
    {
        _lastUserScrollInputTick = Environment.TickCount64;
        _isProgrammaticScroll = false;
        _suppressScrollChangedUntilTick = 0;
        OnControlKeyDown(this, e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty && DataContext is ComicReaderViewModel vm)
        {
            var b = Bounds;
            if (b.Width > 0 && b.Height > 0)
            {
                int savedPage = vm.CurrentPageIndex;
                _suppressScrollChangedUntilTick = Environment.TickCount64 + 800;
                vm.UpdateViewportDimensions(b.Width, b.Height);
                if (savedPage >= 0 && savedPage < vm.Pages.Count)
                {
                    vm.CurrentPageIndex = savedPage;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (DataContext is ComicReaderViewModel currentVm && savedPage >= 0 && savedPage < currentVm.Pages.Count)
                        {
                            OnVmScrollToPageRequested(savedPage);
                        }
                    }, DispatcherPriority.Loaded);
                }
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ComicDownloaderGMTPC.Services.ThermalAndPowerOptimizationService.Instance.ThermalThrottlingChanged -= OnThermalThrottlingChanged;
        ResetIsolatedZoom(false);
        StopKineticScroll();
        DeactivateAutoScrollHelper();
        DeactivateWebScroll();
        StopSmoothAutoScroll();
    }

    private void OnThermalThrottlingChanged(bool isThrottled)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (isThrottled)
            {
                // Máy đang nóng (> 40°C): Tự động hạ xung nhịp render timer xuống 30 FPS và dùng LowQuality interpolation để hạ nhiệt ngay lập tức
                _autoScrollRenderTimer.Interval = TimeSpan.FromMilliseconds(33);
                _autoScrollLoopTimer.Interval = TimeSpan.FromMilliseconds(33);
                SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality);
            }
            else
            {
                // Máy đã nguội mát: Khôi phục FPS mượt mà
                _autoScrollRenderTimer.Interval = TimeSpan.FromMilliseconds(OperatingSystem.IsAndroid() ? 22 : 16);
                _autoScrollLoopTimer.Interval = TimeSpan.FromMilliseconds(OperatingSystem.IsAndroid() ? 25 : 16);
                SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
            }
        });
    }

    public ListBox? GetActiveReaderListBox()
    {
        if (DataContext is ComicReaderViewModel vm && vm.IsHorizontalScrollMode)
            return this.FindControl<ListBox>("HorizontalReaderListBox");
        return this.FindControl<ListBox>("VerticalReaderListBox");
    }

    public ScrollViewer? GetReaderScrollViewer()
    {
        if (DataContext is ComicReaderViewModel vm && vm.IsHorizontalScrollMode)
        {
            if (_cachedHorizontalScrollViewer != null && _cachedHorizontalScrollViewer.IsAttachedToVisualTree())
                return _cachedHorizontalScrollViewer;
            var lbH = this.FindControl<ListBox>("HorizontalReaderListBox");
            _cachedHorizontalScrollViewer = lbH?.FindDescendantOfType<ScrollViewer>();
            return _cachedHorizontalScrollViewer;
        }
        else
        {
            if (_cachedVerticalScrollViewer != null && _cachedVerticalScrollViewer.IsAttachedToVisualTree())
                return _cachedVerticalScrollViewer;
            var lbV = this.FindControl<ListBox>("VerticalReaderListBox");
            _cachedVerticalScrollViewer = lbV?.FindDescendantOfType<ScrollViewer>();
            return _cachedVerticalScrollViewer;
        }
    }

    private ScrollViewer? GetFlipScrollViewer()
    {
        if (_cachedFlipScrollViewer != null)
            return _cachedFlipScrollViewer;
        _cachedFlipScrollViewer = this.FindControl<ScrollViewer>("FlipModeScrollViewer");
        return _cachedFlipScrollViewer;
    }

    private void SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode mode)
    {
        try
        {
            // Luôn đảm bảo HighQuality để ảnh truyện và chữ thoại luôn sắc nét 100% không mờ nhòe
            var targetMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality;
            var lbV = this.FindControl<ListBox>("VerticalReaderListBox");
            if (lbV != null) Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(lbV, targetMode);
            var lbH = this.FindControl<ListBox>("HorizontalReaderListBox");
            if (lbH != null) Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(lbH, targetMode);
        }
        catch { }
    }

    private void StopKineticScroll()
    {
        _kineticTimer.Stop();
        _kineticStopwatch.Reset();
        _kineticVelocityX = 0;
        _kineticVelocityY = 0;
        SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
    }

    // =========================================================================
    // HỆ THỐNG PHƯƠNG THỨC ĐIỀU KHIỂN AUTO-SCROLL / PAN-SCROLL HELPER (ẢNH 1 & ẢNH 2)
    // =========================================================================
    private void OnHoldScrollTimerTick(object? sender, EventArgs e)
    {
        _holdScrollTimer.Stop();
        if (DataContext is not ComicReaderViewModel vm) return;
        if (!vm.IsScrollMode) return;

        // Giữ đủ 2.0s vào giữa màn hình trên Android -> Bật scroll button (1)
        _isPointerTapCandidate = false;
        _isPanHolding = false;
        _isPanDragging = false;
        _lastTapTick = 0;
        _singleTapTimer.Stop();

        ActivateAutoScrollHelper(_holdScrollCandidatePoint);
        _isAutoScrollInteracting = true;
    }

    private void ActivateAutoScrollHelper(Point anchorPoint)
    {
        if (DataContext is not ComicReaderViewModel vm) return;
        if (!vm.IsScrollMode) return;

        StopKineticScroll();
        _isAutoScrollActive = true;
        _autoScrollAnchor = anchorPoint;
        _autoScrollVx = 0;
        _autoScrollVy = 0;
        _autoScrollHelperStopwatch.Restart();
        _autoScrollFadeTimer.Stop();
        SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);

        HideMiniFloatIcon();
        var canvas = this.FindControl<Canvas>("AutoScrollCanvas");
        var border = this.FindControl<Border>("AutoScrollIndicatorBorder");
        if (canvas != null && border != null)
        {
            ApplyAutoScrollAppearance();

            double halfH = border.Height / 2.0;
            // Đặt nút scroll ở sát rìa phải (Right Edge) để không bị bàn tay che khuất
            double marginR = 12.0;
            double left = Math.Max(0, Bounds.Width - border.Width - marginR);
            double top = Math.Clamp(anchorPoint.Y - halfH, 60.0, Math.Max(60.0, Bounds.Height - border.Height - 60.0));
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            _lastAutoScrollHelperTop = top;
            border.IsVisible = true;
            canvas.IsVisible = true;

            // Neo anchor trực tiếp vào tâm của icon helper trên màn hình (chống trượt và nhận ngay lần chạm đầu)
            _autoScrollAnchor = new Point(left + border.Width / 2.0, top + border.Height / 2.0);
        }

        var configToggleBtn = this.FindControl<Button>("AutoScrollConfigToggleBtn");
        if (configToggleBtn != null)
        {
            configToggleBtn.IsVisible = OperatingSystem.IsAndroid();
        }

        UpdateSpeedDisplayAndButtons();
        UpdateAutoScrollVisualState(0, 0);
        // Tối ưu năng lượng: Không kích hoạt _autoScrollLoopTimer chạy không tải khi vận tốc = 0
    }

    private void DeactivateAutoScrollHelper()
    {
        _isAutoScrollActive = false;
        _isAutoScrollInteracting = false;
        _autoScrollVx = 0;
        _autoScrollVy = 0;
        _autoScrollHelperStopwatch.Reset();
        _holdScrollTimer.Stop();
        _autoScrollLoopTimer.Stop();
        _autoScrollFadeTimer.Stop();
        SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);

        var canvas = this.FindControl<Canvas>("AutoScrollCanvas");
        if (canvas != null)
        {
            canvas.IsVisible = false;
        }

        var border = this.FindControl<Border>("AutoScrollIndicatorBorder");
        if (border != null)
        {
            border.IsVisible = false;
        }

        HideMiniFloatIcon();

        var configToggleBtn = this.FindControl<Button>("AutoScrollConfigToggleBtn");
        if (configToggleBtn != null)
        {
            configToggleBtn.IsVisible = false;
        }
        var configPanel = this.FindControl<Border>("AutoScrollConfigPanel");
        if (configPanel != null)
        {
            configPanel.IsVisible = false;
        }
    }

    private void ActivateWebScroll(Point anchorPoint)
    {
        _isWebScrollActive = true;
        _webScrollAnchor = anchorPoint;
        _webScrollVelocityY = 0;
        _webScrollVelocityX = 0;

        if (_webScrollTimer == null)
        {
            _webScrollTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(8), DispatcherPriority.Render, OnWebScrollTick);
        }
        _webScrollStopwatch.Restart();
        _webScrollTimer.Start();
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.ShowTransientToast("🧭 Bật cuộn chuột kiểu Web (Di chuột xa để cuộn nhanh)", 2000);
        }
    }

    private void DeactivateWebScroll()
    {
        if (!_isWebScrollActive) return;
        _isWebScrollActive = false;
        _webScrollVelocityY = 0;
        _webScrollVelocityX = 0;
        _webScrollTimer?.Stop();
        _webScrollStopwatch.Reset();
    }

    private void OnWebScrollTick(object? sender, EventArgs e)
    {
        if (!_isWebScrollActive || DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode)
        {
            DeactivateWebScroll();
            return;
        }

        var sv = GetReaderScrollViewer();
        if (sv == null) return;

        double dt = Math.Clamp(_webScrollStopwatch.Elapsed.TotalSeconds, 0.001, 0.040);
        _webScrollStopwatch.Restart();
        double stepFactor = dt * 60.0;

        if (!vm.IsHorizontalScrollMode)
        {
            if (Math.Abs(_webScrollVelocityY) < 0.05) return;
            double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
            if (maxY <= 0) return;

            double diffY = Math.Abs(sv.Offset.Y - _subpixelScrollOffsetY);
            if (diffY > 4.0)
            {
                _subpixelScrollOffsetY = sv.Offset.Y;
            }

            double targetY = _subpixelScrollOffsetY + _webScrollVelocityY * stepFactor;
            if (targetY >= maxY && _webScrollVelocityY > 0)
            {
                if (vm.IsContinuousChaptersMode && vm.CanGoNextChapter)
                {
                    if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: true))
                    {
                        _subpixelScrollOffsetY = 0;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(sv.Offset.X, 0);
                        _isProgrammaticScroll = false;
                        _hasPreloadedNextInCurrentChapter = false;
                        _hasPreloadedPrevInCurrentChapter = false;
                        return;
                    }
                }
                targetY = maxY;
            }
            else if (targetY <= 0 && _webScrollVelocityY < 0)
            {
                if (vm.IsContinuousChaptersMode && vm.CanGoPrevChapter)
                {
                    if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: false))
                    {
                        double newMaxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                        _subpixelScrollOffsetY = newMaxY;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(sv.Offset.X, newMaxY);
                        _isProgrammaticScroll = false;
                        _hasPreloadedNextInCurrentChapter = false;
                        _hasPreloadedPrevInCurrentChapter = false;
                        return;
                    }
                }
                targetY = 0;
            }

            _subpixelScrollOffsetY = Math.Clamp(targetY, 0, maxY);
            _isProgrammaticScroll = true;
            sv.Offset = new Vector(sv.Offset.X, _subpixelScrollOffsetY);
            _isProgrammaticScroll = false;
        }
        else
        {
            if (Math.Abs(_webScrollVelocityX) < 0.05) return;
            double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
            if (maxX <= 0) return;

            double diffX = Math.Abs(sv.Offset.X - _subpixelScrollOffsetX);
            if (diffX > 4.0)
            {
                _subpixelScrollOffsetX = sv.Offset.X;
            }

            double targetX = _subpixelScrollOffsetX + _webScrollVelocityX * stepFactor;
            if (targetX >= maxX && _webScrollVelocityX > 0)
            {
                if (vm.IsContinuousChaptersMode && vm.CanGoNextChapter)
                {
                    if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: true))
                    {
                        double newTargetX = vm.IsRightToLeft ? Math.Max(0, sv.Extent.Width - sv.Viewport.Width) : 0;
                        _subpixelScrollOffsetX = newTargetX;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(newTargetX, sv.Offset.Y);
                        _isProgrammaticScroll = false;
                        return;
                    }
                }
                targetX = maxX;
            }
            else if (targetX <= 0 && _webScrollVelocityX < 0)
            {
                if (vm.IsContinuousChaptersMode && vm.CanGoPrevChapter)
                {
                    if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: false))
                    {
                        double newTargetX = vm.IsRightToLeft ? 0 : Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                        _subpixelScrollOffsetX = newTargetX;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(newTargetX, sv.Offset.Y);
                        _isProgrammaticScroll = false;
                        return;
                    }
                }
                targetX = 0;
            }

            _subpixelScrollOffsetX = Math.Clamp(targetX, 0, maxX);
            _isProgrammaticScroll = true;
            sv.Offset = new Vector(_subpixelScrollOffsetX, sv.Offset.Y);
            _isProgrammaticScroll = false;
        }
    }

    #region [SEC-READER-AUTOSCROLL-SETTINGS]
    private static double _autoScrollButtonSize = 48.0;
    private static double _autoScrollButtonOpacity = 0.65;
    private static double _autoScrollSpeedMultiplier = 1.0;
    private static bool _showSpeedButtonsOnScrollHelper = true;
    private static bool _showMiniFloatIconWhenAutoScrolling = true;
    private double _lastAutoScrollHelperTop = 160.0;
    private static readonly string AutoScrollSettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ComicDownloaderGMTPC",
        "autoscroll_settings.json");

    private static void LoadAutoScrollSettings()
    {
        try
        {
            if (File.Exists(AutoScrollSettingsPath))
            {
                var json = File.ReadAllText(AutoScrollSettingsPath);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("size", out var sProp) && sProp.TryGetDouble(out var s))
                {
                    _autoScrollButtonSize = Math.Clamp(s, 30.0, 80.0);
                }
                if (doc.RootElement.TryGetProperty("opacity", out var oProp) && oProp.TryGetDouble(out var o))
                {
                    _autoScrollButtonOpacity = Math.Clamp(o, 0.2, 1.0);
                }
                if (doc.RootElement.TryGetProperty("speed", out var spProp) && spProp.TryGetDouble(out var sp))
                {
                    _autoScrollSpeedMultiplier = Math.Clamp(Math.Round(sp * 5.0) / 5.0, 0.2, 4.0);
                }
                if (doc.RootElement.TryGetProperty("showSpeedBtns", out var sbProp))
                {
                    _showSpeedButtonsOnScrollHelper = sbProp.GetBoolean();
                }
                if (doc.RootElement.TryGetProperty("showMiniFloat", out var mfProp))
                {
                    _showMiniFloatIconWhenAutoScrolling = mfProp.GetBoolean();
                }
                else
                {
                    _showMiniFloatIconWhenAutoScrolling = true;
                }
            }
        }
        catch { }
    }

    private static void SaveAutoScrollSettings()
    {
        try
        {
            var dir = Path.GetDirectoryName(AutoScrollSettingsPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = $"{{\"size\":{_autoScrollButtonSize:F1},\"opacity\":{_autoScrollButtonOpacity:F2},\"speed\":{_autoScrollSpeedMultiplier:F1},\"showSpeedBtns\":{(_showSpeedButtonsOnScrollHelper ? "true" : "false")},\"showMiniFloat\":{(_showMiniFloatIconWhenAutoScrolling ? "true" : "false")}}}";
            File.WriteAllText(AutoScrollSettingsPath, json);
        }
        catch { }
    }

    private void ApplyAutoScrollAppearance()
    {
        var border = this.FindControl<Border>("AutoScrollIndicatorBorder");
        if (border != null)
        {
            var speedContainer = this.FindControl<Grid>("AutoScrollSpeedContainer");
            var speedSep = this.FindControl<Border>("AutoScrollSpeedSeparator");
            if (speedContainer != null) speedContainer.IsVisible = _showSpeedButtonsOnScrollHelper;
            if (speedSep != null) speedSep.IsVisible = _showSpeedButtonsOnScrollHelper;

            double baseWidth = _autoScrollButtonSize;
            border.Width = _showSpeedButtonsOnScrollHelper ? baseWidth + 28.0 : baseWidth;
            border.Height = _autoScrollButtonSize * 1.35;
            border.Opacity = _autoScrollButtonOpacity;

            double marginR = 12.0;
            double left = Math.Max(0, Bounds.Width - border.Width - marginR);
            Canvas.SetLeft(border, left);
        }

        var miniBorder = this.FindControl<Border>("AutoScrollMiniFloatBorder");
        if (miniBorder != null)
        {
            miniBorder.Opacity = _autoScrollButtonOpacity;
        }
    }

    private void UpdateConfigButtonsHighlight()
    {
        UpdatePillState(this.FindControl<Button>("BtnScrollSizeSmall"), _autoScrollButtonSize <= 38.0);
        UpdatePillState(this.FindControl<Button>("BtnScrollSizeMedium"), _autoScrollButtonSize > 38.0 && _autoScrollButtonSize <= 52.0);
        UpdatePillState(this.FindControl<Button>("BtnScrollSizeLarge"), _autoScrollButtonSize > 52.0);

        UpdatePillState(this.FindControl<Button>("BtnScrollOp30"), Math.Abs(_autoScrollButtonOpacity - 0.30) < 0.10);
        UpdatePillState(this.FindControl<Button>("BtnScrollOp50"), Math.Abs(_autoScrollButtonOpacity - 0.50) < 0.10);
        UpdatePillState(this.FindControl<Button>("BtnScrollOp75"), Math.Abs(_autoScrollButtonOpacity - 0.75) < 0.10);
        UpdatePillState(this.FindControl<Button>("BtnScrollOp100"), Math.Abs(_autoScrollButtonOpacity - 1.00) < 0.10);

        var chkSpeed = this.FindControl<CheckBox>("ChkShowSpeedButtonsOnScrollHelper");
        if (chkSpeed != null)
        {
            chkSpeed.IsChecked = _showSpeedButtonsOnScrollHelper;
        }

        var chkMiniFloat = this.FindControl<CheckBox>("ChkShowMiniFloatIcon");
        if (chkMiniFloat != null)
        {
            chkMiniFloat.IsChecked = _showMiniFloatIconWhenAutoScrolling;
        }

        UpdateSpeedDisplayAndButtons();
    }

    private void UpdateSpeedDisplayAndButtons()
    {
        var txt = this.FindControl<TextBlock>("TxtScrollSpeedVal");
        if (txt != null)
        {
            txt.Text = $"{_autoScrollSpeedMultiplier:F1}x";
        }

        var indicatorTxt = this.FindControl<TextBlock>("AutoScrollIndicatorSpeedText");
        if (indicatorTxt != null)
        {
            indicatorTxt.Text = $"{_autoScrollSpeedMultiplier:F1}x";
        }

        var slider = this.FindControl<Slider>("SliderScrollSpeed");
        if (slider != null && Math.Abs(slider.Value - _autoScrollSpeedMultiplier) > 0.05)
        {
            slider.Value = _autoScrollSpeedMultiplier;
        }

        UpdatePillState(this.FindControl<Button>("BtnSpeedPreset02"), Math.Abs(_autoScrollSpeedMultiplier - 0.2) < 0.05);
        UpdatePillState(this.FindControl<Button>("BtnSpeedPreset06"), Math.Abs(_autoScrollSpeedMultiplier - 0.6) < 0.05);
        UpdatePillState(this.FindControl<Button>("BtnSpeedPreset10"), Math.Abs(_autoScrollSpeedMultiplier - 1.0) < 0.05);
        UpdatePillState(this.FindControl<Button>("BtnSpeedPreset20"), Math.Abs(_autoScrollSpeedMultiplier - 2.0) < 0.05);
        UpdatePillState(this.FindControl<Button>("BtnSpeedPreset40"), Math.Abs(_autoScrollSpeedMultiplier - 4.0) < 0.05);
    }

    private static void UpdatePillState(Button? btn, bool isSelected)
    {
        if (btn == null) return;
        if (isSelected)
        {
            btn.Background = new SolidColorBrush(Color.Parse("#38BDF8"));
            btn.Foreground = new SolidColorBrush(Color.Parse("#0F172A"));
            btn.FontWeight = FontWeight.Bold;
        }
        else
        {
            btn.Background = new SolidColorBrush(Color.Parse("#1E293B"));
            btn.Foreground = new SolidColorBrush(Color.Parse("#CBD5E1"));
            btn.FontWeight = FontWeight.Normal;
        }
    }

    private void OnToggleAutoScrollConfigClick(object? sender, RoutedEventArgs e)
    {
        var configPanel = this.FindControl<Border>("AutoScrollConfigPanel");
        if (configPanel != null)
        {
            configPanel.IsVisible = !configPanel.IsVisible;
            if (configPanel.IsVisible)
            {
                _autoScrollFadeTimer.Stop();
                UpdateConfigButtonsHighlight();
                AttachSliderScrollSpeedEventOnce();
            }
        }
    }

    private void OnCloseAutoScrollConfigClick(object? sender, RoutedEventArgs e)
    {
        var configPanel = this.FindControl<Border>("AutoScrollConfigPanel");
        if (configPanel != null)
        {
            configPanel.IsVisible = false;
        }
    }

    private void OnOpenAutoScrollConfigFromMoreMenuClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.ActivePopup = string.Empty;
        }

        var configPanel = this.FindControl<Border>("AutoScrollConfigPanel");
        if (configPanel != null)
        {
            configPanel.IsVisible = true;
            UpdateConfigButtonsHighlight();
            AttachSliderScrollSpeedEventOnce();
        }

        // Hiển thị preview nút cuộn ở rìa phải để thấy trực tiếp thay đổi
        var canvas = this.FindControl<Canvas>("AutoScrollCanvas");
        var border = this.FindControl<Border>("AutoScrollIndicatorBorder");
        if (canvas != null && border != null)
        {
            ApplyAutoScrollAppearance();
            double halfH = border.Height > 0 ? border.Height / 2.0 : 24.0;
            double marginR = 12.0;
            double left = Math.Max(0, Bounds.Width - border.Width - marginR);
            double top = Math.Clamp(Bounds.Height / 2.0 - halfH, 60.0, Math.Max(60.0, Bounds.Height - border.Height - 60.0));
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            canvas.IsVisible = true;
            UpdateAutoScrollVisualState(0, 0);
        }
    }

    private bool _isSliderScrollSpeedEventAttached = false;
    private void AttachSliderScrollSpeedEventOnce()
    {
        if (_isSliderScrollSpeedEventAttached) return;
        var slider = this.FindControl<Slider>("SliderScrollSpeed");
        if (slider != null)
        {
            _isSliderScrollSpeedEventAttached = true;
            slider.PropertyChanged += (s, e) =>
            {
                if (e.Property == Slider.ValueProperty && slider.Value is double val)
                {
                    double snapped = Math.Clamp(Math.Round(val * 5.0) / 5.0, 0.2, 4.0);
                    if (Math.Abs(_autoScrollSpeedMultiplier - snapped) > 0.05)
                    {
                        _autoScrollSpeedMultiplier = snapped;
                        SaveAutoScrollSettings();
                        UpdateSpeedDisplayAndButtons();
                    }
                }
            };
        }
    }

    private void OnScrollSpeedMinusClick(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollSpeed(_autoScrollSpeedMultiplier - 0.2);
    }

    private void OnScrollSpeedPlusClick(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollSpeed(_autoScrollSpeedMultiplier + 0.2);
    }

    private void OnAutoScrollIndicatorSpeedPlusPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        _autoScrollFadeTimer.Stop();
        SetAutoScrollSpeed(_autoScrollSpeedMultiplier + 0.2);
        if (OperatingSystem.IsAndroid() && !_isAutoScrollInteracting)
        {
            _autoScrollFadeTimer.Start();
        }
    }

    private void OnAutoScrollIndicatorSpeedMinusPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        _autoScrollFadeTimer.Stop();
        SetAutoScrollSpeed(_autoScrollSpeedMultiplier - 0.2);
        if (OperatingSystem.IsAndroid() && !_isAutoScrollInteracting)
        {
            _autoScrollFadeTimer.Start();
        }
    }

    private void OnShowSpeedButtonsOnScrollHelperChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox chk)
        {
            _showSpeedButtonsOnScrollHelper = chk.IsChecked == true;
            SaveAutoScrollSettings();
            ApplyAutoScrollAppearance();
        }
    }

    private void CollapseToMiniFloatIcon()
    {
        var border = this.FindControl<Border>("AutoScrollIndicatorBorder");
        var miniBorder = this.FindControl<Border>("AutoScrollMiniFloatBorder");
        var canvas = this.FindControl<Canvas>("AutoScrollCanvas");
        var configToggleBtn = this.FindControl<Button>("AutoScrollConfigToggleBtn");
        var configPanel = this.FindControl<Border>("AutoScrollConfigPanel");

        if (configToggleBtn != null) configToggleBtn.IsVisible = false;
        if (configPanel != null) configPanel.IsVisible = false;
        if (border != null) border.IsVisible = false;

        if (miniBorder != null && canvas != null)
        {
            miniBorder.Opacity = _autoScrollButtonOpacity;
            double marginR = 12.0;
            double left = Math.Max(0, Bounds.Width - miniBorder.Width - marginR);
            double top = Math.Clamp(_lastAutoScrollHelperTop + 16.0, 60.0, Math.Max(60.0, Bounds.Height - miniBorder.Height - 60.0));
            Canvas.SetLeft(miniBorder, left);
            Canvas.SetTop(miniBorder, top);
            miniBorder.IsVisible = true;
            canvas.IsVisible = true;
        }
    }

    private void RestoreFullAutoScrollHelper()
    {
        var border = this.FindControl<Border>("AutoScrollIndicatorBorder");
        var miniBorder = this.FindControl<Border>("AutoScrollMiniFloatBorder");
        var canvas = this.FindControl<Canvas>("AutoScrollCanvas");
        var configToggleBtn = this.FindControl<Button>("AutoScrollConfigToggleBtn");

        if (miniBorder != null) miniBorder.IsVisible = false;

        if (border != null && canvas != null)
        {
            ApplyAutoScrollAppearance();
            double marginR = 12.0;
            double left = Math.Max(0, Bounds.Width - border.Width - marginR);
            double top = Math.Clamp(_lastAutoScrollHelperTop, 60.0, Math.Max(60.0, Bounds.Height - border.Height - 60.0));
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            border.IsVisible = true;
            canvas.IsVisible = true;
            _autoScrollAnchor = new Point(left + border.Width / 2.0, top + border.Height / 2.0);
        }

        if (configToggleBtn != null)
        {
            configToggleBtn.IsVisible = OperatingSystem.IsAndroid();
        }

        _isAutoScrollActive = true;
        _isAutoScrollInteracting = false;
        UpdateSpeedDisplayAndButtons();
        _autoScrollFadeTimer.Stop();
        _autoScrollFadeTimer.Start();
    }

    private void HideMiniFloatIcon()
    {
        var miniBorder = this.FindControl<Border>("AutoScrollMiniFloatBorder");
        if (miniBorder != null)
        {
            miniBorder.IsVisible = false;
        }
    }

    private void OnAutoScrollMiniFloatPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        RestoreFullAutoScrollHelper();
    }

    private void OnShowMiniFloatIconChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox chk)
        {
            _showMiniFloatIconWhenAutoScrolling = chk.IsChecked == true;
            SaveAutoScrollSettings();
            if (!_showMiniFloatIconWhenAutoScrolling)
            {
                HideMiniFloatIcon();
            }
        }
    }

    private void OnSpeedPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && double.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double val))
        {
            SetAutoScrollSpeed(val);
        }
    }

    private void SetAutoScrollSpeed(double speed)
    {
        _autoScrollSpeedMultiplier = Math.Clamp(Math.Round(speed * 5.0) / 5.0, 0.2, 4.0);
        SaveAutoScrollSettings();
        UpdateSpeedDisplayAndButtons();
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.ShowTransientToast($"⚡ Tốc độ cuộn: {_autoScrollSpeedMultiplier:F1}x");
        }
    }

    private void OnScrollSizeSmallClick(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollSize(36.0, "Nhỏ (36px)");
    }

    private void OnScrollSizeMediumClick(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollSize(48.0, "Vừa (48px)");
    }

    private void OnScrollSizeLargeClick(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollSize(60.0, "Lớn (60px)");
    }

    private void SetAutoScrollSize(double size, string label)
    {
        _autoScrollButtonSize = size;
        SaveAutoScrollSettings();
        ApplyAutoScrollAppearance();
        UpdateConfigButtonsHighlight();
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.ShowTransientToast($"📐 Kích thước nút cuộn: {label}");
        }
    }

    private void OnScrollOp30Click(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollOpacity(0.30, "30%");
    }

    private void OnScrollOp50Click(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollOpacity(0.50, "50%");
    }

    private void OnScrollOp75Click(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollOpacity(0.75, "75%");
    }

    private void OnScrollOp100Click(object? sender, RoutedEventArgs e)
    {
        SetAutoScrollOpacity(1.00, "100%");
    }

    private void SetAutoScrollOpacity(double opacity, string label)
    {
        _autoScrollButtonOpacity = opacity;
        SaveAutoScrollSettings();
        ApplyAutoScrollAppearance();
        UpdateConfigButtonsHighlight();
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.ShowTransientToast($"👁 Độ trong suốt nút cuộn: {label}");
        }
    }
    #endregion

    private void OnAutoScrollArrowUpPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode) return;

        _isAutoScrollInteracting = false;
        _autoScrollVx = 0;
        _autoScrollVy = 0;

        if (vm.IsAutoScrolling && vm.IsAutoScrollReversed)
        {
            vm.StopAutoScroll();
            UpdateAutoScrollVisualState(0, 0);
        }
        else
        {
            vm.IsOverlayVisible = false; // Tự động Full Screen khi bắt đầu cuộn
            vm.StartAutoScroll(true); // Cuộn lên
            UpdateAutoScrollVisualState(0, -60);
            _autoScrollFadeTimer.Stop();
            _autoScrollFadeTimer.Start();
        }
    }

    private void OnAutoScrollArrowDownPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode) return;

        _isAutoScrollInteracting = false;
        _autoScrollVx = 0;
        _autoScrollVy = 0;

        if (vm.IsAutoScrolling && !vm.IsAutoScrollReversed)
        {
            vm.StopAutoScroll();
            UpdateAutoScrollVisualState(0, 0);
        }
        else
        {
            vm.IsOverlayVisible = false; // Tự động Full Screen khi bắt đầu cuộn
            vm.StartAutoScroll(false); // Cuộn xuống
            UpdateAutoScrollVisualState(0, 60);
            _autoScrollFadeTimer.Stop();
            _autoScrollFadeTimer.Start();
        }
    }

    private void OnAutoScrollArrowLeftPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode) return;

        _isAutoScrollInteracting = false;
        _autoScrollVx = 0;
        _autoScrollVy = 0;

        if (vm.IsAutoScrolling && vm.IsAutoScrollReversed)
        {
            vm.StopAutoScroll();
            UpdateAutoScrollVisualState(0, 0);
        }
        else
        {
            vm.IsOverlayVisible = false; // Tự động Full Screen khi bắt đầu cuộn
            vm.StartAutoScroll(true); // Cuộn trái / lùi
            UpdateAutoScrollVisualState(-60, 0);
            _autoScrollFadeTimer.Stop();
            _autoScrollFadeTimer.Start();
        }
    }

    private void OnAutoScrollArrowRightPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode) return;

        _isAutoScrollInteracting = false;
        _autoScrollVx = 0;
        _autoScrollVy = 0;

        if (vm.IsAutoScrolling && !vm.IsAutoScrollReversed)
        {
            vm.StopAutoScroll();
            UpdateAutoScrollVisualState(0, 0);
        }
        else
        {
            vm.IsOverlayVisible = false; // Tự động Full Screen khi bắt đầu cuộn
            vm.StartAutoScroll(false); // Cuộn phải / tiến
            UpdateAutoScrollVisualState(60, 0);
            _autoScrollFadeTimer.Stop();
            _autoScrollFadeTimer.Start();
        }
    }

    private void UpdateAutoScrollVisualState(double dx, double dy)
    {
        if (DataContext is not ComicReaderViewModel vm) return;

        var vertContainer = this.FindControl<Grid>("AutoScrollVertContainer");
        var vertUpBtn = this.FindControl<Border>("AutoScrollBtn_Up");
        var vertUpPath = this.FindControl<Avalonia.Controls.Shapes.Path>("AutoScrollVertUpPath");
        var vertDownBtn = this.FindControl<Border>("AutoScrollBtn_Down");
        var vertDownPath = this.FindControl<Avalonia.Controls.Shapes.Path>("AutoScrollVertDownPath");

        var horizContainer = this.FindControl<Grid>("AutoScrollHorizContainer");
        var horizLeftBtn = this.FindControl<Border>("AutoScrollBtn_Left");
        var horizLeftPath = this.FindControl<Avalonia.Controls.Shapes.Path>("AutoScrollHorizLeftPath");
        var horizRightBtn = this.FindControl<Border>("AutoScrollBtn_Right");
        var horizRightPath = this.FindControl<Avalonia.Controls.Shapes.Path>("AutoScrollHorizRightPath");

        var activeBgBrush = Brush.Parse("#0284C7");
        var inactiveTextBrush = Brush.Parse("#94A3B8");
        var defaultTextBrush = Brush.Parse("#334155");

        const double DeadZone = 12.0;

        if (vm.IsVerticalScrollMode)
        {
            if (vertContainer != null) vertContainer.IsVisible = true;
            if (horizContainer != null) horizContainer.IsVisible = false;

            if (vm.IsAutoScrolling)
            {
                // Khi đang ở chế độ Tự Cuộn Rảnh Tay (Hands-free Smooth Auto-Scroll):
                // Tuyệt đối không để Loop Timer can thiệp vào ScrollViewer.Offset (_autoScrollVy = 0, _autoScrollVx = 0)
                _autoScrollVx = 0;
                _autoScrollVy = 0;

                if (!vm.IsAutoScrollReversed)
                {
                    // Cuộn xuống: Nút dưới sáng xanh, nút trên mờ
                    if (vertDownBtn != null) vertDownBtn.Background = activeBgBrush;
                    if (vertDownPath != null) vertDownPath.Fill = Brushes.White;
                    if (vertUpBtn != null) vertUpBtn.Background = Brushes.Transparent;
                    if (vertUpPath != null) vertUpPath.Fill = inactiveTextBrush;
                }
                else
                {
                    // Cuộn lên: Nút trên sáng xanh, nút dưới mờ
                    if (vertUpBtn != null) vertUpBtn.Background = activeBgBrush;
                    if (vertUpPath != null) vertUpPath.Fill = Brushes.White;
                    if (vertDownBtn != null) vertDownBtn.Background = Brushes.Transparent;
                    if (vertDownPath != null) vertDownPath.Fill = inactiveTextBrush;
                }
                return;
            }

            if (Math.Abs(dy) <= DeadZone)
            {
                // Ở giữa / Chờ: Cả 2 nút bình thường
                if (vertUpBtn != null) vertUpBtn.Background = Brushes.Transparent;
                if (vertUpPath != null) vertUpPath.Fill = defaultTextBrush;
                if (vertDownBtn != null) vertDownBtn.Background = Brushes.Transparent;
                if (vertDownPath != null) vertDownPath.Fill = defaultTextBrush;
                _autoScrollVy = 0;
            }
            else
            {
                bool isTouchDrag = OperatingSystem.IsAndroid() || _isAutoScrollInteracting;
                bool isSwipeUp = dy < -DeadZone;
                bool isScrollDown = isTouchDrag ? isSwipeUp : !isSwipeUp;

                double maxConfiguredSpeed = Math.Max(0.5, (vm.AutoScrollSpeed * 45.0 * _autoScrollSpeedMultiplier) / 60.0);
                double progress = Math.Clamp((Math.Abs(dy) - DeadZone) / 30.0, 0.0, 1.0);
                double speed = Math.Max(0.2, progress * maxConfiguredSpeed);

                if (isScrollDown)
                {
                    // Cuộn xuống: Nút dưới sáng xanh
                    if (vertDownBtn != null) vertDownBtn.Background = activeBgBrush;
                    if (vertDownPath != null) vertDownPath.Fill = Brushes.White;
                    if (vertUpBtn != null) vertUpBtn.Background = Brushes.Transparent;
                    if (vertUpPath != null) vertUpPath.Fill = inactiveTextBrush;
                    _autoScrollVy = OperatingSystem.IsAndroid() ? speed : 0.0;
                }
                else
                {
                    // Cuộn lên: Nút trên sáng xanh
                    if (vertUpBtn != null) vertUpBtn.Background = activeBgBrush;
                    if (vertUpPath != null) vertUpPath.Fill = Brushes.White;
                    if (vertDownBtn != null) vertDownBtn.Background = Brushes.Transparent;
                    if (vertDownPath != null) vertDownPath.Fill = inactiveTextBrush;
                    _autoScrollVy = OperatingSystem.IsAndroid() ? -speed : 0.0;
                }
            }
            _autoScrollVx = 0;
        }
        else if (vm.IsHorizontalScrollMode)
        {
            if (vertContainer != null) vertContainer.IsVisible = false;
            if (horizContainer != null) horizContainer.IsVisible = true;

            if (vm.IsAutoScrolling)
            {
                // Khi đang ở chế độ Tự Cuộn Rảnh Tay (Hands-free Smooth Auto-Scroll):
                // Tuyệt đối không để Loop Timer can thiệp vào ScrollViewer.Offset (_autoScrollVx = 0, _autoScrollVy = 0)
                _autoScrollVx = 0;
                _autoScrollVy = 0;

                bool isScrollRight = !vm.IsAutoScrollReversed;
                if (isScrollRight)
                {
                    if (horizRightBtn != null) horizRightBtn.Background = activeBgBrush;
                    if (horizRightPath != null) horizRightPath.Fill = Brushes.White;
                    if (horizLeftBtn != null) horizLeftBtn.Background = Brushes.Transparent;
                    if (horizLeftPath != null) horizLeftPath.Fill = inactiveTextBrush;
                }
                else
                {
                    if (horizLeftBtn != null) horizLeftBtn.Background = activeBgBrush;
                    if (horizLeftPath != null) horizLeftPath.Fill = Brushes.White;
                    if (horizRightBtn != null) horizRightBtn.Background = Brushes.Transparent;
                    if (horizRightPath != null) horizRightPath.Fill = inactiveTextBrush;
                }
                return;
            }

            if (Math.Abs(dx) <= DeadZone)
            {
                if (horizLeftBtn != null) horizLeftBtn.Background = Brushes.Transparent;
                if (horizLeftPath != null) horizLeftPath.Fill = defaultTextBrush;
                if (horizRightBtn != null) horizRightBtn.Background = Brushes.Transparent;
                if (horizRightPath != null) horizRightPath.Fill = defaultTextBrush;
                _autoScrollVx = 0;
            }
            else
            {
                bool isTouchDrag = OperatingSystem.IsAndroid() || _isAutoScrollInteracting;
                bool isSwipeLeft = dx < -DeadZone;
                bool isScrollRight;
                if (!vm.IsRightToLeft)
                {
                    isScrollRight = isTouchDrag ? isSwipeLeft : !isSwipeLeft;
                }
                else
                {
                    isScrollRight = isTouchDrag ? !isSwipeLeft : isSwipeLeft;
                }

                double maxConfiguredSpeed = Math.Max(0.5, (vm.AutoScrollSpeed * 45.0 * _autoScrollSpeedMultiplier) / 60.0);
                double progress = Math.Clamp((Math.Abs(dx) - DeadZone) / 30.0, 0.0, 1.0);
                double speed = Math.Max(0.2, progress * maxConfiguredSpeed);

                if (isScrollRight)
                {
                    if (horizRightBtn != null) horizRightBtn.Background = activeBgBrush;
                    if (horizRightPath != null) horizRightPath.Fill = Brushes.White;
                    if (horizLeftBtn != null) horizLeftBtn.Background = Brushes.Transparent;
                    if (horizLeftPath != null) horizLeftPath.Fill = inactiveTextBrush;
                    _autoScrollVx = OperatingSystem.IsAndroid() ? speed : 0.0;
                }
                else
                {
                    if (horizLeftBtn != null) horizLeftBtn.Background = activeBgBrush;
                    if (horizLeftPath != null) horizLeftPath.Fill = Brushes.White;
                    if (horizRightBtn != null) horizRightBtn.Background = Brushes.Transparent;
                    if (horizRightPath != null) horizRightPath.Fill = inactiveTextBrush;
                    _autoScrollVx = OperatingSystem.IsAndroid() ? -speed : 0.0;
                }
            }
            _autoScrollVy = 0;
        }

        // Tối ưu hóa CPU & Pin: Chỉ duy trì Timer khi đang thực sự có vận tốc di chuyển
        if (_autoScrollVx != 0 || _autoScrollVy != 0)
        {
            if (!_autoScrollLoopTimer.IsEnabled)
            {
                _autoScrollHelperStopwatch.Restart();
                _autoScrollLoopTimer.Start();
            }
        }
        else
        {
            if (_autoScrollLoopTimer.IsEnabled)
            {
                _autoScrollLoopTimer.Stop();
            }
        }
    }

    private void OnAutoScrollLoopTick(object? sender, EventArgs e)
    {
        if (!_isAutoScrollActive)
        {
            _autoScrollLoopTimer.Stop();
            return;
        }
        if (DataContext is ComicReaderViewModel vm && vm.IsAutoScrolling)
        {
            // Bảo vệ cứng: Khi đang ở chế độ Tự Cuộn Rảnh Tay (bằng nút mũi tên),
            // Loop Timer tuyệt đối không được phép cuộn và phải DỪNG NGAY để không hao pin/nóng máy!
            _autoScrollVx = 0;
            _autoScrollVy = 0;
            _autoScrollLoopTimer.Stop();
            return;
        }
        if (_autoScrollVx == 0 && _autoScrollVy == 0)
        {
            _autoScrollLoopTimer.Stop();
            return;
        }

        var sv = GetReaderScrollViewer();
        if (sv == null) return;

        double dt = Math.Clamp(_autoScrollHelperStopwatch.Elapsed.TotalSeconds, 0.001, 0.035);
        _autoScrollHelperStopwatch.Restart();

        double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
        double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);

        double diffY = Math.Abs(sv.Offset.Y - _helperSubpixelY);
        if (_isAutoScrollInteracting && diffY > 20.0) _helperSubpixelY = sv.Offset.Y;

        double diffX = Math.Abs(sv.Offset.X - _helperSubpixelX);
        if (_isAutoScrollInteracting && diffX > 20.0) _helperSubpixelX = sv.Offset.X;

        double stepFactor = dt * 60.0;
        if (_autoScrollVx != 0)
        {
            _helperSubpixelX = Math.Clamp(_helperSubpixelX + _autoScrollVx * stepFactor, 0, maxX);
        }
        if (_autoScrollVy != 0)
        {
            _helperSubpixelY = Math.Clamp(_helperSubpixelY + _autoScrollVy * stepFactor, 0, maxY);
        }

        _isProgrammaticScroll = true;
        sv.Offset = new Vector(_helperSubpixelX, _helperSubpixelY);
        _isProgrammaticScroll = false;
        _lastUserScrollInputTick = Environment.TickCount64;
    }

    // =========================================================================
    // HỆ THỐNG TỰ ĐỘNG CUỘN 60-120 FPS ULTRA-SMOOTH (RẢNH TAY - HANDS-FREE)
    // Tự động tính toán theo Delta-Time (Stopwatch), chống giật chữ, bảo vệ mắt tuyệt đối!
    // =========================================================================
    public void StartSmoothAutoScroll()
    {
        StopKineticScroll();
        var sv = GetReaderScrollViewer();
        if (sv != null)
        {
            _subpixelScrollOffsetY = sv.Offset.Y;
            _subpixelScrollOffsetX = sv.Offset.X;
        }
        SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        _lastAutoScrollPageUpdateTick = Environment.TickCount64;
        _autoScrollStopwatch.Restart();
        _autoScrollRenderTimer.Start();
    }

    public void StopSmoothAutoScroll()
    {
        _autoScrollRenderTimer.Stop();
        _autoScrollStopwatch.Reset();
        SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        HideMiniFloatIcon();
    }

    private void OnAutoScrollRenderTick(object? sender, EventArgs e)
    {
        try
        {
            if (DataContext is not ComicReaderViewModel vm || !vm.IsAutoScrolling || !vm.IsScrollMode)
            {
                StopSmoothAutoScroll();
                return;
            }

            var sv = GetReaderScrollViewer();
            if (sv == null) return;

            if (vm.IsLoadingChapter)
            {
                // Trong lúc nạp chương mới: tạm dừng cuộn, giữ nguyên timer để tiếp tục ngay khi nạp xong
                _isWaitingForChapterLoadAfterAutoScroll = true;
                _autoScrollStopwatch.Restart();
                return;
            }

            if (_isWaitingForChapterLoadAfterAutoScroll)
            {
                _isWaitingForChapterLoadAfterAutoScroll = false;
                _hasPreloadedNextInCurrentChapter = false;
                _hasPreloadedPrevInCurrentChapter = false;
                _autoScrollStopwatch.Restart();

                if (!vm.IsHorizontalScrollMode)
                {
                    double newMaxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                    if (!vm.IsAutoScrollReversed)
                    {
                        // Tự cuộn xuống: bắt đầu từ đỉnh chương mới
                        _subpixelScrollOffsetY = 0;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(sv.Offset.X, 0);
                        _isProgrammaticScroll = false;
                    }
                    else
                    {
                        // Tự cuộn lên: bắt đầu từ đáy chương trước
                        _subpixelScrollOffsetY = newMaxY;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(sv.Offset.X, newMaxY);
                        _isProgrammaticScroll = false;
                    }
                }
                else
                {
                    double newMaxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                    if (!vm.IsAutoScrollReversed)
                    {
                        _subpixelScrollOffsetX = vm.IsRightToLeft ? newMaxX : 0;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(_subpixelScrollOffsetX, sv.Offset.Y);
                        _isProgrammaticScroll = false;
                    }
                    else
                    {
                        _subpixelScrollOffsetX = vm.IsRightToLeft ? 0 : newMaxX;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(_subpixelScrollOffsetX, sv.Offset.Y);
                        _isProgrammaticScroll = false;
                    }
                }
                return;
            }

            double dt = Math.Clamp(_autoScrollStopwatch.Elapsed.TotalSeconds, 0.001, 0.040);
            _autoScrollStopwatch.Restart();

            // Vận tốc cuộn pixel/giây: Tốc độ 1.0x tương đương 45 px/s (rất êm dịu, không giật rung chữ)
            double pixelsPerSec = vm.AutoScrollSpeed * 45.0 * _autoScrollSpeedMultiplier;
            double step = pixelsPerSec * dt;

            if (!vm.IsHorizontalScrollMode)
            {
                // A. CHẾ ĐỘ CUỘN DỌC (VERTICAL SCROLL - WEBTOON)
                double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                if (maxY <= 0) return;

                // Đồng bộ siêu mượt nếu sv.Offset.Y bị xê dịch bởi thao tác người dùng (vuốt chạm, kéo thanh cuộn)
                // Tuyệt đối không giật ngược khi layout pass của Avalonia trễ (triệt tiêu 100% hiện tượng rung giật hãm ngược 2% khi width < height)
                long now = Environment.TickCount64;
                double diffY = Math.Abs(sv.Offset.Y - _subpixelScrollOffsetY);
                if (now - _lastUserScrollInputTick < 500)
                {
                    if (diffY > 30.0)
                    {
                        _subpixelScrollOffsetY = sv.Offset.Y;
                    }
                }
                else
                {
                    // Khi đang tự động cuộn (không có tác động tay): Giữ cuộn đơn điệu liên tục (monotonic),
                    // chỉ đồng bộ tiến nếu offset thực tế đi xa hơn theo hướng cuộn, CẤM giật lùi ngược lại!
                    if (!vm.IsAutoScrollReversed)
                    {
                        if (sv.Offset.Y > _subpixelScrollOffsetY + 100.0)
                        {
                            _subpixelScrollOffsetY = sv.Offset.Y;
                        }
                    }
                    else
                    {
                        if (sv.Offset.Y < _subpixelScrollOffsetY - 100.0)
                        {
                            _subpixelScrollOffsetY = sv.Offset.Y;
                        }
                    }
                }

                if (!vm.IsAutoScrollReversed)
                {
                    // 1. TỰ CUỘN XUỐNG:
                    // Tự động nạp ngầm trước chương sau khi tiến vào nửa sau chương (>= 40% chiều dài) - 1 lần duy nhất chống spam task
                    if (maxY > 0 && _subpixelScrollOffsetY >= maxY * 0.40 && vm.CanGoNextChapter && !_hasPreloadedNextInCurrentChapter)
                    {
                        _hasPreloadedNextInCurrentChapter = true;
                        _ = vm.PreloadAdjacentChapterInBackgroundAsync(isNext: true);
                    }

                    _subpixelScrollOffsetY += step;
                    if (_subpixelScrollOffsetY >= maxY)
                    {
                        _subpixelScrollOffsetY = maxY;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(sv.Offset.X, maxY);
                        _isProgrammaticScroll = false;

                        if (vm.IsContinuousChaptersMode && vm.CanGoNextChapter)
                        {
                            if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: true))
                            {
                                _subpixelScrollOffsetY = 0;
                                _isProgrammaticScroll = true;
                                sv.Offset = new Vector(sv.Offset.X, 0);
                                _isProgrammaticScroll = false;
                                _isWaitingForChapterLoadAfterAutoScroll = false;
                                _hasPreloadedNextInCurrentChapter = false;
                                _hasPreloadedPrevInCurrentChapter = false;
                                _autoScrollStopwatch.Restart();
                                return;
                            }
                            else
                            {
                                _isWaitingForChapterLoadAfterAutoScroll = true;
                                vm.NextChapter();
                                return;
                            }
                        }
                        else
                        {
                            vm.StopAutoScroll();
                            return;
                        }
                    }
                }
                else
                {
                    // 2. TỰ CUỘN LÊN:
                    // Tự động nạp ngầm trước chương trước khi tiến vào nửa đầu chương (<= 60% chiều dài) - 1 lần duy nhất chống spam task
                    if (maxY > 0 && _subpixelScrollOffsetY <= maxY * 0.60 && vm.CanGoPrevChapter && !_hasPreloadedPrevInCurrentChapter)
                    {
                        _hasPreloadedPrevInCurrentChapter = true;
                        _ = vm.PreloadAdjacentChapterInBackgroundAsync(isNext: false);
                    }

                    _subpixelScrollOffsetY -= step;
                    if (_subpixelScrollOffsetY <= 0)
                    {
                        _subpixelScrollOffsetY = 0;
                        _isProgrammaticScroll = true;
                        sv.Offset = new Vector(sv.Offset.X, 0);
                        _isProgrammaticScroll = false;

                        if (vm.IsContinuousChaptersMode && vm.CanGoPrevChapter)
                        {
                            if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: false))
                            {
                                double newMaxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                                _subpixelScrollOffsetY = newMaxY;
                                _isProgrammaticScroll = true;
                                sv.Offset = new Vector(sv.Offset.X, newMaxY);
                                _isProgrammaticScroll = false;
                                _isWaitingForChapterLoadAfterAutoScroll = false;
                                _hasPreloadedNextInCurrentChapter = false;
                                _hasPreloadedPrevInCurrentChapter = false;
                                _autoScrollStopwatch.Restart();
                                return;
                            }
                            else
                            {
                                _isWaitingForChapterLoadAfterAutoScroll = true;
                                vm.PrevChapter();
                                return;
                            }
                        }
                        else
                        {
                            vm.StopAutoScroll();
                            return;
                        }
                    }
                }

                _isProgrammaticScroll = true;
                sv.Offset = new Vector(sv.Offset.X, _subpixelScrollOffsetY);
                _isProgrammaticScroll = false;
            }
            else
            {
                // B. CHẾ ĐỘ CUỘN NGANG (HORIZONTAL SCROLL LTR / RTL)
                double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                if (maxX <= 0) return;

                // Đồng bộ siêu mượt nếu sv.Offset.X bị xê dịch bởi thao tác người dùng
                long nowH = Environment.TickCount64;
                double diffX = Math.Abs(sv.Offset.X - _subpixelScrollOffsetX);
                if (nowH - _lastUserScrollInputTick < 500)
                {
                    if (diffX > 30.0)
                    {
                        _subpixelScrollOffsetX = sv.Offset.X;
                    }
                }
                else
                {
                    double dirH = (vm.IsRightToLeft ? !vm.IsAutoScrollReversed : vm.IsAutoScrollReversed) ? -1.0 : 1.0;
                    if (dirH > 0 && sv.Offset.X > _subpixelScrollOffsetX + 100.0)
                    {
                        _subpixelScrollOffsetX = sv.Offset.X;
                    }
                    else if (dirH < 0 && sv.Offset.X < _subpixelScrollOffsetX - 100.0)
                    {
                        _subpixelScrollOffsetX = sv.Offset.X;
                    }
                }

                if (maxX > 0)
                {
                    double hRatio = vm.IsRightToLeft ? (maxX - _subpixelScrollOffsetX) / maxX : _subpixelScrollOffsetX / maxX;
                    if (hRatio >= 0.40 && vm.CanGoNextChapter && !_hasPreloadedNextInCurrentChapter)
                    {
                        _hasPreloadedNextInCurrentChapter = true;
                        _ = vm.PreloadAdjacentChapterInBackgroundAsync(isNext: true);
                    }
                    else if (hRatio <= 0.60 && vm.CanGoPrevChapter && !_hasPreloadedPrevInCurrentChapter)
                    {
                        _hasPreloadedPrevInCurrentChapter = true;
                        _ = vm.PreloadAdjacentChapterInBackgroundAsync(isNext: false);
                    }
                }

                double dir = vm.IsRightToLeft ? -1.0 : 1.0;
                if (vm.IsAutoScrollReversed)
                {
                    dir = -dir;
                }

                _subpixelScrollOffsetX += step * dir;
                double clampedX = Math.Clamp(_subpixelScrollOffsetX, 0, maxX);
                _subpixelScrollOffsetX = clampedX;

                bool isAdvance = (dir > 0 && !vm.IsRightToLeft) || (dir < 0 && vm.IsRightToLeft);
                if ((dir > 0 && clampedX >= maxX) || (dir < 0 && clampedX <= 0))
                {
                    if (vm.IsContinuousChaptersMode)
                    {
                        if (isAdvance && vm.CanGoNextChapter)
                        {
                            if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: true))
                            {
                                double targetX = vm.IsRightToLeft ? Math.Max(0, sv.Extent.Width - sv.Viewport.Width) : 0;
                                _subpixelScrollOffsetX = targetX;
                                _isProgrammaticScroll = true;
                                sv.Offset = new Vector(targetX, sv.Offset.Y);
                                _isProgrammaticScroll = false;
                                _isWaitingForChapterLoadAfterAutoScroll = false;
                                _hasPreloadedNextInCurrentChapter = false;
                                _hasPreloadedPrevInCurrentChapter = false;
                                _autoScrollStopwatch.Restart();
                                return;
                            }
                            else
                            {
                                _isWaitingForChapterLoadAfterAutoScroll = true;
                                vm.NextChapter();
                                return;
                            }
                        }
                        else if (!isAdvance && vm.CanGoPrevChapter)
                        {
                            if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: false))
                            {
                                double targetX = vm.IsRightToLeft ? 0 : Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                                _subpixelScrollOffsetX = targetX;
                                _isProgrammaticScroll = true;
                                sv.Offset = new Vector(targetX, sv.Offset.Y);
                                _isProgrammaticScroll = false;
                                _isWaitingForChapterLoadAfterAutoScroll = false;
                                _hasPreloadedNextInCurrentChapter = false;
                                _hasPreloadedPrevInCurrentChapter = false;
                                _autoScrollStopwatch.Restart();
                                return;
                            }
                            else
                            {
                                _isWaitingForChapterLoadAfterAutoScroll = true;
                                vm.PrevChapter();
                                return;
                            }
                        }
                    }
                    vm.StopAutoScroll();
                    return;
                }

                _isProgrammaticScroll = true;
                sv.Offset = new Vector(clampedX, sv.Offset.Y);
                _isProgrammaticScroll = false;
            }
        }
        catch { }
    }

    private void OnKineticTimerTick(object? sender, EventArgs e)
    {
        if (DataContext is not ComicReaderViewModel vm)
        {
            StopKineticScroll();
            return;
        }

        double dt = Math.Clamp(_kineticStopwatch.Elapsed.TotalSeconds, 0.002, 0.05);
        _kineticStopwatch.Restart();

        // Ma sát hãm đà quán tính mượt mà chuẩn 60-120 FPS
        double friction = Math.Pow(0.915, dt / 0.016);
        _kineticVelocityX *= friction;
        _kineticVelocityY *= friction;

        if (Math.Abs(_kineticVelocityX) < 0.025 && Math.Abs(_kineticVelocityY) < 0.025)
        {
            StopKineticScroll();
            return;
        }

        double stepX = _kineticVelocityX * (dt * 1000.0);
        double stepY = _kineticVelocityY * (dt * 1000.0);


        if (vm.IsScrollMode)
        {
            var scrollViewer = GetReaderScrollViewer();
            if (scrollViewer != null)
            {
                double effectiveStepX = (vm.IsHorizontalScrollMode && vm.IsRightToLeft) ? -stepX : stepX;
                double newX = scrollViewer.Offset.X - effectiveStepX;
                double newY = scrollViewer.Offset.Y - stepY;

                double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);

                if (newX <= 0 || newX >= maxX) _kineticVelocityX = 0;
                if (newY <= 0 || newY >= maxY) _kineticVelocityY = 0;

                scrollViewer.Offset = new Vector(Math.Clamp(newX, 0, maxX), Math.Clamp(newY, 0, maxY));
            }
            else
            {
                StopKineticScroll();
            }
        }
        else if (vm.IsFlipMode && vm.ZoomLevel > 1.02)
        {
            var flipScrollViewer = GetFlipScrollViewer();
            if (flipScrollViewer != null)
            {
                double newX = flipScrollViewer.Offset.X - stepX;
                double newY = flipScrollViewer.Offset.Y - stepY;

                double maxX = Math.Max(0, flipScrollViewer.Extent.Width - flipScrollViewer.Viewport.Width);
                double maxY = Math.Max(0, flipScrollViewer.Extent.Height - flipScrollViewer.Viewport.Height);

                if (newX <= 0 || newX >= maxX) _kineticVelocityX = 0;
                if (newY <= 0 || newY >= maxY) _kineticVelocityY = 0;

                flipScrollViewer.Offset = new Vector(Math.Clamp(newX, 0, maxX), Math.Clamp(newY, 0, maxY));
            }
            else
            {
                StopKineticScroll();
            }
        }
        else
        {
            StopKineticScroll();
        }
    }

    // =========================================================================
    // XỬ LÝ VUỐT NGANG (SWIPE) TRÊN THANH CÔNG CỤ BUTTON 1-5 ↔ BUTTON 6-10
    // =========================================================================

    private void OnToolbarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _toolbarSwipeStartPoint = e.GetPosition(this);
        _isToolbarSwipeTracking = true;
        _toolbarSwipeTriggered = false;
    }

    private void OnToolbarPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isToolbarSwipeTracking || _toolbarSwipeTriggered) return;

        Point current = e.GetPosition(this);
        double dx = current.X - _toolbarSwipeStartPoint.X;
        double dy = current.Y - _toolbarSwipeStartPoint.Y;

        if (Math.Abs(dx) >= 26.0 && Math.Abs(dx) > Math.Abs(dy) * 1.15)
        {
            _toolbarSwipeTriggered = true;
            if (DataContext is ComicReaderViewModel vm)
            {
                if (dx < 0)
                {
                    // Vuốt sang trái: tiến sang trang sau (1-5 -> 6-10 -> 11)
                    vm.NextToolbarPage();
                }
                else
                {
                    // Vuốt sang phải: lùi về trang trước (11 -> 6-10 -> 1-5)
                    vm.PrevToolbarPage();
                }
            }
            e.Handled = true;
        }
    }

    private void OnToolbarPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isToolbarSwipeTracking) return;
        _isToolbarSwipeTracking = false;

        if (_toolbarSwipeTriggered)
        {
            _toolbarSwipeTriggered = false;
            e.Handled = true;
            return;
        }

        Point release = e.GetPosition(this);
        double dx = release.X - _toolbarSwipeStartPoint.X;
        double dy = release.Y - _toolbarSwipeStartPoint.Y;

        if (Math.Abs(dx) >= 24.0 && Math.Abs(dx) > Math.Abs(dy) * 1.15)
        {
            if (DataContext is ComicReaderViewModel vm)
            {
                vm.ToggleToolbarPage();
            }
            e.Handled = true;
        }
    }

    /// <summary>
    /// Xử lý click Nút cuộn (Button 6) trực tiếp trên thanh công cụ để bật/tắt nút cuộn rảnh tay
    /// </summary>
    private void OnToolbarAutoScrollButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_isAutoScrollActive || (DataContext is ComicReaderViewModel vm && vm.IsAutoScrolling))
        {
            DeactivateAutoScrollHelper();
            if (DataContext is ComicReaderViewModel vmStop && vmStop.IsAutoScrolling)
            {
                vmStop.StopAutoScroll();
            }
        }
        else
        {
            double top = Bounds.Height > 0 ? Bounds.Height / 2.0 : 300.0;
            double right = Bounds.Width > 0 ? Bounds.Width - 40.0 : 400.0;
            ActivateAutoScrollHelper(new Point(right, top));
        }
    }

    // =========================================================================
    // XỬ LÝ KÉO KHUNG CẮT LỀ MARGIN CROP (BUTTON 4)
    // =========================================================================

    private void OnCropPanelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control panel) return;
        _cropDragLastPoint = e.GetPosition(panel);
        double w = Math.Max(1.0, panel.Bounds.Width);
        double h = Math.Max(1.0, panel.Bounds.Height);
        _cropStartXRatio = _cropDragLastPoint.X / w;
        _cropStartYRatio = _cropDragLastPoint.Y / h;
        _isCropDragging = true;
    }

    private void OnCropPanelPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isCropDragging || sender is not Control panel || DataContext is not ComicReaderViewModel vm) return;

        Point pt = e.GetPosition(panel);
        double w = Math.Max(100.0, panel.Bounds.Width);
        double h = Math.Max(100.0, panel.Bounds.Height);

        double dxPct = (pt.X - _cropDragLastPoint.X) / w * 100.0;
        double dyPct = (pt.Y - _cropDragLastPoint.Y) / h * 100.0;
        _cropDragLastPoint = pt;

        double dLeft = _cropStartXRatio < 0.5 ? dxPct : 0;
        double dRight = _cropStartXRatio >= 0.5 ? -dxPct : 0;
        double dTop = _cropStartYRatio < 0.5 ? dyPct : 0;
        double dBottom = _cropStartYRatio >= 0.5 ? -dyPct : 0;

        vm.AdjustPendingCropByDrag(dLeft, dTop, dRight, dBottom);
    }

    private void OnCropPanelPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _isCropDragging = false;
    }

    // =========================================================================
    // XỬ LÝ THANH TRƯỢT TIẾN ĐỘ TRANG (PAGE SCRUBBER SLIDER)
    // =========================================================================

    private void OnScrubberPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        StopKineticScroll();
        _isUserDraggingScrubber = true;
        if (sender is Slider slider && DataContext is ComicReaderViewModel vm)
        {
            vm.NavigationState = ReaderNavigationState.UserScrubbing;
            vm.UpdateScrubberHover((int)Math.Round(slider.Value), true);
        }
    }

    private void OnScrubberPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isUserDraggingScrubber) return;
        _isUserDraggingScrubber = false;
        if (sender is Slider slider && DataContext is ComicReaderViewModel vm)
        {
            _suppressScrollChangedUntilTick = Environment.TickCount64 + 200;
            vm.UpdateScrubberHover(0, false);
            vm.ScrubToPage((int)Math.Round(slider.Value));
            vm.NavigationState = ReaderNavigationState.IdleReading;
        }
    }

    private void OnScrubberPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (!_isUserDraggingScrubber) return;
        _isUserDraggingScrubber = false;
        if (sender is Slider slider && DataContext is ComicReaderViewModel vm)
        {
            _suppressScrollChangedUntilTick = Environment.TickCount64 + 200;
            vm.UpdateScrubberHover(0, false);
            vm.ScrubToPage((int)Math.Round(slider.Value));
            vm.NavigationState = ReaderNavigationState.IdleReading;
        }
    }

    private void OnScrubberPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_isUserDraggingScrubber &&
            e.Property == RangeBase.ValueProperty &&
            sender is Slider slider &&
            DataContext is ComicReaderViewModel vm)
        {
            int targetPage = (int)Math.Round(slider.Value);
            // Trong khi đang kéo thanh trượt: CHỈ cập nhật bong bóng số trang (Preview HUD)
            // TUYỆT ĐỐI KHÔNG cuộn dồn dập ScrollViewer để tránh rung lắc và nghẽn decode với hàng ngàn trang
            vm.UpdateScrubberHover(targetPage, true);
        }
    }

    private void OnReaderDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedVm != null)
        {
            StopSmoothAutoScroll();
            StopKineticScroll();
            ResetIsolatedZoom(false);
            _subpixelScrollOffsetY = 0;
            _subpixelScrollOffsetX = 0;
            _subscribedVm.ScrollToPageRequested -= OnVmScrollToPageRequested;
            _subscribedVm.PageButtonAreaScrollRequested -= OnVmPageButtonAreaScrollRequested;
            _subscribedVm.RefreshScrubberRequested -= OnVmRefreshScrubberRequested;
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }

        if (DataContext is ComicReaderViewModel vm)
        {
            _subpixelScrollOffsetY = 0;
            _subpixelScrollOffsetX = 0;
            _subscribedVm = vm;
            vm.ScrollToPageRequested += OnVmScrollToPageRequested;
            vm.PageButtonAreaScrollRequested += OnVmPageButtonAreaScrollRequested;
            vm.RefreshScrubberRequested += OnVmRefreshScrubberRequested;
            vm.PropertyChanged += OnVmPropertyChanged;
            if (vm.IsAutoScrolling)
            {
                StartSmoothAutoScroll();
            }
            if (Bounds.Width > 0 && Bounds.Height > 0)
            {
                vm.UpdateViewportDimensions(Bounds.Width, Bounds.Height);
            }
            if (vm.Pages.Count > 0 && vm.CurrentPageIndex >= 0)
            {
                OnVmScrollToPageRequested(vm.CurrentPageIndex);
            }
            RefreshScrubberSlider();
        }
    }

    private void OnVmRefreshScrubberRequested()
    {
        RefreshScrubberSlider();
    }

    /// <summary>
    /// Đồng bộ và làm mới thanh seekbar (Slider) theo đúng chỉ số trang và tổng số trang hiện tại của ViewModel.
    /// Triệt tiêu hoàn toàn lỗi lệch thanh trượt khi đổi chương hoặc khi mở chương chưa xem.
    /// </summary>
    public void RefreshScrubberSlider()
    {
        if (_isUserDraggingScrubber) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_isUserDraggingScrubber) return;
            var scrubber = this.FindControl<Slider>("PageScrubberSlider");
            if (scrubber != null && DataContext is ComicReaderViewModel vm)
            {
                if (vm.NavigationState == ReaderNavigationState.UserScrubbing) return;
                double max = Math.Max(0, vm.TotalPages - 1);
                double targetVal = Math.Clamp(vm.CurrentPageIndex, 0, max);
                scrubber.Minimum = 0;
                if (Math.Abs(scrubber.Maximum - max) > 0.001)
                {
                    scrubber.Maximum = max;
                }
                if (Math.Abs(scrubber.Value - targetVal) > 0.001)
                {
                    scrubber.Value = targetVal;
                }
                scrubber.InvalidateVisual();
                scrubber.InvalidateArrange();
            }
        }, DispatcherPriority.Normal);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComicReaderViewModel.IsAutoScrolling))
        {
            if (DataContext is ComicReaderViewModel vmAuto)
            {
                if (vmAuto.IsAutoScrolling) StartSmoothAutoScroll();
                else StopSmoothAutoScroll();
            }
        }
        else if (e.PropertyName == nameof(ComicReaderViewModel.CurrentChapter))
        {
            _hasPreloadedNextInCurrentChapter = false;
            _hasPreloadedPrevInCurrentChapter = false;
        }
        else if (e.PropertyName == nameof(ComicReaderViewModel.CurrentPageIndex) ||
            e.PropertyName == nameof(ComicReaderViewModel.TotalPages) ||
            e.PropertyName == nameof(ComicReaderViewModel.MaxPageIndex))
        {
            RefreshScrubberSlider();
        }
        else if (e.PropertyName == nameof(ComicReaderViewModel.IsLoadingChapter))
        {
            if (DataContext is ComicReaderViewModel vm)
            {
                if (vm.IsLoadingChapter)
                {
                    ResetIsolatedZoom(false);
                    StopKineticScroll();
                    _isProgrammaticScroll = true;
                    _suppressScrollChangedUntilTick = Environment.TickCount64 + 1500;
                    var sv = GetReaderScrollViewer();
                    if (sv != null)
                    {
                        sv.Offset = Vector.Zero;
                    }
                    var flipSv = GetFlipScrollViewer();
                    if (flipSv != null)
                    {
                        flipSv.Offset = Vector.Zero;
                    }
                    _cumulativeOverscrollX = 0;
                    _cumulativeOverscrollY = 0;
                    RefreshScrubberSlider();
                }
                else
                {
                    _isProgrammaticScroll = false;
                    _suppressScrollChangedUntilTick = Environment.TickCount64 + 150;
                    RefreshScrubberSlider();

                    // TỰ CUỘN LIỀN MẠCH HAI CHIỀU: Đặt vị trí chính xác khi chương mới nạp xong
                    if (vm.IsAutoScrolling && vm.IsScrollMode)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            var sv = GetReaderScrollViewer();
                            if (sv != null)
                            {
                                if (!vm.IsHorizontalScrollMode)
                                {
                                    double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                                    if (vm.IsAutoScrollReversed)
                                    {
                                        _subpixelScrollOffsetY = maxY;
                                        sv.Offset = new Vector(sv.Offset.X, maxY);
                                    }
                                    else
                                    {
                                        _subpixelScrollOffsetY = 0;
                                        sv.Offset = new Vector(sv.Offset.X, 0);
                                    }
                                }
                                else
                                {
                                    double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                                    if (vm.IsAutoScrollReversed)
                                    {
                                        double targetX = vm.IsRightToLeft ? 0 : maxX;
                                        _subpixelScrollOffsetX = targetX;
                                        sv.Offset = new Vector(targetX, sv.Offset.Y);
                                    }
                                    else
                                    {
                                        double targetX = vm.IsRightToLeft ? maxX : 0;
                                        _subpixelScrollOffsetX = targetX;
                                        sv.Offset = new Vector(targetX, sv.Offset.Y);
                                    }
                                }
                                _autoScrollStopwatch.Restart();
                            }
                        }, DispatcherPriority.Loaded);
                    }
                }
            }
        }
        else if (e.PropertyName == nameof(ComicReaderViewModel.IsOverlayVisible))
        {
            _suppressScrollChangedUntilTick = Environment.TickCount64 + 800;
        }
        else if (e.PropertyName == nameof(ComicReaderViewModel.PageScrollingMode) ||
                 e.PropertyName == nameof(ComicReaderViewModel.IsHorizontalScrollMode) ||
                 e.PropertyName == nameof(ComicReaderViewModel.IsVerticalScrollMode) ||
                 e.PropertyName == nameof(ComicReaderViewModel.PageScrollOrientation) ||
                 e.PropertyName == nameof(ComicReaderViewModel.IsScrollMode) ||
                 e.PropertyName == nameof(ComicReaderViewModel.IsDoublePage))
        {
            if (DataContext is ComicReaderViewModel vm)
            {
                StopKineticScroll();
                _cumulativeOverscrollX = 0;
                _cumulativeOverscrollY = 0;
                _lastAutoChapterTransitionTick = Environment.TickCount64 + (OperatingSystem.IsAndroid() ? 3500 : 2000);
                _suppressScrollChangedUntilTick = Environment.TickCount64 + (OperatingSystem.IsAndroid() ? 2000 : 1200);
                _isProgrammaticScroll = true;

                // Đồng bộ chính xác trạng thái mép biên theo trang hiện tại để chống nhảy chương sai lệch
                vm.IsScrollAtStart = (vm.CurrentPageIndex <= 0);
                vm.IsScrollAtEnd = (vm.CurrentPageIndex >= vm.Pages.Count - 1 && vm.Pages.Count > 0);

                var activeLb = GetActiveReaderListBox();
                activeLb?.InvalidateMeasure();
                activeLb?.InvalidateArrange();

                var scrollViewer = GetReaderScrollViewer();
                if (scrollViewer != null && vm.CurrentPageIndex <= 0)
                {
                    scrollViewer.Offset = Vector.Zero;
                }

                var flipSv = GetFlipScrollViewer();
                if (vm.IsFlipMode && flipSv != null)
                {
                    flipSv.Offset = Vector.Zero;
                    if (vm.LeftFlipPage != null) _ = vm.EnsureSinglePageLoadedAsync(vm.LeftFlipPage);
                    if (vm.RightFlipPage != null) _ = vm.EnsureSinglePageLoadedAsync(vm.RightFlipPage);
                }

                if (!_isPinching && !vm.IsPinchInteracting && vm.IsScrollMode && vm.Pages.Count > 0 && vm.CurrentPageIndex >= 0)
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (!_isPinching && !vm.IsPinchInteracting)
                        {
                            OnVmScrollToPageRequested(vm.CurrentPageIndex);
                        }
                    }, Avalonia.Threading.DispatcherPriority.Loaded);
                }
            }
        }
    }

    private void OnPageButtonAreaPrevClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.PageButtonAreaPrev();
            e.Handled = true;
        }
    }

    private void OnPageButtonAreaNextClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ComicReaderViewModel vm)
        {
            vm.PageButtonAreaNext();
            e.Handled = true;
        }
    }

    private void OnBoundaryNextChapterClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ComicReaderViewModel vm && vm.CanGoNextChapter)
        {
            vm.NextChapter();
            e.Handled = true;
        }
    }

    private void OnBoundaryPrevChapterClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ComicReaderViewModel vm && vm.CanGoPrevChapter)
        {
            vm.PrevChapter();
            e.Handled = true;
        }
    }

    private void OnVmPageButtonAreaScrollRequested(double fraction, bool animated)
    {
        StopKineticScroll();
        if (DataContext is not ComicReaderViewModel vm) return;
        if (!vm.IsScrollMode) return;

        var scrollViewer = GetReaderScrollViewer();
        if (scrollViewer == null) return;

        long now = Environment.TickCount64;
        _lastUserScrollInputTick = now;
        _isProgrammaticScroll = false;
        _suppressScrollChangedUntilTick = 0;
        bool isAutoChapterBlocked = now < _lastAutoChapterTransitionTick || now < vm.SuppressAutoChapterUntilTick;

        if (vm.IsHorizontalScrollMode)
        {
            double dir = vm.IsRightToLeft ? -1.0 : 1.0;
            double vpWidth = scrollViewer.Viewport.Width > 0 ? scrollViewer.Viewport.Width : Bounds.Width;
            if (vpWidth <= 0) vpWidth = 800.0;
            double step = vpWidth * fraction * dir;
            double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);

            // Chốt chặn an toàn: nếu Extent chưa kịp dãn nở trong khi truyện có nhiều trang,
            // fallback chuyển trang theo chỉ số logic (CurrentPageIndex ± 1) để phím không bị liệt, đồng thời không nhảy chương bậy!
            if (maxX <= 10 && vm.Pages.Count > 1)
            {
                int targetPage = fraction > 0
                    ? Math.Min(vm.Pages.Count - 1, vm.CurrentPageIndex + 1)
                    : Math.Max(0, vm.CurrentPageIndex - 1);
                if (targetPage != vm.CurrentPageIndex)
                {
                    vm.CurrentPageIndex = targetPage;
                    vm.RequestScrollToPage(targetPage);
                }
                return;
            }

            double targetX = scrollViewer.Offset.X + step;

            if (fraction > 0)
            {
                // Nút Tiến (+): Chuyển chương nếu đã thực sự ở cuối và không bị khóa bởi cờ chuyển mode
                bool atEnd = vm.IsRightToLeft
                    ? (maxX > 10 && scrollViewer.Offset.X <= 4 && (vm.CurrentPageIndex >= vm.Pages.Count - 1 || vm.IsScrollAtEnd))
                    : (maxX > 10 && scrollViewer.Offset.X >= maxX - 4 && (vm.CurrentPageIndex >= vm.Pages.Count - 1 || vm.IsScrollAtEnd));

                if (atEnd)
                {
                    if (!isAutoChapterBlocked && vm.CanGoNextChapter)
                    {
                        vm.NextChapter();
                        return;
                    }
                    double finalX = vm.IsRightToLeft ? 0 : maxX;
                    scrollViewer.Offset = new Vector(finalX, scrollViewer.Offset.Y);
                    return;
                }
                else
                {
                    bool reachingEnd = vm.IsRightToLeft ? targetX <= 4 : targetX >= maxX - 4;
                    if (reachingEnd)
                    {
                        double finalX = vm.IsRightToLeft ? 0 : maxX;
                        scrollViewer.Offset = new Vector(finalX, scrollViewer.Offset.Y);
                        vm.IsScrollAtEnd = true;
                        vm.IsScrollAtStart = false;
                        vm.UpdatePageIndexFromScroll(vm.Pages.Count - 1);
                        return;
                    }
                }
            }
            else if (fraction < 0)
            {
                // Nút Lùi (-): Chuyển chương nếu đã thực sự ở đầu và không bị khóa bởi cờ chuyển mode
                bool atStart = vm.IsRightToLeft
                    ? (maxX > 10 && scrollViewer.Offset.X >= maxX - 4 && (vm.CurrentPageIndex <= 0 || vm.IsScrollAtStart))
                    : (scrollViewer.Offset.X <= 4 && (vm.CurrentPageIndex <= 0 || vm.IsScrollAtStart));

                if (atStart)
                {
                    if (!isAutoChapterBlocked && vm.CanGoPrevChapter)
                    {
                        vm.PrevChapter();
                        return;
                    }
                    double finalX = vm.IsRightToLeft ? maxX : 0;
                    scrollViewer.Offset = new Vector(finalX, scrollViewer.Offset.Y);
                    return;
                }
                else
                {
                    bool reachingStart = vm.IsRightToLeft ? targetX >= maxX - 4 : targetX <= 4;
                    if (reachingStart)
                    {
                        double finalX = vm.IsRightToLeft ? maxX : 0;
                        scrollViewer.Offset = new Vector(finalX, scrollViewer.Offset.Y);
                        vm.IsScrollAtStart = true;
                        vm.IsScrollAtEnd = false;
                        vm.UpdatePageIndexFromScroll(0);
                        return;
                    }
                }
            }

            // Xử lý chuyển chương khi cuộn chạm mép ở chế độ Đọc liền mạch
            if (vm.IsContinuousChaptersMode && !isAutoChapterBlocked)
            {
                bool atEnd = vm.IsRightToLeft ? targetX <= -10 : targetX >= maxX + 10;
                bool atStart = vm.IsRightToLeft ? targetX >= maxX + 10 : targetX <= -10;
                if (atEnd && vm.CanGoNextChapter)
                {
                    vm.NextChapter();
                    return;
                }
                if (atStart && vm.CanGoPrevChapter)
                {
                    vm.PrevChapter();
                    return;
                }
            }

            scrollViewer.Offset = new Vector(Math.Clamp(targetX, 0, maxX), scrollViewer.Offset.Y);
            Dispatcher.UIThread.Post(() =>
            {
                UpdateCurrentPageFromActiveOffset(scrollViewer);
                RefreshScrubberSlider();
            }, DispatcherPriority.Input);
        }
        else
        {
            double vpHeight = scrollViewer.Viewport.Height > 0 ? scrollViewer.Viewport.Height : Bounds.Height;
            if (vpHeight <= 0) vpHeight = 600.0;
            double step = vpHeight * fraction;
            double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);

            // Chốt chặn an toàn tương tự cho Vertical khi Extent chưa kịp tính toán
            if (maxY <= 10 && vm.Pages.Count > 1)
            {
                int targetPage = fraction > 0
                    ? Math.Min(vm.Pages.Count - 1, vm.CurrentPageIndex + 1)
                    : Math.Max(0, vm.CurrentPageIndex - 1);
                if (targetPage != vm.CurrentPageIndex)
                {
                    vm.CurrentPageIndex = targetPage;
                    vm.RequestScrollToPage(targetPage);
                }
                return;
            }

            double targetY = scrollViewer.Offset.Y + step;

            if (fraction > 0)
            {
                // Nút Tiến (+): Chuyển chương nếu đã ở đáy hoặc đang hiện nút chuyển chap tiếp theo
                if (scrollViewer.Offset.Y >= maxY - 4 || vm.CurrentPageIndex >= vm.Pages.Count - 1 || vm.IsScrollAtEnd)
                {
                    if (!isAutoChapterBlocked && vm.CanGoNextChapter)
                    {
                        vm.NextChapter();
                        return;
                    }
                    scrollViewer.Offset = new Vector(scrollViewer.Offset.X, maxY);
                    return;
                }
                else if (targetY >= maxY - 4)
                {
                    scrollViewer.Offset = new Vector(scrollViewer.Offset.X, maxY);
                    vm.IsScrollAtEnd = true;
                    vm.IsScrollAtStart = false;
                    vm.UpdatePageIndexFromScroll(vm.Pages.Count - 1);
                    return;
                }
            }
            else if (fraction < 0)
            {
                // Nút Lùi (-): Chuyển chương nếu đã ở đỉnh hoặc đang hiện nút chuyển chap trước
                if (scrollViewer.Offset.Y <= 4 || vm.CurrentPageIndex <= 0 || vm.IsScrollAtStart)
                {
                    if (!isAutoChapterBlocked && vm.CanGoPrevChapter)
                    {
                        vm.PrevChapter();
                        return;
                    }
                    scrollViewer.Offset = new Vector(scrollViewer.Offset.X, 0);
                    return;
                }
                else if (targetY <= 4)
                {
                    scrollViewer.Offset = new Vector(scrollViewer.Offset.X, 0);
                    vm.IsScrollAtStart = true;
                    vm.IsScrollAtEnd = false;
                    vm.UpdatePageIndexFromScroll(0);
                    return;
                }
            }

            // Xử lý chuyển chương khi cuộn chạm mép ở chế độ Đọc liền mạch
            if (vm.IsContinuousChaptersMode && !isAutoChapterBlocked)
            {
                if (targetY >= maxY + 10 && vm.CanGoNextChapter)
                {
                    vm.NextChapter();
                    return;
                }
                if (targetY <= -10 && vm.CanGoPrevChapter)
                {
                    vm.PrevChapter();
                    return;
                }
            }

            scrollViewer.Offset = new Vector(scrollViewer.Offset.X, Math.Clamp(targetY, 0, maxY));
            Dispatcher.UIThread.Post(() =>
            {
                UpdateCurrentPageFromActiveOffset(scrollViewer);
                RefreshScrubberSlider();
            }, DispatcherPriority.Input);
        }
    }

    private void UpdateCurrentPageFromActiveOffset(ScrollViewer scrollViewer)
    {
        if (DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode || vm.Pages.Count == 0) return;
        var listBox = GetActiveReaderListBox();
        if (listBox == null) return;

        int bestIndex = -1;
        if (vm.IsHorizontalScrollMode)
        {
            double vw = scrollViewer.Viewport.Width > 10 ? scrollViewer.Viewport.Width : listBox.Bounds.Width;
            double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
            if (maxX > 0)
            {
                double ratio = vm.IsRightToLeft
                    ? Math.Clamp((maxX - scrollViewer.Offset.X) / maxX, 0.0, 1.0)
                    : Math.Clamp(scrollViewer.Offset.X / maxX, 0.0, 1.0);
                bestIndex = (int)Math.Round(ratio * (vm.Pages.Count - 1));
            }
        }
        else
        {
            double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
            if (maxY > 0)
            {
                double ratio = Math.Clamp(scrollViewer.Offset.Y / maxY, 0.0, 1.0);
                bestIndex = (int)Math.Round(ratio * (vm.Pages.Count - 1));
            }
        }

        if (bestIndex >= 0 && bestIndex != vm.CurrentPageIndex)
        {
            vm.UpdatePageIndexFromScroll(bestIndex);
        }
    }

    private void OnVmScrollToPageRequested(int pageIndex)
    {
        StopKineticScroll();
        if (DataContext is not ComicReaderViewModel vm) return;
        if (_isPinching || vm.IsPinchInteracting) return;
        if (pageIndex < 0 || pageIndex >= vm.Pages.Count) return;

        var listBox = GetActiveReaderListBox();
        if (listBox == null) return;

        int reqVersion = ++_scrollRequestVersion;
        var targetItem = vm.Pages[pageIndex];
        _targetRequestedPageIndex = pageIndex;
        _lastTargetRequestedTick = Environment.TickCount64;
        _isProgrammaticScroll = true;
        // Khóa sự kiện ScrollChanged đủ lâu để bố cục và ảo hóa ổn định
        _suppressScrollChangedUntilTick = Environment.TickCount64 + (OperatingSystem.IsAndroid() ? 1000 : 500);

        void ApplyScrollPosition()
        {
            var sv = GetReaderScrollViewer();
            if (sv == null) return;

            if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
            {
                double targetY = 0;
                for (int i = 0; i < pageIndex && i < vm.Pages.Count; i++)
                {
                    var p = vm.Pages[i];
                    targetY += p.DisplayHeight + p.PageMargin.Top + p.PageMargin.Bottom;
                }
                double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                if (pageIndex == 0)
                {
                    sv.Offset = new Vector(0, 0);
                }
                else
                {
                    double clampedY = maxY > 10 ? Math.Clamp(targetY, 0, maxY) : targetY;
                    sv.Offset = new Vector(0, clampedY);
                }
            }
            else if (vm.IsScrollMode && vm.IsHorizontalScrollMode)
            {
                double accX = 0;
                for (int i = 0; i < pageIndex && i < vm.Pages.Count; i++)
                {
                    var p = vm.Pages[i];
                    accX += p.DisplayWidth + p.PageMargin.Left + p.PageMargin.Right;
                }
                double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                if (pageIndex == 0)
                {
                    double targetX = vm.IsRightToLeft ? maxX : 0;
                    sv.Offset = new Vector(Math.Clamp(targetX, 0, Math.Max(0, maxX)), 0);
                }
                else
                {
                    double targetX = vm.IsRightToLeft
                        ? (maxX > 10 ? Math.Clamp(maxX - accX, 0, maxX) : 0)
                        : (maxX > 10 ? Math.Clamp(accX, 0, maxX) : accX);
                    sv.Offset = new Vector(targetX, 0);
                }
            }
            else if (vm.IsFlipMode)
            {
                var flipSv = GetFlipScrollViewer();
                if (flipSv != null)
                {
                    flipSv.Offset = Vector.Zero;
                }
            }
        }

        // Pass 0: Áp dụng ngay lập tức
        ApplyScrollPosition();
        try { listBox.ScrollIntoView(targetItem); } catch { }

        // Kích hoạt giải mã ngay lập tức trang mục tiêu và các trang lân cận để triệt tiêu lỗi stuck '⏳ Đang tải trang...'
        _ = vm.EnsureSinglePageLoadedAsync(targetItem);
        if (pageIndex + 1 < vm.Pages.Count)
        {
            _ = vm.EnsureSinglePageLoadedAsync(vm.Pages[pageIndex + 1]);
        }
        if (pageIndex > 0)
        {
            _ = vm.EnsureSinglePageLoadedAsync(vm.Pages[pageIndex - 1]);
        }

        // Pass 1: Sau khi layout hoàn tất lượt đầu
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (reqVersion != _scrollRequestVersion) return;
            ApplyScrollPosition();
            try { listBox.ScrollIntoView(targetItem); } catch { }

            // Pass 2: Sau khi Render layout
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (reqVersion != _scrollRequestVersion) return;
                ApplyScrollPosition();
                try { listBox.ScrollIntoView(targetItem); } catch { }

                // Pass 3: Background - kết thúc programmatic scroll
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (reqVersion != _scrollRequestVersion) return;
                    _targetRequestedPageIndex = null;
                    _isProgrammaticScroll = false;
                    RefreshScrubberSlider();
                }, Avalonia.Threading.DispatcherPriority.Background);
            }, Avalonia.Threading.DispatcherPriority.Render);
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void OnPageContainerAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control ctrl && ctrl.DataContext is ReaderPageItem pageItem && DataContext is ComicReaderViewModel vm)
        {
            // Tự động đồng bộ kích thước trang nếu ZoomLevel > 1.0:
            if (Math.Abs(vm.ZoomLevel - 1.0) > 0.01)
            {
                double vw = Math.Max(240, vm.ViewportWidth);
                double vh = Math.Max(240, vm.ViewportHeight);
                double singlePageVw = (vm.IsFlipMode && vm.IsDoublePage) ? Math.Max(120, vw * 0.5) : vw;
                pageItem.RecalculateDimensions(vm.FitMode, singlePageVw, vh, vm.ZoomLevel);
            }

            // Luôn luôn kích hoạt nạp ảnh (tự load trang không bị gián đoạn):
            if (!pageItem.IsLoaded)
            {
                _ = vm.EnsureSinglePageLoadedAsync(pageItem);
            }
        }
    }

    private void OnReaderScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        try
        {
            var listBox = GetActiveReaderListBox();
            if (listBox == null || !listBox.IsVisible) return;

            // 1. Chỉ chấp nhận sự kiện bắt nguồn từ bên trong ReaderPagesListBox (loại bỏ hoàn toàn Drawer, Popups, Settings)
            if (e.Source is not Visual visual || (!listBox.IsVisualAncestorOf(visual) && e.Source != listBox))
            {
                return;
            }

            var scrollViewer = GetReaderScrollViewer();
            if (scrollViewer == null) return;

            if (DataContext is not ComicReaderViewModel vm || !vm.IsScrollMode || vm.Pages.Count == 0 || vm.IsLoadingChapter) return;
            if (vm.NavigationState == ReaderNavigationState.UserScrubbing) return;

            long now = Environment.TickCount64;
            if (now < _suppressScrollChangedUntilTick) return;
            long pinchElapsed = now - _lastPinchEndTick;

            if (_isPinching || now < _pinchCooldownUntilTick ||
                (_lastPinchEndTick > 0 && pinchElapsed >= 0 && pinchElapsed < 800))
            {
                if (_pinchTargetPageIndex >= 0 && vm.Pages.Count > _pinchTargetPageIndex)
                {
                    vm.CurrentPageIndex = _pinchTargetPageIndex;
                }
                return;
            }

            if (_isProgrammaticScroll)
            {
                if (now - _lastUserScrollInputTick < 600)
                {
                    _isProgrammaticScroll = false;
                }
                else
                {
                    return;
                }
            }

            if (_isUserDraggingScrubber || _isDoubleTapZooming)
            {
                return;
            }

            // TỐI ƯU HÓA 60-120 FPS KHI ĐANG TỰ CUỘN (AUTO-SCROLL):
            // Tuyệt đối không duyệt Visual Tree (GetVisualDescendants) để triệt tiêu 100% hiện tượng drop frame / khựng giật
            if (vm.IsAutoScrolling || _isAutoScrollActive || _isWebScrollActive)
            {
                if (now - _lastAutoScrollPageUpdateTick < 500) return;
                _lastAutoScrollPageUpdateTick = now;

                if (!vm.IsHorizontalScrollMode)
                {
                    double autoScrollMaxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
                    if (autoScrollMaxY > 0)
                    {
                        int quickIdx = (int)Math.Round(Math.Clamp(scrollViewer.Offset.Y / autoScrollMaxY, 0.0, 1.0) * (vm.Pages.Count - 1));
                        if (quickIdx != vm.CurrentPageIndex)
                        {
                            vm.UpdatePageIndexFromScroll(quickIdx);
                        }
                    }
                }
                else
                {
                    double autoScrollMaxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                    if (autoScrollMaxX > 0)
                    {
                        double ratio = vm.IsRightToLeft
                            ? Math.Clamp((autoScrollMaxX - scrollViewer.Offset.X) / autoScrollMaxX, 0.0, 1.0)
                            : Math.Clamp(scrollViewer.Offset.X / autoScrollMaxX, 0.0, 1.0);
                        int quickIdx = (int)Math.Round(ratio * (vm.Pages.Count - 1));
                        if (quickIdx != vm.CurrentPageIndex)
                        {
                            vm.UpdatePageIndexFromScroll(quickIdx);
                        }
                    }
                }
                return;
            }

            bool isTargetingNonZeroPage = _targetRequestedPageIndex.HasValue && _targetRequestedPageIndex.Value > 0 && (now - _lastTargetRequestedTick < 3000);

            // A. CHẾ ĐỘ CUỘN NGANG (Horizontal Scroll Mode LTR / RTL)
            if (vm.IsHorizontalScrollMode)
            {
                double vw = scrollViewer.Viewport.Width > 10 ? scrollViewer.Viewport.Width : listBox.Bounds.Width;
                if (vw <= 10) return;

                double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                if (maxX <= 10 && vm.Pages.Count > 1) return;
                bool isAtStart = vm.IsRightToLeft ? scrollViewer.Offset.X >= maxX - 6 : scrollViewer.Offset.X <= 6;
                bool isAtEnd = vm.IsRightToLeft ? scrollViewer.Offset.X <= 6 : (maxX > 0 && scrollViewer.Offset.X >= maxX - 6);

                if (isAtStart)
                {
                    if (isTargetingNonZeroPage || _isProgrammaticScroll || (vm.CurrentPageIndex > 0 && now - _lastTargetRequestedTick < 2500)) return;
                    vm.IsScrollAtStart = true;
                    vm.IsScrollAtEnd = false;
                    vm.UpdatePageIndexFromScroll(0);
                    return;
                }
                if (isAtEnd)
                {
                    vm.IsScrollAtStart = false;
                    vm.IsScrollAtEnd = true;
                    vm.UpdatePageIndexFromScroll(vm.Pages.Count - 1);
                    return;
                }
                vm.IsScrollAtStart = false;
                vm.IsScrollAtEnd = false;

                int bestPageIndexX = -1;
                // Với LTR: điểm đọc 35% từ mép trái; Với RTL (Manga): điểm đọc 35% từ mép phải (tức 65% từ mép trái)
                double anchorX = vm.IsRightToLeft ? vw * 0.65 : vw * 0.35;

                try
                {
                    var realizedContainers = listBox.GetVisualDescendants().OfType<ListBoxItem>().ToList();
                    foreach (var container in realizedContainers)
                    {
                        if (container == null || !container.IsAttachedToVisualTree() || !container.IsVisible) continue;
                        var pt = container.TranslatePoint(new Point(0, 0), scrollViewer);
                        if (pt.HasValue)
                        {
                            double left = pt.Value.X;
                            double right = left + container.Bounds.Width;
                            if (anchorX >= left && anchorX < right)
                            {
                                if (container.DataContext is ReaderPageItem pageItem)
                                {
                                    bestPageIndexX = pageItem.Index;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }

                if (bestPageIndexX < 0 && maxX > 0)
                {
                    double ratio = vm.IsRightToLeft
                        ? Math.Clamp((maxX - scrollViewer.Offset.X) / maxX, 0.0, 1.0)
                        : Math.Clamp(scrollViewer.Offset.X / maxX, 0.0, 1.0);
                    bestPageIndexX = (int)Math.Round(ratio * (vm.Pages.Count - 1));
                }

                if (bestPageIndexX >= 0 && bestPageIndexX != vm.CurrentPageIndex)
                {
                    vm.UpdatePageIndexFromScroll(bestPageIndexX);
                }
                return;
            }

            // B. CHẾ ĐỘ CUỘN DỌC (Webtoon Vertical Scroll Mode)
            double vh = scrollViewer.Viewport.Height > 10 ? scrollViewer.Viewport.Height : listBox.Bounds.Height;
            if (vh <= 10) return;

            double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
            if (maxY <= 10 && vm.Pages.Count > 1) return;

            // Kích hoạt preload ngầm chương kế tiếp/trước khi cuộn bằng tay (kéo scrollbar hoặc swipe)
            if (maxY > 0)
            {
                if (scrollViewer.Offset.Y >= maxY * 0.40 && vm.CanGoNextChapter && !_hasPreloadedNextInCurrentChapter)
                {
                    _hasPreloadedNextInCurrentChapter = true;
                    _ = vm.PreloadAdjacentChapterInBackgroundAsync(isNext: true);
                }
                else if (scrollViewer.Offset.Y <= maxY * 0.60 && vm.CanGoPrevChapter && !_hasPreloadedPrevInCurrentChapter)
                {
                    _hasPreloadedPrevInCurrentChapter = true;
                    _ = vm.PreloadAdjacentChapterInBackgroundAsync(isNext: false);
                }
            }

            if (scrollViewer.Offset.Y <= 6)
            {
                if (isTargetingNonZeroPage || _isProgrammaticScroll || (vm.CurrentPageIndex > 0 && now - _lastTargetRequestedTick < 2500)) return;
                vm.IsScrollAtStart = true;
                vm.IsScrollAtEnd = false;
                vm.UpdatePageIndexFromScroll(0);
                return;
            }
            if (maxY > 0 && scrollViewer.Offset.Y >= maxY - 6)
            {
                vm.IsScrollAtStart = false;
                vm.IsScrollAtEnd = true;
                vm.UpdatePageIndexFromScroll(vm.Pages.Count - 1);
                return;
            }
            vm.IsScrollAtStart = false;
            vm.IsScrollAtEnd = false;

            // Điểm đọc trọng tâm Read Anchor 35% từ đỉnh màn hình
            int bestPageIndex = -1;
            double anchorY = vh * 0.35;

            // Ưu tiên 1: Lấy trực tiếp từ các ListBoxItem đang hiện thực hóa trong Viewport
            try
            {
                var realizedContainers = listBox.GetVisualDescendants().OfType<ListBoxItem>().ToList();
                foreach (var container in realizedContainers)
                {
                    if (container == null || !container.IsAttachedToVisualTree() || !container.IsVisible) continue;
                    var pt = container.TranslatePoint(new Point(0, 0), scrollViewer);
                    if (pt.HasValue)
                    {
                        double top = pt.Value.Y;
                        double bottom = top + container.Bounds.Height;
                        if (anchorY >= top && anchorY < bottom)
                        {
                            if (container.DataContext is ReaderPageItem pageItem)
                            {
                                bestPageIndex = pageItem.Index;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }

            // Ưu tiên 2: Fallback chính xác theo tỷ lệ Offset / MaxY thực tế của ScrollViewer
            if (bestPageIndex < 0 && maxY > 0)
            {
                double ratio = Math.Clamp(scrollViewer.Offset.Y / maxY, 0.0, 1.0);
                bestPageIndex = (int)Math.Round(ratio * (vm.Pages.Count - 1));
            }

            if (bestPageIndex >= 0 && bestPageIndex != vm.CurrentPageIndex)
            {
                vm.UpdatePageIndexFromScroll(bestPageIndex);
            }
        }
        catch { }
    }
    private void OnViewportPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // 0. Nếu click/tap trúng Float Icon thu nhỏ: mở lại nút cuộn đầy đủ ngay lập tức mà vẫn tiếp tục cuộn
        if (e.Source is Visual v && (v == this.FindControl<Border>("AutoScrollMiniFloatBorder") || v.FindAncestorOfType<Border>()?.Name == "AutoScrollMiniFloatBorder"))
        {
            RestoreFullAutoScrollHelper();
            e.Handled = true;
            return;
        }

        // 1. Nếu chế độ Auto-Scroll Helper đang kích hoạt:
        if (_isAutoScrollActive)
        {
            Point clickPos = e.GetPosition(this);
            double distToAnchor = Math.Sqrt(Math.Pow(clickPos.X - _autoScrollAnchor.X, 2) + Math.Pow(clickPos.Y - _autoScrollAnchor.Y, 2));
            if (e.Pointer.Type == PointerType.Mouse || distToAnchor > 70.0)
            {
                // Click chuột (Windows) hoặc chạm ra ngoài nút (Android) -> Thoát Auto-Scroll ngay lập tức
                DeactivateAutoScrollHelper();
                _isPointerTapCandidate = false;
                _isPanHolding = false;
                _isPanDragging = false;
                e.Handled = true;
                return;
            }
            else
            {
                // Chạm vào nút trên màn hình cảm ứng: Giữ tương tác để swipe tiếp
                _isAutoScrollInteracting = true;
                _autoScrollFadeTimer.Stop();
                e.Handled = true;
                return;
            }
        }

        StopKineticScroll();
        if (DataContext is ComicReaderViewModel vmAuto && vmAuto.IsAutoScrolling)
        {
            vmAuto.StopAutoScroll();
        }

        if (IsScrollBarOrInteractiveControl(e.Source as Visual))
        {
            _lastUserScrollInputTick = Environment.TickCount64;
            _isPointerTapCandidate = false;
            _isPanHolding = false;
            _isPanDragging = false;
            _holdScrollTimer.Stop();
            return;
        }

        Point pressPtInit = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;

        // Nếu đang ở chế độ Cuộn chuột kiểu Web (Windows) mà người dùng click bất kỳ phím chuột nào (Trái, Phải, Giữa...): Thoát chế độ
        if (_isWebScrollActive && !OperatingSystem.IsAndroid())
        {
            DeactivateWebScroll();
            _isPointerTapCandidate = false;
            _isPanHolding = false;
            _isPanDragging = false;
            e.Handled = true;
            return;
        }

        // 2. Hỗ trợ Chuột giữa (Middle Click) trên Windows / Android:
        if (props.IsMiddleButtonPressed)
        {
            if (DataContext is ComicReaderViewModel vmMid && vmMid.IsScrollMode)
            {
                if (OperatingSystem.IsAndroid())
                {
                    // ANDROID: Giữ nguyên 100% logic cũ
                    bool isCtrlPressed = (e.KeyModifiers & KeyModifiers.Control) != 0;
                    if (isCtrlPressed)
                    {
                        OnOpenAutoScrollConfigFromMoreMenuClick(this, new RoutedEventArgs());
                        _isPointerTapCandidate = false;
                        _isPanHolding = false;
                        _isPanDragging = false;
                        e.Handled = true;
                        return;
                    }

                    ActivateAutoScrollHelper(pressPtInit);
                    vmMid.ShowTransientToast("💡 Mẹo: Nhấn Ctrl + Chuột giữa để cài đặt nút cuộn", 3000);
                    _isPointerTapCandidate = false;
                    _isPanHolding = false;
                    _isPanDragging = false;
                    e.Handled = true;
                    return;
                }
                else
                {
                    // WINDOWS:
                    // 1. Shift + Middle Click -> Vào cài đặt nút cuộn
                    bool isShiftPressed = (e.KeyModifiers & KeyModifiers.Shift) != 0;
                    if (isShiftPressed)
                    {
                        DeactivateWebScroll();
                        OnOpenAutoScrollConfigFromMoreMenuClick(this, new RoutedEventArgs());
                        _isPointerTapCandidate = false;
                        _isPanHolding = false;
                        _isPanDragging = false;
                        e.Handled = true;
                        return;
                    }

                    // 2. Ctrl + Middle Click -> Dùng nút cuộn (không cho move mouse để cuộn, chỉ click nút mũi tên)
                    bool isCtrlPressed = (e.KeyModifiers & KeyModifiers.Control) != 0;
                    if (isCtrlPressed)
                    {
                        DeactivateWebScroll();
                        ActivateAutoScrollHelper(pressPtInit);
                        vmMid.ShowTransientToast("💡 Mẹo: Nhấn Shift + Chuột giữa để cài đặt nút cuộn", 3000);
                        _isPointerTapCandidate = false;
                        _isPanHolding = false;
                        _isPanDragging = false;
                        e.Handled = true;
                        return;
                    }

                    // 3. Single Middle Click -> Tự do cuộn lên xuống mượt mà như Web (tách biệt nút cuộn, không icon, hover xa nhanh, gần chậm)
                    if (_isWebScrollActive)
                    {
                        DeactivateWebScroll();
                    }
                    else
                    {
                        DeactivateAutoScrollHelper();
                        ActivateWebScroll(pressPtInit);
                    }
                    _isPointerTapCandidate = false;
                    _isPanHolding = false;
                    _isPanDragging = false;
                    e.Handled = true;
                    return;
                }
            }
        }

        // Hỗ trợ 2 phím hông chuột phụ trên Desktop (XButton1 = Back, XButton2 = Forward)
        if (props.IsXButton1Pressed)
        {
            if (DataContext is ComicReaderViewModel vmX1)
            {
                if (vmX1.IsRightToLeft) vmX1.NextPage();
                else vmX1.PrevPage();
                e.Handled = true;
                return;
            }
        }
        else if (props.IsXButton2Pressed)
        {
            if (DataContext is ComicReaderViewModel vmX2)
            {
                if (vmX2.IsRightToLeft) vmX2.PrevPage();
                else vmX2.NextPage();
                e.Handled = true;
                return;
            }
        }

        if (!props.IsLeftButtonPressed && e.Pointer.Type != PointerType.Touch && e.Pointer.Type != PointerType.Pen)
        {
            _isPointerTapCandidate = false;
            _isPanHolding = false;
            _isPanDragging = false;
            _holdScrollTimer.Stop();
            return;
        }

        Point pos = e.GetPosition(this);

        // 3. Trên Android: Bỏ qua việc hold tap để bật nút cuộn vì đã có nút cuộn trực tiếp trên thanh công cụ
        _holdScrollTimer.Stop();
        long now = Environment.TickCount64;

        long pinchElapsed = now - _lastPinchEndTick;
        // Chuẩn Tachiyomi/Mihon: Không bao giờ nuốt cú chạm ngón tay của người dùng (Zero Input Delay)!
        // Chỉ vô hiệu hóa Tap Candidate nếu chạm quá sát thời điểm vừa pinch (chống nảy mở HUD nhầm)
        if (_lastPinchEndTick > 0 && pinchElapsed >= 0 && pinchElapsed < 80)
        {
            _isPointerTapCandidate = false;
        }

        // Dọn sạch con trỏ mồ côi (Ghost Pointers) khi KHÔNG trong cử chỉ pinch (> 70ms)
        if (!_isPinching && _pointerLastSeenTicks.Count > 0)
        {
            List<int>? staleKeys = null;
            foreach (var kvp in _pointerLastSeenTicks)
            {
                if (now - kvp.Value > 70)
                {
                    staleKeys ??= new List<int>();
                    staleKeys.Add(kvp.Key);
                }
            }
            if (staleKeys != null)
            {
                foreach (var k in staleKeys)
                {
                    _activePointers.Remove(k);
                    _pointerLastSeenTicks.Remove(k);
                }
            }
        }

        if (_activePointers.Count == 0)
        {
            _isPinching = false;
            _isPanHolding = false;
            _isPanDragging = false;
        }

        _activePointers[e.Pointer.Id] = pos;
        _pointerLastSeenTicks[e.Pointer.Id] = now;

        // Cử chỉ 2 ngón tay Pinch-to-zoom: Kích hoạt ngay khi có từ 2 con trỏ trở lên trên màn hình
        if (_activePointers.Count >= 2)
        {
            _isOneFingerZoomCandidate = false;
            _isOneFingerZooming = false;
            _isPanHolding = false;
            _isPanDragging = false;
            _isPointerTapCandidate = false;
            StopKineticScroll();

            var points = _activePointers.Values.Take(2).ToArray();
            StartPinchGesture(points[0], points[1]);
            return;
        }

        // Cử chỉ Zoom 1 ngón tay (One-finger Double-Tap & Drag - Gợi ý 18):
        // Nếu nhấp lần 2 trong vòng 400ms và giữ ngón tay trên màn hình -> Kích hoạt chế độ kéo để zoom
        long tapInterval = now - _lastTapTick;
        double tapDist = Math.Sqrt(Math.Pow(pos.X - _lastTapPoint.X, 2) + Math.Pow(pos.Y - _lastTapPoint.Y, 2));
        if (tapInterval <= 400 && tapDist < 50.0 && DataContext is ComicReaderViewModel vmTap)
        {
            _isOneFingerZoomCandidate = true;
            _isOneFingerZooming = false;
            _oneFingerZoomStartPoint = pos;
            _oneFingerZoomStartZoom = vmTap.ZoomLevel;
        }
        else
        {
            _isOneFingerZoomCandidate = false;
            _isOneFingerZooming = false;
        }

        _pointerPressPoint = pos;
        _pointerPressTick = now;
        _isPointerTapCandidate = true;

        _panStartPoint = pos;
        _panLastPoint = pos;
        _panStartTick = now;
        _lastPanMoveTick = now;
        _isPanHolding = true;
        _isPanDragging = false;
        _panVelocityX = 0;
        _panVelocityY = 0;
    }

    private void OnViewportPointerMoved(object? sender, PointerEventArgs e)
    {
        Point currentPoint = e.GetPosition(this);
        long moveNow = Environment.TickCount64;

        if (_isWebScrollActive && !OperatingSystem.IsAndroid())
        {
            double dy = currentPoint.Y - _webScrollAnchor.Y;
            double dx = currentPoint.X - _webScrollAnchor.X;
            const double DeadZone = 10.0;

            if (Math.Abs(dy) <= DeadZone)
            {
                _webScrollVelocityY = 0;
            }
            else
            {
                double distY = dy - Math.Sign(dy) * DeadZone;
                // Vận tốc phi tuyến chuẩn Web: Điểm hover càng gần cuộn càng chậm, càng xa cuộn càng nhanh
                _webScrollVelocityY = Math.Sign(distY) * Math.Pow(Math.Abs(distY), 1.25) * 0.14;
            }

            if (Math.Abs(dx) <= DeadZone)
            {
                _webScrollVelocityX = 0;
            }
            else
            {
                double distX = dx - Math.Sign(dx) * DeadZone;
                _webScrollVelocityX = Math.Sign(distX) * Math.Pow(Math.Abs(distX), 1.25) * 0.14;
            }
            e.Handled = true;
            return;
        }

        if (_holdScrollTimer.IsEnabled)
        {
            double holdDist = Math.Sqrt(Math.Pow(currentPoint.X - _holdScrollCandidatePoint.X, 2) + Math.Pow(currentPoint.Y - _holdScrollCandidatePoint.Y, 2));
            if (holdDist > 25.0)
            {
                // Ngón tay di chuyển quá 25px -> Người dùng đang vuốt cuộn bình thường, hủy hold 2s
                _holdScrollTimer.Stop();
            }
        }

        if (_isAutoScrollActive)
        {
            if (DataContext is ComicReaderViewModel vmAuto && vmAuto.IsAutoScrolling)
            {
                // Đang trong chế độ tự động cuộn rảnh tay bằng nút mũi tên:
                // Chuột di chuyển tự do không được thay đổi vận tốc hay làm giật cuộn!
                e.Handled = true;
                return;
            }

            double dx = currentPoint.X - _autoScrollAnchor.X;
            double dy = currentPoint.Y - _autoScrollAnchor.Y;
            UpdateAutoScrollVisualState(dx, dy);
            e.Handled = true;
            return;
        }

        if (_activePointers.Count == 0 && !_isPanDragging)
        {
            _isPanHolding = false;
            _isPointerTapCandidate = false;
            return;
        }

        // QUY TẮC CỐT LÕI: Chỉ cập nhật con trỏ nếu con trỏ này ĐÃ ĐƯỢC ghi nhận trong Pressed!
        // Tuyệt đối không tự tiện thêm con trỏ ma vào _activePointers!
        if (!_activePointers.ContainsKey(e.Pointer.Id))
        {
            if (!_isPinching && !_isPanHolding)
            {
                return;
            }
            _activePointers[e.Pointer.Id] = currentPoint;
        }
        else
        {
            _activePointers[e.Pointer.Id] = currentPoint;
        }
        _pointerLastSeenTicks[e.Pointer.Id] = moveNow;

        // Dọn sạch con trỏ mồ côi nếu không di chuyển trong 90ms (chống dính ngón tay ảo)
        if (!_isPinching && _pointerLastSeenTicks.Count > 1)
        {
            List<int>? staleKeys = null;
            foreach (var kvp in _pointerLastSeenTicks)
            {
                if (kvp.Key != e.Pointer.Id && moveNow - kvp.Value > 90)
                {
                    staleKeys ??= new List<int>();
                    staleKeys.Add(kvp.Key);
                }
            }
            if (staleKeys != null)
            {
                foreach (var k in staleKeys)
                {
                    _activePointers.Remove(k);
                    _pointerLastSeenTicks.Remove(k);
                }
            }
        }

        if (DataContext is not ComicReaderViewModel vm) return;
        if (vm.IsMarginEditorOpen) return;

        // Xử lý cử chỉ Zoom 1 ngón tay (One-finger Double-Tap & Drag - Gợi ý 18):
        if (_isOneFingerZoomCandidate || _isOneFingerZooming)
        {
            double dragDy = currentPoint.Y - _oneFingerZoomStartPoint.Y;
            if (!_isOneFingerZooming && Math.Abs(dragDy) >= 12.0)
            {
                _isOneFingerZooming = true;
                _isPanHolding = false;
                _isPanDragging = false;
                _isPointerTapCandidate = false;
                _singleTapTimer.Stop();
                _lastTapTick = 0;
            }

            if (_isOneFingerZooming)
            {
                // Kéo ngón tay lên (Y giảm) -> Phóng to (Zoom In); Kéo ngón tay xuống (Y tăng) -> Thu nhỏ (Zoom Out)
                double factor = Math.Pow(2.0, -dragDy / 240.0);
                double targetZoom = Math.Clamp(_oneFingerZoomStartZoom * factor, 0.25, 8.0);
                if (Math.Abs(targetZoom - 1.0) <= 0.03) targetZoom = 1.0;

                ShowFloatingZoomBadge(targetZoom);

                long nowTick = Environment.TickCount64;
                if (nowTick - _lastPinchLayoutTick >= 33 && Math.Abs(targetZoom - _lastAppliedPinchZoom) >= 0.01)
                {
                    _lastAppliedPinchZoom = targetZoom;
                    _lastPinchLayoutTick = nowTick;
                    vm.ApplyPinchZoomFast(targetZoom, vm.CurrentPageIndex);
                }
                e.Handled = true;
                return;
            }
        }

        // Xử lý cử chỉ 2 ngón tay Pinch-to-zoom: Kích hoạt ngay khi có từ 2 con trỏ trở lên trên màn hình
        if (_activePointers.Count >= 2)
        {
            // KHÓA HOÀN TOÀN THAO TÁC DRAG KHI CÓ 2 NGÓN TAY TRÊN MÀN HÌNH:
            _isPanHolding = false;
            _isPanDragging = false;
            var points = _activePointers.Values.Take(2).ToArray();
            PerformPinchZoomStep(points[0], points[1]);
            e.Handled = true;
            return;
        }

        if (_isPinching)
        {
            // Trong khi đang pinch: CHẶN ĐỨNG HOÀN TOÀN không cho scroll theo ngón tay lên xuống!
            e.Handled = true;
            return;
        }

        // CHỈ ĐƯỢC PHÉP DRAG ẢNH KHI CHỈ CÒN 1 NGÓN TAY:
        if (!_isPanHolding) return;
        double totalDx = currentPoint.X - _panStartPoint.X;
        double totalDy = currentPoint.Y - _panStartPoint.Y;
        double totalDist = Math.Sqrt(totalDx * totalDx + totalDy * totalDy);

        bool isZoomedFlip = vm.IsFlipMode && vm.ZoomLevel > 1.02;
        bool canPanScroll = vm.IsScrollMode || isZoomedFlip;

        if (!canPanScroll)
        {
            // Ở chế độ Flip mode zoom 1.0: không pan ScrollViewer, để cử chỉ Swipe lật trang xử lý khi nhả tay
            return;
        }

        // Ngưỡng kéo (Touch Slop): Phân biệt rõ ràng giữa chạm ngón tay (Tap) và kéo rê (Pan)
        // Trên màn hình cảm ứng Android DPI cao, vi rung lắc da ngón tay đạt tới 20px, do đó ngưỡng là 28.0px
        double slopThreshold = (e.Pointer.Type == PointerType.Mouse) ? 8.0 : 28.0;
        if (!_isPanDragging)
        {
            if (totalDist >= slopThreshold)
            {
                _isPanDragging = true;
                _isPointerTapCandidate = false; // Đã kéo quá ngưỡng slop thì mới hủy Tap
                _lastTapTick = 0;
                _lastTapPoint = new Point(-9999, -9999);
                _singleTapTimer.Stop();

                // QUY TẮC WORKFLOW MỤC 15.14: TUYỆT ĐỐI KHÔNG CAPTURE TOUCH TRÊN ANDROID!
                if (e.Pointer.Type == PointerType.Mouse)
                {
                    var viewport = sender as IInputElement ?? this;
                    e.Pointer.Capture(viewport);
                }

                // Không tự động ẩn thanh overlay khi cuộn trang: Phải đợi người dùng bấm vào lại mới ẩn
                // if (vm.IsOverlayVisible && !vm.HasActivePopup)
                // {
                //     vm.IsOverlayVisible = false;
                // }
            }
            else
            {
                return;
            }
        }

        double deltaX = currentPoint.X - _panLastPoint.X;
        double deltaY = currentPoint.Y - _panLastPoint.Y;

        long now = Environment.TickCount64;
        double dt = Math.Max(1.0, now - _lastPanMoveTick);
        _lastPanMoveTick = now;

        // Vận tốc tức thời (px/ms)
        double instantVx = deltaX / dt;
        double instantVy = deltaY / dt;
        _panVelocityX = _panVelocityX * 0.35 + instantVx * 0.65;
        _panVelocityY = _panVelocityY * 0.35 + instantVy * 0.65;

        _panLastPoint = currentPoint;
        _lastUserScrollInputTick = now;

        if (vm.IsScrollMode)
        {
            var scrollViewer = GetReaderScrollViewer();
            if (scrollViewer != null)
            {
                double effectiveDeltaX = (vm.IsHorizontalScrollMode && vm.IsRightToLeft) ? -deltaX : deltaX;
                double newX = scrollViewer.Offset.X - effectiveDeltaX;
                double newY = scrollViewer.Offset.Y - deltaY;

                double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);

                scrollViewer.Offset = new Vector(Math.Clamp(newX, 0, maxX), Math.Clamp(newY, 0, maxY));
                CheckContinuousOverscroll(vm, scrollViewer, deltaX, deltaY, maxX, maxY);
            }
        }
        else if (isZoomedFlip)
        {
            var flipScrollViewer = GetFlipScrollViewer();
            if (flipScrollViewer != null)
            {
                double newX = flipScrollViewer.Offset.X - deltaX;
                double newY = flipScrollViewer.Offset.Y - deltaY;

                double maxX = Math.Max(0, flipScrollViewer.Extent.Width - flipScrollViewer.Viewport.Width);
                double maxY = Math.Max(0, flipScrollViewer.Extent.Height - flipScrollViewer.Viewport.Height);

                flipScrollViewer.Offset = new Vector(Math.Clamp(newX, 0, maxX), Math.Clamp(newY, 0, maxY));
            }
        }

        e.Handled = true;
    }

    private void OnViewportPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _holdScrollTimer.Stop();

        if (_isAutoScrollActive)
        {
            if (DataContext is ComicReaderViewModel vmAuto && vmAuto.IsAutoScrolling)
            {
                // Đang tự cuộn rảnh tay bằng nút mũi tên: nhấc tay trên cảm ứng không reset visual state và không hủy cuộn
                _isAutoScrollInteracting = false;
                _isPointerTapCandidate = false;
                _isPanHolding = false;
                _isPanDragging = false;
                _lastTapTick = 0;
                e.Handled = true;
                return;
            }

            if (e.Pointer.Type == PointerType.Touch || OperatingSystem.IsAndroid())
            {
                _isAutoScrollInteracting = false;
                // Nhấc ngón tay ra: trở về trạng thái (1) (cả 2 mũi tên) và dừng cuộn
                UpdateAutoScrollVisualState(0, 0);
                _autoScrollFadeTimer.Stop();
                _autoScrollFadeTimer.Start(); // Đếm 1.5s tự động ẩn nếu không chạm tiếp
                _isPointerTapCandidate = false;
                _isPanHolding = false;
                _isPanDragging = false;
                _lastTapTick = 0;
                e.Handled = true;
                return;
            }
            // Trên Windows (Mouse): Sau cú click chuột giữa, người dùng di chuyển chuột tự do cho đến khi click lại
        }

        if (e.Pointer.Type == PointerType.Mouse)
        {
            e.Pointer.Capture(null);
        }

        if (_isOneFingerZooming)
        {
            if (DataContext is ComicReaderViewModel vm1)
            {
                vm1.FinishPinchZoom(_lastAppliedPinchZoom, vm1.CurrentPageIndex);
            }
            _isOneFingerZooming = false;
            _isOneFingerZoomCandidate = false;
            _floatingZoomBadgeTimer?.Stop();
            _floatingZoomBadgeTimer?.Start();
            _isPointerTapCandidate = false;
            _isPanHolding = false;
            _isPanDragging = false;
            _lastTapTick = 0;
            _activePointers.Remove(e.Pointer.Id);
            _pointerLastSeenTicks.Remove(e.Pointer.Id);
            e.Handled = true;
            return;
        }

        _activePointers.Remove(e.Pointer.Id);
        _pointerLastSeenTicks.Remove(e.Pointer.Id);

        // KHI NGƯỜI DÙNG NHẤC TAY TRONG KHI ĐANG PINCH ZOOM:
        if (_isPinching)
        {
            // Bất kỳ ngón tay nào nhấc lên khi đang pinch đều kết thúc cử chỉ pinch dứt điểm!
            // Dọn sạch con trỏ, triệt tiêu 100% hiện tượng ngón tay thứ 2 biến thành con trỏ ma dính ảo!
            EndPinchZoom();
            e.Handled = true;
            return;
        }

        // Nếu không còn con trỏ nào, dọn sạch hoàn toàn trạng thái Pan
        if (_activePointers.Count == 0)
        {
            _activePointers.Clear();
            _pointerLastSeenTicks.Clear();
            _isPanHolding = false;
            _isPanDragging = false;
        }

        long now = Environment.TickCount64;
        long pinchElapsed = now - _lastPinchEndTick;
        // Chống nảy chạm Tap mở HUD nếu vừa kết thúc cử chỉ pinch hai ngón tay trong vòng 120ms
        if (_lastPinchEndTick > 0 && pinchElapsed >= 0 && pinchElapsed < 120)
        {
            _isPointerTapCandidate = false;
        }

        _cumulativeOverscrollX = 0;
        _cumulativeOverscrollY = 0;

        bool wasDragging = _isPanDragging;
        _isPanHolding = false;
        _isPanDragging = false;

        if (IsScrollBarOrInteractiveControl(e.Source as Visual))
        {
            _isPointerTapCandidate = false;
            return;
        }

        if (DataContext is not ComicReaderViewModel vm)
        {
            _isPointerTapCandidate = false;
            return;
        }

        Point releasePoint = e.GetPosition(this);
        long elapsedMs = now - _pointerPressTick;
        double dx = releasePoint.X - _pointerPressPoint.X;
        double dy = releasePoint.Y - _pointerPressPoint.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        // Đánh giá chuẩn xác cú Tap (Single-Tap) trên thiết bị di động Android:
        double maxTapDist = (e.Pointer.Type == PointerType.Mouse) ? 12.0 : 18.0;
        bool isLegitTap = distance <= maxTapDist && elapsedMs <= 350 && !wasDragging && !_isPanDragging;

        if (wasDragging)
        {
            _isPointerTapCandidate = false;
            _lastTapTick = 0;
            _lastTapPoint = new Point(-9999, -9999);
            _singleTapTimer.Stop();
            e.Handled = true;

            // Kích hoạt Quán tính cuộn mượt mà (Kinetic Momentum)
            long releaseNow = Environment.TickCount64;
            long timeSinceLastMove = releaseNow - _lastPanMoveTick;

            if (timeSinceLastMove <= 90)
            {
                const double MaxV = 3.0; // px/ms
                _panVelocityX = Math.Clamp(_panVelocityX, -MaxV, MaxV);
                _panVelocityY = Math.Clamp(_panVelocityY, -MaxV, MaxV);

                if (Math.Abs(_panVelocityX) > 0.08 || Math.Abs(_panVelocityY) > 0.08)
                {
                    _kineticVelocityX = _panVelocityX;
                    _kineticVelocityY = _panVelocityY;
                    _kineticStopwatch.Restart();
                    SetReaderInterpolationMode(Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality);
                    _kineticTimer.Start();

                }
            }
            return;
        }

        if (!isLegitTap && !_isPointerTapCandidate) return;
        _isPointerTapCandidate = false;

        long tapNow = Environment.TickCount64;
        double tapDx = releasePoint.X - _lastTapPoint.X;
        double tapDy = releasePoint.Y - _lastTapPoint.Y;
        double tapDist = Math.Sqrt(tapDx * tapDx + tapDy * tapDy);

        if (tapNow - _lastTapTick <= 500 && tapDist < 50.0)
        {
            // Chạm đúp (Double-Tap) nhanh trong vòng 500ms -> HỦY timer single-tap ngay lập tức!
            _singleTapTimer.Stop();
            _lastTapTick = 0;

            PerformDoubleTapZoom(releasePoint);
            return;
        }

        // Chạm đơn (Single-Tap): Ghi nhận vị trí và bắt đầu đếm lùi 500ms (0.5 giây).
        // Chỉ khi hết 500ms mà không có cú chạm đúp nào thì mới ẩn / hiện thanh công cụ!
        _lastTapTick = tapNow;
        _lastTapPoint = releasePoint;
        _singleTapTimer.Stop();
        _singleTapTimer.Start();
    }

    /// <summary>
    /// Điều phối xử lý Ma trận 9 Vùng Chạm (9-Zone Tap Area) chuẩn ComicScreen:
    /// - Tâm giữa: Bật/Tắt thanh công cụ Menu HUD
    /// - Mép trái / Mép phải: Lật trang trước / sau theo chiều đọc RTL / LTR
    /// - Vùng trên / Vùng dưới (Webtoon): Cuộn trang 75% chiều cao khung hình
    /// </summary>
    private void Handle9ZoneTap(ComicReaderViewModel vm, Point pt)
    {
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 10 || h <= 10)
        {
            vm.ToggleOverlay();
            return;
        }

        // Khi bật phím ảo chuyển trang Page Button Area (- / +):
        // Các nút - và + ở dải dưới đã đảm nhiệm lùi/tiến trang, toàn bộ vùng đọc bên trên chỉ dùng để Bật/Tắt HUD.
        if (vm.IsPageButtonAreaEnabled)
        {
            vm.ToggleOverlay();
            return;
        }

        // Tỷ lệ phân vùng: Trái 30%, Giữa 40%, Phải 30% | Trên 25%, Giữa 50%, Dưới 25%
        int col = pt.X < w * 0.30 ? (vm.IsRightToLeft ? 2 : 0) : (pt.X > w * 0.70 ? (vm.IsRightToLeft ? 0 : 2) : 1);
        int row = pt.Y < h * 0.25 ? 0 : (pt.Y > h * 0.75 ? 2 : 1);

        // Vùng tâm giữa (Center: col == 1, row == 1): Bật/Tắt Menu HUD
        if (col == 1 && row == 1)
        {
            vm.ToggleOverlay();
            return;
        }

        if (vm.IsScrollMode)
        {
            var sv = GetReaderScrollViewer();
            if (sv != null)
            {
                double scrollStep = Math.Max(120, sv.Bounds.Height * 0.75);
                if (row == 0) // Vùng trên: Cuộn lên
                {
                    sv.Offset = new Vector(sv.Offset.X, Math.Max(0, sv.Offset.Y - scrollStep));
                    return;
                }
                if (row == 2) // Vùng dưới: Cuộn xuống
                {
                    sv.Offset = new Vector(sv.Offset.X, sv.Offset.Y + scrollStep);
                    return;
                }
            }

            // Trong chế độ Webtoon (cuộn dọc), chạm mép trái / mép phải không tự ý lật trang mà Bật/Tắt HUD
            vm.ToggleOverlay();
            return;
        }

        // Chế độ Lật trang (Flip Mode) khi người dùng chủ động bật 9 Vùng Chạm trong Cài Đặt:
        if (col == 0)
        {
            if (vm.IsRightToLeft) vm.NextPage();
            else vm.PrevPage();
        }
        else if (col == 2)
        {
            if (vm.IsRightToLeft) vm.PrevPage();
            else vm.NextPage();
        }
        else
        {
            vm.ToggleOverlay();
        }
    }

    /// <summary>
    /// Thực hiện thao tác Chạm đúp (Double-Tap) Zoom In / Out mượt mà, neo điểm tựa chính xác tuyệt đối,
    /// loại bỏ hoàn toàn lỗi lệch trang / tua trang trong cả chế độ Cuộn dọc (Vertical Scroll) và Lật trang (Flip Mode).
    /// </summary>
    public void PerformDoubleTapZoom(Point releasePoint)
    {
        if (DataContext is not ComicReaderViewModel vm) return;

        int savedPageIndex = vm.CurrentPageIndex;
        double oldZoom = vm.ZoomLevel;
        var scrollViewer = vm.IsScrollMode ? GetReaderScrollViewer() : GetFlipScrollViewer();
        Vector oldOffset = scrollViewer?.Offset ?? Vector.Zero;

        var lb = GetActiveReaderListBox();
        Point touchInLb = releasePoint;
        if (lb != null)
        {
            var ptInLb = this.TranslatePoint(releasePoint, lb);
            if (ptInLb.HasValue) touchInLb = ptInLb.Value;
        }

        // BẮT CHÍNH XÁC TRANG VÀ ĐIỂM TỰA NẰM NGAY DƯỚI NGÓN TAY CHẠM ĐÚP ĐỂ KHÓA CỨNG NEO ZOOM (CHỐNG TRÔI TRANG CHO TRUYỆN >3000 ẢNH)
        int targetPageIndex = FindPageIndexAtPoint(touchInLb, out double pageTopInLb, out double pageHeight, out double pageLeftInLb, out double pageWidth);
        if (targetPageIndex < 0)
        {
            targetPageIndex = Math.Clamp(savedPageIndex, 0, Math.Max(0, vm.Pages.Count - 1));
        }

        double normY = (pageHeight > 1.0) ? Math.Clamp((touchInLb.Y - pageTopInLb) / pageHeight, 0.0, 1.0) : 0.5;
        double normX = (pageWidth > 1.0) ? Math.Clamp((touchInLb.X - pageLeftInLb) / pageWidth, 0.0, 1.0) : 0.5;

        _isDoubleTapZooming = true;
        _isProgrammaticScroll = true;
        _suppressScrollChangedUntilTick = Environment.TickCount64 + 400;

        // Kích hoạt Double-Tap Zoom in / out trên mọi vùng (true = không phụ thuộc vùng ảnh)
        vm.ExecuteDoubleTapZoom(true);

        double newZoom = vm.ZoomLevel;
        double ratio = (oldZoom > 0.05) ? (newZoom / oldZoom) : 1.0;

        if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
        {
            // Chế độ Cuộn dọc (Vertical Scroll):
            // Tính toán tổng chiều cao tích lũy các trang trước đó sau khi zoom để neo chính xác 100% không trôi trang
            double topOfTargetPageY = 0;
            for (int i = 0; i < targetPageIndex && i < vm.Pages.Count; i++)
            {
                var p = vm.Pages[i];
                topOfTargetPageY += p.DisplayHeight + p.PageMargin.Top + p.PageMargin.Bottom;
            }

            var targetItem = (targetPageIndex >= 0 && targetPageIndex < vm.Pages.Count) ? vm.Pages[targetPageIndex] : null;
            double targetItemH = targetItem?.DisplayHeight ?? 1350;
            double targetItemW = targetItem?.DisplayWidth ?? 900;

            double targetOffsetY;
            double targetOffsetX;

            if (newZoom > 1.05)
            {
                // Neo chính xác tuyệt đối theo tâm điểm double-tap của người dùng:
                targetOffsetY = Math.Max(0, topOfTargetPageY + (normY * targetItemH) - touchInLb.Y);
                if (targetItemW > (scrollViewer?.Viewport.Width ?? 800))
                {
                    double docTouchX = normX * targetItemW;
                    targetOffsetX = Math.Max(0, docTouchX - touchInLb.X);
                }
                else
                {
                    targetOffsetX = 0;
                }
            }
            else
            {
                // Khi Zoom Out về 100%: căn giữa khít màn hình
                targetOffsetX = 0;
                targetOffsetY = Math.Max(0, topOfTargetPageY + (normY * targetItemH) - touchInLb.Y);
            }

            Dispatcher.UIThread.Post(() =>
            {
                var sv = GetReaderScrollViewer();
                if (sv != null)
                {
                    double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                    double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                    sv.Offset = new Vector(Math.Clamp(targetOffsetX, 0, maxX), Math.Clamp(targetOffsetY, 0, maxY));
                }

                vm.CurrentPageIndex = targetPageIndex;
                _isDoubleTapZooming = false;
                _isProgrammaticScroll = false;
                _suppressScrollChangedUntilTick = Environment.TickCount64 + 250;
            }, DispatcherPriority.Render);
        }
        else if (vm.IsScrollMode && vm.IsHorizontalScrollMode)
        {
            // Chế độ Cuộn ngang (Horizontal Scroll):
            double accX = 0;
            for (int i = 0; i < targetPageIndex && i < vm.Pages.Count; i++)
            {
                var p = vm.Pages[i];
                accX += p.DisplayWidth + p.PageMargin.Left + p.PageMargin.Right;
            }

            var targetItem = (targetPageIndex >= 0 && targetPageIndex < vm.Pages.Count) ? vm.Pages[targetPageIndex] : null;
            double targetItemW = targetItem?.DisplayWidth ?? 900;
            double targetItemH = targetItem?.DisplayHeight ?? 1350;

            double targetOffsetX;
            double targetOffsetY;

            if (newZoom > 1.05)
            {
                targetOffsetX = Math.Max(0, accX + (normX * targetItemW) - touchInLb.X);
                targetOffsetY = Math.Max(0, (normY * targetItemH) - touchInLb.Y);
            }
            else
            {
                targetOffsetX = Math.Max(0, accX + (normX * targetItemW) - touchInLb.X);
                targetOffsetY = 0;
            }

            Dispatcher.UIThread.Post(() =>
            {
                var sv = GetReaderScrollViewer();
                if (sv != null)
                {
                    double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                    double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                    sv.Offset = new Vector(Math.Clamp(targetOffsetX, 0, maxX), Math.Clamp(targetOffsetY, 0, maxY));
                }

                vm.CurrentPageIndex = targetPageIndex;
                _isDoubleTapZooming = false;
                _isProgrammaticScroll = false;
                _suppressScrollChangedUntilTick = Environment.TickCount64 + 250;
            }, DispatcherPriority.Render);
        }
        else
        {
            // Chế độ Lật trang (Flip Mode):
            double targetX;
            double targetY;
            if (newZoom > 1.05)
            {
                targetX = Math.Max(0, (oldOffset.X + releasePoint.X) * ratio - releasePoint.X);
                targetY = Math.Max(0, (oldOffset.Y + releasePoint.Y) * ratio - releasePoint.Y);
            }
            else
            {
                targetX = 0;
                targetY = 0;
            }

            Dispatcher.UIThread.Post(() =>
            {
                var sv = GetFlipScrollViewer();
                if (sv != null)
                {
                    double maxX = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
                    double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                    sv.Offset = new Vector(Math.Clamp(targetX, 0, maxX), Math.Clamp(targetY, 0, maxY));
                }

                vm.CurrentPageIndex = targetPageIndex;
                _isDoubleTapZooming = false;
                _isProgrammaticScroll = false;
                _suppressScrollChangedUntilTick = Environment.TickCount64 + 250;
            }, DispatcherPriority.Render);
        }
    }

    private bool CheckIfPointIsInsideImage(Point p)
    {
        if (DataContext is not ComicReaderViewModel vm) return true;

        double vw = Math.Max(1.0, Bounds.Width);
        double vh = Math.Max(1.0, Bounds.Height);

        if (vm.IsFlipMode)
        {
            double imgW = vm.FlipDisplayWidth;
            double imgH = vm.FlipDisplayHeight;
            if (double.IsNaN(imgW) || double.IsNaN(imgH) || imgW <= 0 || imgH <= 0)
                return true;

            double left = (vw - imgW) / 2.0;
            double top = (vh - imgH) / 2.0;
            return p.X >= left && p.X <= left + imgW && p.Y >= top && p.Y <= top + imgH;
        }
        else if (vm.IsScrollMode)
        {
            return true;
        }

        return true;
    }

    private void OnViewportPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_isPinching)
        {
            EndPinchZoom();
        }
        if (_isOneFingerZooming && DataContext is ComicReaderViewModel vm1)
        {
            vm1.FinishPinchZoom(_lastAppliedPinchZoom, vm1.CurrentPageIndex);
        }
        _isOneFingerZooming = false;
        _isOneFingerZoomCandidate = false;
        _floatingZoomBadgeTimer?.Stop();
        _floatingZoomBadgeTimer?.Start();
        _activePointers.Clear();
        _pointerLastSeenTicks.Clear();
        _isPanHolding = false;
        _isPanDragging = false;
        _isPinching = false;
        _isPointerTapCandidate = false;
        _lastTapTick = 0;
        _lastTapPoint = new Point(-9999, -9999);
        _singleTapTimer.Stop();
    }

    private void OnViewportPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        DeactivateWebScroll();
        StopKineticScroll();
        if (DataContext is not ComicReaderViewModel vm) return;

        _lastUserScrollInputTick = Environment.TickCount64;

        // Giữ Ctrl + lăn chuột = Phóng to / Thu nhỏ
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.Delta.Y > 0) ZoomWithAnchor(true);
            else if (e.Delta.Y < 0) ZoomWithAnchor(false);
            e.Handled = true;
            return;
        }

        // Chế độ Cuộn ngang liên tiếp: lăn chuột dọc chuyển thành cuộn ngang mượt mà
        if (vm.IsScrollMode && vm.IsHorizontalScrollMode && vm.ZoomLevel <= 1.05)
        {
            var scrollViewer = GetReaderScrollViewer();
            if (scrollViewer != null)
            {
                // Lăn chuột xuống (e.Delta.Y < 0): step > 0 -> tiến tới (tua tới)
                // Lăn chuột lên (e.Delta.Y > 0): step < 0 -> lùi lại (tua lui)
                double step = (e.Delta.Y != 0 ? -e.Delta.Y : e.Delta.X) * 140.0;
                double maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                double targetX = scrollViewer.Offset.X + step;

                if (vm.IsContinuousChaptersMode)
                {
                    long now = Environment.TickCount64;
                    if (now >= _lastAutoChapterTransitionTick && now - _lastAutoChapterTransitionTick > 1200)
                    {
                        bool atEnd = targetX >= maxX + 10;
                        bool atStart = targetX <= -10;
                        if (atEnd && vm.CanGoNextChapter)
                        {
                            _lastAutoChapterTransitionTick = now;
                            vm.NextChapter();
                            e.Handled = true;
                            return;
                        }
                        if (atStart && vm.CanGoPrevChapter)
                        {
                            _lastAutoChapterTransitionTick = now;
                            vm.PrevPage();
                            e.Handled = true;
                            return;
                        }
                    }
                }

                scrollViewer.Offset = new Vector(Math.Clamp(targetX, 0, maxX), scrollViewer.Offset.Y);
                e.Handled = true;
                return;
            }
        }

        // Chế độ Cuộn dọc: lăn chuột vượt biên ở chế độ đọc liền mạch
        if (vm.IsScrollMode && !vm.IsHorizontalScrollMode && vm.ZoomLevel <= 1.05 && vm.IsContinuousChaptersMode)
        {
            var scrollViewer = GetReaderScrollViewer();
            if (scrollViewer != null)
            {
                double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
                long now = Environment.TickCount64;
                if (scrollViewer.Offset.Y >= maxY - 2 && e.Delta.Y < -0.15 && vm.CanGoNextChapter && now >= _lastAutoChapterTransitionTick && now - _lastAutoChapterTransitionTick > 1200)
                {
                    _lastAutoChapterTransitionTick = now;
                    if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: true))
                    {
                        _subpixelScrollOffsetY = 0;
                        _isProgrammaticScroll = true;
                        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, 0);
                        _isProgrammaticScroll = false;
                        _hasPreloadedNextInCurrentChapter = false;
                        _hasPreloadedPrevInCurrentChapter = false;
                        e.Handled = true;
                        return;
                    }
                    vm.NextChapter();
                    e.Handled = true;
                    return;
                }
                if (scrollViewer.Offset.Y <= 2 && e.Delta.Y > 0.15 && vm.CanGoPrevChapter && now >= _lastAutoChapterTransitionTick && now - _lastAutoChapterTransitionTick > 1200)
                {
                    _lastAutoChapterTransitionTick = now;
                    if (vm.TrySeamlessTransitionToAdjacentChapter(isNext: false))
                    {
                        double newMaxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
                        _subpixelScrollOffsetY = newMaxY;
                        _isProgrammaticScroll = true;
                        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, newMaxY);
                        _isProgrammaticScroll = false;
                        _hasPreloadedNextInCurrentChapter = false;
                        _hasPreloadedPrevInCurrentChapter = false;
                        e.Handled = true;
                        return;
                    }
                    vm.PrevChapter();
                    e.Handled = true;
                    return;
                }
            }
        }

        // Ở chế độ Flip mode (khi không giữ Ctrl): lăn chuột dọc và lăn chuột ngang chuyển trang mượt mà
        if (vm.IsFlipMode && vm.ZoomLevel <= 1.05)
        {
            if (e.Delta.Y < -0.1 || e.Delta.X < -0.1) vm.NextPage();
            else if (e.Delta.Y > 0.1 || e.Delta.X > 0.1) vm.PrevPage();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Kiểm tra cử chỉ kéo vượt biên trong chế độ cuộn trang để tự động chuyển sang chương tiếp theo/chương trước
    /// khi người dùng bật tùy chọn "Đọc liền mạch" (Continuous Chapters Mode).
    /// </summary>
    private void CheckContinuousOverscroll(ComicReaderViewModel vm, ScrollViewer scrollViewer, double deltaX, double deltaY, double maxX, double maxY)
    {
        if (vm.IsLoadingChapter) return;
        // Bỏ qua hoàn toàn việc chuyển chương tự động khi đang zoom phóng to ảnh (> 1.05)
        // để người dùng tự do cuộn/drag kiểm tra chi tiết tranh và đọc chữ sát mép
        if (vm.ZoomLevel > 1.05) return;
        // Bảo vệ an toàn: Không tự ý chuyển chương nếu nội dung quá ngắn không đủ chiều dài cuộn
        if (!vm.IsHorizontalScrollMode && maxY <= 20) return;
        if (vm.IsHorizontalScrollMode && maxX <= 20) return;
        long now = Environment.TickCount64;
        if (now < _lastAutoChapterTransitionTick || now - _lastAutoChapterTransitionTick < 1400) return;

        double threshold = vm.IsContinuousChaptersMode ? 50.0 : 75.0;

        if (vm.IsHorizontalScrollMode)
        {
            bool isAtEnd = vm.IsRightToLeft
                ? scrollViewer.Offset.X <= 4
                : scrollViewer.Offset.X >= maxX - 4;
            bool isAtStart = vm.IsRightToLeft
                ? scrollViewer.Offset.X >= maxX - 4
                : scrollViewer.Offset.X <= 4;

            double pullDelta = vm.IsRightToLeft ? deltaX : -deltaX;

            if (isAtEnd && pullDelta > 0)
            {
                vm.IsScrollAtEnd = true;
                vm.IsScrollAtStart = false;
                vm.UpdatePageIndexFromScroll(vm.Pages.Count - 1);

                _cumulativeOverscrollX += pullDelta;
                if (_cumulativeOverscrollX > threshold && vm.CanGoNextChapter)
                {
                    _cumulativeOverscrollX = 0;
                    _lastAutoChapterTransitionTick = now;
                    StopKineticScroll();
                    vm.NextChapter();
                }
            }
            else if (isAtStart && pullDelta < 0)
            {
                vm.IsScrollAtStart = true;
                vm.IsScrollAtEnd = false;
                vm.UpdatePageIndexFromScroll(0);

                _cumulativeOverscrollX += pullDelta;
                if (_cumulativeOverscrollX < -threshold && vm.CanGoPrevChapter)
                {
                    _cumulativeOverscrollX = 0;
                    _lastAutoChapterTransitionTick = now;
                    StopKineticScroll();
                    vm.PrevChapter();
                }
            }
            else
            {
                _cumulativeOverscrollX = 0;
            }
        }
        else
        {
            bool isAtBottom = scrollViewer.Offset.Y >= maxY - 4;
            bool isAtTop = scrollViewer.Offset.Y <= 4;

            if (isAtBottom && deltaY < 0)
            {
                vm.IsScrollAtEnd = true;
                vm.IsScrollAtStart = false;
                vm.UpdatePageIndexFromScroll(vm.Pages.Count - 1);

                _cumulativeOverscrollY += Math.Abs(deltaY);
                if (_cumulativeOverscrollY > threshold && vm.CanGoNextChapter)
                {
                    _cumulativeOverscrollY = 0;
                    _lastAutoChapterTransitionTick = now;
                    StopKineticScroll();
                    vm.NextChapter();
                }
            }
            else if (isAtTop && deltaY > 0)
            {
                vm.IsScrollAtStart = true;
                vm.IsScrollAtEnd = false;
                vm.UpdatePageIndexFromScroll(0);

                _cumulativeOverscrollY -= Math.Abs(deltaY);
                if (_cumulativeOverscrollY < -threshold && vm.CanGoPrevChapter)
                {
                    _cumulativeOverscrollY = 0;
                    _lastAutoChapterTransitionTick = now;
                    StopKineticScroll();
                    vm.PrevChapter();
                }
            }
            else
            {
                _cumulativeOverscrollY = 0;
            }
        }
    }

    private void OnControlKeyDown(object? sender, KeyEventArgs e)
    {
        if (_isWebScrollActive)
        {
            DeactivateWebScroll();
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                return;
            }
        }

        if (_isAutoScrollActive && e.Key == Key.Escape)
        {
            DeactivateAutoScrollHelper();
            e.Handled = true;
            return;
        }

        if (DataContext is not ComicReaderViewModel vm) return;

        // Nếu đang trong ô TextBox (tìm kiếm phím tắt hoặc ghi chú memo)
        if (e.Source is TextBox)
        {
            if (vm.IsSettingsPopupOpen)
            {
                if (e.Key == Key.Escape || e.Key == Key.F5)
                {
                    vm.CloseSettingsPopup();
                    e.Handled = true;
                }
                return;
            }

            if (e.Key == Key.Escape)
            {
                vm.CancelAddBookmark();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                vm.ConfirmAddBookmark();
                e.Handled = true;
            }
            return;
        }

        // Ghi nhận tương tác phím người dùng: giải phóng ngay các cờ khóa programmatic
        _lastUserScrollInputTick = Environment.TickCount64;
        _isProgrammaticScroll = false;
        _suppressScrollChangedUntilTick = 0;

        // Trên Android: không xử lý bộ phím tắt Honeyview/Bandiview theo yêu cầu
        if (OperatingSystem.IsAndroid())
        {
            if (e.Key == Key.Back || e.Key == Key.Escape)
            {
                if (vm.HandleBackNavigation())
                {
                    e.Handled = true;
                    return;
                }
                if (vm.IsFullScreen) vm.ToggleFullScreen();
                else vm.CloseReader();
                e.Handled = true;
            }
            return;
        }

        // =========================================================================
        // 1. CHẾ ĐỘ LẮNG NGHE GÁN PHÍM TẮT MỚI (SHORTCUT LISTENING MODE)
        // =========================================================================
        if (vm.IsListeningForShortcutKey)
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                vm.CancelAssignKey();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl ||
                e.Key == Key.LeftAlt || e.Key == Key.RightAlt ||
                e.Key == Key.LeftShift || e.Key == Key.RightShift)
            {
                // Đang nhấn giữ phím bổ trợ, chờ phím chính
                return;
            }

            vm.AssignKeyToEditingShortcut(e.Key, e.KeyModifiers);
            e.Handled = true;
            return;
        }

        // =========================================================================
        // 2. KHI HỘP THOẠI CÀI ĐẶT (F5 SETTINGS MODAL) ĐANG MỞ
        // =========================================================================
        if (vm.IsSettingsPopupOpen)
        {
            if (e.Key == Key.Escape || e.Key == Key.F5)
            {
                vm.CloseSettingsPopup();
                e.Handled = true;
                return;
            }
            // Không thực hiện các lệnh đọc truyện khi đang mở Settings
            return;
        }

        // =========================================================================
        // 3. MỞ HỘP THOẠI CÀI ĐẶT & PHÍM TẮT BẰNG PHÍM F5 (BANDIVIEW STANDARD)
        // =========================================================================
        if (e.Key == Key.F5)
        {
            vm.OpenSettingsPopup(0);
            e.Handled = true;
            return;
        }

        // =========================================================================
        // 4. TRA CỨU & THỰC THI PHÍM TẮT TÙY BIẾN HOẶC MẶC ĐỊNH BANDIVIEW
        // =========================================================================
        string? action = ReaderShortcutService.Instance.MatchAction(e.Key, e.KeyModifiers);
        if (!string.IsNullOrEmpty(action))
        {
            ExecuteShortcutAction(action, vm);
            e.Handled = true;
            return;
        }

        // =========================================================================
        // 5. BỘ DỰ PHÒNG PHÍM TẮT CŨ (FALLBACK NẾU KHÔNG CÓ ACTION NÀO MATCH)
        // =========================================================================

        // Chuyển chương: Ctrl/Shift + Left/Right hoặc [ / ]
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (e.Key == Key.Right)
            {
                vm.NextChapter();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Left)
            {
                vm.PrevChapter();
                e.Handled = true;
                return;
            }
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            // Ctrl + / Ctrl -: Thu phóng có neo giữ trang (Zoom In / Zoom Out with Anchor)
            if (e.Key == Key.OemPlus || e.Key == Key.Add)
            {
                ZoomWithAnchor(true);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
            {
                ZoomWithAnchor(false);
                e.Handled = true;
                return;
            }

            // Ctrl + 6: Kiểu đọc Right to Left Scroll (Cuộn ngang liên tục Phải → Trái)
            if (e.Key == Key.D6 || e.Key == Key.NumPad6)
            {
                vm.SelectPageScrollingMode("4");
                e.Handled = true;
                return;
            }

            // Ctrl + 7: Kiểu đọc Left to Right Scroll (Cuộn ngang liên tục Trái → Phải)
            if (e.Key == Key.D7 || e.Key == Key.NumPad7)
            {
                vm.SelectPageScrollingMode("3");
                e.Handled = true;
                return;
            }

            // Ctrl + 0: Khớp trọn vẹn màn hình (best fit / FitScreen)
            if (e.Key == Key.D0 || e.Key == Key.NumPad0)
            {
                vm.SetFitMode("FitScreen");
                e.Handled = true;
                return;
            }

            // Ctrl + D: Thêm / Xóa dấu trang (Bookmark) trang hiện tại
            if (e.Key == Key.D)
            {
                vm.ToggleBookmarkCurrentPage();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.F)
            {
                vm.ToggleChapterDrawer();
                e.Handled = true;
                return;
            }
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            // Shift + D: Mở danh sách bookmark
            if (e.Key == Key.D)
            {
                vm.OpenBookmarkListPopup();
                e.Handled = true;
                return;
            }
        }


        switch (e.Key)
        {
            // Phím [ / ]: Chuyển chương trước / sau (Honeyview / Bandiview)
            case Key.OemOpenBrackets:
                vm.PrevChapter();
                e.Handled = true;
                break;

            case Key.OemCloseBrackets:
                vm.NextChapter();
                e.Handled = true;
                break;

            // Phím Escape: Thoát Popup/Drawer -> Thoát Fullscreen -> Đóng Reader
            case Key.Escape:
                if (vm.HandleBackNavigation())
                {
                    e.Handled = true;
                    break;
                }
                if (vm.IsFullScreen)
                {
                    vm.ToggleFullScreen();
                }
                else
                {
                    vm.CloseReader();
                }
                e.Handled = true;
                break;

            // Phím Backspace: Lùi trang / Cuộn lên (Honeyview)
            case Key.Back:
                if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                    vm.PageButtonAreaPrev();
                else
                    vm.PrevPage();
                e.Handled = true;
                break;

            // Phím F11 / Enter / F: Bật/Tắt Toàn màn hình (Honeyview / Bandiview)
            case Key.F:
            case Key.F11:
            case Key.Enter:
                vm.ToggleFullScreen();
                e.Handled = true;
                break;

            // Phím Tab: Ẩn/Hiện thanh công cụ & thông tin Overlay (Honeyview)
            case Key.Tab:
                vm.ToggleOverlay();
                e.Handled = true;
                break;

            // Phím M: Chuyển đổi chế độ Cuộn (Vertical Webtoon) / Lật trang (Flip)
            case Key.M:
                vm.ToggleMode();
                e.Handled = true;
                break;

            // Phím R: Đổi hướng đọc Phải sang Trái (RTL) / Trái sang Phải (LTR)
            case Key.R:
                if (vm.IsFlipMode)
                {
                    vm.ToggleRtl();
                    e.Handled = true;
                }
                break;

            // Phím P: Bật/Tắt chế độ 2 trang song song (Double Page)
            case Key.P:
                if (vm.IsFlipMode)
                {
                    vm.ToggleDoublePage();
                    e.Handled = true;
                }
                break;

            // Phím Home / End: Về trang đầu tiên / Đến trang cuối cùng (Bandiview / Honeyview)
            case Key.Home:
                vm.ScrubToPage(0);
                e.Handled = true;
                break;

            case Key.End:
                if (vm.Pages.Count > 0)
                {
                    vm.ScrubToPage(vm.Pages.Count - 1);
                }
                e.Handled = true;
                break;

            // Phím Left / A / PageUp / Up: Trang trước hoặc cuộn lên 1 phân đoạn trang
            case Key.Left:
            case Key.A:
            case Key.PageUp:
            case Key.Up:
                if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                {
                    vm.PageButtonAreaPrev();
                }
                else
                {
                    vm.PrevPage();
                }
                e.Handled = true;
                break;

            // Phím Right / D / PageDown / Down: Trang sau hoặc cuộn xuống 1 phân đoạn trang
            case Key.Right:
            case Key.D:
            case Key.PageDown:
            case Key.Down:
                if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                {
                    vm.PageButtonAreaNext();
                }
                else
                {
                    vm.NextPage();
                }
                e.Handled = true;
                break;

            // Phím Space: Tiến trang sau (hoặc Shift+Space lùi trang trước)
            case Key.Space:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                        vm.PageButtonAreaPrev();
                    else
                        vm.PrevPage();
                }
                else
                {
                    if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                        vm.PageButtonAreaNext();
                    else
                        vm.NextPage();
                }
                e.Handled = true;
                break;

            // Phím Thu Phóng (Zoom): +, -, 0
            case Key.OemPlus:
            case Key.Add:
                ZoomWithAnchor(true);
                e.Handled = true;
                break;

            case Key.OemMinus:
            case Key.Subtract:
                ZoomWithAnchor(false);
                e.Handled = true;
                break;

            // Phím số 0: Kích thước gốc ảnh (Original size 1:1, zoom 100%)
            case Key.D0:
            case Key.NumPad0:
                vm.SetOriginalSizeImage();
                e.Handled = true;
                break;

            case Key.Z:
                vm.ResetZoom();
                e.Handled = true;
                break;

            // Phím số 1: Chuyển đổi tuần tự các tỉ lệ vừa khung hình: Fit Width -> Fit Height -> Fit Screen -> Stretch Full
            case Key.D1:
            case Key.NumPad1:
                vm.CycleFitMode();
                e.Handled = true;
                break;

            // Phím ` / ~: Bật/Tắt HUD hiển thị chi tiết thuộc tính ảnh (Độ phân giải, dung lượng, codec, container)
            case Key.OemTilde:
                vm.ToggleImagePropertiesHud();
                e.Handled = true;
                break;


            // Phím số 2: Chuyển đổi bố cục trang (Toggle Page Layout: Off -> Single -> Dual -> Auto)
            case Key.D2:
            case Key.NumPad2:
                vm.TogglePageLayout();
                e.Handled = true;
                break;

            // Phím 8 hoặc W: Vừa chiều rộng (Fit Width)
            case Key.W:
            case Key.D8:
            case Key.NumPad8:
                vm.SetFitMode("FitWidth");
                e.Handled = true;
                break;

            // Phím 9 hoặc H: Vừa chiều cao (Fit Height)
            case Key.H:
            case Key.D9:
            case Key.NumPad9:
                vm.SetFitMode("FitHeight");
                e.Handled = true;
                break;

            case Key.D3:
            case Key.NumPad3:
            case Key.B:
                vm.SetFitMode("FitScreen");
                e.Handled = true;
                break;

            case Key.D5:
            case Key.NumPad5:
                vm.SelectPageScrollingMode("5"); // Webtoon (Cuộn dọc)
                e.Handled = true;
                break;

            case Key.D6:
            case Key.NumPad6:
                vm.SelectPageScrollingMode("1"); // Manga Right to Left (Lật trang Phải → Trái)
                e.Handled = true;
                break;

            case Key.D7:
            case Key.NumPad7:
                vm.SelectPageScrollingMode("0"); // Manga Left to Right (Lật trang Trái → Phải)
                e.Handled = true;
                break;

            case Key.S:
                vm.SetFitMode("StretchFull");
                e.Handled = true;
                break;

            // Phím V: Tự động cuộn (Auto Scroll)
            case Key.V:
                vm.ToggleAutoScroll();
                e.Handled = true;
                break;

            // Phím C: Mở danh sách chương (Chapter Drawer)
            case Key.C:
                vm.ToggleChapterDrawer();
                e.Handled = true;
                break;
        }
    }

    private void ExecuteShortcutAction(string action, ComicReaderViewModel vm)
    {
        switch (action)
        {
            case "PageNext":
                if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                    vm.PageButtonAreaNext();
                else
                    vm.NextPage();
                break;

            case "PagePrev":
                if (vm.IsScrollMode && !vm.IsHorizontalScrollMode)
                    vm.PageButtonAreaPrev();
                else
                    vm.PrevPage();
                break;

            case "PageFirst":
                vm.ScrubToPage(0);
                break;

            case "PageLast":
                if (vm.Pages.Count > 0)
                {
                    vm.ScrubToPage(vm.Pages.Count - 1);
                }
                break;

            case "ChapterNext":
                vm.NextChapter();
                break;

            case "ChapterPrev":
                vm.PrevChapter();
                break;

            case "FullScreen":
                vm.ToggleFullScreen();
                break;

            case "ToggleOverlay":
                vm.ToggleOverlay();
                break;

            case "ZoomIn":
                ZoomWithAnchor(true);
                break;

            case "ZoomOut":
                ZoomWithAnchor(false);
                break;

            case "ResetZoom":
                ResetIsolatedZoom(false);
                vm.ResetZoom();
                break;

            case "OriginalSize":
            case "Zoom100":
                vm.SetOriginalSizeImage();
                break;

            case "TogglePageLayout":
                vm.TogglePageLayout();
                break;

            case "FitWidth":
                vm.SetFitMode("FitWidth");
                break;

            case "FitHeight":
                vm.SetFitMode("FitHeight");
                break;

            case "FitScreen":
                vm.SetFitMode("FitScreen");
                break;

            case "StretchFull":
                vm.SetFitMode("StretchFull");
                break;

            case "WebtoonMode":
                vm.SelectPageScrollingMode("5");
                break;

            case "MangaRtlMode":
                vm.SelectPageScrollingMode("1");
                break;

            case "MangaLtrMode":
                vm.SelectPageScrollingMode("0");
                break;

            case "RtlScrollMode":
                vm.SelectPageScrollingMode("4");
                break;

            case "LtrScrollMode":
                vm.SelectPageScrollingMode("3");
                break;

            case "ChapterDrawer":
                vm.ToggleChapterDrawer();
                break;

            case "AutoScroll":
                vm.ToggleAutoScroll();
                break;

            case "OpenSettings":
                vm.OpenSettingsPopup(0);
                break;

            case "CycleFitMode":
                vm.CycleFitMode();
                break;

            case "ToggleBookmark":
                vm.ToggleBookmarkCurrentPage();
                break;

            case "BookmarkList":
                vm.OpenBookmarkListPopup();
                break;

            case "ImageProperties":
                vm.ToggleImagePropertiesHud();
                break;

            case "CloseReader":
                if (vm.HandleBackNavigation()) return;
                if (vm.IsFullScreen) vm.ToggleFullScreen();
                else vm.CloseReader();
                break;
        }

    }

    private static bool IsScrollBarOrInteractiveControl(Visual? source)
    {
        var current = source;
        while (current != null)
        {
            if (current is ScrollBar ||
                current is Thumb ||
                current is Track ||
                current is RepeatButton ||
                current is Button ||
                current is Slider ||
                current is CheckBox ||
                current is TextBox ||
                current is ComboBox ||
                current is ComboBoxItem)
            {
                return true;
            }
            current = current.GetVisualParent();
        }
        return false;
    }
}
