using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Model thông tin tệp/thư mục trong Thùng rác ứng dụng (Universal App Recycle Bin).
/// </summary>
public class TrashItemModel
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string OriginalPath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string TrashPath { get; set; } = string.Empty;
    public DateTime DeletedDate { get; set; } = DateTime.Now;
    public long Size { get; set; } = 0;
    public bool IsDirectory { get; set; } = false;

    public string DeletedDateText => DeletedDate.ToString("yyyy-MM-dd HH:mm:ss");
    public string SizeText => IsDirectory ? "Thư mục" : FormatFileSize(Size);
    public string Icon => IsDirectory ? "📁" : GetFileIcon(FileName);

    private static string GetFileIcon(string fileName)
    {
        string ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" => "🎬",
            ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".bmp" => "🖼️",
            ".cbz" or ".zip" or ".rar" or ".pdf" or ".mobi" => "📦",
            _ => "📄"
        };
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{(bytes / 1024.0):0.0} KB";
        if (bytes < 1024 * 1024 * 1024) return $"{(bytes / (1024.0 * 1024.0)):0.0} MB";
        return $"{(bytes / (1024.0 * 1024.0 * 1024.0)):0.0} GB";
    }
}

/// <summary>
/// Dịch vụ xóa tệp và thư mục an toàn vào Thùng rác (Recycle Bin trên Windows, Trash trên Linux, App Trash trên Android & Desktop).
/// Hỗ trợ bật/tắt thùng rác, hiển thị danh sách, khôi phục file về vị trí cũ và dọn sạch thùng rác.
/// </summary>
public static class RecycleBinService
{
    private static readonly object _lock = new();
    private static bool _isRecycleBinEnabled = true;
    private static bool _isInitialized = false;
    private const string ManifestFileName = "trash_manifest.json";
    private const string SettingsFileName = "recycle_bin_settings.json";

    public static event Action? TrashUpdated;

    static RecycleBinService()
    {
        EnsureInitialized();
    }

    private static void EnsureInitialized()
    {
        if (_isInitialized) return;
        lock (_lock)
        {
            if (_isInitialized) return;
            try
            {
                string baseDir = QueueBackupService.GetAutoSaveDirectory();
                string settingsPath = Path.Combine(baseDir, SettingsFileName);
                if (File.Exists(settingsPath))
                {
                    string json = File.ReadAllText(settingsPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("IsEnabled", out var isEnabledProp))
                    {
                        _isRecycleBinEnabled = isEnabledProp.GetBoolean();
                    }
                }
            }
            catch { }
            _isInitialized = true;
        }
    }

    public static bool IsRecycleBinEnabled
    {
        get
        {
            EnsureInitialized();
            return _isRecycleBinEnabled;
        }
        set
        {
            EnsureInitialized();
            lock (_lock)
            {
                if (_isRecycleBinEnabled != value)
                {
                    _isRecycleBinEnabled = value;
                    SaveSettings();
                    TrashUpdated?.Invoke();
                }
            }
        }
    }

    private static void SaveSettings()
    {
        try
        {
            string baseDir = QueueBackupService.GetAutoSaveDirectory();
            string settingsPath = Path.Combine(baseDir, SettingsFileName);
            string json = JsonSerializer.Serialize(new { IsEnabled = _isRecycleBinEnabled }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(settingsPath, json);
        }
        catch { }
    }

    public static string GetAppTrashDirectory()
    {
        string baseDir = QueueBackupService.GetAutoSaveDirectory();
        string trashDir = Path.Combine(baseDir, ".app_trash");
        string filesDir = Path.Combine(trashDir, "files");
        if (!Directory.Exists(filesDir))
        {
            try { Directory.CreateDirectory(filesDir); } catch { }
        }
        return trashDir;
    }

    private static string GetManifestFilePath()
    {
        return Path.Combine(GetAppTrashDirectory(), ManifestFileName);
    }

    public static List<TrashItemModel> GetTrashItems()
    {
        lock (_lock)
        {
            try
            {
                string manifestPath = GetManifestFilePath();
                if (File.Exists(manifestPath))
                {
                    string json = File.ReadAllText(manifestPath);
                    var items = JsonSerializer.Deserialize<List<TrashItemModel>>(json) ?? new List<TrashItemModel>();
                    // Lọc bỏ những mục mà file trong trash không còn tồn tại
                    return items.Where(i => File.Exists(i.TrashPath) || Directory.Exists(i.TrashPath))
                                .OrderByDescending(i => i.DeletedDate)
                                .ToList();
                }
            }
            catch { }
            return new List<TrashItemModel>();
        }
    }

    private static void SaveManifest(List<TrashItemModel> items)
    {
        try
        {
            string manifestPath = GetManifestFilePath();
            string json = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(manifestPath, json);
        }
        catch { }
    }

    /// <summary>
    /// Xóa tệp hoặc thư mục chuyển an toàn vào Thùng rác.
    /// Nếu tính năng Thùng rác bị tắt, sẽ xóa vĩnh viễn khỏi đĩa.
    /// </summary>
    public static bool DeleteToRecycleBin(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            if (!IsRecycleBinEnabled)
            {
                return PermanentDelete(path);
            }

            // Chuyển vào Thùng rác nội bộ ứng dụng (hoạt động 100% nhất quán trên Android, Windows, Linux)
            bool success = MoveToAppTrash(path);
            if (success)
            {
                TrashUpdated?.Invoke();
                return true;
            }

            // Fallback sang Win32 / Linux trash nếu di chuyển app trash gặp lỗi
            if (OperatingSystem.IsWindows())
            {
                return DeleteWindowsRecycleBin(path);
            }
            else if (OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid())
            {
                return DeleteLinuxTrash(path);
            }
            else
            {
                return PermanentDelete(path);
            }
        }
        catch
        {
            return PermanentDelete(path);
        }
    }

