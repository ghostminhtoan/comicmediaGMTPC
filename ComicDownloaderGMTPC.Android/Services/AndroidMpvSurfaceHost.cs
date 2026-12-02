using System;
using Android.Runtime;
using Android.Views;
using Avalonia.Android;
using Avalonia.Platform;
using ComicDownloaderGMTPC.Services;

namespace ComicDownloaderGMTPC.Android;

/// <summary>
/// Tạo và quản lý Android SurfaceView native cho libmpv (--vo=gpu --gpu-context=android --wid).
/// Loại bỏ copy texture qua Avalonia OpenGL/WriteableBitmap, giảm tải GPU mạnh và giữ A/V sync chuẩn.
/// </summary>
public static class AndroidMpvSurfaceHost
{
    private static IntPtr _surfaceGlobalRef = IntPtr.Zero;

    public static void Register()
    {
        SharedVideoPlaybackEngine.AndroidCreateNativeSurfaceHost ??= CreateSurfaceHost;
        SharedVideoPlaybackEngine.AndroidDestroyNativeSurfaceHost ??= DestroySurfaceHost;
    }

    private static IPlatformHandle? CreateSurfaceHost(IPlatformHandle parent)
    {
        var context = (parent as AndroidViewControlHandle)?.View?.Context
                      ?? global::Android.App.Application.Context;
        if (context == null) return null;

        var surfaceView = new SurfaceView(context);
        surfaceView.Holder?.AddCallback(new SurfaceCallback());
        return new AndroidViewControlHandle(surfaceView);
    }

    private static void DestroySurfaceHost(IPlatformHandle control)
    {
        SharedVideoPlaybackEngine.Instance.UnregisterNativeWindowHost();
        if (_surfaceGlobalRef != IntPtr.Zero)
        {
            try { JNIEnv.DeleteGlobalRef(_surfaceGlobalRef); } catch { }
            _surfaceGlobalRef = IntPtr.Zero;
        }
        if (control is AndroidViewControlHandle avh)
        {
            try { avh.View.Dispose(); } catch { }
        }
    }

    private sealed class SurfaceCallback : Java.Lang.Object, ISurfaceHolderCallback
    {
        public void SurfaceCreated(ISurfaceHolder holder)
        {
            var surface = holder.Surface;
            if (surface != null && surface.Handle != IntPtr.Zero)
            {
                if (_surfaceGlobalRef != IntPtr.Zero)
                {
                    try { JNIEnv.DeleteGlobalRef(_surfaceGlobalRef); } catch { }
                }
                _surfaceGlobalRef = JNIEnv.NewGlobalRef(surface.Handle);
                SharedVideoPlaybackEngine.Instance.RegisterNativeWindowHost(_surfaceGlobalRef);
            }
        }

        public void SurfaceChanged(ISurfaceHolder holder, global::Android.Graphics.Format format, int width, int height)
        {
        }

        public void SurfaceDestroyed(ISurfaceHolder holder)
        {
            SharedVideoPlaybackEngine.Instance.UnregisterNativeWindowHost();
            if (_surfaceGlobalRef != IntPtr.Zero)
            {
                try { JNIEnv.DeleteGlobalRef(_surfaceGlobalRef); } catch { }
                _surfaceGlobalRef = IntPtr.Zero;
            }
        }
    }
}
