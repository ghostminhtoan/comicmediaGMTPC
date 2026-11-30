using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Avalonia.Android;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.ViewModels;
using ComicDownloaderGMTPC.Views;

namespace ComicDownloaderGMTPC.Android;

/// <summary>
/// Activity phát Video độc lập trên Android (Multiple Tasks / New Task Launch Mode).
/// Chạy trên một Task riêng biệt (TaskAffinity = .videoplayer),
/// hiển thị tách thành thẻ ứng dụng độc lập trong danh sách Đa nhiệm (Recents).
/// Khắc phục 100% lỗi Black Screen trên Android do chia sẻ Surface của MainActivity.
/// </summary>
[Activity(
    Name = "com.CompanyName.ComicDownloaderGMTPC.VideoPlayerActivity",
    Label = "Video Player - ComicDownloaderGMTPC",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = false,
    TaskAffinity = "com.CompanyName.ComicDownloaderGMTPC.videoplayer",
    LaunchMode = LaunchMode.SingleTask,
    DocumentLaunchMode = DocumentLaunchMode.IntoExisting,
    AutoRemoveFromRecents = false,
    SupportsPictureInPicture = true,
    ResizeableActivity = true,
    Exported = true,
    WindowSoftInputMode = SoftInput.AdjustResize,
    ScreenOrientation = ScreenOrientation.Unspecified,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Density | ConfigChanges.FontScale)]
