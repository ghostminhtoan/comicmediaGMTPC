using System;

namespace ComicDownloaderGMTPC.Models;

/// <summary>
/// Đại diện cho thông tin một luồng (Track) âm thanh hoặc phụ đề của video
/// (hỗ trợ container MKV, MP4, TS, WEBM...).
/// </summary>
public sealed class VideoTrackInfo
{
    /// <summary>
    /// ID định danh của track trong engine (1, 2, 3... hoặc 0 cho tắt).
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Phân loại track: "audio", "sub", hoặc "video".
    /// </summary>
    public string Type { get; set; } = "audio";

    /// <summary>
    /// Tiêu đề được gán trong container (ví dụ "Lồng tiếng Việt", "English (Stereo)", "Full Vietsub").
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Mã ngôn ngữ (ví dụ: "vie", "vi", "jpn", "ja", "eng", "en").
    /// </summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// Định dạng codec (ví dụ: "aac", "ac3", "flac", "subrip", "ass", "pgs", "vtt").
    /// </summary>
    public string Codec { get; set; } = string.Empty;

    /// <summary>
    /// Trạng thái track hiện tại có đang được chọn phát hay không.
    /// </summary>
    public bool IsSelected { get; set; }

    /// <summary>
    /// Có phải track mặc định trong file không.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// Có phải phụ đề được nạp từ tệp bên ngoài không.
    /// </summary>
    public bool IsExternal { get; set; }

    /// <summary>
    /// Tên hiển thị thân thiện trên giao diện (UI Display Name).
    /// </summary>
    public string DisplayName
    {
        get
        {
            if (Id <= 0)
            {
                return Type == "sub" ? "🚫 Tắt phụ đề (Off)" : "🔇 Tắt âm thanh (Mute)";
            }

            string langDisplay = ResolveLanguageName(Language);
            string titleDisplay = !string.IsNullOrWhiteSpace(Title) ? Title.Trim() : string.Empty;

            if (!string.IsNullOrEmpty(titleDisplay) && !string.IsNullOrEmpty(langDisplay))
            {
                string codecInfo = !string.IsNullOrEmpty(Codec) ? $" [{Codec.ToUpperInvariant()}]" : "";
                return $"{titleDisplay} ({langDisplay}){codecInfo}";
            }

            if (!string.IsNullOrEmpty(titleDisplay))
            {
                string codecInfo = !string.IsNullOrEmpty(Codec) ? $" [{Codec.ToUpperInvariant()}]" : "";
                return $"{titleDisplay}{codecInfo}";
            }

            if (!string.IsNullOrEmpty(langDisplay))
            {
                string codecInfo = !string.IsNullOrEmpty(Codec) ? $" [{Codec.ToUpperInvariant()}]" : "";
                return $"{langDisplay}{codecInfo} (Track {Id})";
            }

            string typePrefix = Type == "sub" ? "Phụ đề" : "Âm thanh";
            string fallbackCodec = !string.IsNullOrEmpty(Codec) ? $" [{Codec.ToUpperInvariant()}]" : "";
            return $"{typePrefix} #{Id}{fallbackCodec}";
        }
    }

    /// <summary>
    /// Icon hiển thị trạng thái chọn
    /// </summary>
    public string SelectionIcon => IsSelected ? "✓" : "  ";

    private static string ResolveLanguageName(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return string.Empty;
        string lower = code.Trim().ToLowerInvariant();

        return lower switch
        {
            "vie" or "vi" or "vietnamese" or "tiếng việt" => "Tiếng Việt",
            "jpn" or "ja" or "japanese" or "tiếng nhật" => "Tiếng Nhật (Japanese)",
            "eng" or "en" or "english" or "tiếng anh" => "English",
            "kor" or "ko" or "korean" or "tiếng hàn" => "Tiếng Hàn (Korean)",
            "chi" or "zho" or "zh" or "chinese" or "tiếng trung" => "Tiếng Trung (Chinese)",
            "fra" or "fr" or "french" or "tiếng pháp" => "Tiếng Pháp (French)",
            "deu" or "ger" or "de" or "german" => "Tiếng Đức (German)",
            "rus" or "ru" or "russian" => "Tiếng Nga (Russian)",
            "spa" or "es" or "spanish" => "Tiếng Tây Ban Nha (Spanish)",
            "tha" or "th" or "thai" => "Tiếng Thái (Thai)",
            "ind" or "id" or "indonesian" => "Tiếng Indonesia",
            "und" or "unknown" => "Không rõ",
            _ => code.ToUpperInvariant()
        };
    }
}
