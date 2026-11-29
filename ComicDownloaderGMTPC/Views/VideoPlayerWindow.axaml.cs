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
    private bool _wasPausedByMinimize = false;

    public VideoPlayerWindow()
    {
        InitializeComponent();

        DataContextChanged += OnWindowDataContextChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        PropertyChanged += (sender, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                if (WindowState == WindowState.Minimized)
                {
                    if (!SharedVideoPlaybackEngine.Instance.IsBackgroundPlayActive &&
                        SharedVideoPlaybackEngine.Instance.IsPlaying &&
                        !SharedVideoPlaybackEngine.Instance.IsPaused)
                    {
                        _wasPausedByMinimize = true;
                        SharedVideoPlaybackEngine.Instance.Pause();
                    }
                }
                else if (_wasPausedByMinimize)
                {
                    _wasPausedByMinimize = false;
                    SharedVideoPlaybackEngine.Instance.Resume();
                }
            }
        };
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
