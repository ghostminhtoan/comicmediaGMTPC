using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Mô hình cấu hình phát video của ứng dụng.
/// Mặc định LoopMode = 2 (Loop All) theo yêu cầu người dùng.
/// </summary>
public sealed class VideoPlayerSettingsData
{
    /// <summary>
    /// Chế độ lặp lại video:
    /// 0: Tắt lặp lại
    /// 1: Lặp lại 1 video (Loop 1)
    /// 2: Lặp lại toàn bộ danh sách (Loop All) - Mặc định
    /// </summary>
    [JsonPropertyName("loopMode")]
    public int LoopMode { get; set; } = 2;

    [JsonPropertyName("isBackgroundPlayActive")]
    public bool IsBackgroundPlayActive { get; set; } = false;

    [JsonPropertyName("videoVolume")]
    public double VideoVolume { get; set; } = 80.0;
}

/// <summary>
/// Kho lưu trữ cấu hình trình phát video (Single Source of Truth cho Video Playback Settings).
/// Tự động ghi nhớ cấu hình của người dùng và khôi phục khi mở lại app.
/// </summary>
public sealed class VideoPlayerSettingsStore
{
    private static readonly Lazy<VideoPlayerSettingsStore> _lazy = new(() => new VideoPlayerSettingsStore());
    public static VideoPlayerSettingsStore Instance => _lazy.Value;

    public const string SettingsFileName = "video_player_settings.json";
    private readonly object _lock = new();
    private VideoPlayerSettingsData _settings = new();

    public VideoPlayerSettingsData Settings
    {
        get
        {
            lock (_lock)
            {
                return _settings;
            }
        }
    }

    private VideoPlayerSettingsStore()
    {
        LoadFromDisk();
    }

    public static string GetSettingsFilePath()
    {
        string dir = QueueBackupService.GetAutoSaveDirectory();
        if (!Directory.Exists(dir))
        {
            try { Directory.CreateDirectory(dir); } catch { }
        }
        return Path.Combine(dir, SettingsFileName);
    }

    public void LoadFromDisk()
    {
        lock (_lock)
        {
            try
            {
                string path = GetSettingsFilePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var data = JsonSerializer.Deserialize<VideoPlayerSettingsData>(json);
                    if (data != null)
                    {
                        _settings = data;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[VideoPlayerSettingsStore Load Error]: {ex.Message}");
            }

            // Mặc định lần đầu: LoopMode = 2 (Loop All)
            _settings = new VideoPlayerSettingsData { LoopMode = 2 };
        }
    }

    public void SaveLoopMode(int mode)
    {
        lock (_lock)
        {
            _settings.LoopMode = mode;
            SaveToDiskInternal();
        }
    }

    public void SaveBackgroundPlay(bool active)
    {
        lock (_lock)
        {
            _settings.IsBackgroundPlayActive = active;
            SaveToDiskInternal();
        }
    }

    public void SaveVolume(double volume)
    {
        lock (_lock)
        {
            _settings.VideoVolume = volume;
            SaveToDiskInternal();
        }
    }

    private void SaveToDiskInternal()
    {
        try
        {
            string path = GetSettingsFilePath();
            string json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VideoPlayerSettingsStore Save Error]: {ex.Message}");
        }
    }
}
