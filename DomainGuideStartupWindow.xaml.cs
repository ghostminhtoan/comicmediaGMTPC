using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json;

namespace get_link_manga
{
    public class DomainGuideStartupSettings
    {
        public bool DoNotShowAgain { get; set; } = false;
        public bool HasShownPostDismissNotification { get; set; } = false;

        private static readonly string SettingsFilePath = Path.Combine(PortablePaths.PortableDataRoot, "domain_guide_startup.json");

        public static DomainGuideStartupSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                    var settings = JsonConvert.DeserializeObject<DomainGuideStartupSettings>(json);
                    if (settings != null) return settings;
                }
            }
            catch { /* ignore corrupted settings */ }

            return new DomainGuideStartupSettings();
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(PortablePaths.PortableDataRoot))
                {
                    Directory.CreateDirectory(PortablePaths.PortableDataRoot);
                }

                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(SettingsFilePath, json, Encoding.UTF8);
            }
            catch { /* ignore file write errors */ }
        }
    }

    public partial class DomainGuideStartupWindow : Window
    {
        public DomainGuideStartupWindow()
        {
            InitializeComponent();
            LoadTutorialContent();
        }

        private void LoadTutorialContent()
        {
            string viContent = "";
            string enContent = "";

            try
            {
                string tutorialPath = Path.Combine(PortablePaths.AppRoot, "tutorials", "03_domain_connections.md");
                if (File.Exists(tutorialPath))
                {
                    string raw = File.ReadAllText(tutorialPath, Encoding.UTF8);
                    ParseTutorial(raw, out viContent, out enContent);
                }
            }
            catch
            {
                // Fallback nếu không đọc được file
            }

            if (string.IsNullOrWhiteSpace(viContent))
            {
                viContent = GetDefaultVietnameseGuide();
            }
            if (string.IsNullOrWhiteSpace(enContent))
            {
                enContent = GetDefaultEnglishGuide();
            }

            RenderToPanel(pnlVietnameseContent, viContent);
            RenderToPanel(pnlEnglishContent, enContent);
        }

        private void ParseTutorial(string raw, out string viBody, out string enBody)
        {
            viBody = "";
            enBody = "";
            string content = raw;

            // Loại bỏ YAML frontmatter giữa 2 hàng --- nếu có
            if (content.StartsWith("---"))
            {
                int endFm = content.IndexOf("\n---", 3);
                if (endFm < 0) endFm = content.IndexOf("\r\n---", 3);
                if (endFm > 0)
                {
                    content = content.Substring(content.IndexOf('\n', endFm + 3) + 1);
                }
            }

            int viIdx = content.IndexOf("<!-- VI -->", StringComparison.OrdinalIgnoreCase);
            int enIdx = content.IndexOf("<!-- EN -->", StringComparison.OrdinalIgnoreCase);

            if (viIdx >= 0 && enIdx >= 0)
            {
                if (viIdx < enIdx)
                {
                    viBody = content.Substring(viIdx + 11, enIdx - viIdx - 11).Trim();
                    enBody = content.Substring(enIdx + 11).Trim();
                }
                else
                {
                    enBody = content.Substring(enIdx + 11, viIdx - enIdx - 11).Trim();
                    viBody = content.Substring(viIdx + 11).Trim();
                }
            }
            else
            {
                viBody = content.Trim();
                enBody = content.Trim();
            }
        }

        private void RenderToPanel(StackPanel targetPanel, string markdown)
        {
            targetPanel.Children.Clear();
            if (string.IsNullOrWhiteSpace(markdown)) return;

            var lines = markdown.Split('\n');
            var cardBodyLines = new List<string>();
            string currentCardTitle = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');

                if (line.StartsWith("## ") || line.StartsWith("### "))
                {
                    if (currentCardTitle != null)
                    {
                        AddSectionCard(targetPanel, currentCardTitle, string.Join("\n", cardBodyLines).Trim());
                        cardBodyLines.Clear();
                    }
                    else if (cardBodyLines.Count > 0)
                    {
                        AddSectionCard(targetPanel, "", string.Join("\n", cardBodyLines).Trim());
                        cardBodyLines.Clear();
                    }

                    int prefixLen = line.StartsWith("### ") ? 4 : 3;
                    currentCardTitle = line.Substring(prefixLen).Trim();
                }
                else if (line.StartsWith("---"))
                {
                    // Phân cách ghi chú
                    if (currentCardTitle != null)
                    {
                        AddSectionCard(targetPanel, currentCardTitle, string.Join("\n", cardBodyLines).Trim());
                        cardBodyLines.Clear();
                        currentCardTitle = null;
                    }
                }
                else
                {
                    cardBodyLines.Add(line);
                }
            }

            if (currentCardTitle != null)
            {
                AddSectionCard(targetPanel, currentCardTitle, string.Join("\n", cardBodyLines).Trim());
            }
            else if (cardBodyLines.Count > 0)
            {
                AddSectionCard(targetPanel, "", string.Join("\n", cardBodyLines).Trim());
            }
        }

        private void AddSectionCard(StackPanel parent, string title, string body)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x14, 0x22)),
                BorderBrush = (Brush)TryFindResource("CyberpunkBorderBrush") ?? new SolidColorBrush(Color.FromRgb(0x1F, 0x2E, 0x48)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var stack = new StackPanel();

            if (!string.IsNullOrWhiteSpace(title))
            {
                bool isNotes = title.Contains("GHI CHÚ") || title.Contains("NOTES") || title.Contains("⚠️");
                var titleBlock = new TextBlock
                {
                    Text = title,
                    Foreground = isNotes 
                        ? ((Brush)TryFindResource("CyberpunkYellowBrush") ?? Brushes.Gold)
                        : ((Brush)TryFindResource("CyberpunkCyanBrush") ?? Brushes.Cyan),
                    FontWeight = FontWeights.Bold,
                    FontSize = 13.5,
                    Margin = new Thickness(0, 0, 0, 6)
                };
                stack.Children.Add(titleBlock);
            }

            if (!string.IsNullOrWhiteSpace(body))
            {
                var bodyLines = body.Split('\n');
                foreach (var rawLine in bodyLines)
                {
                    string line = rawLine.TrimEnd('\r').Trim();
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    var lineBlock = new TextBlock
                    {
                        Foreground = (Brush)TryFindResource("CyberpunkTextBrush") ?? Brushes.White,
                        FontSize = 12.0,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 18,
                        Margin = new Thickness(0, 2, 0, 2)
                    };

                    // Format bullet hoặc bold
                    if (line.StartsWith("•") || line.StartsWith("-") || line.StartsWith("*"))
                    {
                        lineBlock.Margin = new Thickness(6, 2, 0, 2);
                        lineBlock.Text = line;
                    }
                    else
                    {
                        lineBlock.Text = line;
                    }

                    stack.Children.Add(lineBlock);
                }
            }

            card.Child = stack;
            parent.Children.Add(card);
        }

        private bool _settingsSaved = false;

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveStartupSettings();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void SaveStartupSettings()
        {
            if (_settingsSaved) return;
            _settingsSaved = true;

            var settings = DomainGuideStartupSettings.Load();
            bool doNotShow = chkDoNotShowAgain.IsChecked == true;
            settings.DoNotShowAgain = doNotShow;

            if (doNotShow)
            {
                // Đánh dấu đã hiển thị thông báo
                settings.HasShownPostDismissNotification = true;
                settings.Save();

                // Hiển thị ngay lập tức thông báo hướng dẫn theo yêu cầu người dùng
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Normal, new Action(() =>
                {
                    try
                    {
                        MainWindow main = Owner as MainWindow ?? Application.Current.MainWindow as MainWindow;
                        string msg = (main != null && !main._isVietnameseUi)
                            ? "To view this guide later, navigate to Tutorial -> Domain Connections & Concurrency."
                            : "Nếu muốn xem hướng dẫn thì vào Hướng dẫn -> Kết nối & Luồng tải domain.";
                        string title = (main != null && !main._isVietnameseUi)
                            ? "Domain Guide & Settings"
                            : "Hướng dẫn & Cấu hình Domain";

                        if (main != null)
                        {
                            main.ShowInfo(msg, title);
                        }
                        else
                        {
                            MessageBox.Show(msg, title, MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                    catch { }
                }));
            }
            else
            {
                settings.HasShownPostDismissNotification = false;
                settings.Save();
            }
        }

        private string GetDefaultVietnameseGuide()
        {
            return @"## 🚀 CẤU HÌNH KẾT NỐI (CONNECTION) & TẢI NHIỀU TRUYỆN (MULTI-BOOK) THEO DOMAIN
Để tối ưu hóa tốc độ tải và tránh bị máy chủ website giới hạn IP/Block tạm thời (429 Too Many Requests, Cloudflare 403/503), ứng dụng đề xuất cấu hình Connection (kết nối trang/chương) và Multi Download (số truyện tải cùng lúc) chuẩn xác cho từng domain:

### 📖 1. Manga
• truyenqq (truyenqqko.com): 2 kết nối, 4 truyện
• nettruyenviet10.com: 2 kết nối, 2 truyện
• nettruyen.tech: 2 kết nối, 2 truyện
• thuviensach.vn (dilib.vn): 2 kết nối, 4 truyện
• loppytoonn.com: 4 kết nối, 4 truyện
• mangadex.org: 2 kết nối, 2 truyện

### 🔞 2. Hentai
• hentaivn (vi-hentai.pro): 2 kết nối, 2 truyện
• damconuong.shop: 2 kết nối, 2 truyện
• sayhentai (sayhentai.cx / truyengg): 2 kết nối, 2 truyện
• hentaiforce (hentaiforce.net): 4 kết nối, 4 truyện
• hitomi.la: 1 kết nối, 1 truyện
• hentai2read (hentai2read.com): 2 kết nối, 4 truyện
• hentaiera (hentaiera.com): 2 kết nối, 2 truyện
• daomeoden (daomeoden.net): 4 kết nối, 2 truyện
• e-hentai (e-hentai.org / exhentai.org): 2 kết nối, 2 truyện

### 📚 3. Novel
• hako (ln.hako.vn / docln.net): 1 kết nối, 2 truyện

### ⚠️ GHI CHÚ
• CONNECTION (Kết nối): Điều chỉnh số trang/chương tải song song trong cùng 1 cuốn truyện.
• DOWNLOAD MULTIPLE BOOK (Tải nhiều truyện): Điều chỉnh số lượng truyện được tải song song cùng lúc trong hàng chờ.";
        }

        private string GetDefaultEnglishGuide()
        {
            return @"## 🚀 RECOMMENDED CONNECTIONS & MULTI-BOOK CONCURRENCY BY DOMAIN
To optimize download speed and avoid server rate-limits (HTTP 429 / Cloudflare 403/503 blocks), please configure Connections (page threads per book) and Multi-Book concurrency according to each domain:

### 📖 1. Manga
• truyenqq (truyenqqko.com): 2 connections, 4 books
• nettruyenviet10.com: 2 connections, 2 books
• nettruyen.tech: 2 connections, 2 books
• thuviensach.vn (dilib.vn): 2 connections, 4 books
• loppytoonn.com: 4 connections, 4 books
• mangadex.org: 2 connections, 2 books

### 🔞 2. Hentai
• hentaivn (vi-hentai.pro): 2 connections, 2 books
• damconuong.shop: 2 connections, 2 books
• sayhentai (sayhentai.cx / truyengg): 2 connections, 2 books
• hentaiforce (hentaiforce.net): 4 connections, 4 books
• hitomi.la: 2 connections, 1 book
• hentai2read (hentai2read.com): 2 connections, 4 books
• hentaiera (hentaiera.com): 2 connections, 2 books
• daomeoden (daomeoden.net): 4 connections, 2 books
• e-hentai (e-hentai.org / exhentai.org): 2 connections, 2 books

### 📚 3. Novel
• hako (ln.hako.vn / docln.net): 1 connection, 2 books

### ⚠️ NOTES
• CONNECTION: Adjusts parallel page/chapter download threads within a single book.
• DOWNLOAD MULTIPLE BOOK: Adjusts how many books download simultaneously in queue.";
        }
    }
}
