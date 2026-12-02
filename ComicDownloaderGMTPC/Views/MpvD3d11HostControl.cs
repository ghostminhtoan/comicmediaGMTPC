using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using ComicDownloaderGMTPC.Services;

namespace ComicDownloaderGMTPC.Views;

/// <summary>
/// Control nhúng cửa sổ Win32 native (HWND) cho libmpv chạy trực tiếp Direct3D 11 (--vo=gpu --gpu-api=d3d11 --wid).
/// Giúp GPU render Zero-Copy độc lập với Avalonia UI và cho phép MSI Afterburner/RTSS đo FPS trực tiếp.
/// </summary>
public sealed class MpvD3d11HostControl : NativeControlHost
{
    private IntPtr _hwnd = IntPtr.Zero;

    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_CLIPSIBLINGS = 0x04000000;
    private const int WS_CLIPCHILDREN = 0x02000000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        int dwExStyle, string lpClassName, string lpWindowName, int dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (OperatingSystem.IsWindows())
        {
            IntPtr hInstance = GetModuleHandleW(null);
            _hwnd = CreateWindowExW(
                0,
                "STATIC",
                string.Empty,
                WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS | WS_CLIPCHILDREN,
                0, 0, 1, 1,
                parent.Handle,
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (_hwnd != IntPtr.Zero)
            {
                SharedVideoPlaybackEngine.Instance.RegisterNativeWindowHost(_hwnd);
                return new PlatformHandle(_hwnd, "HWND");
            }
        }
        else if (OperatingSystem.IsAndroid() && SharedVideoPlaybackEngine.AndroidCreateNativeSurfaceHost != null)
        {
            var androidHandle = SharedVideoPlaybackEngine.AndroidCreateNativeSurfaceHost(parent);
            if (androidHandle != null)
            {
                return androidHandle;
            }
        }
        return base.CreateNativeControlCore(parent);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero)
        {
            // BẮT BUỘC dừng libmpv và giải phóng Direct3D 11 SwapChain TRƯỚC khi hủy HWND để tránh 0xc0000005 Access Violation!
            try { SharedVideoPlaybackEngine.Instance.Stop(); } catch { }
            SharedVideoPlaybackEngine.Instance.UnregisterNativeWindowHost();
            System.Threading.Thread.Sleep(50);
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
            return;
        }
        else if (OperatingSystem.IsAndroid() && SharedVideoPlaybackEngine.AndroidDestroyNativeSurfaceHost != null)
        {
            try { SharedVideoPlaybackEngine.Instance.Stop(); } catch { }
            SharedVideoPlaybackEngine.AndroidDestroyNativeSurfaceHost(control);
            return;
        }
        base.DestroyNativeControlCore(control);
    }
}
