using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Quản lý lưu trữ bền vững danh sách các thư mục đã Pin (Ghim) trong Thư viện Storage.
/// Tự động đồng bộ đa vị trí: Cả trong .portable/autosave lẫn %LocalAppData% để không bao giờ bị mất khi update máy khác.
/// Tích hợp Smart Path Resolver tự động phục hồi đường dẫn khi chuyển máy/đổi ký tự ổ đĩa/đổi username.
/// </summary>
public class PinnedStorageFolderStore
{
    private static readonly Lazy<PinnedStorageFolderStore> _instance = new(() => new PinnedStorageFolderStore());
    public static PinnedStorageFolderStore Instance => _instance.Value;

    private readonly object _lock = new();
    private readonly List<string> _pinnedPaths = new();
    private bool _loaded = false;

    private PinnedStorageFolderStore()
    {
        EnsureLoaded();
    }

    private static string GetPortableFilePath()
    {
        string baseDir = AppContext.BaseDirectory;
        return Path.Combine(baseDir, ".portable", "autosave", "pinned_storage_folders.json");
    }

    private static string GetLocalAppDataFilePath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "ComicDownloaderGMTPC", "pinned_storage_folders.json");
    }

    private void EnsureLoaded()
    {
        lock (_lock)
        {
            if (_loaded) return;
            _loaded = true;

            HashSet<string> loaded = new(StringComparer.OrdinalIgnoreCase);

            // 1. Thử nạp từ LocalAppData
            try
            {
                string localPath = GetLocalAppDataFilePath();
                if (File.Exists(localPath))
                {
                    string json = File.ReadAllText(localPath);
                    var list = JsonSerializer.Deserialize<List<string>>(json);
                    if (list != null)
                    {
                        foreach (var item in list)
                        {
                            if (!string.IsNullOrWhiteSpace(item)) loaded.Add(item.Trim());
                        }
                    }
                }
            }
            catch { }

            // 2. Thử nạp từ Portable
            try
            {
                string portablePath = GetPortableFilePath();
                if (File.Exists(portablePath))
                {
                    string json = File.ReadAllText(portablePath);
                    var list = JsonSerializer.Deserialize<List<string>>(json);
                    if (list != null)
                    {
                        foreach (var item in list)
                        {
                            if (!string.IsNullOrWhiteSpace(item)) loaded.Add(item.Trim());
                        }
                    }
                }
            }
            catch { }

            // 3. Tương thích ngược: Nạp từ ReadProgressStore nếu có
            try
            {
                var legacy = ReadProgressStore.Instance.GetPinnedFolders();
                foreach (var item in legacy)
                {
                    if (!string.IsNullOrWhiteSpace(item)) loaded.Add(item.Trim());
                }
            }
            catch { }

            _pinnedPaths.Clear();
            _pinnedPaths.AddRange(loaded);
        }
    }

    public List<string> GetAllPinnedPaths()
    {
        lock (_lock)
        {
            EnsureLoaded();
            return new List<string>(_pinnedPaths);
        }
    }

    public void AddPin(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        lock (_lock)
        {
            EnsureLoaded();
            string clean = path.Trim();
            if (!_pinnedPaths.Any(p => string.Equals(p, clean, StringComparison.OrdinalIgnoreCase)))
            {
                _pinnedPaths.Add(clean);
                Save();
            }
        }
    }

    public void RemovePin(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        lock (_lock)
        {
            EnsureLoaded();
            string clean = path.Trim();
            _pinnedPaths.RemoveAll(p => string.Equals(p, clean, StringComparison.OrdinalIgnoreCase));
            Save();
        }
    }

    public void UpdatePin(string oldPath, string newPath)
    {
        if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath)) return;
        lock (_lock)
        {
            EnsureLoaded();
            int idx = _pinnedPaths.FindIndex(p => string.Equals(p, oldPath.Trim(), StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                _pinnedPaths[idx] = newPath.Trim();
            }
            else
            {
                _pinnedPaths.Add(newPath.Trim());
            }
            Save();
        }
    }

    private void Save()
    {
        lock (_lock)
        {
            string json = JsonSerializer.Serialize(_pinnedPaths, new JsonSerializerOptions { WriteIndented = true });

            // Lưu LocalAppData
            try
            {
                string localPath = GetLocalAppDataFilePath();
                string? dir = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(localPath, json);
            }
            catch { }

            // Lưu Portable
            try
            {
                string portablePath = GetPortableFilePath();
                string? dir = Path.GetDirectoryName(portablePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(portablePath, json);
            }
            catch { }

            // Đồng bộ sang ReadProgressStore
            try
            {
                foreach (var p in _pinnedPaths)
                {
                    ReadProgressStore.Instance.AddPinnedFolder(p);
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Smart Path Resolver: Tự động ánh xạ lại đường dẫn thư mục khi chạy trên máy khác,
    /// đổi tên người dùng (UserProfile), hoặc thay đổi ký tự ổ đĩa.
    /// </summary>
    public static string ResolvePath(string originalPath)
    {
        if (string.IsNullOrWhiteSpace(originalPath)) return originalPath;

        // 1. Nếu đường dẫn gốc tồn tại -> dùng luôn
        if (Directory.Exists(originalPath)) return originalPath;

        try
        {
            // 2. Thử thay thế UserProfile hiện tại nếu đường dẫn cũ thuộc UserProfile máy khác
            // Ví dụ C:\Users\Admin\Downloads -> C:\Users\Thang\Downloads
            string currentUserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(currentUserProfile))
            {
                int usersIdx = originalPath.IndexOf(@"\Users\", StringComparison.OrdinalIgnoreCase);
                if (usersIdx >= 0)
                {
                    int nextSlash = originalPath.IndexOf('\\', usersIdx + 7);
                    if (nextSlash >= 0)
                    {
                        string subPath = originalPath.Substring(nextSlash + 1);
                        string candidate = Path.Combine(currentUserProfile, subPath);
                        if (Directory.Exists(candidate)) return candidate;
                    }
                }
            }

            // 3. Thử tìm thư mục cùng tên trên các ổ đĩa hiện có của máy tính (Windows)
            if (OperatingSystem.IsWindows())
            {
                string folderName = Path.GetFileName(originalPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.IsNullOrWhiteSpace(folderName))
                {
                    var drives = DriveInfo.GetDrives().Where(d => d.IsReady);
                    foreach (var drive in drives)
                    {
                        // Thử thay ký tự ổ đĩa (ví dụ D:\Truyen -> E:\Truyen)
                        if (originalPath.Length >= 3 && originalPath[1] == ':')
                        {
                            string candidate = drive.RootDirectory.FullName.TrimEnd('\\') + originalPath.Substring(2);
                            if (Directory.Exists(candidate)) return candidate;
                        }

                        // Thử tìm trong Downloads của ổ đĩa
                        string candDownloads = Path.Combine(drive.RootDirectory.FullName, "Downloads", folderName);
                        if (Directory.Exists(candDownloads)) return candDownloads;
                    }
                }
            }
        }
        catch { }

        // Trả về nguyên gốc nếu chưa resolve được (sẽ hiển thị cảnh báo Chưa kết nối)
        return originalPath;
    }
}
