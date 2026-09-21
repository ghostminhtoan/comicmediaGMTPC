using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace get_link_manga
{
    public partial class AutoSplitLongImagesView : UserControl
    {
        private CancellationTokenSource _cts;
        private Stopwatch _stopwatch;
        private DispatcherTimer _uiTimer;
        private int _totalFiles;
        private int _processedFiles;
        private int _splitCount;
        private int _errorCount;
        private bool _isVietnamese = true;
        private readonly object _logLock = new object();
        private readonly StringBuilder _pendingLogs = new StringBuilder();
        private string _lastProcessedFile = "";

        public AutoSplitLongImagesView()
        {
            InitializeComponent();
            InitializeThreadsInfo();
            Loaded += AutoSplitLongImagesView_Loaded;
        }

        private void InitializeThreadsInfo()
        {
            int maxThreads = Math.Max(1, Environment.ProcessorCount);
            if (lblSplitThreadsMax != null)
            {
                lblSplitThreadsMax.Text = $"(1->{maxThreads})";
                lblSplitThreadsMax.ToolTip = _isVietnamese
                    ? $"Hệ thống có {maxThreads} luồng CPU (Logical Processors). Khuyến nghị chọn từ 1 đến {maxThreads} luồng."
                    : $"System has {maxThreads} CPU threads. Recommended range: 1 to {maxThreads}.";
            }
            if (txtSplitThreads != null && string.IsNullOrWhiteSpace(txtSplitThreads.Text))
            {
                txtSplitThreads.Text = Math.Min(2, maxThreads).ToString();
            }
        }

        private void AutoSplitLongImagesView_Loaded(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mainWindow)
            {
                ApplyLanguage(mainWindow._isVietnameseUi);
            }
        }

        private void BtnBrowseSplitFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new VistaFolderBrowser
            {
                Title = _isVietnamese ? "Chọn thư mục chứa ảnh dài để tự động cắt" : "Select folder containing long images to auto split",
                SelectedPath = txtSplitFolderPath.Text
            };
            var window = Window.GetWindow(this);
            if (window != null && dialog.ShowDialog(new System.Windows.Interop.WindowInteropHelper(window).Handle))
            {
                txtSplitFolderPath.Text = dialog.SelectedPath;
            }
        }

        private void BtnOpenSplitFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = txtSplitFolderPath.Text.Trim();
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                try
                {
                    Process.Start("explorer.exe", folder);
                }
                catch (Exception ex)
                {
                    Log(_isVietnamese ? $"[Lỗi mở thư mục] {ex.Message}" : $"[Error opening folder] {ex.Message}");
                }
            }
            else
            {
                MessageBox.Show(
                    _isVietnamese ? "Thư mục không tồn tại hoặc chưa được chọn!" : "Folder does not exist or has not been selected!",
                    _isVietnamese ? "Thông báo" : "Notice",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void BtnClearSplitLog_Click(object sender, RoutedEventArgs e)
        {
            lock (_logLock)
            {
                _pendingLogs.Clear();
            }
            txtSplitLog.Clear();
        }

        private void BtnStopSplit_Click(object sender, RoutedEventArgs e)
        {
            if (_cts != null && !_cts.IsCancellationRequested)
            {
                _cts.Cancel();
                btnStopSplit.IsEnabled = false;
                Log(_isVietnamese ? "[Đang dừng] Đang gửi yêu cầu dừng tiến trình..." : "[Stopping] Cancellation requested...");
            }
        }

        private async void BtnStartSplit_Click(object sender, RoutedEventArgs e)
        {
            string folder = txtSplitFolderPath.Text.Trim();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                MessageBox.Show(
                    _isVietnamese ? "Vui lòng chọn thư mục hợp lệ!" : "Please select a valid folder!",
                    _isVietnamese ? "Lỗi" : "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            if (!int.TryParse(txtSplitHeight.Text, out int splitHeight) || splitHeight < 100)
            {
                MessageBox.Show(
                    _isVietnamese ? "Chiều cao cắt không hợp lệ (phải >= 100)." : "Invalid split height (must be >= 100).",
                    _isVietnamese ? "Lỗi" : "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            if (!int.TryParse(txtSplitQuality.Text, out int splitQuality) || splitQuality < 10 || splitQuality > 100)
            {
                MessageBox.Show(
                    _isVietnamese ? "Quality không hợp lệ (từ 10 - 100)." : "Invalid quality (must be 10 - 100).",
                    _isVietnamese ? "Lỗi" : "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            int maxThreads = Math.Max(1, Environment.ProcessorCount);
            if (!int.TryParse(txtSplitThreads.Text, out int splitThreads) || splitThreads < 1 || splitThreads > maxThreads)
            {
                MessageBox.Show(
                    _isVietnamese
                        ? $"Số luồng không hợp lệ! Vui lòng chọn từ 1->{maxThreads} thread (Hệ thống của bạn có {maxThreads} thread)."
                        : $"Invalid thread count! Please choose 1->{maxThreads} threads (Your system has {maxThreads} threads).",
                    _isVietnamese ? "Lỗi cấu hình luồng" : "Thread Configuration Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            btnStartSplit.IsEnabled = false;
            btnStopSplit.IsEnabled = true;
            lock (_logLock)
            {
                _pendingLogs.Clear();
            }
            txtSplitLog.Clear();
            pbSplitProgress.Value = 0;
            _splitCount = 0;
            _errorCount = 0;
            _processedFiles = 0;
            _totalFiles = 0;
            _lastProcessedFile = "";
            txtSplitCount.Text = "0 " + (_isVietnamese ? "ảnh" : "images");
            txtSplitErrors.Text = "0";
            txtSplitPercent.Text = "0.0% (0 / 0)";
            txtSplitElapsed.Text = "00:00:00";
            txtSplitRemaining.Text = "--:--:--";
            txtSplitCurrentFile.Text = _isVietnamese ? "Đang chuẩn bị quét thư mục..." : "Preparing to scan folder...";

            _cts = new CancellationTokenSource();
            _stopwatch = Stopwatch.StartNew();

            if (_uiTimer == null)
            {
                _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _uiTimer.Tick += UiTimer_Tick;
            }
            _uiTimer.Start();

            try
            {
                await Task.Run(() => ProcessFolder(folder, splitHeight, splitQuality, splitThreads, _cts.Token));
                if (_cts.IsCancellationRequested)
                {
                    Log(_isVietnamese ? "[Đã hủy] Quá trình cắt ảnh đã dừng theo yêu cầu." : "[Cancelled] Process stopped by user.");
                }
                else
                {
                    Log(_isVietnamese ? "[Hoàn tất] Toàn bộ tác vụ đã kết thúc thành công!" : "[Completed] All tasks finished successfully!");
                }
            }
            catch (OperationCanceledException)
            {
                Log(_isVietnamese ? "[Đã hủy] Quá trình cắt ảnh đã dừng theo yêu cầu." : "[Cancelled] Process stopped by user.");
            }
            catch (Exception ex)
            {
                Log(_isVietnamese ? $"[Lỗi] {ex.Message}" : $"[Error] {ex.Message}");
            }
            finally
            {
                _uiTimer?.Stop();
                _stopwatch?.Stop();
                FlushLogs();
                btnStartSplit.IsEnabled = true;
                btnStopSplit.IsEnabled = false;
                UpdateTimerDisplays();
                UpdateProgressUi();
                txtSplitCurrentFile.Text = _isVietnamese ? "Sẵn sàng." : "Ready.";
            }
        }

        private void UiTimer_Tick(object sender, EventArgs e)
        {
            FlushLogs();
            UpdateTimerDisplays();
            UpdateProgressUi();
        }

        private void UpdateProgressUi()
        {
            if (_totalFiles <= 0) return;
            int processed = _processedFiles;
            double percent = Math.Min(100.0, (double)processed / _totalFiles * 100.0);
            pbSplitProgress.Value = percent;
            string unit = _isVietnamese ? "ảnh" : "images";
            txtSplitPercent.Text = $"{percent:0.0}% ({processed} / {_totalFiles} {unit})";
            txtSplitCount.Text = $"{_splitCount} {unit}";
            txtSplitErrors.Text = _errorCount.ToString();
            if (!string.IsNullOrEmpty(_lastProcessedFile))
            {
                txtSplitCurrentFile.Text = _lastProcessedFile;
            }
        }

        private void UpdateTimerDisplays()
        {
            if (_stopwatch == null) return;
            TimeSpan elapsed = _stopwatch.Elapsed;
            txtSplitElapsed.Text = string.Format("{0:D2}:{1:D2}:{2:D2}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);

            int processed = _processedFiles;
            if (processed == 0)
            {
                txtSplitRemaining.Text = _totalFiles > 0 ? (_isVietnamese ? "Đang tính..." : "Calculating...") : "--:--:--";
            }
            else if (processed >= _totalFiles && _totalFiles > 0)
            {
                txtSplitRemaining.Text = "00:00:00";
            }
            else
            {
                double avgSeconds = elapsed.TotalSeconds / processed;
                double remainingSeconds = avgSeconds * (_totalFiles - processed);
                TimeSpan remaining = TimeSpan.FromSeconds(Math.Max(0, remainingSeconds));
                txtSplitRemaining.Text = string.Format("{0:D2}:{1:D2}:{2:D2}", (int)remaining.TotalHours, remaining.Minutes, remaining.Seconds);
            }
        }

        private void ProcessFolder(string folder, int height, int quality, int threads, CancellationToken token)
        {
            Log(_isVietnamese ? $"Bắt đầu quét thư mục: {folder}..." : $"Scanning directory: {folder}...");

            var extensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
            var files = Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories)
                                 .Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                                 .ToList();

            _totalFiles = files.Count;
            if (_totalFiles == 0)
            {
                Log(_isVietnamese ? "Không tìm thấy ảnh nào trong thư mục này." : "No supported images found in this directory.");
                return;
            }

            int maxThreads = Math.Max(1, Environment.ProcessorCount);
            Log(_isVietnamese
                ? $"Tìm thấy {_totalFiles} ảnh. Bắt đầu kiểm tra và cắt ảnh (> {height}px) với {threads} luồng song song (CPU hỗ trợ 1->{maxThreads} thread)..."
                : $"Found {_totalFiles} images. Checking and splitting long images (> {height}px) with {threads} threads (CPU supports 1->{maxThreads} threads)...");

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = threads,
                CancellationToken = token
            };

            try
            {
                Parallel.ForEach(files, parallelOptions, (file, state) =>
                {
                    if (token.IsCancellationRequested)
                    {
                        state.Stop();
                        return;
                    }

                    Interlocked.Exchange(ref _lastProcessedFile, file);

                    try
                    {
                        bool wasSplit = MainWindow.TrySplitImageFile(file, height, quality);
                        if (wasSplit)
                        {
                            Interlocked.Increment(ref _splitCount);
                            Log($"[Đã cắt] {file}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref _errorCount);
                        Log($"[Lỗi] {file}: {ex.Message}");
                    }

                    Interlocked.Increment(ref _processedFiles);
                });
            }
            catch (OperationCanceledException)
            {
            }

            FlushLogs();

            Log(_isVietnamese
                ? $"Đã kiểm tra xong {_processedFiles}/{_totalFiles} ảnh. Tổng cộng cắt thành công {_splitCount} ảnh dài. Lỗi: {_errorCount}."
                : $"Checked {_processedFiles}/{_totalFiles} images. Successfully split {_splitCount} long images. Errors: {_errorCount}.");
        }

        private void Log(string message)
        {
            lock (_logLock)
            {
                _pendingLogs.AppendLine($"[{DateTime.Now:HH:mm:ss}] {message}");
            }
        }

        private void FlushLogs()
        {
            string toAppend = null;
            lock (_logLock)
            {
                if (_pendingLogs.Length > 0)
                {
                    toAppend = _pendingLogs.ToString();
                    _pendingLogs.Clear();
                }
            }

            if (!string.IsNullOrEmpty(toAppend))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    txtSplitLog.AppendText(toAppend);
                    txtSplitLog.ScrollToEnd();
                });
            }
        }

        internal void ApplyLanguage(bool isVietnamese)
        {
            _isVietnamese = isVietnamese;

            if (txtSplitCardHeader != null)
                txtSplitCardHeader.Text = LanguageHelper.Get("AUTO SPLIT LONG IMAGES IN FOLDER", isVietnamese);

            if (txtSplitCardDesc != null)
                txtSplitCardDesc.Text = LanguageHelper.Get("Scan all images in folder and automatically split long images into smaller slices (e.g. webtoon/long strip manga). Original files are deleted after successful split.", isVietnamese);

            if (lblSplitFolder != null)
                lblSplitFolder.Text = LanguageHelper.Get("Scan folder:", isVietnamese);

            if (btnBrowseSplitFolder != null)
                btnBrowseSplitFolder.Content = LanguageHelper.Get("BROWSE", isVietnamese);

            if (lblSplitHeight != null)
                lblSplitHeight.Text = LanguageHelper.Get("Height:", isVietnamese);

            if (lblSplitQuality != null)
                lblSplitQuality.Text = LanguageHelper.Get("Quality:", isVietnamese);

            if (lblSplitThreads != null)
                lblSplitThreads.Text = LanguageHelper.Get("Threads:", isVietnamese);

            int maxThreads = Math.Max(1, Environment.ProcessorCount);
            if (lblSplitThreadsMax != null)
            {
                lblSplitThreadsMax.Text = $"(1->{maxThreads})";
                lblSplitThreadsMax.ToolTip = isVietnamese
                    ? $"Hệ thống có {maxThreads} luồng CPU (Logical Processors). Khuyến nghị chọn từ 1 đến {maxThreads} luồng."
                    : $"System has {maxThreads} CPU threads. Recommended range: 1 to {maxThreads}.";
            }

            if (btnStartSplit != null)
                btnStartSplit.Content = LanguageHelper.Get("START SCAN & SPLIT IMAGES", isVietnamese);

            if (btnStopSplit != null)
                btnStopSplit.Content = LanguageHelper.Get("STOP", isVietnamese);

            if (btnClearSplitLog != null)
                btnClearSplitLog.Content = LanguageHelper.Get("CLEAR LOG", isVietnamese);

            if (btnOpenSplitFolder != null)
                btnOpenSplitFolder.Content = LanguageHelper.Get("OPEN FOLDER", isVietnamese);

            if (lblProgressTitle != null)
                lblProgressTitle.Text = LanguageHelper.Get("PROGRESS:", isVietnamese);

            if (lblSplitElapsedTitle != null)
                lblSplitElapsedTitle.Text = LanguageHelper.Get("Elapsed time: ", isVietnamese);

            if (lblSplitRemainingTitle != null)
                lblSplitRemainingTitle.Text = LanguageHelper.Get("Remaining time: ", isVietnamese);

            if (lblSplitProcessedTitle != null)
                lblSplitProcessedTitle.Text = LanguageHelper.Get("Split: ", isVietnamese);

            if (lblSplitErrorsTitle != null)
                lblSplitErrorsTitle.Text = LanguageHelper.Get("Errors: ", isVietnamese);

            if (lblSplitCurrentFileTitle != null)
                lblSplitCurrentFileTitle.Text = LanguageHelper.Get("Current: ", isVietnamese);

            if (lblSplitLogHeader != null)
                lblSplitLogHeader.Text = LanguageHelper.Get("DETAILED LOG (FILE PATH & STATUS):", isVietnamese);

            if (txtSplitCount != null)
                txtSplitCount.Text = $"{_splitCount} " + (isVietnamese ? "ảnh" : "images");

            if (txtSplitPercent != null && _totalFiles > 0)
            {
                double percent = (double)_processedFiles / _totalFiles * 100.0;
                string unit = isVietnamese ? "ảnh" : "images";
                txtSplitPercent.Text = $"{percent:0.0}% ({_processedFiles} / {_totalFiles} {unit})";
            }
        }
    }
}


