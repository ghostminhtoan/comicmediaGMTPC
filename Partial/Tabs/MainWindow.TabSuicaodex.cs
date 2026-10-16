using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace get_link_manga
{
    public partial class MainWindow : Window
    {
        private const string SuicaodexBaseUrl = "https://suicaodex.com";
        private const string SuicaodexSiteFolder = "suicaodex.com";

        private static readonly Regex SuicaodexUuidRegex = new Regex(
            @"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex SuicaodexImageRegex = new Regex(
            @"https?://i\.suicaodex\.com/data/[0-9a-f\-]+/(?<file>(?<slug>\d+)[a-zA-Z0-9_\-]*\.(?:webp|gif|jpg|jpeg|png|bmp))(?:\?[^""'\s\\]*)?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex SuicaodexCoverRegex = new Regex(
            @"\[grid-area:cover\][^>]*>.*?<img[^>]+src=""(?<url>[^""]+)""",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex SuicaodexChapterBlockRegex = new Regex(
            @"<a[^>]+aria-label=""(?:Đọc\s+)?(?<title>[^""]+)""[^>]+href=""(?<url>/chapter/[0-9a-f\-]+)""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex SuicaodexChapterSpanRegex = new Regex(
            @"href=""(?<url>/chapter/[0-9a-f\-]+)""[^>]*>.*?<span[^>]*class=""[^""]*break-all[^""]*""[^>]*>(?<title>[^<]+)</span>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex SuicaodexPageNumberRegex = new Regex(
            @"[?&]page=(?<num>\d+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private void SuicaodexLog(string message)
        {
            Log("[suicaodex.com] " + message);
        }

        private bool IsSuicaodexUrl(string url)
        {
            return TryParseSuicaodexUri(url, out _);
        }

        private bool TryParseSuicaodexUri(string url, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            string normalized = WebUtility.HtmlDecode(url).Trim();
            if (!normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                normalized = SuicaodexBaseUrl + (normalized.StartsWith("/", StringComparison.Ordinal) ? string.Empty : "/") + normalized;
            }

            if (!Uri.TryCreate(normalized, UriKind.Absolute, out uri))
            {
                return false;
            }

            return uri.Host.Equals("suicaodex.com", StringComparison.OrdinalIgnoreCase) ||
                   uri.Host.Equals("www.suicaodex.com", StringComparison.OrdinalIgnoreCase);
        }

        private string NormalizeSuicaodexUrl(string url)
        {
            if (!TryParseSuicaodexUri(url, out Uri uri))
            {
                throw new ArgumentException("URL suicaodex.com không hợp lệ.");
            }

            string[] segments = GetSuicaodexSegments(uri);
            var builder = new UriBuilder(SuicaodexBaseUrl)
            {
                Fragment = string.Empty
            };

            if (segments.Length == 0)
            {
                builder.Path = "/";
                builder.Query = string.Empty;
                return builder.Uri.AbsoluteUri.TrimEnd('/');
            }

            builder.Path = "/" + string.Join("/", segments);

            // Giữ lại tham số page nếu có trong category hoặc book
            var matchPage = SuicaodexPageNumberRegex.Match(uri.Query ?? string.Empty);
            if (matchPage.Success)
            {
                builder.Query = $"page={matchPage.Groups["num"].Value}";
            }
            else
            {
                builder.Query = string.Empty;
            }

            return builder.Uri.AbsoluteUri.TrimEnd('/');
        }

        private static string[] GetSuicaodexSegments(Uri uri)
        {
            return uri?.AbsolutePath
                .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(segment => !string.IsNullOrWhiteSpace(segment))
                .ToArray() ?? Array.Empty<string>();
        }

        private bool IsSuicaodexCategoryUrl(string url)
        {
            if (!TryParseSuicaodexUri(url, out Uri uri))
            {
                return false;
            }

            string[] segments = GetSuicaodexSegments(uri);
            if (segments.Length < 2)
            {
                return false;
            }

            string first = segments[0].ToLowerInvariant();
            return first == "tag" || first == "artist" || first == "group" || first == "author" || first == "category";
        }

        private bool IsSuicaodexBookUrl(string url)
        {
            if (!TryParseSuicaodexUri(url, out Uri uri))
            {
                return false;
            }

            string[] segments = GetSuicaodexSegments(uri);
            if (segments.Length < 2)
            {
                return false;
            }

            return segments[0].Equals("manga", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsSuicaodexChapterUrl(string url)
        {
            if (!TryParseSuicaodexUri(url, out Uri uri))
            {
                return false;
            }

            string[] segments = GetSuicaodexSegments(uri);
            if (segments.Length < 2)
            {
                return false;
            }

            return segments[0].Equals("chapter", StringComparison.OrdinalIgnoreCase);
        }

        private bool TryParseSuicaodexChapterId(string url, out string chapterId)
        {
            chapterId = string.Empty;
            if (!TryParseSuicaodexUri(url, out Uri uri))
            {
                return false;
            }

            string[] segments = GetSuicaodexSegments(uri);
            if (segments.Length < 2 || !segments[0].Equals("chapter", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            chapterId = segments[1];
            return true;
        }

        private async Task<string> FetchSuicaodexHtmlAsync(string url, CancellationToken token)
        {
            using (var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = true
            })
            using (var client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                client.DefaultRequestHeaders.Add("Referer", "https://suicaodex.com/");
                client.DefaultRequestHeaders.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
                client.DefaultRequestHeaders.Add("Accept-Language", "vi-VN,vi;q=0.9,en-US;q=0.8,en;q=0.7");

                // Thêm cookie UI classic nếu cần
                client.DefaultRequestHeaders.Add("Cookie", "reader_mode=classic; ui_mode=classic");

                HttpResponseMessage response = await client.GetAsync(url, token);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        private int ParseSuicaodexMaxPageFromHtml(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return 1;
            }

            int maxPage = 1;
            var matches = SuicaodexPageNumberRegex.Matches(html);
            foreach (Match m in matches)
            {
                if (int.TryParse(m.Groups["num"].Value, out int p) && p > maxPage)
                {
                    maxPage = p;
                }
            }

            return maxPage;
        }

        private string ExtractSuicaodexBookCover(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return string.Empty;
            }

            Match mCover = SuicaodexCoverRegex.Match(html);
            if (mCover.Success)
            {
                return mCover.Groups["url"].Value.Trim();
            }

            // Fallback 1: i.suicaodex.com/covers
            Match mCoverDirect = Regex.Match(html, @"https?://i\.suicaodex\.com/covers/[a-zA-Z0-9_\-\./]+", RegexOptions.IgnoreCase);
            if (mCoverDirect.Success)
            {
                return mCoverDirect.Value.Trim();
            }

            // Fallback 2: og:image
            Match mOg = Regex.Match(html, @"<meta\s+property=""og:image""\s+content=""(?<url>[^""]+)""", RegexOptions.IgnoreCase);
            if (mOg.Success)
            {
                return mOg.Groups["url"].Value.Trim();
            }

            return string.Empty;
        }

        private string ExtractSuicaodexBookTitle(string html, string defaultSlug = null)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return !string.IsNullOrWhiteSpace(defaultSlug) ? HumanizeSlug(defaultSlug) : "Unknown Manga";
            }

            // Thử lấy từ H1
            Match mH1 = Regex.Match(html, @"<h1[^>]*>(?<title>.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (mH1.Success)
            {
                string cleanH1 = WebUtility.HtmlDecode(Regex.Replace(mH1.Groups["title"].Value, @"<[^>]+>", " ")).Trim();
                if (!string.IsNullOrWhiteSpace(cleanH1) && !cleanH1.Equals("Facebook", StringComparison.OrdinalIgnoreCase))
                {
                    return cleanH1;
                }
            }

            // Thử lấy từ og:title
            Match mOg = Regex.Match(html, @"<meta\s+property=""og:title""\s+content=""(?<title>[^""]+)""", RegexOptions.IgnoreCase);
            if (mOg.Success)
            {
                string cleanOg = WebUtility.HtmlDecode(mOg.Groups["title"].Value).Trim();
                if (!string.IsNullOrWhiteSpace(cleanOg) && !cleanOg.Equals("Facebook", StringComparison.OrdinalIgnoreCase))
                {
                    return cleanOg;
                }
            }

            // Thử lấy từ alt của bìa
            Match mAlt = Regex.Match(html, @"alt=""Bìa truyện (?<title>[^""]+)""", RegexOptions.IgnoreCase);
            if (mAlt.Success)
            {
                return mAlt.Groups["title"].Value.Trim();
            }

            return !string.IsNullOrWhiteSpace(defaultSlug) ? HumanizeSlug(defaultSlug) : "Suicaodex Manga";
        }

        private static string HumanizeSlug(string slug)
        {
            if (string.IsNullOrWhiteSpace(slug)) return string.Empty;
            string unescaped = Uri.UnescapeDataString(slug).Replace('-', ' ').Replace('_', ' ');
            return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(unescaped.Trim());
        }

        private sealed class SuicaodexChapterEntry
        {
            public string Url { get; set; }
            public string Title { get; set; }
            public double Number { get; set; }
        }

        private List<SuicaodexChapterEntry> ParseSuicaodexChaptersFromHtml(string html)
        {
            var chapters = new Dictionary<string, SuicaodexChapterEntry>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(html))
            {
                return new List<SuicaodexChapterEntry>();
            }

            // Pattern 1: aria-label="Đọc Ch. 221 - ..." href="/chapter/..."
            MatchCollection matches = SuicaodexChapterBlockRegex.Matches(html);
            foreach (Match m in matches)
            {
                string chapRelUrl = m.Groups["url"].Value.Trim();
                string title = WebUtility.HtmlDecode(m.Groups["title"].Value).Trim();
                string fullUrl = SuicaodexBaseUrl + chapRelUrl;

                if (!chapters.ContainsKey(fullUrl))
                {
                    chapters[fullUrl] = new SuicaodexChapterEntry
                    {
                        Url = fullUrl,
                        Title = title,
                        Number = ParseChapterNumberFromTitle(title)
                    };
                }
            }

            // Pattern 2: span break-all
            if (chapters.Count == 0)
            {
                MatchCollection matchesSpan = SuicaodexChapterSpanRegex.Matches(html);
                foreach (Match m in matchesSpan)
                {
                    string chapRelUrl = m.Groups["url"].Value.Trim();
                    string title = WebUtility.HtmlDecode(Regex.Replace(m.Groups["title"].Value, @"<[^>]+>", " ")).Trim();
                    string fullUrl = SuicaodexBaseUrl + chapRelUrl;

                    if (!chapters.ContainsKey(fullUrl))
                    {
                        chapters[fullUrl] = new SuicaodexChapterEntry
                        {
                            Url = fullUrl,
                            Title = title,
                            Number = ParseChapterNumberFromTitle(title)
                        };
                    }
                }
            }

            // Fallback: mọi thẻ a có href /chapter/
            if (chapters.Count == 0)
            {
                var fallbackMatches = Regex.Matches(html, @"href=""(?<url>/chapter/[0-9a-f\-]+)""", RegexOptions.IgnoreCase);
                int seq = 1;
                foreach (Match m in fallbackMatches)
                {
                    string fullUrl = SuicaodexBaseUrl + m.Groups["url"].Value.Trim();
                    if (!chapters.ContainsKey(fullUrl))
                    {
                        chapters[fullUrl] = new SuicaodexChapterEntry
                        {
                            Url = fullUrl,
                            Title = $"Chapter {seq++}",
                            Number = seq
                        };
                    }
                }
            }

            return chapters.Values.ToList();
        }

        private static double ParseChapterNumberFromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return 0;
            Match m = Regex.Match(title, @"(?:Ch\.|Chapter|Chương|Chap|Tập)\s*(?<num>\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
            if (m.Success && double.TryParse(m.Groups["num"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                return parsed;
            }
            Match mDigit = Regex.Match(title, @"\b(?<num>\d+(?:\.\d+)?)\b");
            if (mDigit.Success && double.TryParse(mDigit.Groups["num"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDigit))
            {
                return parsedDigit;
            }
            return 0;
        }

        private List<string> ParseSuicaodexBookLinksFromCategoryHtml(string html)
        {
            var books = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(html))
            {
                return new List<string>();
            }

            var matches = Regex.Matches(html, @"href=""(?<url>/manga/[0-9a-f\-]+(?:/[^""\s?#]+)?)""", RegexOptions.IgnoreCase);
            foreach (Match m in matches)
            {
                string relUrl = m.Groups["url"].Value.Trim();
                string fullUrl = SuicaodexBaseUrl + relUrl;
                books.Add(fullUrl);
            }

            return books.ToList();
        }

        private async Task<List<string>> ExtractSuicaodexChapterImageUrlsAsync(string chapterUrl, CancellationToken token)
        {
            string cleanUrl = chapterUrl;
            int hashIndex = cleanUrl.IndexOf('#');
            if (hashIndex >= 0)
            {
                cleanUrl = cleanUrl.Substring(0, hashIndex);
            }

            string html = await FetchSuicaodexHtmlAsync(cleanUrl, token);
            var images = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            MatchCollection matches = SuicaodexImageRegex.Matches(html);
            foreach (Match m in matches)
            {
                string rawUrl = m.Value.Trim();
                // Bỏ query ?v=...
                int qIdx = rawUrl.IndexOf('?');
                string finalUrl = qIdx >= 0 ? rawUrl.Substring(0, qIdx) : rawUrl;
                images.Add(finalUrl);
            }

            // Sắp xếp theo tên file để đảm bảo thứ tự trang
            return images.OrderBy(u => Path.GetFileName(u), StringComparer.OrdinalIgnoreCase).ToList();
        }

        // =========================================================================
        // UI EVENT HANDLERS
        // =========================================================================

        private async void BtnSuicaodexAnalyze_Click(object sender, RoutedEventArgs e)
        {
            string url = txtSuicaodexTagUrl?.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                MessageBox.Show("Vui lòng nhập URL suicaodex.com hợp lệ.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!IsSuicaodexUrl(url))
            {
                MessageBox.Show("URL không thuộc domain suicaodex.com.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            btnSuicaodexAnalyze.IsEnabled = false;
            lblStatus.Text = "Đang phân tích trang suicaodex.com...";
            progressBar.IsIndeterminate = true;

            try
            {
                string normalized = NormalizeSuicaodexUrl(url);
                txtSuicaodexTagUrl.Text = normalized;

                if (IsSuicaodexCategoryUrl(normalized))
                {
                    string html = await FetchSuicaodexHtmlAsync(normalized, CancellationToken.None);
                    int totalPages = ParseSuicaodexMaxPageFromHtml(html);
                    txtSuicaodexTotalPages.Text = totalPages.ToString();
                    txtSuicaodexPageFrom.Text = "1";
                    txtSuicaodexPageTo.Text = totalPages.ToString();
                    lblStatus.Text = $"Đã phân tích thể loại: Tổng {totalPages} trang.";
                }
                else if (IsSuicaodexBookUrl(normalized))
                {
                    string html = await FetchSuicaodexHtmlAsync(normalized, CancellationToken.None);
                    string title = ExtractSuicaodexBookTitle(html);
                    int totalChapterPages = ParseSuicaodexMaxPageFromHtml(html);
                    txtSuicaodexTotalPages.Text = totalChapterPages.ToString();
                    txtSuicaodexPageFrom.Text = "1";
                    txtSuicaodexPageTo.Text = totalChapterPages.ToString();
                    lblStatus.Text = $"Đã phân tích truyện: '{title}' ({totalChapterPages} trang chapter).";
                }
                else if (IsSuicaodexChapterUrl(normalized))
                {
                    txtSuicaodexTotalPages.Text = "1";
                    txtSuicaodexPageFrom.Text = "1";
                    txtSuicaodexPageTo.Text = "1";
                    lblStatus.Text = "Đã nhận diện link chapter đơn.";
                }
                else
                {
                    string html = await FetchSuicaodexHtmlAsync(normalized, CancellationToken.None);
                    int totalPages = ParseSuicaodexMaxPageFromHtml(html);
                    txtSuicaodexTotalPages.Text = totalPages.ToString();
                    txtSuicaodexPageFrom.Text = "1";
                    txtSuicaodexPageTo.Text = totalPages.ToString();
                    lblStatus.Text = $"Đã phân tích trang: Tổng {totalPages} trang.";
                }
            }
            catch (Exception ex)
            {
                SuicaodexLog("Analyze thất bại: " + ex.Message);
                MessageBox.Show("Lỗi phân tích suicaodex.com: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                lblStatus.Text = "Phân tích thất bại.";
            }
            finally
            {
                btnSuicaodexAnalyze.IsEnabled = true;
                progressBar.IsIndeterminate = false;
            }
        }

        private async void BtnSuicaodexScrape_Click(object sender, RoutedEventArgs e)
        {
            await CrawlSuicaodexInternalAsync(isCrawlMore: false);
        }

        private async void BtnSuicaodexCrawlMore_Click(object sender, RoutedEventArgs e)
        {
            await CrawlSuicaodexInternalAsync(isCrawlMore: true);
        }

        private async void BtnSuicaodexPasteDirect_Click(object sender, RoutedEventArgs e)
        {
            await PasteDirectLinksFromClipboardAsync(
                async links => await ImportSuicaodexDirectLinksAsync(links, clearExisting: false, showMessageBox: true),
                "Không có link suicaodex.com hợp lệ trong clipboard.");
        }

        private void TxtSuicaodexTotalPages_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (txtSuicaodexTotalPages == null || txtSuicaodexPageTo == null) return;
            if (int.TryParse(txtSuicaodexTotalPages.Text.Trim(), out int total) && total > 0)
            {
                txtSuicaodexPageTo.Text = total.ToString();
            }
        }

        private async Task CrawlSuicaodexInternalAsync(bool isCrawlMore)
        {
            string url = txtSuicaodexTagUrl?.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url) || !IsSuicaodexUrl(url))
            {
                MessageBox.Show("Vui lòng nhập URL suicaodex.com hợp lệ trước khi lấy link.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int pageFrom = 1;
            int pageTo = 1;
            int.TryParse(txtSuicaodexPageFrom?.Text?.Trim(), out pageFrom);
            int.TryParse(txtSuicaodexPageTo?.Text?.Trim(), out pageTo);
            if (pageFrom <= 0) pageFrom = 1;
            if (pageTo < pageFrom) pageTo = pageFrom;

            btnSuicaodexScrape.IsEnabled = false;
            btnSuicaodexCrawlMore.IsEnabled = false;
            progressBar.IsIndeterminate = true;
            lblStatus.Text = "Đang lấy danh sách từ suicaodex.com...";

            try
            {
                string normalized = NormalizeSuicaodexUrl(url);

                if (!isCrawlMore)
                {
                    _scrapedItems.Clear();
                    lblLinkCount.Text = "0";
                }

                var existingLinks = new HashSet<string>(
                    _scrapedItems.Where(it => it != null && !string.IsNullOrWhiteSpace(it.Link)).Select(it => it.Link),
                    StringComparer.OrdinalIgnoreCase);

                int imported = 0;

                if (IsSuicaodexCategoryUrl(normalized))
                {
                    // Crawl từng trang category từ pageFrom đến pageTo
                    for (int p = pageFrom; p <= pageTo; p++)
                    {
                        lblStatus.Text = $"Đang crawl trang thể loại {p}/{pageTo}...";
                        string pageUrl = p == 1 ? normalized : $"{normalized}{(normalized.Contains("?") ? "&" : "?")}page={p}";
                        string pageHtml = await FetchSuicaodexHtmlAsync(pageUrl, CancellationToken.None);
                        List<string> bookLinks = ParseSuicaodexBookLinksFromCategoryHtml(pageHtml);

                        foreach (string bLink in bookLinks)
                        {
                            if (existingLinks.Contains(bLink)) continue;
                            existingLinks.Add(bLink);

                            string bSlug = GetSuicaodexSegments(new Uri(bLink)).LastOrDefault();
                            string bookTitle = HumanizeSlug(bSlug);

                            var item = new GalleryItem
                            {
                                Link = bLink,
                                Name = bookTitle,
                                LinkCount = string.Empty,
                                SourceDomain = SuicaodexSiteFolder,
                                IsChecked = true
                            };

                            _scrapedItems.Add(item);
                            imported++;
                        }

                        lblLinkCount.Text = _scrapedItems.Count.ToString();
                    }
                }
                else if (IsSuicaodexBookUrl(normalized))
                {
                    // Crawl toàn bộ chapter của book từ tất cả các trang
                    lblStatus.Text = "Đang lấy danh sách chapter từ các trang book...";
                    string bookHtml = await FetchSuicaodexHtmlAsync(normalized, CancellationToken.None);
                    string bookTitle = ExtractSuicaodexBookTitle(bookHtml);
                    string bookCover = ExtractSuicaodexBookCover(bookHtml);
                    int maxChapterPages = ParseSuicaodexMaxPageFromHtml(bookHtml);

                    var allChapters = new List<SuicaodexChapterEntry>();
                    allChapters.AddRange(ParseSuicaodexChaptersFromHtml(bookHtml));

                    for (int cp = 2; cp <= maxChapterPages; cp++)
                    {
                        lblStatus.Text = $"Đang lấy chapter trang {cp}/{maxChapterPages}...";
                        string cpUrl = $"{normalized}{(normalized.Contains("?") ? "&" : "?")}page={cp}";
                        try
                        {
                            string cpHtml = await FetchSuicaodexHtmlAsync(cpUrl, CancellationToken.None);
                            allChapters.AddRange(ParseSuicaodexChaptersFromHtml(cpHtml));
                        }
                        catch (Exception ex)
                        {
                            SuicaodexLog($"Lỗi lấy chapter trang {cp}: {ex.Message}");
                        }
                    }

                    // Sắp xếp chapter tăng dần theo số
                    var distinctChapters = allChapters
                        .GroupBy(c => c.Url, StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.First())
                        .OrderBy(c => c.Number)
                        .ToList();

                    foreach (var chap in distinctChapters)
                    {
                        if (existingLinks.Contains(chap.Url)) continue;
                        existingLinks.Add(chap.Url);

                        var item = new GalleryItem
                        {
                            Link = chap.Url,
                            Name = $"{bookTitle} - {chap.Title}",
                            LinkCount = string.Empty,
                            HoverPreviewThumbnailUrl = bookCover,
                            SourceDomain = SuicaodexSiteFolder,
                            IsChecked = true
                        };

                        _scrapedItems.Add(item);
                        imported++;
                    }

                    lblLinkCount.Text = _scrapedItems.Count.ToString();
                }
                else if (IsSuicaodexChapterUrl(normalized))
                {
                    if (!existingLinks.Contains(normalized))
                    {
                        existingLinks.Add(normalized);
                        string chapHtml = await FetchSuicaodexHtmlAsync(normalized, CancellationToken.None);
                        string bookTitle = ExtractSuicaodexBookTitle(chapHtml);
                        string bookCover = ExtractSuicaodexBookCover(chapHtml);

                        var item = new GalleryItem
                        {
                            Link = normalized,
                            Name = !string.IsNullOrWhiteSpace(bookTitle) ? $"{bookTitle} - Chapter" : "Suicaodex Chapter",
                            LinkCount = string.Empty,
                            HoverPreviewThumbnailUrl = bookCover,
                            SourceDomain = SuicaodexSiteFolder,
                            IsChecked = true
                        };

                        _scrapedItems.Add(item);
                        imported++;
                        lblLinkCount.Text = _scrapedItems.Count.ToString();
                    }
                }

                RecalculateDuplicates();
                lblStatus.Text = $"Đã lấy xong: thêm {imported} item(s) từ suicaodex.com.";
            }
            catch (Exception ex)
            {
                SuicaodexLog("Crawl thất bại: " + ex.Message);
                MessageBox.Show("Lỗi lấy link suicaodex.com: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                lblStatus.Text = "Lấy link thất bại.";
            }
            finally
            {
                btnSuicaodexScrape.IsEnabled = true;
                btnSuicaodexCrawlMore.IsEnabled = true;
                progressBar.IsIndeterminate = false;
            }
        }

        public async Task ImportSuicaodexDirectLinksAsync(IReadOnlyList<string> links, bool clearExisting = false, bool showMessageBox = true, CancellationToken? token = null)
        {
            if (links == null || links.Count == 0) return;

            CancellationToken effectiveToken = token ?? _downloadCts?.Token ?? CancellationToken.None;

            if (clearExisting)
            {
                _scrapedItems.Clear();
                lblLinkCount.Text = "0";
            }

            int imported = 0;
            int failed = 0;
            var existingLinks = new HashSet<string>(
                _scrapedItems.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Link)).Select(item => item.Link),
                StringComparer.OrdinalIgnoreCase);

            foreach (string rawLink in links)
            {
                effectiveToken.ThrowIfCancellationRequested();

                try
                {
                    string normalized = NormalizeSuicaodexUrl(rawLink);
                    if (txtSuicaodexTagUrl != null) txtSuicaodexTagUrl.Text = normalized;

                    if (IsSuicaodexCategoryUrl(normalized))
                    {
                        string pageHtml = await FetchSuicaodexHtmlAsync(normalized, effectiveToken);
                        List<string> bLinks = ParseSuicaodexBookLinksFromCategoryHtml(pageHtml);
                        foreach (string bl in bLinks)
                        {
                            if (existingLinks.Contains(bl)) continue;
                            existingLinks.Add(bl);
                            string bSlug = GetSuicaodexSegments(new Uri(bl)).LastOrDefault();
                            _scrapedItems.Add(new GalleryItem
                            {
                                Link = bl,
                                Name = HumanizeSlug(bSlug),
                                SourceDomain = SuicaodexSiteFolder,
                                IsChecked = true
                            });
                            imported++;
                        }
                    }
                    else if (IsSuicaodexBookUrl(normalized))
                    {
                        string bHtml = await FetchSuicaodexHtmlAsync(normalized, effectiveToken);
                        string bTitle = ExtractSuicaodexBookTitle(bHtml);
                        string bCover = ExtractSuicaodexBookCover(bHtml);
                        int maxPages = ParseSuicaodexMaxPageFromHtml(bHtml);

                        var chaps = new List<SuicaodexChapterEntry>();
                        chaps.AddRange(ParseSuicaodexChaptersFromHtml(bHtml));

                        for (int p = 2; p <= maxPages; p++)
                        {
                            try
                            {
                                string cpHtml = await FetchSuicaodexHtmlAsync($"{normalized}?page={p}", effectiveToken);
                                chaps.AddRange(ParseSuicaodexChaptersFromHtml(cpHtml));
                            }
                            catch {}
                        }

                        var distinctChaps = chaps.GroupBy(c => c.Url, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(c => c.Number).ToList();
                        foreach (var ch in distinctChaps)
                        {
                            if (existingLinks.Contains(ch.Url)) continue;
                            existingLinks.Add(ch.Url);
                            _scrapedItems.Add(new GalleryItem
                            {
                                Link = ch.Url,
                                Name = $"{bTitle} - {ch.Title}",
                                HoverPreviewThumbnailUrl = bCover,
                                SourceDomain = SuicaodexSiteFolder,
                                IsChecked = true
                            });
                            imported++;
                        }
                    }
                    else if (IsSuicaodexChapterUrl(normalized))
                    {
                        if (!existingLinks.Contains(normalized))
                        {
                            existingLinks.Add(normalized);
                            string chHtml = await FetchSuicaodexHtmlAsync(normalized, effectiveToken);
                            string bTitle = ExtractSuicaodexBookTitle(chHtml);
                            string bCover = ExtractSuicaodexBookCover(chHtml);
                            _scrapedItems.Add(new GalleryItem
                            {
                                Link = normalized,
                                Name = !string.IsNullOrWhiteSpace(bTitle) ? $"{bTitle} - Chapter" : "Suicaodex Chapter",
                                HoverPreviewThumbnailUrl = bCover,
                                SourceDomain = SuicaodexSiteFolder,
                                IsChecked = true
                            });
                            imported++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    SuicaodexLog($"Lỗi import '{rawLink}': {ex.Message}");
                }
            }

            RecalculateDuplicates();
            lblLinkCount.Text = _scrapedItems.Count.ToString();
            lblStatus.Text = $"Đã import {imported} item(s) suicaodex.com.";
            ShowImportSummaryIfNeeded(showMessageBox, links.Count, imported, failed);
        }

        // =========================================================================
        // DOWNLOAD PIPELINE
        // =========================================================================

        private async Task DownloadSuicaodexGalleryAsync(GalleryItem item, string rootFolder, CancellationToken token, GalleryItem queueItem = null, ChapterFilter chapterFilter = null)
        {
            item.Link = NormalizeSuicaodexUrl(item.Link);

            if (IsSuicaodexChapterUrl(item.Link))
            {
                await DownloadSuicaodexChapterDirectAsync(item, rootFolder, token, queueItem);
                return;
            }

            if (IsSuicaodexBookUrl(item.Link))
            {
                await DownloadSuicaodexBookDirectAsync(item, rootFolder, token, queueItem, chapterFilter);
                return;
            }

            throw new Exception("Link suicaodex.com không hợp lệ. Cần link book hoặc chapter.");
        }

        private async Task DownloadSuicaodexBookDirectAsync(GalleryItem item, string rootFolder, CancellationToken token, GalleryItem queueItem, ChapterFilter chapterFilter)
        {
            string bookUrl = NormalizeSuicaodexUrl(item.Link);
            string bookHtml = await FetchSuicaodexHtmlAsync(bookUrl, token);
            string bookTitle = ExtractSuicaodexBookTitle(bookHtml);
            int maxPages = ParseSuicaodexMaxPageFromHtml(bookHtml);

            var allChaps = new List<SuicaodexChapterEntry>();
            allChaps.AddRange(ParseSuicaodexChaptersFromHtml(bookHtml));

            for (int p = 2; p <= maxPages; p++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    string cpHtml = await FetchSuicaodexHtmlAsync($"{bookUrl}?page={p}", token);
                    allChaps.AddRange(ParseSuicaodexChaptersFromHtml(cpHtml));
                }
                catch (Exception ex)
                {
                    SuicaodexLog($"Lỗi tải chapter trang {p}: {ex.Message}");
                }
            }

            var chapters = allChaps
                .GroupBy(c => c.Url, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.Number)
                .ToList();

            if (chapterFilter != null)
            {
                chapters = chapters.Where(ch => chapterFilter.IsMatch(ch.Number)).ToList();
            }

            if (chapters.Count == 0)
            {
                throw new Exception($"Không tìm thấy chapter nào phù hợp của truyện '{bookTitle}'.");
            }

            if (queueItem != null)
            {
                Dispatcher.Invoke(() =>
                {
                    queueItem.TotalChapters = chapters.Count;
                    queueItem.CompletedChapters = 0;
                });
            }

            int completed = 0;
            foreach (var ch in chapters)
            {
                token.ThrowIfCancellationRequested();
                var chapterItem = new GalleryItem
                {
                    Link = ch.Url,
                    Name = $"{bookTitle} - {ch.Title}",
                    SourceDomain = SuicaodexSiteFolder
                };

                bool chapOk = await DownloadSuicaodexChapterCoreAsync(chapterItem, bookTitle, ch.Title, ch.Url, rootFolder, token, queueItem, isParentQueue: true);
                if (chapOk)
                {
                    completed++;
                }

                if (queueItem != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        queueItem.CompletedChapters = completed;
                    });
                }
            }

            // Hoàn thành toàn bộ sách
            if (queueItem != null)
            {
                Dispatcher.Invoke(() =>
                {
                    queueItem.Status = "Completed";
                    queueItem.CurrentProcess = "Download hoàn tất";
                });
            }
        }

        private async Task DownloadSuicaodexChapterDirectAsync(GalleryItem item, string rootFolder, CancellationToken token, GalleryItem queueItem)
        {
            string chapterUrl = NormalizeSuicaodexUrl(item.Link);
            string chapterHtml = await FetchSuicaodexHtmlAsync(chapterUrl, token);
            string bookTitle = ExtractSuicaodexBookTitle(chapterHtml);

            // Tìm tiêu đề chapter
            string chapterTitle = "Chapter";
            Match mChap = Regex.Match(chapterHtml, @"aria-label=""(?:Đọc\s+)?(?<title>[^""]+)""", RegexOptions.IgnoreCase);
            if (mChap.Success)
            {
                chapterTitle = mChap.Groups["title"].Value.Trim();
            }

            await DownloadSuicaodexChapterCoreAsync(item, bookTitle, chapterTitle, chapterUrl, rootFolder, token, queueItem, isParentQueue: false);

            if (queueItem != null)
            {
                Dispatcher.Invoke(() =>
                {
                    queueItem.Status = "Completed";
                    queueItem.CurrentProcess = "Download hoàn tất";
                });
            }
        }

        private async Task<bool> DownloadSuicaodexChapterCoreAsync(
            GalleryItem item,
            string bookTitle,
            string chapterTitle,
            string chapterUrl,
            string rootFolder,
            CancellationToken token,
            GalleryItem queueItem,
            bool isParentQueue)
        {
            List<string> imageUrls = await ExtractSuicaodexChapterImageUrlsAsync(chapterUrl, token);
            if (imageUrls.Count == 0)
            {
                throw new Exception($"Không tìm thấy ảnh nào trong chapter: {chapterUrl}");
            }

            item.Name = bookTitle;
            string processChapterLabel = CompactSingleLine(chapterTitle);
            string safeBook = GetCanonicalBookFolderName(item, bookTitle, "Unknown Book");
            string aliasSafeBook = GetSafePathName(bookTitle);
            string safeChapter = GetDownloadChapterFolderName(bookTitle, chapterTitle);

            string siteRootFolder = GetSiteDownloadRoot(rootFolder, SuicaodexSiteFolder);
            await NormalizeChapterFolderAliasAsync(siteRootFolder, safeBook, aliasSafeBook, safeChapter, token);

            string unmergedPath = Path.Combine(siteRootFolder, $"{safeBook}-{safeChapter}");
            string mergedPath = Path.Combine(siteRootFolder, safeBook, safeChapter);
            string finalTargetFolder = _isSingleComicFolderType ? mergedPath : unmergedPath;
            string tempFolder = BuildStableTempFolderPath(siteRootFolder, SuicaodexSiteFolder, safeBook, safeChapter, chapterUrl);
            Directory.CreateDirectory(tempFolder);
            RegisterTempFolder(tempFolder);

            try
            {
                if (queueItem != null && !isParentQueue)
                {
                    Dispatcher.Invoke(() =>
                    {
                        queueItem.TotalChapters = imageUrls.Count;
                        queueItem.CompletedChapters = 0;
                    });
                }

                if (queueItem != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        queueItem.DownloadingChapter = processChapterLabel;
                        queueItem.DownloadingPageProgress = $"1/{imageUrls.Count}";
                        queueItem.CurrentProcess = isParentQueue
                            ? $"{processChapterLabel} (trang 1/{imageUrls.Count})"
                            : $"1/{imageUrls.Count} pages";
                    });
                }

                WriteTempProgressLog(tempFolder, item, "Downloading", 0, imageUrls.Count, "0/0 pages", $"Bắt đầu tải {chapterTitle}");

                int maxThreads = GetCurrentConnectionLimit();
                List<string> pageFilenames = DetermineImageFilenames(imageUrls);

                using (var semaphore = new DynamicSemaphore(maxThreads, GetCurrentConnectionLimit))
                {
                    var tasks = new List<Task>();
                    int completedPages = 0;
                    object lockObj = new object();

                    for (int p = 0; p < imageUrls.Count; p++)
                    {
                        int index = p;
                        string imgUrl = imageUrls[index];

                        tasks.Add(Task.Run(async () =>
                        {
                            var pageWatch = System.Diagnostics.Stopwatch.StartNew();
                            while (_isDownloadPaused || (queueItem != null && queueItem.IsPaused))
                            {
                                token.ThrowIfCancellationRequested();
                                if (queueItem != null && queueItem.IsStopped)
                                {
                                    throw new OperationCanceledException();
                                }
                                await Task.Delay(200, token);
                            }

                            token.ThrowIfCancellationRequested();
                            await semaphore.WaitAsync(token);
                            try
                            {
                                string fileName = pageFilenames[index];
                                string localFilePath = Path.Combine(tempFolder, fileName);
                                if (File.Exists(localFilePath) && new FileInfo(localFilePath).Length > 1024)
                                {
                                    lock (lockObj)
                                    {
                                        completedPages++;
                                        string processText = isParentQueue
                                            ? $"{processChapterLabel} (trang {completedPages}/{imageUrls.Count})"
                                            : $"{completedPages}/{imageUrls.Count} pages";
                                        UpdateDownloadRowMetrics(queueItem, completedPages, imageUrls.Count, processText, 0, 0, isParentQueue);
                                    }
                                    return;
                                }

                                if (queueItem != null && queueItem.IsStopped)
                                {
                                    throw new OperationCanceledException();
                                }

                                await DownloadUrlToFileWithRefererAsync(imgUrl, "https://suicaodex.com/", localFilePath, token);

                                pageWatch.Stop();
                                lock (lockObj)
                                {
                                    completedPages++;
                                    long downloadedBytes = File.Exists(localFilePath) ? new FileInfo(localFilePath).Length : 0;
                                    string processText = isParentQueue
                                        ? $"{processChapterLabel} (trang {completedPages}/{imageUrls.Count})"
                                        : $"{completedPages}/{imageUrls.Count} pages";
                                    UpdateDownloadRowMetrics(queueItem, completedPages, imageUrls.Count, processText, downloadedBytes, pageWatch.ElapsedMilliseconds, isParentQueue);
                                    if (queueItem != null)
                                    {
                                        int pageNumber = completedPages;
                                        Dispatcher.BeginInvoke((Action)(() => queueItem.DownloadingPageProgress = $"{pageNumber}/{imageUrls.Count}"));
                                    }
                                }
                            }
                            finally
                            {
                                semaphore.Release();
                            }
                        }, token));
                    }

                    await Task.WhenAll(tasks);
                }

                WriteTempProgressLog(tempFolder, item, "Done", imageUrls.Count, imageUrls.Count, $"{imageUrls.Count}/{imageUrls.Count} pages", "Download completed");
                MoveTempFolderToTarget(tempFolder, finalTargetFolder, SuicaodexSiteFolder);
                bool isValid = ValidateDownloadedFiles(finalTargetFolder, imageUrls.Count, queueItem ?? item, chapterTitle, chapterUrl: chapterUrl);
                UnregisterTempFolder(tempFolder);
                SuicaodexLog($"Tải thành công: {safeBook} - {safeChapter} ({imageUrls.Count} trang)");
                return isValid;
            }
            catch (Exception ex)
            {
                SuicaodexLog($"Lỗi tải chapter '{chapterTitle}': {ex.Message}");
                throw;
            }
        }
    }
}