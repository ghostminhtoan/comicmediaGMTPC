using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ComicDownloaderGMTPC.Models;

namespace ComicDownloaderGMTPC.Services;

/// <summary>
/// Trình phân tích container video siêu nhẹ thuần C# (0ms, 0 phụ thuộc thư viện ngoài).
/// Hỗ trợ đọc chính xác thời lượng (Duration), kích thước (Width x Height), và các luồng Audio/Subtitle của các định dạng:
/// - MP4 / MOV / M4V / 3GP (chuẩn ISO/IEC 14496-12 qua Box 'mvhd')
/// - WebM / MKV (chuẩn Matroska/EBML qua Segment Info 'Duration' & 'TimestampScale' & 'Tracks')
/// Hoạt động 100% trên cả Windows, Linux và Android.
/// </summary>
public static class VideoMetadataParser
{
    public static List<VideoTrackInfo> GetVideoTracks(string videoPath)
    {
        var tracks = new List<VideoTrackInfo>();
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return tracks;

        try
        {
            string ext = Path.GetExtension(videoPath).ToLowerInvariant();
            if (ext == ".webm" || ext == ".mkv")
            {
                return ParseMatroskaTracks(videoPath);
            }
            if (ext == ".mp4" || ext == ".mov" || ext == ".m4v" || ext == ".3gp" || ext == ".m4a")
            {
                return ParseMp4Tracks(videoPath);
            }
            if (ext == ".ts" || ext == ".m2ts" || ext == ".mts")
            {
                return ParseMpegTsTracks(videoPath);
            }
            if (IsStandaloneAudioExtension(ext))
            {
                return ParseAudioFileTracks(ext);
            }
        }
        catch { }

        return tracks;
    }
    public static long GetVideoDurationMs(string videoPath)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return 0;

        try
        {
            string ext = Path.GetExtension(videoPath).ToLowerInvariant();
            if (ext == ".mp4" || ext == ".mov" || ext == ".m4v" || ext == ".3gp")
            {
                return ParseMp4DurationMs(videoPath);
            }
            if (ext == ".webm" || ext == ".mkv")
            {
                return ParseMatroskaDurationMs(videoPath);
            }
            if (ext == ".ts" || ext == ".m2ts" || ext == ".mts")
            {
                return ParseMpegTsDurationMs(videoPath);
            }
        }
        catch { }