    private static bool MoveToAppTrash(string fullPath)
    {
        lock (_lock)
        {
            try
            {
                fullPath = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return true;

                string trashDir = GetAppTrashDirectory();
                string filesDir = Path.Combine(trashDir, "files");
                string id = Guid.NewGuid().ToString("N");
                string fileName = Path.GetFileName(fullPath);
                if (string.IsNullOrWhiteSpace(fileName)) fileName = "folder";
                string trashPath = Path.Combine(filesDir, $"{id}_{fileName}");

                bool isDir = Directory.Exists(fullPath);
                long size = 0;
                if (!isDir)
                {
                    try { size = new FileInfo(fullPath).Length; } catch { }
                    File.Move(fullPath, trashPath);
                }
                else
                {
                    try
                    {
                        var di = new DirectoryInfo(fullPath);
                        size = di.EnumerateFiles("*", SearchOption.AllDirectories).Sum(fi => fi.Length);
                    }
                    catch { }
                    Directory.Move(fullPath, trashPath);
                }

                var item = new TrashItemModel
                {
                    Id = id,
                    OriginalPath = fullPath,
                    FileName = fileName,
                    TrashPath = trashPath,
                    DeletedDate = DateTime.Now,
                    Size = size,
                    IsDirectory = isDir
                };

                var items = GetTrashItems();
                items.Insert(0, item);
                SaveManifest(items);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Khôi phục một tệp hoặc thư mục từ Thùng rác trở về vị trí ban đầu.
    /// </summary>
    public static bool RestoreItem(string id)
    {
        lock (_lock)
        {
            try
            {
                var items = GetTrashItems();
                var item = items.FirstOrDefault(i => i.Id == id);
                if (item == null) return false;

                if (!File.Exists(item.TrashPath) && !Directory.Exists(item.TrashPath))
                {
                    items.Remove(item);
                    SaveManifest(items);
                    TrashUpdated?.Invoke();
                    return false;
                }

                string? parentDir = Path.GetDirectoryName(item.OriginalPath);
                if (!string.IsNullOrWhiteSpace(parentDir) && !Directory.Exists(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                if (item.IsDirectory)
                {
                    if (Directory.Exists(item.OriginalPath))
                    {
                        string stem = item.OriginalPath;
                        int counter = 1;
                        while (Directory.Exists($"{stem}_restored_{counter}")) counter++;
                        Directory.Move(item.TrashPath, $"{stem}_restored_{counter}");
                    }
                    else
                    {
                        Directory.Move(item.TrashPath, item.OriginalPath);
                    }
                }
                else
                {
                    if (File.Exists(item.OriginalPath))
                    {
                        string dir = Path.GetDirectoryName(item.OriginalPath) ?? "";
                        string nameOnly = Path.GetFileNameWithoutExtension(item.OriginalPath);
                        string ext = Path.GetExtension(item.OriginalPath);
                        int counter = 1;
                        string newPath = Path.Combine(dir, $"{nameOnly}_restored_{counter}{ext}");
                        while (File.Exists(newPath))
                        {
                            counter++;
                            newPath = Path.Combine(dir, $"{nameOnly}_restored_{counter}{ext}");
                        }
                        File.Move(item.TrashPath, newPath);
                    }
                    else
                    {
                        File.Move(item.TrashPath, item.OriginalPath);
                    }
                }

                items.Remove(item);
                SaveManifest(items);
                TrashUpdated?.Invoke();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Xóa vĩnh viễn một mục cụ thể khỏi Thùng rác.
    /// </summary>
    public static bool DeletePermanently(string id)
    {
        lock (_lock)
        {
            try
            {
                var items = GetTrashItems();
                var item = items.FirstOrDefault(i => i.Id == id);
                if (item != null)
                {
                    PermanentDelete(item.TrashPath);
                    items.Remove(item);
                    SaveManifest(items);
                    TrashUpdated?.Invoke();
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Dọn sạch toàn bộ Thùng rác.
    /// </summary>
    public static void EmptyTrash()
    {
        lock (_lock)
        {
            try
            {
                var items = GetTrashItems();
                foreach (var item in items)
                {
                    PermanentDelete(item.TrashPath);
                }
                items.Clear();
                SaveManifest(items);
                TrashUpdated?.Invoke();
            }
            catch { }
        }
    }

    // ==========================================
    // WIN32 SHELL API CHO WINDOWS FALLBACK
    // ==========================================
    private const int FO_DELETE = 0x0003;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

    private static bool DeleteWindowsRecycleBin(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return true;

            var fileOp = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = fullPath + '\0' + '\0',
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
            };

            int result = SHFileOperation(ref fileOp);
            if (result == 0 && !fileOp.fAnyOperationsAborted) return true;
            return PermanentDelete(fullPath);
        }
        catch
        {
            return PermanentDelete(path);
        }
    }

    private static bool DeleteLinuxTrash(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return true;

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "gio",
                    Arguments = $"trash \"{fullPath}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    proc.WaitForExit(5000);
                    if (proc.ExitCode == 0) return true;
                }
            }
            catch { }

            return PermanentDelete(fullPath);
        }
        catch
        {
            return PermanentDelete(path);
        }
    }

    public static bool PermanentDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                return true;
            }
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
                return true;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Thư mục Thùng rác vật lý chuyên biệt cho chức năng Dual Sort: downloads\recycle bin\
    /// Lưu giữ nguyên vẹn tệp và thư mục đã xóa để người dùng có thể mở trực tiếp kiểm tra,
    /// chỉ khi người dùng chủ động xóa vĩnh viễn trong Thùng rác thì mới biến mất khỏi đĩa.
    /// </summary>
    public static string GetDualSortRecycleBinDirectory()
    {
        string downloads;
        if (OperatingSystem.IsAndroid())
        {
            downloads = "/storage/emulated/0/Download";
            if (!Directory.Exists(downloads))
            {
                downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Download");
            }
        }
        else
        {
            downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!Directory.Exists(downloads))
            {
                downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Downloads");
            }
        }

        string recycleBinDir = Path.Combine(downloads, "recycle bin");
        try
        {
            if (!Directory.Exists(recycleBinDir))
            {
                Directory.CreateDirectory(recycleBinDir);
            }
        }
        catch { }
        return recycleBinDir;
    }

    /// <summary>
    /// Xóa tệp hoặc thư mục trong Dual Sort: Chuyển (Move) an toàn vào downloads\recycle bin\.
    /// Nếu tính năng Thùng rác bị tắt, mới xóa vĩnh viễn khỏi đĩa.
    /// </summary>
    public static bool DeleteDualSortToRecycleBin(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            if (!IsRecycleBinEnabled)
            {
                return PermanentDelete(path);
            }

            lock (_lock)
            {
                string fullPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return true;

                string recycleBinDir = GetDualSortRecycleBinDirectory();
                string id = Guid.NewGuid().ToString("N");
                string origFileName = Path.GetFileName(fullPath);
                if (string.IsNullOrWhiteSpace(origFileName)) origFileName = "folder";

                string targetTrashPath = Path.Combine(recycleBinDir, origFileName);

                // Nếu trong downloads\recycle bin\ đã có tệp/thư mục cùng tên thì đổi tên duy nhất
                if (File.Exists(targetTrashPath) || Directory.Exists(targetTrashPath))
                {
                    string nameNoExt = Path.GetFileNameWithoutExtension(origFileName);
                    string ext = Path.GetExtension(origFileName);
                    string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    targetTrashPath = Path.Combine(recycleBinDir, $"{nameNoExt}_{timeStamp}_{id[..6]}{ext}");
                }

                bool isDir = Directory.Exists(fullPath);
                long size = 0;
                if (!isDir)
                {
                    try { size = new FileInfo(fullPath).Length; } catch { }
                    File.Move(fullPath, targetTrashPath);
                }
                else
                {
                    try
                    {
                        var di = new DirectoryInfo(fullPath);
                        size = di.EnumerateFiles("*", SearchOption.AllDirectories).Sum(fi => fi.Length);
                    }
                    catch { }
                    Directory.Move(fullPath, targetTrashPath);
                }

                var item = new TrashItemModel
                {
                    Id = id,
                    OriginalPath = fullPath,
                    FileName = origFileName,
                    TrashPath = targetTrashPath,
                    DeletedDate = DateTime.Now,
                    Size = size,
                    IsDirectory = isDir
                };

                var items = GetTrashItems();
                items.Insert(0, item);
                SaveManifest(items);
                TrashUpdated?.Invoke();
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Mở thư mục Thùng rác Dual Sort (downloads\recycle bin\) bằng Trình quản lý tệp hệ thống.
    /// </summary>
    public static void OpenDualSortRecycleBinFolder()
    {
        try
        {
            string trashDir = GetDualSortRecycleBinDirectory();
            if (Directory.Exists(trashDir))
            {
                if (OperatingSystem.IsWindows())
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{trashDir}\"",
                        UseShellExecute = true
                    });
                }
                else if (OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid())
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "xdg-open",
                        Arguments = $"\"{trashDir}\"",
                        UseShellExecute = true
                    });
                }
            }
        }
        catch { }
    }
}
