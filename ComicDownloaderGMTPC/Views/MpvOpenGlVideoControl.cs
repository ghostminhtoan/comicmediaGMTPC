using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;
using ComicDownloaderGMTPC.Services;

namespace ComicDownloaderGMTPC.Views;

/// <summary>
/// Control hiển thị video Zero-Copy trực tiếp trên GPU thông qua Avalonia OpenGlControlBase + libmpv OpenGL Render API.
/// Loại bỏ hoàn toàn WriteableBitmap CPU copy và lệch pha VSync gây drop frame.
/// </summary>
public sealed class MpvOpenGlVideoControl : OpenGlControlBase
{
    protected override void OnOpenGlInit(GlInterface gl)
    {
        base.OnOpenGlInit(gl);
        SharedVideoPlaybackEngine.Instance.RegisterOpenGlHost(
            gl.GetProcAddress,
            () => Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Render));
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        SharedVideoPlaybackEngine.Instance.UnregisterOpenGlHost();
        base.OnOpenGlDeinit(gl);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        int pixelW = Math.Max(1, (int)Math.Round(Bounds.Width * scaling));
        int pixelH = Math.Max(1, (int)Math.Round(Bounds.Height * scaling));
        SharedVideoPlaybackEngine.Instance.RenderCurrentOpenGlFrame(fb, pixelW, pixelH);
    }
}