        return 0;
    }

    public static bool GetVideoDimensions(string videoPath, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return false;

        try
        {
            string ext = Path.GetExtension(videoPath).ToLowerInvariant();
            if (ext == ".mp4" || ext == ".mov" || ext == ".m4v" || ext == ".3gp")
            {
                if (ParseMp4Dimensions(videoPath, out width, out height))
                    return true;
            }
            else if (ext == ".webm" || ext == ".mkv")
            {
                if (ParseMatroskaDimensions(videoPath, out width, out height))
                    return true;
            }
        }
        catch { }

        return false;
    }

    #region MP4 / MOV Parser ('moov' -> 'mvhd')
    private static long ParseMp4DurationMs(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);

            long fileLength = fs.Length;
            while (fs.Position < fileLength - 8)
            {
                long boxStart = fs.Position;
                uint boxSize = ReadBigEndianUInt32(br);
                byte[] typeBytes = br.ReadBytes(4);
                if (typeBytes.Length < 4) break;
                string boxType = Encoding.ASCII.GetString(typeBytes);

                long actualBoxSize = boxSize;
                if (boxSize == 1) // 64-bit large box size
                {
                    actualBoxSize = (long)ReadBigEndianUInt64(br);
                }
                else if (boxSize == 0) // Kéo dài đến cuối file
                {
                    actualBoxSize = fileLength - boxStart;
                }

                if (actualBoxSize < 8) break;

                if (boxType == "moov")
                {
                    // Quét bên trong box 'moov' để tìm 'mvhd'
                    long moovEnd = boxStart + actualBoxSize;
                    while (fs.Position < moovEnd - 8)
                    {
                        long subStart = fs.Position;
                        uint subSize = ReadBigEndianUInt32(br);
                        byte[] subTypeBytes = br.ReadBytes(4);
                        if (subTypeBytes.Length < 4) break;
                        string subType = Encoding.ASCII.GetString(subTypeBytes);

                        long actualSubSize = subSize == 1 ? (long)ReadBigEndianUInt64(br) : subSize;
                        if (actualSubSize < 8) break;

                        if (subType == "mvhd")
                        {
                            byte version = br.ReadByte();
                            br.ReadBytes(3); // flags

                            uint timescale;
                            ulong duration;

                            if (version == 1) // 64-bit timestamps
                            {
                                br.ReadBytes(16); // creation + modification time
                                timescale = ReadBigEndianUInt32(br);
                                duration = ReadBigEndianUInt64(br);
                            }
                            else // 32-bit timestamps (version 0)
                            {
                                br.ReadBytes(8); // creation + modification time
                                timescale = ReadBigEndianUInt32(br);
                                duration = ReadBigEndianUInt32(br);
                            }

                            if (timescale > 0 && duration > 0)
                            {
                                return (long)Math.Round((double)duration * 1000.0 / timescale);
                            }
                            return 0;
                        }

                        fs.Position = subStart + actualSubSize;
                    }
                    break;
                }

                fs.Position = boxStart + actualBoxSize;
            }
        }
        catch { }

        return 0;
    }

    private static bool ParseMp4Dimensions(string filePath, out int width, out int height)
    {
        width = 0;
        height = 0;
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);

            long fileLength = fs.Length;
            while (fs.Position < fileLength - 8)
            {
                long boxStart = fs.Position;
                uint boxSize = ReadBigEndianUInt32(br);
                byte[] typeBytes = br.ReadBytes(4);
                if (typeBytes.Length < 4) break;
                string boxType = Encoding.ASCII.GetString(typeBytes);

                long actualBoxSize = boxSize == 1 ? (long)ReadBigEndianUInt64(br) : (boxSize == 0 ? fileLength - boxStart : boxSize);
                if (actualBoxSize < 8) break;

                if (boxType == "moov")
                {
                    long moovEnd = boxStart + actualBoxSize;
                    while (fs.Position < moovEnd - 8)
                    {
                        long trakStart = fs.Position;
                        uint trakSize = ReadBigEndianUInt32(br);
                        byte[] trakTypeBytes = br.ReadBytes(4);
                        if (trakTypeBytes.Length < 4) break;
                        string trakType = Encoding.ASCII.GetString(trakTypeBytes);

                        long actualTrakSize = trakSize == 1 ? (long)ReadBigEndianUInt64(br) : trakSize;
                        if (actualTrakSize < 8) break;

                        if (trakType == "trak")
                        {
                            long trakEnd = trakStart + actualTrakSize;
                            while (fs.Position < trakEnd - 8)
                            {
                                long subStart = fs.Position;
                                uint subSize = ReadBigEndianUInt32(br);
                                byte[] subTypeBytes = br.ReadBytes(4);
                                if (subTypeBytes.Length < 4) break;
                                string subType = Encoding.ASCII.GetString(subTypeBytes);

                                long actualSubSize = subSize == 1 ? (long)ReadBigEndianUInt64(br) : subSize;
                                if (actualSubSize < 8) break;

                                if (subType == "tkhd")
                                {
                                    byte version = br.ReadByte();
                                    br.ReadBytes(3); // flags

                                    if (version == 1)
                                    {
                                        br.ReadBytes(32); // creation(8) + mod(8) + track_id(4) + res(4) + duration(8)
                                    }
                                    else
                                    {
                                        br.ReadBytes(20); // creation(4) + mod(4) + track_id(4) + res(4) + duration(4)
                                    }

                                    br.ReadBytes(8 + 2 + 2 + 2 + 2); // res(8) + layer(2) + alt(2) + vol(2) + res(2) = 16 bytes
                                    int a = ReadBigEndianInt32(br);
                                    int b = ReadBigEndianInt32(br);
                                    br.ReadBytes(4); // u
                                    int c = ReadBigEndianInt32(br);
                                    int d = ReadBigEndianInt32(br);
                                    br.ReadBytes(16); // v(4) + x(4) + y(4) + w(4) = 16 bytes

                                    uint wFixed = ReadBigEndianUInt32(br);
                                    uint hFixed = ReadBigEndianUInt32(br);

                                    int trackW = (int)(wFixed >> 16);
                                    int trackH = (int)(hFixed >> 16);

                                    // Nếu video xoay 90 độ hoặc 270 độ (chuẩn matrix transformation của MP4 video dọc quay trên điện thoại)
                                    if (a == 0 && b != 0 && c != 0 && d == 0)
                                    {
                                        int temp = trackW;
                                        trackW = trackH;
                                        trackH = temp;
                                    }

                                    if (trackW > 0 && trackH > 0)
                                    {
                                        width = trackW;
                                        height = trackH;
                                        return true;
                                    }
                                }

                                fs.Position = subStart + actualSubSize;
                            }
                        }

                        fs.Position = trakStart + actualTrakSize;
                    }
                    break;
                }

                fs.Position = boxStart + actualBoxSize;
            }
        }
        catch { }

        return false;
    }
    #endregion

    #region WebM / MKV Parser (EBML Info -> Duration & TimestampScale)
    private static long ParseMatroskaDurationMs(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            // Đọc 128KB đầu tiên (Info box của WebM/MKV luôn nằm trong vài KB đầu)
            int bufferSize = (int)Math.Min(131072, fs.Length);
            byte[] buf = new byte[bufferSize];
            int read = fs.Read(buf, 0, bufferSize);
            if (read < 16) return 0;

            // Kiểm tra EBML Header: 0x1A 0x45 0xDF 0xA3
            if (buf[0] != 0x1A || buf[1] != 0x45 || buf[2] != 0xDF || buf[3] != 0xA3) return 0;

            long timeScale = 1_000_000; // Mặc định trong Matroska là 1,000,000 ns (1ms)
            double durationRaw = 0;

            int i = 4;
            while (i < read - 6)
            {
                // Tìm TimestampScale: Element ID 0x2AD7B1 (3 bytes)
                if (buf[i] == 0x2A && buf[i + 1] == 0xD7 && buf[i + 2] == 0xB1)
                {
                    int lenIdx = i + 3;
                    if (lenIdx < read)
                    {
                        int len = buf[lenIdx] & 0x7F;
                        if (lenIdx + 1 + len <= read && len >= 1 && len <= 8)
                        {
                            long val = 0;
                            for (int b = 0; b < len; b++)
                            {
                                val = (val << 8) | buf[lenIdx + 1 + b];
                            }
                            if (val > 0) timeScale = val;
                        }
                    }
                }

                // Tìm Duration: Element ID 0x4489 (2 bytes)
                if (buf[i] == 0x44 && buf[i + 1] == 0x89)
                {
                    int lenIdx = i + 2;
                    if (lenIdx < read)
                    {
                        int len = buf[lenIdx] & 0x7F;
                        if (lenIdx + 1 + len <= read)
                        {
                            if (len == 4) // Float 32-bit big-endian
                            {
                                byte[] fBytes = new byte[4];
                                Array.Copy(buf, lenIdx + 1, fBytes, 0, 4);
                                if (BitConverter.IsLittleEndian) Array.Reverse(fBytes);
                                durationRaw = BitConverter.ToSingle(fBytes, 0);
                            }
                            else if (len == 8) // Double 64-bit big-endian
                            {
                                byte[] dBytes = new byte[8];
                                Array.Copy(buf, lenIdx + 1, dBytes, 0, 8);
                                if (BitConverter.IsLittleEndian) Array.Reverse(dBytes);
                                durationRaw = BitConverter.ToDouble(dBytes, 0);
                            }

                            if (durationRaw > 0)
                            {
                                double totalNs = durationRaw * timeScale;
                                return (long)Math.Round(totalNs / 1_000_000.0);
                            }
                        }
                    }
                }

                i++;
            }
        }
        catch { }

        return 0;
    }

    private static bool ParseMatroskaDimensions(string filePath, out int width, out int height)
    {
        width = 0;
        height = 0;
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int bufferSize = (int)Math.Min(262144, fs.Length);
            byte[] buf = new byte[bufferSize];
            int read = fs.Read(buf, 0, bufferSize);
            if (read < 16) return false;

            if (buf[0] != 0x1A || buf[1] != 0x45 || buf[2] != 0xDF || buf[3] != 0xA3) return false;

            int i = 4;
            while (i < read - 6)
            {
                // PixelWidth: Element ID 0xB0 (trong Video settings của Track)
                if (buf[i] == 0xB0 && i > 0 && buf[i - 1] != 0)
                {
                    int wLen = ParseEbmlVint(buf, i + 1, read, out int wVintBytes);
                    if (wLen >= 1 && wLen <= 4 && i + 1 + wVintBytes + wLen <= read)
                    {
                        int valW = 0;
                        for (int b = 0; b < wLen; b++)
                        {
                            valW = (valW << 8) | buf[i + 1 + wVintBytes + b];
                        }

                        // Tìm PixelHeight (0xBA) trong phạm vi 60 bytes tiếp theo
                        int searchEnd = Math.Min(read - 4, i + 1 + wVintBytes + wLen + 60);
                        for (int j = i + 1 + wVintBytes + wLen; j < searchEnd; j++)
                        {
                            if (buf[j] == 0xBA)
                            {
                                int hLen = ParseEbmlVint(buf, j + 1, read, out int hVintBytes);
                                if (hLen >= 1 && hLen <= 4 && j + 1 + hVintBytes + hLen <= read)
                                {
                                    int valH = 0;
                                    for (int b = 0; b < hLen; b++)
                                    {
                                        valH = (valH << 8) | buf[j + 1 + hVintBytes + b];
                                    }

                                    if (valW > 0 && valH > 0)
                                    {
                                        width = valW;
                                        height = valH;
                                        return true;
                                    }
                                }
                            }
                        }
                    }
                }
                i++;
            }
        }
        catch { }

        return false;
    }

    private static List<VideoTrackInfo> ParseMatroskaTracks(string filePath)
    {
        var tracks = new List<VideoTrackInfo>();
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int bufferSize = (int)Math.Min(1048576, fs.Length);
            byte[] buf = new byte[bufferSize];
            int read = fs.Read(buf, 0, bufferSize);
            if (read < 16) return tracks;

            if (buf[0] != 0x1A || buf[1] != 0x45 || buf[2] != 0xDF || buf[3] != 0xA3) return tracks;

            int tracksStart = -1;
            for (int i = 4; i < read - 8; i++)
            {
                if (buf[i] == 0x16 && buf[i + 1] == 0x54 && buf[i + 2] == 0xAE && buf[i + 3] == 0x6B)
                {
                    tracksStart = i + 4;
                    break;
                }
            }

            if (tracksStart < 0) return tracks;

            int tracksLen = ParseEbmlVint(buf, tracksStart, read, out int tracksVintBytes);
            int tracksEnd = Math.Min(read, tracksStart + tracksVintBytes + tracksLen);
            int pos = tracksStart + tracksVintBytes;

            int audioIdx = 1;
            int subIdx = 1;

            while (pos < tracksEnd - 4)
            {
                if (buf[pos] == 0xAE)
                {
                    int entryLen = ParseEbmlVint(buf, pos + 1, tracksEnd, out int entryVintBytes);
                    int entryEnd = Math.Min(tracksEnd, pos + 1 + entryVintBytes + entryLen);
                    int cur = pos + 1 + entryVintBytes;

                    int trackNumber = 0;
                    int trackType = 0;
                    string name = string.Empty;
                    string lang = string.Empty;
                    string codec = string.Empty;
                    bool isDefault = false;

                    while (cur < entryEnd - 2)
                    {
                        byte b1 = buf[cur];
                        if (b1 == 0xD7)
                        {
                            int valLen = ParseEbmlVint(buf, cur + 1, entryEnd, out int vBytes);
                            int start = cur + 1 + vBytes;
                            if (valLen >= 1 && valLen <= 4 && start + valLen <= entryEnd)
                            {
                                int val = 0;
                                for (int b = 0; b < valLen; b++) val = (val << 8) | buf[start + b];
                                trackNumber = val;
                            }
                            cur = start + valLen;
                            continue;
                        }
                        if (b1 == 0x83)
                        {
                            int valLen = ParseEbmlVint(buf, cur + 1, entryEnd, out int vBytes);
                            int start = cur + 1 + vBytes;
                            if (valLen >= 1 && valLen <= 4 && start + valLen <= entryEnd)
                            {
                                int val = 0;
                                for (int b = 0; b < valLen; b++) val = (val << 8) | buf[start + b];
                                trackType = val;
                            }
                            cur = start + valLen;
                            continue;
                        }
                        if (b1 == 0x88)
                        {
                            int valLen = ParseEbmlVint(buf, cur + 1, entryEnd, out int vBytes);
                            int start = cur + 1 + vBytes;
                            if (valLen >= 1 && start + valLen <= entryEnd)
                            {
                                isDefault = buf[start] != 0;
                            }
                            cur = start + valLen;
                            continue;
                        }
                        if (b1 == 0x86)
                        {
                            int valLen = ParseEbmlVint(buf, cur + 1, entryEnd, out int vBytes);
                            int start = cur + 1 + vBytes;
                            if (valLen > 0 && start + valLen <= entryEnd)
                            {
                                codec = Encoding.ASCII.GetString(buf, start, valLen).TrimEnd('\0');
                            }
                            cur = start + valLen;
                            continue;
                        }
                        if (cur + 1 < entryEnd && buf[cur] == 0x53 && buf[cur + 1] == 0x6E)
                        {
                            int valLen = ParseEbmlVint(buf, cur + 2, entryEnd, out int vBytes);
                            int start = cur + 2 + vBytes;
                            if (valLen > 0 && start + valLen <= entryEnd)
                            {
                                name = Encoding.UTF8.GetString(buf, start, valLen).TrimEnd('\0');
                            }
                            cur = start + valLen;
                            continue;
                        }
                        if (cur + 2 < entryEnd && buf[cur] == 0x22 && buf[cur + 1] == 0xB5 && buf[cur + 2] == 0x9C)
                        {
                            int valLen = ParseEbmlVint(buf, cur + 3, entryEnd, out int vBytes);
                            int start = cur + 3 + vBytes;
                            if (valLen > 0 && start + valLen <= entryEnd)
                            {
                                lang = Encoding.ASCII.GetString(buf, start, valLen).TrimEnd('\0');
                            }
                            cur = start + valLen;
                            continue;
                        }

                        cur++;
                    }

                    if (trackType == 2)
                    {
                        tracks.Add(new VideoTrackInfo
                        {
                            Id = trackNumber > 0 ? trackNumber : audioIdx,
                            Type = "audio",
                            Title = name,
                            Language = lang,
                            Codec = CleanCodecName(codec),
                            IsDefault = isDefault,
                            IsSelected = audioIdx == 1
                        });
                        audioIdx++;
                    }
                    else if (trackType == 17)
                    {
                        tracks.Add(new VideoTrackInfo
                        {
                            Id = trackNumber > 0 ? trackNumber : subIdx,
                            Type = "sub",
                            Title = name,
                            Language = lang,
                            Codec = CleanCodecName(codec),
                            IsDefault = isDefault,
                            IsSelected = false
                        });
                        subIdx++;
                    }

                    pos = entryEnd;
                    continue;
                }
                pos++;
            }
        }
        catch { }
        return tracks;
    }

    private static string CleanCodecName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        // Video (MKV / WebM)
        if (raw.StartsWith("V_MPEG4/ISO/AVC", StringComparison.OrdinalIgnoreCase)) return "h264";
        if (raw.StartsWith("V_MPEGH/ISO/HEVC", StringComparison.OrdinalIgnoreCase)) return "hevc";
        if (raw.StartsWith("V_AV1", StringComparison.OrdinalIgnoreCase)) return "av1";
        if (raw.StartsWith("V_VP9", StringComparison.OrdinalIgnoreCase)) return "vp9";
        if (raw.StartsWith("V_VP8", StringComparison.OrdinalIgnoreCase)) return "vp8";
        if (raw.StartsWith("V_MPEG2", StringComparison.OrdinalIgnoreCase)) return "mpeg2";
        if (raw.StartsWith("V_MPEG1", StringComparison.OrdinalIgnoreCase)) return "mpeg1";
        if (raw.StartsWith("V_MPEG4/ISO/ASP", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("V_MPEG4/ISO/SP", StringComparison.OrdinalIgnoreCase)) return "mpeg4";
        if (raw.StartsWith("V_MS/VFW/FOURCC", StringComparison.OrdinalIgnoreCase)) return "vfw";
        if (raw.StartsWith("V_PRORES", StringComparison.OrdinalIgnoreCase)) return "prores";
        if (raw.StartsWith("V_THEORA", StringComparison.OrdinalIgnoreCase)) return "theora";
        if (raw.StartsWith("V_FFV1", StringComparison.OrdinalIgnoreCase)) return "ffv1";

        // Audio (MKV / WebM)
        if (raw.StartsWith("A_AAC", StringComparison.OrdinalIgnoreCase)) return "aac";
        if (raw.StartsWith("A_AC3", StringComparison.OrdinalIgnoreCase)) return "ac3";
        if (raw.StartsWith("A_EAC3", StringComparison.OrdinalIgnoreCase)) return "eac3";
        if (raw.StartsWith("A_DTS", StringComparison.OrdinalIgnoreCase)) return "dts";
        if (raw.StartsWith("A_TRUEHD", StringComparison.OrdinalIgnoreCase)) return "truehd";
        if (raw.StartsWith("A_MLP", StringComparison.OrdinalIgnoreCase)) return "mlp";
        if (raw.StartsWith("A_FLAC", StringComparison.OrdinalIgnoreCase)) return "flac";
        if (raw.StartsWith("A_OPUS", StringComparison.OrdinalIgnoreCase)) return "opus";
        if (raw.StartsWith("A_VORBIS", StringComparison.OrdinalIgnoreCase)) return "vorbis";
        if (raw.StartsWith("A_MP3", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("A_MPEG/L3", StringComparison.OrdinalIgnoreCase)) return "mp3";
        if (raw.StartsWith("A_MPEG/L2", StringComparison.OrdinalIgnoreCase)) return "mp2";
        if (raw.StartsWith("A_MPEG/L1", StringComparison.OrdinalIgnoreCase)) return "mp1";
        if (raw.StartsWith("A_ALAC", StringComparison.OrdinalIgnoreCase)) return "alac";
        if (raw.StartsWith("A_PCM/", StringComparison.OrdinalIgnoreCase)) return "pcm";
        if (raw.StartsWith("A_WAVPACK4", StringComparison.OrdinalIgnoreCase)) return "wavpack";
        if (raw.StartsWith("A_TTA1", StringComparison.OrdinalIgnoreCase)) return "tta";
        if (raw.StartsWith("A_REAL/", StringComparison.OrdinalIgnoreCase)) return "ra";

        // Subtitle (MKV / WebM)
        if (raw.StartsWith("S_TEXT/ASS", StringComparison.OrdinalIgnoreCase)) return "ass";
        if (raw.StartsWith("S_TEXT/SSA", StringComparison.OrdinalIgnoreCase)) return "ssa";
        if (raw.StartsWith("S_TEXT/UTF8", StringComparison.OrdinalIgnoreCase)) return "srt";
        if (raw.StartsWith("S_TEXT/WEBVTT", StringComparison.OrdinalIgnoreCase)) return "vtt";
        if (raw.StartsWith("S_TEXT/USF", StringComparison.OrdinalIgnoreCase)) return "usf";
        if (raw.StartsWith("S_HDMV/PGS", StringComparison.OrdinalIgnoreCase)) return "pgs";
        if (raw.StartsWith("S_HDMV/TEXTST", StringComparison.OrdinalIgnoreCase)) return "textst";
        if (raw.StartsWith("S_VOBSUB", StringComparison.OrdinalIgnoreCase)) return "vobsub";
        if (raw.StartsWith("S_DVBSUB", StringComparison.OrdinalIgnoreCase)) return "dvbsub";
        return raw;
    }

    #region MP4 / MOV / M4A Track Parser
    private static List<VideoTrackInfo> ParseMp4Tracks(string filePath)
    {
        var tracks = new List<VideoTrackInfo>();
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);
            long fileLength = fs.Length;
            int audioIdx = 0;
            int subIdx = 0;

            while (fs.Position < fileLength - 8)
            {
                long boxStart = fs.Position;
                uint boxSize = ReadBigEndianUInt32(br);
                byte[] typeBytes = br.ReadBytes(4);
                if (typeBytes.Length < 4) break;
                string boxType = Encoding.ASCII.GetString(typeBytes);

                long actualBoxSize = boxSize == 1 ? (long)ReadBigEndianUInt64(br) : (boxSize == 0 ? fileLength - boxStart : boxSize);
                if (actualBoxSize < 8) break;

                if (boxType == "moov")
                {
                    long moovEnd = Math.Min(fileLength, boxStart + actualBoxSize);
                    while (fs.Position < moovEnd - 8)
                    {
                        long subStart = fs.Position;
                        uint subSize = ReadBigEndianUInt32(br);
                        byte[] subTypeBytes = br.ReadBytes(4);
                        if (subTypeBytes.Length < 4) break;
                        string subType = Encoding.ASCII.GetString(subTypeBytes);
                        long actualSubSize = subSize == 1 ? (long)ReadBigEndianUInt64(br) : (subSize == 0 ? moovEnd - subStart : subSize);
                        if (actualSubSize < 8) break;

                        if (subType == "trak")
                        {
                            long trakEnd = Math.Min(moovEnd, subStart + actualSubSize);
                            var info = ParseMp4TrakBox(fs, br, trakEnd);
                            if (info != null)
                            {
                                if (info.Type == "audio")
                                {
                                    audioIdx++;
                                    info.Id = audioIdx;
                                    info.IsDefault = audioIdx == 1;
                                    tracks.Add(info);
                                }
                                else if (info.Type == "sub")
                                {
                                    subIdx++;
                                    info.Id = subIdx;
                                    tracks.Add(info);
                                }
                            }
                        }

                        fs.Position = subStart + actualSubSize;
                    }
                    break;
                }

                fs.Position = boxStart + actualBoxSize;
            }
        }
        catch { }

        return tracks;
    }

    private static VideoTrackInfo? ParseMp4TrakBox(FileStream fs, BinaryReader br, long trakEnd)
    {
        string handlerType = string.Empty;
        string language = string.Empty;
        string codec = string.Empty;
        string title = string.Empty;

        while (fs.Position < trakEnd - 8)
        {
            long boxStart = fs.Position;
            uint boxSize = ReadBigEndianUInt32(br);
            byte[] typeBytes = br.ReadBytes(4);
            if (typeBytes.Length < 4) break;
            string boxType = Encoding.ASCII.GetString(typeBytes);
            long actualSize = boxSize == 1 ? (long)ReadBigEndianUInt64(br) : (boxSize == 0 ? trakEnd - boxStart : boxSize);
            if (actualSize < 8) break;
            long boxEnd = Math.Min(trakEnd, boxStart + actualSize);

            if (boxType == "mdia")
            {
                while (fs.Position < boxEnd - 8)
                {
                    long mStart = fs.Position;
                    uint mSize = ReadBigEndianUInt32(br);
                    byte[] mTypeBytes = br.ReadBytes(4);
                    if (mTypeBytes.Length < 4) break;
                    string mType = Encoding.ASCII.GetString(mTypeBytes);
                    long actualMSize = mSize == 1 ? (long)ReadBigEndianUInt64(br) : (mSize == 0 ? boxEnd - mStart : mSize);
                    if (actualMSize < 8) break;
                    long mEnd = Math.Min(boxEnd, mStart + actualMSize);

                    if (mType == "mdhd" && mEnd - fs.Position >= 22)
                    {
                        byte version = br.ReadByte();
                        br.ReadBytes(3);
                        fs.Position += version == 1 ? 28 : 16;
                        if (fs.Position + 2 <= mEnd)
                        {
                            ushort packedLang = (ushort)((br.ReadByte() << 8) | br.ReadByte());
                            if (packedLang > 0)
                            {
                                char c1 = (char)(((packedLang >> 10) & 0x1F) + 0x60);
                                char c2 = (char)(((packedLang >> 5) & 0x1F) + 0x60);
                                char c3 = (char)((packedLang & 0x1F) + 0x60);
                                string decoded = new string(new[] { c1, c2, c3 });
                                if (decoded != "und" && decoded != "```")
                                    language = decoded;
                            }
                        }
                    }
                    else if (mType == "hdlr" && mEnd - fs.Position >= 12)
                    {
                        fs.Position += 8; // version(1) + flags(3) + pre_defined(4)
                        byte[] hdlrBytes = br.ReadBytes(4);
                        if (hdlrBytes.Length == 4)
                            handlerType = Encoding.ASCII.GetString(hdlrBytes);
                        if (fs.Position + 12 < mEnd)
                        {
                            fs.Position += 12; // reserved
                            int nameLen = (int)(mEnd - fs.Position);
                            if (nameLen > 0 && nameLen <= 128)
                            {
                                string hdlrName = Encoding.UTF8.GetString(br.ReadBytes(nameLen)).TrimEnd('\0').Trim();
                                if (!string.IsNullOrWhiteSpace(hdlrName) && !hdlrName.Contains("Handler", StringComparison.OrdinalIgnoreCase))
                                    title = hdlrName;
                            }
                        }
                    }
                    else if (mType == "minf")
                    {
                        codec = ExtractMp4CodecFromMinf(fs, br, mEnd);
                    }

                    fs.Position = mEnd;
                }
            }

            fs.Position = boxEnd;
        }

        string trackType = handlerType switch
        {
            "soun" => "audio",
            "sbtl" or "subt" or "text" or "clcp" => "sub",
            _ => string.Empty
        };
        if (string.IsNullOrEmpty(trackType)) return null;

        return new VideoTrackInfo
        {
            Type = trackType,
            Language = language,
            Title = title,
            Codec = CleanMp4FourCc(codec)
        };
    }

    private static string ExtractMp4CodecFromMinf(FileStream fs, BinaryReader br, long minfEnd)
    {
        while (fs.Position < minfEnd - 8)
        {
            long bStart = fs.Position;
            uint bSize = ReadBigEndianUInt32(br);
            byte[] bTypeBytes = br.ReadBytes(4);
            if (bTypeBytes.Length < 4) break;
            string bType = Encoding.ASCII.GetString(bTypeBytes);
            long actualBSize = bSize == 1 ? (long)ReadBigEndianUInt64(br) : (bSize == 0 ? minfEnd - bStart : bSize);
            if (actualBSize < 8) break;
            long bEnd = Math.Min(minfEnd, bStart + actualBSize);

            if (bType == "stbl")
            {
                while (fs.Position < bEnd - 8)
                {
                    long sStart = fs.Position;
                    uint sSize = ReadBigEndianUInt32(br);
                    byte[] sTypeBytes = br.ReadBytes(4);
                    if (sTypeBytes.Length < 4) break;
                    string sType = Encoding.ASCII.GetString(sTypeBytes);
                    long actualSSize = sSize == 1 ? (long)ReadBigEndianUInt64(br) : (sSize == 0 ? bEnd - sStart : sSize);
                    if (actualSSize < 8) break;
                    long sEnd = Math.Min(bEnd, sStart + actualSSize);

                    if (sType == "stsd" && sEnd - fs.Position >= 16)
                    {
                        fs.Position += 8; // version(1) + flags(3) + entry_count(4)
                        fs.Position += 4; // sample_entry_size(4)
                        byte[] fourCc = br.ReadBytes(4);
                        if (fourCc.Length == 4)
                            return Encoding.ASCII.GetString(fourCc);
                    }

                    fs.Position = sEnd;
                }
            }

            fs.Position = bEnd;
        }
        return string.Empty;
    }

    private static string CleanMp4FourCc(string fourCc)
    {
        if (string.IsNullOrWhiteSpace(fourCc)) return string.Empty;
        return fourCc.Trim().ToLowerInvariant() switch
        {
            "avc1" or "avc3" => "h264",
            "hvc1" or "hev1" => "hevc",
            "av01" => "av1",
            "vp09" => "vp9",
            "vp08" => "vp8",
            "mp4v" => "mpeg4",
            "mp4a" => "aac",
            "ac-3" => "ac3",
            "ec-3" => "eac3",
            "dtsc" or "dtsh" or "dtsl" or "dtse" => "dts",
            "mlpa" => "truehd",
            "opus" => "opus",
            "flac" => "flac",
            "alac" => "alac",
            "sowt" or "twos" or "lpcm" or "ipcm" or "fpcm" => "pcm",
            "tx3g" or "text" => "mov_text",
            "wvtt" => "vtt",
            "stpp" => "ttml",
            "c608" or "c708" => "cea608",
            _ => fourCc.Trim().ToLowerInvariant()
        };
    }
    #endregion

    #region MPEG-TS / M2TS Track Parser
    private static List<VideoTrackInfo> ParseMpegTsTracks(string filePath)
    {
        var tracks = new List<VideoTrackInfo>();
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int packetSize = 188;
            byte[] probe = new byte[512];
            int probeRead = fs.Read(probe, 0, probe.Length);
            if (probeRead >= 196 && probe[0] != 0x47 && probe[4] == 0x47)
                packetSize = 192; // M2TS (4-byte timestamp + 188-byte TS packet)

            fs.Position = 0;
            byte[] buf = new byte[Math.Min(fs.Length, 2 * 1024 * 1024)];
            int read = fs.Read(buf, 0, buf.Length);
            int pmtPid = -1;
            int audioIdx = 0;
            int subIdx = 0;

            int syncOffset = packetSize == 192 ? 4 : 0;
            for (int i = 0; i + packetSize <= read; i += packetSize)
            {
                if (buf[i + syncOffset] != 0x47) continue;
                int pid = ((buf[i + syncOffset + 1] & 0x1F) << 8) | buf[i + syncOffset + 2];
                bool pusi = (buf[i + syncOffset + 1] & 0x40) != 0;
                int afc = (buf[i + syncOffset + 3] >> 4) & 0x03;
                if (afc == 0 || afc == 2) continue;

                int payloadOffset = i + syncOffset + 4;
                if (afc == 3)
                {
                    if (payloadOffset >= i + packetSize) continue;
                    int adaptLen = buf[payloadOffset];
                    payloadOffset += 1 + adaptLen;
                }
                if (payloadOffset >= i + packetSize) continue;

                if (pid == 0 && pusi && pmtPid < 0)
                {
                    int ptrField = buf[payloadOffset];
                    int secStart = payloadOffset + 1 + ptrField;
                    if (secStart + 12 < i + packetSize && buf[secStart] == 0x00)
                    {
                        int secLen = ((buf[secStart + 1] & 0x0F) << 8) | buf[secStart + 2];
                        int progStart = secStart + 8;
                        int progEnd = Math.Min(i + packetSize, secStart + 3 + secLen - 4);
                        for (int p = progStart; p + 4 <= progEnd; p += 4)
                        {
                            int progNum = (buf[p] << 8) | buf[p + 1];
                            int progPid = ((buf[p + 2] & 0x1F) << 8) | buf[p + 3];
                            if (progNum != 0)
                            {
                                pmtPid = progPid;
                                break;
                            }
                        }
                    }
                }
                else if (pmtPid > 0 && pid == pmtPid && pusi)
                {
                    int ptrField = buf[payloadOffset];
                    int secStart = payloadOffset + 1 + ptrField;
                    if (secStart + 12 < i + packetSize && buf[secStart] == 0x02)
                    {
                        int secLen = ((buf[secStart + 1] & 0x0F) << 8) | buf[secStart + 2];
                        int progInfoLen = ((buf[secStart + 10] & 0x0F) << 8) | buf[secStart + 11];
                        int esPos = secStart + 12 + progInfoLen;
                        int esEnd = Math.Min(i + packetSize, secStart + 3 + secLen - 4);

                        while (esPos + 5 <= esEnd)
                        {
                            byte streamType = buf[esPos];
                            int esInfoLen = ((buf[esPos + 3] & 0x0F) << 8) | buf[esPos + 4];
                            var (trackType, codec) = MapMpegTsStreamType(streamType);
                            if (trackType == "audio")
                            {
                                audioIdx++;
                                tracks.Add(new VideoTrackInfo
                                {
                                    Id = audioIdx,
                                    Type = "audio",
                                    Codec = codec,
                                    IsDefault = audioIdx == 1
                                });
                            }
                            else if (trackType == "sub")
                            {
                                subIdx++;
                                tracks.Add(new VideoTrackInfo
                                {
                                    Id = subIdx,
                                    Type = "sub",
                                    Codec = codec
                                });
                            }
                            esPos += 5 + esInfoLen;
                        }
                        break;
                    }
                }
            }
        }
        catch { }

        return tracks;
    }

    private static (string Type, string Codec) MapMpegTsStreamType(byte streamType)
    {
        return streamType switch
        {
            0x01 => ("video", "mpeg1"),
            0x02 => ("video", "mpeg2"),
            0x10 => ("video", "mpeg4"),
            0x1B => ("video", "h264"),
            0x24 => ("video", "hevc"),
            0x42 => ("video", "cavs"),
            0xEA => ("video", "vc1"),

            0x03 or 0x04 => ("audio", "mp3"),
            0x0F => ("audio", "aac"),
            0x11 => ("audio", "aac_latm"),
            0x81 => ("audio", "ac3"),
            0x82 or 0x85 or 0x86 => ("audio", "dts"),
            0x83 => ("audio", "truehd"),
            0x84 or 0x87 => ("audio", "eac3"),
            0x80 => ("audio", "pcm"),

            0x06 => ("sub", "dvbsub"),
            0x90 => ("sub", "pgs"),
            _ => (string.Empty, string.Empty)
        };
    }
    #endregion

    #region Standalone Audio File Parser
    private static bool IsStandaloneAudioExtension(string ext)
    {
        return ext is ".mp3" or ".aac" or ".flac" or ".ogg" or ".oga" or ".opus"
            or ".wav" or ".wma" or ".alac" or ".aiff" or ".aif" or ".ape"
            or ".wv" or ".dsf" or ".dff" or ".ac3" or ".dts" or ".mka";
    }

    private static List<VideoTrackInfo> ParseAudioFileTracks(string ext)
    {
        string codec = ext switch
        {
            ".mp3" => "mp3",
            ".aac" => "aac",
            ".flac" => "flac",
            ".ogg" or ".oga" => "vorbis",
            ".opus" => "opus",
            ".wav" => "pcm",
            ".wma" => "wma",
            ".alac" => "alac",
            ".aiff" or ".aif" => "pcm",
            ".ape" => "ape",
            ".wv" => "wavpack",
            ".dsf" or ".dff" => "dsd",
            ".ac3" => "ac3",
            ".dts" => "dts",
            ".mka" => "mka",
            _ => ext.TrimStart('.')
        };

        return new List<VideoTrackInfo>
        {
            new VideoTrackInfo
            {
                Id = 1,
                Type = "audio",
                Codec = codec,
                IsDefault = true,
                IsSelected = true
            }
        };
    }
    #endregion

    private static int ParseEbmlVint(byte[] buf, int offset, int maxLen, out int vintBytes)
    {
        vintBytes = 0;
        if (offset >= maxLen) return 0;
        byte b = buf[offset];
        int mask = 0x80;
        int length = 1;
        while (mask > 0 && (b & mask) == 0)
        {
            mask >>= 1;
            length++;
        }
        if (length > 8 || offset + length > maxLen) return 0;
        vintBytes = length;
        int val = b & (mask - 1);
        for (int i = 1; i < length; i++)
        {
            val = (val << 8) | buf[offset + i];
        }
        return val;
    }
    #endregion

    #region Helpers
    private static uint ReadBigEndianUInt32(BinaryReader br)
    {
        byte[] bytes = br.ReadBytes(4);
        if (bytes.Length < 4) return 0;
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static int ReadBigEndianInt32(BinaryReader br)
    {
        return (int)ReadBigEndianUInt32(br);
    }

    private static ulong ReadBigEndianUInt64(BinaryReader br)
    {
        byte[] bytes = br.ReadBytes(8);
        if (bytes.Length < 8) return 0;
        return ((ulong)bytes[0] << 56) | ((ulong)bytes[1] << 48) | ((ulong)bytes[2] << 40) | ((ulong)bytes[3] << 32)
             | ((ulong)bytes[4] << 24) | ((ulong)bytes[5] << 16) | ((ulong)bytes[6] << 8) | bytes[7];
    }

    #region MPEG-TS Parser
    private static long ParseMpegTsDurationMs(string videoPath)
    {
        try
        {
            using var fs = new FileStream(videoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long fileLen = fs.Length;
            if (fileLen < 188 * 10) return 0;

            const int packetSize = 188;
            byte[] buf = new byte[packetSize * 100];

            // 1. Tìm PCR đầu tiên từ đầu file
            long firstPcr = -1;
            int read = fs.Read(buf, 0, buf.Length);
            for (int i = 0; i <= read - packetSize; i++)
            {
                if (buf[i] == 0x47 && (i + packetSize >= read || buf[i + packetSize] == 0x47))
                {
                    if (TryExtractPcr(buf, i, out long pcr))
                    {
                        firstPcr = pcr;
                        break;
                    }
                }
            }

            if (firstPcr < 0) return 0;

            // 2. Tìm PCR cuối cùng từ cuối file (đọc 64KB cuối)
            long lastPcr = -1;
            long endOffset = Math.Max(0, fileLen - buf.Length);
            fs.Seek(endOffset, SeekOrigin.Begin);
            read = fs.Read(buf, 0, buf.Length);
            for (int i = read - packetSize; i >= 0; i--)
            {
                if (buf[i] == 0x47)
                {
                    if (TryExtractPcr(buf, i, out long pcr))
                    {
                        lastPcr = pcr;
                        break;
                    }
                }
            }

            if (lastPcr > firstPcr)
            {
                long diff = lastPcr - firstPcr;
                long ms = diff / 90; // 90 kHz clock -> ms
                if (ms > 0 && ms < 86400000) // dưới 24 giờ
                {
                    // Kiểm tra tính hợp lệ của bitrate: nếu thời lượng tính ra làm bitrate < 350 kbps
                    // (chứng tỏ timestamp bị ngắt quãng discontinuity/reset timecode do stream capture OBS),
                    // trả về 0 để engine MPV phân tích demuxer chuẩn xác!
                    double bitrateBps = (double)fileLen * 8.0 / (ms / 1000.0);
                    if (bitrateBps >= 350_000 && bitrateBps <= 500_000_000)
                    {
                        return ms;
                    }
                }
            }
        }
        catch { }
        return 0;
    }

    private static bool TryExtractPcr(byte[] buf, int offset, out long pcr)
    {
        pcr = 0;
        if (offset + 11 > buf.Length) return false;
        if (buf[offset] != 0x47) return false;

        byte adaptationFieldControl = (byte)((buf[offset + 3] >> 4) & 0x03);
        if (adaptationFieldControl != 2 && adaptationFieldControl != 3) return false;

        int adaptLen = buf[offset + 4];
        if (adaptLen < 7) return false;

        byte flags = buf[offset + 5];
        bool hasPcr = (flags & 0x10) != 0;
        if (!hasPcr) return false;

        long pcrBase = ((long)buf[offset + 6] << 25) |
                       ((long)buf[offset + 7] << 17) |
                       ((long)buf[offset + 8] << 9) |
                       ((long)buf[offset + 9] << 1) |
                       ((long)buf[offset + 10] >> 7);

        pcr = pcrBase;
        return true;
    }
    #endregion

    public static string FormatDuration(long durationMs)
    {
        if (durationMs <= 0) return "00:00";
        var ts = TimeSpan.FromMilliseconds(durationMs);
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
        }
        return $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    /// <summary>
    /// Định dạng thời lượng video với độ chính xác cao đến từng mili giây (.fff)
    /// Ví dụ: 01:23.456 hoặc 02:22:01.320
    /// </summary>
    public static string FormatDurationWithMs(long durationMs)
    {
        if (durationMs <= 0) return "00:00.000";
        var ts = TimeSpan.FromMilliseconds(durationMs);
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}.{ts.Milliseconds:D3}";
        }
        return $"{ts.Minutes:D2}:{ts.Seconds:D2}.{ts.Milliseconds:D3}";
    }
    #endregion
}
