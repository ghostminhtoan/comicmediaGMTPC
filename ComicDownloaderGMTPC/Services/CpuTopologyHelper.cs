using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Trình tự động nhận diện và tính toán số luồng CPU logic (Logical Processors) tối đa của hệ thống
/// cho cả Windows, Linux và Android (hỗ trợ toàn diện máy đơn chip, máy đa socket, AMD Threadripper, Intel Xeon 64/72/128 luồng...).
/// </summary>
public static class CpuTopologyHelper
{
    private static int _cachedMaxThreads = 0;

    private const ushort ALL_PROCESSOR_GROUPS = 0xFFFF;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetActiveProcessorCount(ushort groupNumber);

    [DllImport("libc", EntryPoint = "sched_setaffinity", SetLastError = true)]
    private static extern unsafe int sched_setaffinity(int pid, IntPtr cpusetsize, byte* mask);

    /// <summary>
    /// Kích hoạt trọn vẹn 8 CPU affinity (hoặc toàn bộ nhân phần cứng) cho riêng Video Player trên Android/Linux,
    /// giải phóng hoàn toàn giới hạn 6 CPU của app download để video 1080p/2K/4K phát siêu mượt mà không bị nghẽn giật.
    /// </summary>
    public static unsafe void SetFullCpuAffinityForVideo()
    {
        if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsLinux()) return;

        try
        {
            // Mở khóa tối thiểu 8 CPU affinity (hoặc toàn bộ số nhân có sẵn)
            int cores = Math.Max(8, GetMaxLogicalProcessorCount());
            int maxCore = Math.Clamp(cores, 8, 1024);
            byte[] mask = new byte[128]; // 1024 bits cpu_set_t
            for (int i = 0; i < maxCore; i++)
            {
                mask[i / 8] |= (byte)(1 << (i % 8));
            }

            fixed (byte* pMask = mask)
            {
                IntPtr size = (IntPtr)mask.Length;
                // 1. Áp dụng cho tiến trình hiện tại (ProcessId)
                try { sched_setaffinity(Environment.ProcessId, size, pMask); } catch { }
                // 2. Áp dụng cho luồng gọi hiện tại (pid = 0)
                try { sched_setaffinity(0, size, pMask); } catch { }
            }
        }
        catch
        {
            // Bỏ qua an toàn nếu hệ điều hành hoặc cgroup hạn chế quyền
        }
    }

    /// <summary>
    /// Lấy số luồng CPU logic tối đa mà hệ điều hành và phần cứng hỗ trợ.
    /// </summary>
    public static int GetMaxLogicalProcessorCount()
    {
        if (_cachedMaxThreads > 0)
        {
            return _cachedMaxThreads;
        }

        int count = Environment.ProcessorCount;

        try
        {
            if (OperatingSystem.IsWindows())
            {
                // Trên Windows (đặc biệt là máy Dual Xeon, Quad Xeon, AMD Threadripper/EPYC có >64 luồng hoặc chia processor group)
                uint allGroupCores = GetActiveProcessorCount(ALL_PROCESSOR_GROUPS);
                if (allGroupCores > 0 && allGroupCores > count)
                {
                    count = (int)allGroupCores;
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                // Trên Linux kiểm tra thêm từ sysfs nếu có
                if (File.Exists("/sys/devices/system/cpu/online"))
                {
                    string online = File.ReadAllText("/sys/devices/system/cpu/online").Trim();
                    int parsed = ParseCpuOnlineRange(online);
                    if (parsed > count)
                    {
                        count = parsed;
                    }
                }
            }
        }
        catch
        {
            // Fallback an toàn về Environment.ProcessorCount
        }

        // Đảm bảo tối thiểu là 1 luồng
        _cachedMaxThreads = Math.Max(1, count);
        return _cachedMaxThreads;
    }

    private static int ParseCpuOnlineRange(string rangeText)
    {
        try
        {
            // Định dạng thường gặp: "0-63" hoặc "0-71" hoặc "0-15,32-47"
            int total = 0;
            var parts = rangeText.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                var dash = part.Split('-');
                if (dash.Length == 2 && int.TryParse(dash[0], out int start) && int.TryParse(dash[1], out int end))
                {
                    total += (end - start + 1);
                }
                else if (dash.Length == 1 && int.TryParse(dash[0], out _))
                {
                    total += 1;
                }
            }
            return total > 0 ? total : 0;
        }
        catch
        {
            return 0;
        }
    }
}
