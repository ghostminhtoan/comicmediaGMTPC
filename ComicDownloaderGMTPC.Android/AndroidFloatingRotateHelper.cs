using System;
using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace ComicDownloaderGMTPC.Android;

/// <summary>
/// Helper tạo nút Xoay Màn Hình nổi (Floating Rotate Button) ở góc dưới cùng bên phải
/// (ngay cạnh nút Back trên thanh điều hướng Android) theo đúng chuẩn hình ảnh thực tế.
/// Áp dụng cho: MainActivity (Tải về/Thư viện), ComicReaderActivity (Xem ảnh/Đọc truyện), VideoPlayerActivity (Xem video).
/// </summary>
public static class AndroidFloatingRotateHelper
{
    public const int ButtonViewId = 0x7F0A8899;

    /// <summary>
    /// Thay đổi hiển thị nút Xoay nổi (ẩn khi đóng toolbar, hiện khi mở toolbar).
    /// </summary>
    public static void SetVisibility(Activity? activity, bool visible)
    {
        if (activity == null || activity.IsFinishing || activity.IsDestroyed) return;
        activity.RunOnUiThread(() =>
        {
            try
            {
                var decorView = activity.Window?.DecorView as ViewGroup;
                var button = decorView?.FindViewById(ButtonViewId);
                if (button != null)
                {
                    button.Visibility = visible ? ViewStates.Visible : ViewStates.Gone;
                }
            }
            catch { }
        });
    }

    public static void Attach(Activity activity)
    {
        if (activity == null || activity.IsFinishing || activity.IsDestroyed) return;

        activity.RunOnUiThread(() =>
        {
            try
            {
                var decorView = activity.Window?.DecorView as ViewGroup;
                if (decorView == null) return;

                const int ButtonViewId = 0x7F0A8899;
                var existing = decorView.FindViewById(ButtonViewId);
                if (existing != null)
                {
                    // Đã tồn tại nút trên decorView
                    return;
                }

                float density = activity.Resources?.DisplayMetrics?.Density ?? 1.0f;
                if (density <= 0) density = 1.0f;

                int sizePx = (int)(40 * density);
                int marginEdgePx = (int)(12 * density);

                var button = new Button(activity)
                {
                    Id = ButtonViewId,
                    Text = "⟲",
                    TextSize = 18f,
                    Gravity = GravityFlags.Center
                };
                button.SetTextColor(Color.ParseColor("#38BDF8"));
                button.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);

                // Nền bo tròn Glassmorphism bán trong suốt
                var shape = new GradientDrawable();
                shape.SetShape(ShapeType.Oval);
                shape.SetColor(Color.Argb(195, 15, 23, 42)); // Nền xanh đen mờ #0F172A
                shape.SetStroke((int)(1.8f * density), Color.ParseColor("#38BDF8")); // Viền cyan nổi bật
                button.Background = shape;

                if (OperatingSystem.IsAndroidVersionAtLeast(21))
                {
                    button.Elevation = 16 * density;
                }

                // Layout Parameters góc dưới cùng bên phải (cạnh nút Back)
                var lp = new FrameLayout.LayoutParams(sizePx, sizePx)
                {
                    Gravity = GravityFlags.Bottom | GravityFlags.Right,
                    RightMargin = marginEdgePx,
                    BottomMargin = marginEdgePx + (int)(12 * density)
                };

                button.LayoutParameters = lp;

                // Xử lý sự kiện bấm: Xoay màn hình Dọc <-> Ngang ngay lập tức
                button.Click += (s, e) =>
                {
                    try
                    {
                        bool isLandscape = activity.Resources?.Configuration?.Orientation == global::Android.Content.Res.Orientation.Landscape;
                        activity.RequestedOrientation = isLandscape ? ScreenOrientation.SensorPortrait : ScreenOrientation.SensorLandscape;
                    }
                    catch (Exception ex)
                    {
                        global::Android.Util.Log.Warn("ComicGMTPC_Rotate", $"Lỗi xoay màn hình: {ex.Message}");
                    }
                };

                // Cập nhật vị trí bám sát thanh Navigation Bar (Recent - Home - Back) thời gian thực
                if (OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    decorView.SetOnApplyWindowInsetsListener(new InsetsListener(button, density, marginEdgePx));
                }

                decorView.AddView(button);
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Warn("ComicGMTPC_Rotate", $"Không thể gắn nút xoay: {ex.Message}");
            }
        });
    }

    private class InsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        private readonly WeakReference<Button> _buttonRef;
        private readonly float _density;
        private readonly int _marginEdgePx;

        public InsetsListener(Button button, float density, int marginEdgePx)
        {
            _buttonRef = new WeakReference<Button>(button);
            _density = density;
            _marginEdgePx = marginEdgePx;
        }

        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            try
            {
                if (_buttonRef.TryGetTarget(out var button))
                {
                    int navBottom = 0;
                    int navRight = 0;

                    if (OperatingSystem.IsAndroidVersionAtLeast(30))
                    {
                        var systemBars = insets.GetInsets(WindowInsets.Type.NavigationBars() | WindowInsets.Type.DisplayCutout());
                        navBottom = systemBars.Bottom;
                        navRight = systemBars.Right;
                    }

                    if (button.LayoutParameters is FrameLayout.LayoutParams lp)
                    {
                        lp.BottomMargin = navBottom + _marginEdgePx;
                        lp.RightMargin = navRight + _marginEdgePx;
                        button.LayoutParameters = lp;
                    }
                }
            }
            catch { }
            return insets;
        }
    }
}
