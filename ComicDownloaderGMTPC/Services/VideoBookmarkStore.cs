using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ComicDownloaderGMTPC.Models;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Kho lưu trữ Dấu trang Video (Single Source of Truth cho Video Bookmarks).
/// Lưu trữ an toàn, tự động đồng bộ thời gian thực và thread-safe với độ chính xác mili giây.
/// </summary>
public sealed class VideoBookmarkStore
{
    private static readonly Lazy<VideoBookmarkStore> _lazy = new(() => new VideoBookmarkStore());
    public static VideoBookmarkStore Instance => _lazy.Value;

    public const string VideoBookmarkFileName = "video_bookmarks.json";
    private readonly object _lock = new();
    private readonly List<VideoBookmarkItem> _items = new();
    private bool _isLoaded = false;

    public static event Action? VideoBookmarksUpdated;

    private VideoBookmarkStore()
    {
        LoadFromDisk();
    }

    public static string GetVideoBookmarkFilePath()
    {
        string dir = QueueBackupService.GetAutoSaveDirectory();
        if (!Directory.Exists(dir))
        {
            try { Directory.CreateDirectory(dir); } catch { }
        }
        return Path.Combine(dir, VideoBookmarkFileName);
    }

    public void LoadFromDisk()
    {
        lock (_lock)
        {
            try
            {
                string path = GetVideoBookmarkFilePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var list = JsonSerializer.Deserialize<List<VideoBookmarkItem>>(json);
                    _items.Clear();
                    if (list != null)
                    {
                        _items.AddRange(list);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[VideoBookmarkStore Load Error]: {ex.Message}");
            }
            finally
            {
                _isLoaded = true;
            }
        }
    }

    public void SaveToDisk()
    {
        lock (_lock)
        {
            try
            {
                string path = GetVideoBookmarkFilePath();
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_items, options);
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[VideoBookmarkStore Save Error]: {ex.Message}");
            }
        }

        try
        {
            VideoBookmarksUpdated?.Invoke();
        }
        catch { }
    }

    public VideoBookmarkItem AddBookmark(string videoPath, string? title, long positionMs, long durationMs, string memo = "")
    {
        if (string.IsNullOrWhiteSpace(videoPath)) return new VideoBookmarkItem();

        VideoBookmarkItem item;
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();

            string normPath = Path.GetFullPath(videoPath);
            item = new VideoBookmarkItem
            {
                VideoPath = normPath,
                VideoTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(normPath) : title,
                PositionMs = Math.Max(0, positionMs),
                DurationMs = durationMs,
                Memo = memo ?? string.Empty,
                CreatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
            _items.Insert(0, item);
        }

        SaveToDisk();
        return item;
    }

    public List<VideoBookmarkItem> GetBookmarksForVideo(string videoPath)
    {
        if (string.IsNullOrWhiteSpace(videoPath)) return new List<VideoBookmarkItem>();
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            string normPath = Path.GetFullPath(videoPath);
            return _items
                .Where(x => string.Equals(x.VideoPath, normPath, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.PositionMs)
                .ToList();
        }
    }

    public List<VideoBookmarkItem> GetAllBookmarks()
    {
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            return _items.OrderByDescending(x => x.CreatedAtUnixSeconds).ToList();
        }
    }

    public void RemoveBookmark(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            int count = _items.RemoveAll(x => x.Id == id);
            if (count > 0)
            {
                SaveToDisk();
            }
        }
    }

    public void ClearBookmarksForVideo(string videoPath)
    {
        if (string.IsNullOrWhiteSpace(videoPath)) return;
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            string normPath = Path.GetFullPath(videoPath);
            int count = _items.RemoveAll(x => string.Equals(x.VideoPath, normPath, StringComparison.OrdinalIgnoreCase));
            if (count > 0)
            {
                SaveToDisk();
            }
        }
    }

    public void ClearAllBookmarks()
    {
        lock (_lock)
        {
            _items.Clear();
            SaveToDisk();
        }
    }
}