// === CÁC INTENT FILTER CHO PHÉP MỞ TRỰC TIẾP VIDEO PLAYER TỪ FILE MANAGER & CHIA SẺ ===
// 1. MIME Types: Video Formats
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/mp4")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/mkv")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/webm")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/mp2t")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/ts")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/mpegts")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/avi")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/quicktime")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/x-matroska")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/x-msvideo")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/3gpp")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataMimeType = "video/*")]
// 2. Scheme file:// cho toàn bộ định dạng Video (mp4, mkv, ts, webm, avi, mov)
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.mp4")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.MP4")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.mkv")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.MKV")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.ts")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.TS")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.webm")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.WEBM")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.avi")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.AVI")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.mov")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "file", DataHost = "*", DataPathPattern = ".*\\.MOV")]
// 3. Scheme content:// cho Video
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "content", DataHost = "*", DataPathPattern = ".*\\.mp4")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "content", DataHost = "*", DataPathPattern = ".*\\.mkv")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "content", DataHost = "*", DataPathPattern = ".*\\.ts")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "content", DataHost = "*", DataPathPattern = ".*\\.TS")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "content", DataHost = "*", DataPathPattern = ".*\\.webm")]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "content", DataHost = "*", DataPathPattern = ".*\\.avi")]
// 4. ActionSend (Chia sẻ video sang app)
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "video/*")]
public class VideoPlayerActivity : AvaloniaActivity
{
    public const string ExtraVideoPath = "video_path";
    public const string ExtraVideoTitle = "video_title";

    public static VideoPlayerActivity? CurrentInstance { get; private set; }

    /// <summary>
    /// Lưu giữ thông tin phiên video đang phát gần nhất để khôi phục ngay lập tức khi tắt/bật lại màn hình.
    /// </summary>
    public static (string Path, string Title, long PositionMs)? LastActiveSession { get; private set; }

    private SharedVideoPlayerControl? _playerControl;
    private SharedVideoPlayerViewModel? _subscribedVm;
    private ScreenOffReceiver? _screenOffReceiver;
    private bool _isClosingTask;

    private sealed class ScreenOffReceiver : BroadcastReceiver
    {
        private readonly Action _onScreenOff;
        public ScreenOffReceiver(Action onScreenOff) => _onScreenOff = onScreenOff;
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.Action == Intent.ActionScreenOff)
            {
                _onScreenOff();
            }
        }
    }

    private sealed class VideoWindowInsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        private readonly Action<WindowInsets> _onInsets;
        public VideoWindowInsetsListener(Action<WindowInsets> onInsets) => _onInsets = onInsets;
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            _onInsets(insets);
            return insets;
        }
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        CurrentInstance = this;

        // Kích hoạt trọn vẹn 8 CPU affinity cho riêng Activity Video Player trên Android
        CpuTopologyHelper.SetFullCpuAffinityForVideo();

        AndroidStorageHelper.WakeUpStorage(this);
        AndroidStorageHelper.RequestAppStoragePermissions(this);

        try
        {
            Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        }
        catch { }

        // Mặc định tuân theo cấu hình hệ thống Android (Unspecified để Android OS tự hiện nút Rotate Suggestion cạnh nút Back khi tắt Auto-rotate)
        try
        {
            RequestedOrientation = ScreenOrientation.Unspecified;
        }
        catch { }

        SharedVideoPlayerService.AndroidSetOrientationMode = ApplyOrientationMode;

        // Đăng ký đồng bộ SystemBars (giờ, pin, wifi) chuẩn MX Player theo thanh công cụ
        SharedVideoPlayerViewModel.AndroidControlsVisibilityChanged = (showTools) =>
        {
            RunOnUiThread(() => ApplySystemBarsVisibility(showTools));
        };

        // Đăng ký lắng nghe sự kiện tắt màn hình (ActionScreenOff) -> Tự động dừng nếu tắt phát nền
        try
        {
            _screenOffReceiver = new ScreenOffReceiver(PauseIfBackgroundDisabled);
            var filter = new IntentFilter(Intent.ActionScreenOff);
            RegisterReceiver(_screenOffReceiver, filter);
        }
        catch { }

        _playerControl = new SharedVideoPlayerControl();
        Content = _playerControl;

        // Lắng nghe Window Insets thời gian thực (đẩy sát viền nhưng không bị che bởi phím điều hướng hệ thống)
        try
        {
            Window?.DecorView?.SetOnApplyWindowInsetsListener(new VideoWindowInsetsListener(ApplyInsets));
        }
        catch { }

        BindOrRestorePlayerSession(Intent, savedInstanceState);
        ApplySystemBarsVisibility(_subscribedVm?.IsVideoControlsVisible ?? true);

        // Gắn nút Xoay Màn Hình nổi góc dưới cùng bên phải cạnh nút Back Android
        AndroidFloatingRotateHelper.Attach(this);
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        try
        {
            string? path = _subscribedVm?.PlayingVideoPath ?? LastActiveSession?.Path;
            string? title = _subscribedVm?.PlayingVideoTitle ?? LastActiveSession?.Title;
            long posMs = _subscribedVm?.VideoCurrentPlaybackMs ?? LastActiveSession?.PositionMs ?? 0;

            if (!string.IsNullOrWhiteSpace(path))
            {
                outState.PutString(ExtraVideoPath, path);
                outState.PutString(ExtraVideoTitle, title ?? string.Empty);
                outState.PutLong("video_pos_ms", posMs);
            }
        }
        catch { }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        _isClosingTask = false;
        Intent = intent;
        BindOrRestorePlayerSession(intent);
        ApplySystemBarsVisibility(_subscribedVm?.IsVideoControlsVisible ?? true);
    }

    protected override void OnResume()
    {
        base.OnResume();
        _isClosingTask = false;
        CurrentInstance = this;
        CpuTopologyHelper.SetFullCpuAffinityForVideo();
        AndroidStorageHelper.WakeUpStorage(this);
        SharedVideoPlayerService.AndroidSetOrientationMode = ApplyOrientationMode;

        if (SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel != null &&
            !ReferenceEquals(_subscribedVm, SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel))
        {
            BindOrRestorePlayerSession(Intent);
        }
        ApplySystemBarsVisibility(_subscribedVm?.IsVideoControlsVisible ?? true);

        try
        {
            ApplyInsets(Window?.DecorView?.RootWindowInsets);
        }
        catch { }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            ApplySystemBarsVisibility(_subscribedVm?.IsVideoControlsVisible ?? true);
        }
    }

    protected override void OnStop()
    {
        base.OnStop();
        // Khi người dùng chuyển sang ứng dụng khác (Home / Recents) -> Tự động tạm dừng nếu tắt phát nền
        PauseIfBackgroundDisabled();
    }

    private void PauseIfBackgroundDisabled()
    {
        RunOnUiThread(() =>
        {
            try
            {
                if (_subscribedVm != null && !_subscribedVm.IsBackgroundPlayActive && _subscribedVm.IsVideoPlaying)
                {
                    _subscribedVm.ToggleVideoPlayPauseCommand.Execute(null);
                }
            }
            catch { }
        });
    }

    private void ApplyInsets(WindowInsets? insets)
    {
        if (insets == null) return;
        try
        {
            float density = Resources?.DisplayMetrics?.Density ?? 1.0f;
            if (density <= 0) density = 1.0f;

            int top = 0;
            int bottom = 0;
            int left = 0;
            int right = 0;

            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var systemBars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                top = systemBars.Top;
                bottom = systemBars.Bottom;
                left = systemBars.Left;
                right = systemBars.Right;
            }
            else
            {
#pragma warning disable CA1422
                top = insets.SystemWindowInsetTop;
                bottom = insets.SystemWindowInsetBottom;
                left = insets.SystemWindowInsetLeft;
                right = insets.SystemWindowInsetRight;
#pragma warning restore CA1422
            }

            bool isLandscape = Resources?.Configuration?.Orientation == global::Android.Content.Res.Orientation.Landscape;

            double topDip = top / density;
            double bottomDip = bottom / density;
            double leftDip = left / density;
            double rightDip = right / density;

            _subscribedVm?.UpdateSystemInsets(topDip, bottomDip, leftDip, rightDip, isLandscape);
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error("ComicGMTPC_Video", $"Lỗi tính Window Insets: {ex.Message}");
        }
    }

    private void BindOrRestorePlayerSession(Intent? intent, Bundle? savedInstanceState = null)
    {
        // 1. Nếu mở từ Thư viện qua SharedVideoPlayerService và VM còn sống
        var activeVm = SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel;
        if (activeVm != null && !string.IsNullOrWhiteSpace(activeVm.PlayingVideoPath))
        {
            AttachViewModel(activeVm);
            return;
        }

        // 2. Khôi phục từ savedInstanceState khi Android recreate Activity (sau tắt màn hình hoặc xoay)
        if (savedInstanceState != null)
        {
            string? savedPath = savedInstanceState.GetString(ExtraVideoPath);
            string? savedTitle = savedInstanceState.GetString(ExtraVideoTitle);
            long savedPos = savedInstanceState.GetLong("video_pos_ms", 0);

            if (!string.IsNullOrWhiteSpace(savedPath) && File.Exists(savedPath))
            {
                var vm = new SharedVideoPlayerViewModel();
                SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel = vm;
                AttachViewModel(vm);
                _ = vm.PlayVideoAsync(savedPath, savedTitle, savedPos > 0 ? savedPos : -1);
                return;
            }
        }

        // 3. Nếu mở trực tiếp từ Intent File Manager / ActionView / ActionSend
        if (intent != null)
        {
            string? action = intent.Action;
            if (action == Intent.ActionView || action == Intent.ActionSend)
            {
                OpenIncomingVideoDirectly(intent);
                return;
            }

            string? videoPath = intent.GetStringExtra(ExtraVideoPath);
            string? videoTitle = intent.GetStringExtra(ExtraVideoTitle);
            if (!string.IsNullOrWhiteSpace(videoPath) && File.Exists(videoPath))
            {
                var vm = new SharedVideoPlayerViewModel();
                SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel = vm;
                AttachViewModel(vm);
                _ = vm.PlayVideoAsync(videoPath, videoTitle);
                return;
            }
        }

        // 4. Khôi phục từ LastActiveSession (giữ phiên khi tắt màn hình giống đọc truyện)
        if (LastActiveSession.HasValue && !string.IsNullOrWhiteSpace(LastActiveSession.Value.Path) && File.Exists(LastActiveSession.Value.Path))
        {
            var vm = new SharedVideoPlayerViewModel();
            SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel = vm;
            AttachViewModel(vm);
            _ = vm.PlayVideoAsync(LastActiveSession.Value.Path, LastActiveSession.Value.Title, LastActiveSession.Value.PositionMs);
            return;
        }

        // 5. Fallback cuối cùng: khôi phục video gần nhất trong VideoHistory
        try
        {
            var historyItem = VideoHistoryStore.Instance.GetAll().FirstOrDefault(h => File.Exists(h.FilePath));
            if (historyItem != null)
            {
                var vm = new SharedVideoPlayerViewModel();
                SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel = vm;
                AttachViewModel(vm);
                _ = vm.PlayVideoAsync(historyItem.FilePath, historyItem.Title, historyItem.LastPositionMs);
                return;
            }
        }
        catch { }

        AttachViewModel(null);
    }

    private void OpenIncomingVideoDirectly(Intent intent)
    {
        string? action = intent.Action;
        global::Android.Net.Uri? uri = intent.Data;
#pragma warning disable CA1422
        if (uri == null && action == Intent.ActionSend)
        {
            uri = intent.GetParcelableExtra(Intent.ExtraStream) as global::Android.Net.Uri;
        }
#pragma warning restore CA1422

        if (uri == null)
        {
            Toast.MakeText(this, "Không tìm thấy dữ liệu tệp video.", ToastLength.Short)?.Show();
            return;
        }

        var activeVm = new SharedVideoPlayerViewModel();
        SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel = activeVm;
        AttachViewModel(activeVm);

        _ = Task.Run(async () =>
        {
            try
            {
                AndroidStorageHelper.WakeUpStorage(this);
                string? resolvedFilePath = await AndroidStorageHelper.ResolveUriToFilePathAsync(this, uri);

                if (string.IsNullOrWhiteSpace(resolvedFilePath) || !File.Exists(resolvedFilePath))
                {
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        Toast.MakeText(this, "Không thể đọc tệp video.", ToastLength.Short)?.Show();
                    });
                    return;
                }

                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    activeVm.EnsurePlaylistForVideo(resolvedFilePath);
                    await activeVm.PlayVideoAsync(resolvedFilePath, Path.GetFileName(resolvedFilePath));
                });
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("ComicGMTPC_Video", $"Lỗi mở video intent: {ex.Message}");
            }
        });
    }

    private void AttachViewModel(SharedVideoPlayerViewModel? vm)
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.RequestClose = null;
            _subscribedVm.RequestFullScreenChanged = null;
        }

        _subscribedVm = vm;
        if (_playerControl != null)
        {
            _playerControl.DataContext = vm;
        }

        if (vm != null)
        {
            vm.RequestClose = () =>
            {
                RunOnUiThread(() => ClosePlayerTask());
            };
            vm.RequestFullScreenChanged = isFs =>
            {
                RunOnUiThread(() => ApplySystemBarsVisibility(!isFs));
            };

            try
            {
                ApplyInsets(Window?.DecorView?.RootWindowInsets);
            }
            catch { }
        }
    }

    public void ApplyOrientationMode(int mode)
    {
        RunOnUiThread(() =>
        {
            try
            {
                RequestedOrientation = mode switch
                {
                    1 => ScreenOrientation.SensorLandscape,
                    2 => ScreenOrientation.SensorPortrait,
                    _ => ScreenOrientation.Unspecified
                };
            }
            catch { }
        });
    }

    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        try
        {
            ApplySystemBarsVisibility(_subscribedVm?.IsVideoControlsVisible ?? true);
            ApplyInsets(Window?.DecorView?.RootWindowInsets);
        }
        catch { }
    }

#pragma warning disable CA1422, CS0618
    /// <summary>
    /// Đồng bộ hiển thị SystemBars chuẩn xác như MX Player:
    /// - Navigation Bar (Recent, Home, Back): LUÔN LUÔN HIỂN THỊ để thao tác tức thì.
    /// - Status Bar (Giờ, pin, wifi): Ẩn khi ẩn toolbar (Hide tools), Hiện khi hiện toolbar (Show tools).
    /// </summary>
    private void ApplySystemBarsVisibility(bool showTools)
    {
        try
        {
            var window = Window;
            if (window == null) return;

            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                window.SetDecorFitsSystemWindows(false);
                var controller = window.InsetsController;
                if (controller != null)
                {
                    // 1. Navigation Bar (Home, Recent, Back): LUÔN LUÔN HIỂN THỊ
                    controller.Show(WindowInsets.Type.NavigationBars());

                    // 2. Status Bar: Ẩn khi hide tools, Hiện khi show tools
                    if (showTools)
                    {
                        controller.Show(WindowInsets.Type.StatusBars());
                    }
                    else
                    {
                        controller.Hide(WindowInsets.Type.StatusBars());
                        controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                    }
                }
            }
            else
            {
                var decorView = window.DecorView;
                if (decorView != null)
                {
                    if (showTools)
                    {
                        // Show tools: Hiện Status Bar (giờ, pin), giữ Navigation Bar
                        decorView.SystemUiVisibility = (StatusBarVisibility)(
                            SystemUiFlags.LayoutStable |
                            SystemUiFlags.LayoutFullscreen);
                    }
                    else
                    {
                        // Hide tools: Ẩn Status Bar (Fullscreen), giữ Navigation Bar
                        decorView.SystemUiVisibility = (StatusBarVisibility)(
                            SystemUiFlags.Fullscreen |
                            SystemUiFlags.LayoutStable |
                            SystemUiFlags.LayoutFullscreen);
                    }
                }
            }

            // Đồng bộ ẩn/hiện nút Xoay Màn Hình nổi theo thanh công cụ Toolbar
            AndroidFloatingRotateHelper.SetVisibility(this, showTools);
        }
        catch { }
    }
#pragma warning restore CA1422, CS0618

#pragma warning disable CA1422
    public override void OnBackPressed()
    {
        ClosePlayerTask();
    }
#pragma warning restore CA1422

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode == Keycode.Back && e?.Action == KeyEventActions.Down)
        {
            ClosePlayerTask();
            return true;
        }

        return base.OnKeyDown(keyCode, e);
    }

    private void ClosePlayerTask()
    {
        if (_isClosingTask) return;
        _isClosingTask = true;

        RunOnUiThread(() =>
        {
            try
            {
                // Phục hồi hướng màn hình tự do theo cảm biến khi đóng player
                try { RequestedOrientation = ScreenOrientation.Unspecified; } catch { }

                var vm = _subscribedVm;
                AttachViewModel(null);

                if (ReferenceEquals(SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel, vm))
                {
                    SharedVideoPlayerService.Instance.ActiveExternalPlayerViewModel = null;
                }

                SharedVideoPlayerService.Instance.ActiveExternalPlayerClosedCallback?.Invoke();

                if (vm != null)
                {
                    try { vm.StopVideo(); } catch { }
                }

                // Xóa session khi người dùng chủ động đóng player
                LastActiveSession = null;
                SharedVideoPlaybackEngine.Instance.Stop();

                FinishAndRemoveTask();
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("ComicGMTPC_Video", $"Lỗi thoát VideoPlayerTask: {ex.Message}");
                try { Finish(); } catch { }
            }
        });
    }

    protected override void OnPause()
    {
        base.OnPause();
        try
        {
            if (_subscribedVm != null && !string.IsNullOrWhiteSpace(_subscribedVm.PlayingVideoPath))
            {
                LastActiveSession = (_subscribedVm.PlayingVideoPath, _subscribedVm.PlayingVideoTitle, _subscribedVm.VideoCurrentPlaybackMs);
                VideoHistoryStore.Instance.AddOrUpdate(
                    _subscribedVm.PlayingVideoPath,
                    _subscribedVm.PlayingVideoTitle,
                    _subscribedVm.VideoCurrentPlaybackMs,
                    _subscribedVm.VideoDurationMs);
            }
        }
        catch { }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        try
        {
            if (_screenOffReceiver != null)
            {
                try { UnregisterReceiver(_screenOffReceiver); } catch { }
                _screenOffReceiver = null;
            }
            if (ReferenceEquals(CurrentInstance, this))
            {
                CurrentInstance = null;
            }

            // CHỈ DỪNG VÀ HỦY ENGINE KHI NGƯỜI DÙNG THỰC SỰ CHỦ ĐỘNG ĐÓNG PLAYER (_isClosingTask == true)
            // Nếu do Android sleep / tắt màn hình / xoay màn hình, TUYỆT ĐỐI KHÔNG STOP để duy trì phiên video giống đọc truyện!
            if (_isClosingTask)
            {
                LastActiveSession = null;
                SharedVideoPlaybackEngine.Instance.Stop();
            }
        }
        catch { }
    }
}
