using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Mục lưu trữ lịch sử xem video
/// </summary>
public sealed class VideoHistoryItemSnapshot
{
    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("lastPositionMs")]
    public long LastPositionMs { get; set; }

    [JsonPropertyName("durationMs")]
    public long DurationMs { get; set; }

    [JsonPropertyName("lastWatchedUtc")]
    public DateTime LastWatchedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public double ProgressPercent => DurationMs > 0 ? Math.Clamp((double)LastPositionMs / DurationMs * 100.0, 0.0, 100.0) : 0.0;

    [JsonIgnore]
    public string ProgressText
    {
        get
        {
            string pos = VideoMetadataParser.FormatDuration(LastPositionMs);
            string dur = VideoMetadataParser.FormatDuration(DurationMs);
            return $"{pos} / {dur} ({(int)ProgressPercent}%)";
        }
    }

    [JsonIgnore]
    public string LastWatchedFormatted => LastWatchedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
}

/// <summary>
/// Kho lưu trữ Lịch sử Xem Video (Single Source of Truth cho Video Playback History).
/// Lưu trữ an toàn, tự động đồng bộ thời gian thực và thread-safe.
/// </summary>
public sealed class VideoHistoryStore
{
    private static readonly Lazy<VideoHistoryStore> _lazy = new(() => new VideoHistoryStore());
    public static VideoHistoryStore Instance => _lazy.Value;

    public const string VideoHistoryFileName = "video_history.json";
    private readonly object _lock = new();
    private readonly List<VideoHistoryItemSnapshot> _items = new();
    private bool _isLoaded = false;

    public static event Action? VideoHistoryUpdated;

    private VideoHistoryStore()
    {
        LoadFromDisk();
    }

    public static string GetVideoHistoryFilePath()
    {
        string dir = QueueBackupService.GetAutoSaveDirectory();
        if (!Directory.Exists(dir))
        {
            try { Directory.CreateDirectory(dir); } catch { }
        }
        return Path.Combine(dir, VideoHistoryFileName);
    }

    public void LoadFromDisk()
    {
        lock (_lock)
        {
            try
            {
                string path = GetVideoHistoryFilePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var list = JsonSerializer.Deserialize<List<VideoHistoryItemSnapshot>>(json);
                    _items.Clear();
                    if (list != null)
                    {
                        _items.AddRange(list);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[VideoHistoryStore Load Error]: {ex.Message}");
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
                string path = GetVideoHistoryFilePath();
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_items, options);
                string tmpPath = $"{path}.tmp_{Guid.NewGuid():N}.tmp";
                try
                {
                    File.WriteAllText(tmpPath, json);
                    File.Move(tmpPath, path, overwrite: true);
                }
                finally
                {
                    if (File.Exists(tmpPath))
                    {
                        try { File.Delete(tmpPath); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[VideoHistoryStore Save Error]: {ex.Message}");
            }
        }

        try
        {
            VideoHistoryUpdated?.Invoke();
        }
        catch { }
    }

    private int _backgroundSaveQueued = 0;

    private void ScheduleBackgroundSave()
    {
        if (Interlocked.CompareExchange(ref _backgroundSaveQueued, 1, 0) == 0)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    Interlocked.Exchange(ref _backgroundSaveQueued, 0);
                    SaveToDisk();
                }
                catch { }
            });
        }
    }

    public void AddOrUpdate(string filePath, string? title, long positionMs, long durationMs, bool flushSync = false)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;

        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();

            string normPath = Path.GetFullPath(filePath);
            var existing = _items.FirstOrDefault(x => string.Equals(x.FilePath, normPath, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.LastPositionMs = Math.Max(0, positionMs);
                if (durationMs > 0) existing.DurationMs = durationMs;
                existing.LastWatchedUtc = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(title)) existing.Title = title;

                // Đưa lên đầu danh sách
                _items.Remove(existing);
                _items.Insert(0, existing);
            }
            else
            {
                var newItem = new VideoHistoryItemSnapshot
                {
                    FilePath = normPath,
                    Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(normPath) : title,
                    LastPositionMs = Math.Max(0, positionMs),
                    DurationMs = durationMs,
                    LastWatchedUtc = DateTime.UtcNow
                };
                _items.Insert(0, newItem);
            }

            // Giới hạn tối đa 500 mục video gần nhất
            while (_items.Count > 500)
            {
                _items.RemoveAt(_items.Count - 1);
            }
        }

        if (flushSync)
        {
            SaveToDisk();
        }
        else
        {
            ScheduleBackgroundSave();
        }
    }

    public List<VideoHistoryItemSnapshot> GetAll()
    {
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            return _items.OrderByDescending(x => x.LastWatchedUtc).ToList();
        }
    }

    public long GetLastPosition(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return 0;
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            string normPath = Path.GetFullPath(filePath);
            var item = _items.FirstOrDefault(x => string.Equals(x.FilePath, normPath, StringComparison.OrdinalIgnoreCase));
            return item?.LastPositionMs ?? 0;
        }
    }

    public void Remove(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        lock (_lock)
        {
            if (!_isLoaded) LoadFromDisk();
            string normPath = Path.GetFullPath(filePath);
            int count = _items.RemoveAll(x => string.Equals(x.FilePath, normPath, StringComparison.OrdinalIgnoreCase));
            if (count > 0)
            {
                SaveToDisk();
            }
        }
    }

    public void ClearAll()
    {
        lock (_lock)
        {
            _items.Clear();
            SaveToDisk();
        }
    }
}
