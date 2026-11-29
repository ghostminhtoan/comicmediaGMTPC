using System;
using System.Text.Json.Serialization;
using ComicDownloaderGMTPC.Services;

namespace ComicDownloaderGMTPC.Models;

/// <summary>
/// Mục dấu trang Video với độ chính xác cao đến từng mili giây.
/// </summary>
public sealed class VideoBookmarkItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("videoPath")]
    public string VideoPath { get; set; } = string.Empty;

    [JsonPropertyName("videoTitle")]
    public string VideoTitle { get; set; } = string.Empty;

    /// <summary>
    /// Vị trí thời gian phát chính xác đến từng mili giây.
    /// </summary>
    [JsonPropertyName("positionMs")]
    public long PositionMs { get; set; }

    [JsonPropertyName("durationMs")]
    public long DurationMs { get; set; }

    [JsonPropertyName("memo")]
    public string Memo { get; set; } = string.Empty;

    [JsonPropertyName("createdAtUnixSeconds")]
    public long CreatedAtUnixSeconds { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    [JsonIgnore]
    public string FormattedTimeWithMs => VideoMetadataParser.FormatDurationWithMs(PositionMs);

    [JsonIgnore]
    public string FormattedDurationWithMs => VideoMetadataParser.FormatDurationWithMs(DurationMs);

    [JsonIgnore]
    public string TimeProgressText => $"{FormattedTimeWithMs} / {FormattedDurationWithMs}";

    [JsonIgnore]
    public double ProgressPercent => DurationMs > 0 ? Math.Clamp((double)PositionMs / DurationMs * 100.0, 0.0, 100.0) : 0.0;

    [JsonIgnore]
    public string PercentText => $"{ProgressPercent:0.0}%";

    [JsonIgnore]
    public string CreatedDateText => DateTimeOffset.FromUnixTimeSeconds(CreatedAtUnixSeconds).ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    [JsonIgnore]
    public bool HasMemo => !string.IsNullOrWhiteSpace(Memo);

    [JsonIgnore]
    public string DisplayTitle => !string.IsNullOrWhiteSpace(VideoTitle) ? VideoTitle : System.IO.Path.GetFileName(VideoPath);
}
