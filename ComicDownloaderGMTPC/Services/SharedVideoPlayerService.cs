using System;
using ComicDownloaderGMTPC.ViewModels;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Dịch vụ Điều phối Trình phát Video Cửa sổ Riêng Biệt (Single Source Video Window/Activity Coordinator)
/// Cho phép mở Cửa sổ Video Player độc lập trên Desktop (VideoPlayerWindow) và Android Task độc lập (VideoPlayerActivity).
/// </summary>
public sealed class SharedVideoPlayerService
{
    private static readonly Lazy<SharedVideoPlayerService> _lazy = new(() => new SharedVideoPlayerService());
    public static SharedVideoPlayerService Instance => _lazy.Value;

    private SharedVideoPlayerService() { }

    /// <summary>
    /// Delegate gọi từ Android MainActivity để khởi chạy VideoPlayerActivity trên một Task riêng biệt
    /// </summary>
    public static Action<SharedVideoPlayerViewModel, string, string?>? AndroidLaunchSeparateVideoPlayerTask { get; set; }

    /// <summary>
    /// Kiểm tra xem môi trường Android có hỗ trợ mở Cửa sổ Task Video Player riêng không
    /// </summary>
    public static bool IsAndroidSeparatePlayerSupported => AndroidLaunchSeparateVideoPlayerTask != null;

    /// <summary>
    /// Delegate đổi hướng màn hình trên Android (1: Landscape, 2: Portrait, 0: Sensor/Auto)
    /// </summary>
    public static Action<int>? AndroidSetOrientationMode { get; set; }

    /// <summary>
    /// ViewModel của phiên Video đang chạy trong Cửa sổ / Activity riêng biệt
    /// </summary>
    public SharedVideoPlayerViewModel? ActiveExternalPlayerViewModel { get; set; }

    /// <summary>
    /// Callback gọi khi Cửa sổ / Activity Video Player riêng biệt bị đóng
    /// </summary>
    public Action? ActiveExternalPlayerClosedCallback { get; set; }
}
