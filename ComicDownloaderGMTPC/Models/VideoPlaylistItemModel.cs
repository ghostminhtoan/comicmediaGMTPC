using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ComicDownloaderGMTPC.Models;

/// <summary>
/// Đại diện cho một mục video trong Danh sách phát (Playlist / Queue).
/// Hỗ trợ sắp xếp thứ tự, xóa khỏi hàng đợi và xóa vĩnh viễn tệp trên đĩa.
/// </summary>
public partial class VideoPlaylistItemModel : ObservableObject
{
    public string FilePath { get; set; } = string.Empty;

    public string FileName => Path.GetFileName(FilePath);

    public string Title { get; set; } = string.Empty;

    public string DisplayTitle => !string.IsNullOrWhiteSpace(Title) ? Title : FileName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayingBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(PlayStatusIcon))]
    [NotifyPropertyChangedFor(nameof(TitleBrush))]
    [NotifyPropertyChangedFor(nameof(TitleFontWeight))]
    private bool _isPlaying;

    public bool PlayingBadgeVisibility => IsPlaying;

    public string PlayStatusIcon => IsPlaying ? "▶" : "🎬";

    public Avalonia.Media.IBrush TitleBrush => IsPlaying
        ? Avalonia.Media.Brush.Parse("#38BDF8")
        : Avalonia.Media.Brush.Parse("#F8FAFC");

    public Avalonia.Media.FontWeight TitleFontWeight => IsPlaying
        ? Avalonia.Media.FontWeight.Bold
        : Avalonia.Media.FontWeight.Normal;

    [ObservableProperty]
    private string _durationText = string.Empty;

    [ObservableProperty]
    private string _fileSizeText = string.Empty;

    public bool Exists => !string.IsNullOrWhiteSpace(FilePath) && File.Exists(FilePath);
}
