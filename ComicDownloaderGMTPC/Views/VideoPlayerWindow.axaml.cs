using System;
using Avalonia.Controls;
using Avalonia.Threading;
using ComicDownloaderGMTPC.Services;
using ComicDownloaderGMTPC.ViewModels;

namespace ComicDownloaderGMTPC.Views;

/// <summary>
/// Cửa sổ phát video độc lập trên Desktop (Video Player Window)
/// Sử dụng trực tiếp SharedVideoPlayerControl - Single Source of Truth cho toàn bộ UI Video
/// </summary>
public partial class VideoPlayerWindow : Window
{
    private LibraryViewModel? _subscribedVm;

    public VideoPlayerWindow()
    {
        InitializeComponent();

        DataContextChanged += OnWindowDataContextChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    private void OnWindowDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.VideoPlayer.RequestFullScreenChanged -= OnFullScreenChanged;
            _subscribedVm.VideoPlayer.RequestClose -= OnPlayerRequestClose;
            _subscribedVm = null;
        }

        if (DataContext is LibraryViewModel vm)
        {
            _subscribedVm = vm;
            vm.VideoPlayer.RequestFullScreenChanged += OnFullScreenChanged;
            vm.VideoPlayer.RequestClose += OnPlayerRequestClose;
        }
    }

    private void OnFullScreenChanged(bool isFullScreen)
    {
        Dispatcher.UIThread.Post(() =>
        {
            WindowState = isFullScreen ? WindowState.FullScreen : WindowState.Normal;
        });
    }

    private void OnPlayerRequestClose()
    {
        Dispatcher.UIThread.Post(() =>
        {
            Close();
        });
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try
        {
            SharedVideoPlaybackEngine.Instance.Stop();
            if (_subscribedVm != null)
            {
                _subscribedVm.VideoPlayer.StopVideo();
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
                _subscribedVm.VideoPlayer.RequestFullScreenChanged -= OnFullScreenChanged;
                _subscribedVm.VideoPlayer.RequestClose -= OnPlayerRequestClose;
                _subscribedVm.VideoPlayer.StopVideo();
                _subscribedVm.CloseInlineVideoPlayerInternal();
                _subscribedVm = null;
            }
        }
        catch { }
    }
}
