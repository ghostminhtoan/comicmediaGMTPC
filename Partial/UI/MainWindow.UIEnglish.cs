using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace get_link_manga
{
    public partial class MainWindow : Window
    {
        internal bool _isVietnameseUi;

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            LanguageHelper.Initialize();
            PlaySoundResource("Startup.wav");
            InitializePostDownloadUI();
            _ = HandlePendingFirstRunCleanupAsync();
            ApplyCurrentUiLanguage();
            UpdateTruyenqqSpecificActions();
            PromptExtractPortableArchiveOnStartup();
        }

        private async System.Threading.Tasks.Task HandlePendingFirstRunCleanupAsync()
        {
            string[] args = Environment.GetCommandLineArgs();
            string cleanupSourceDir = null;
            string preserveDir = null;
            string cleanupExePath = null;
            string migrateNewExePath = null;
            string migrateFinalExePath = null;
            bool migrateFinish = false;
            int killPid = -1;

            foreach (string arg in args.Skip(1))
            {
                if (arg.StartsWith("--cleanup-source=", StringComparison.OrdinalIgnoreCase))
                {
                    cleanupSourceDir = UnquoteCliValue(arg.Substring("--cleanup-source=".Length));
                }
                else if (arg.StartsWith("--preserve-dir=", StringComparison.OrdinalIgnoreCase))
                {
                    preserveDir = UnquoteCliValue(arg.Substring("--preserve-dir=".Length));
                }
                else if (arg.StartsWith("--kill-pid=", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(arg.Substring("--kill-pid=".Length), out killPid);
                }
                else if (arg.StartsWith("--cleanup-exe=", StringComparison.OrdinalIgnoreCase))
                {
                    cleanupExePath = UnquoteCliValue(arg.Substring("--cleanup-exe=".Length));
                }
                else if (string.Equals(arg, "--migrate-finish", StringComparison.OrdinalIgnoreCase))
                {
                    migrateFinish = true;
                }
                else if (arg.StartsWith("--migrate-new-exe=", StringComparison.OrdinalIgnoreCase))
                {
                    migrateNewExePath = UnquoteCliValue(arg.Substring("--migrate-new-exe=".Length));
                }
                else if (arg.StartsWith("--migrate-final-exe=", StringComparison.OrdinalIgnoreCase))
                {
                    migrateFinalExePath = UnquoteCliValue(arg.Substring("--migrate-final-exe=".Length));
                }
            }

            if (migrateFinish)
            {
                await System.Threading.Tasks.Task.Delay(1200);

                if (killPid > 0)
                {
                    TryKillProcessById(killPid);
                }

                TryDeleteFileWithRetry(cleanupExePath, 8, 250);
                DeleteDirectoryEntriesExcept(cleanupSourceDir, preserveDir);
                ScheduleRenameAndRelaunch(migrateNewExePath, migrateFinalExePath, cleanupExePath, killPid);
                System.Windows.Application.Current.Shutdown();
                System.Environment.Exit(0);
                return;
            }

            if (string.IsNullOrWhiteSpace(cleanupSourceDir) || string.IsNullOrWhiteSpace(preserveDir))
            {
                return;
            }

            await System.Threading.Tasks.Task.Delay(1200);

            if (killPid > 0)
            {
                TryKillProcessById(killPid);
            }

            TryDeleteFileWithRetry(cleanupExePath, 8, 250);
            if (!string.IsNullOrWhiteSpace(cleanupExePath) && File.Exists(cleanupExePath))
            {
                ScheduleDeleteFile(cleanupExePath, 4);
            }
            DeleteDirectoryEntriesExcept(cleanupSourceDir, preserveDir);
        }

        private static string UnquoteCliValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().Trim('"');
        }

        private static void TryKillProcessById(int pid)
        {
            try
            {
                var process = Process.GetProcessById(pid);
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            catch
            {
            }
        }

        private static void DeleteDirectoryEntriesExcept(string sourceDir, string preserveDir)
        {
            try
            {
                string sourceFull = Path.GetFullPath(sourceDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string preserveFull = Path.GetFullPath(preserveDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                if (!Directory.Exists(sourceFull) || !Directory.Exists(preserveFull))
                {
                    return;
                }

                foreach (string entry in Directory.EnumerateFileSystemEntries(sourceFull))
                {
                    string entryFull = Path.GetFullPath(entry).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(entryFull, preserveFull, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    DeletePathRecursively(entryFull);
                }
            }
            catch
            {
            }
        }

        private static void DeletePathRecursively(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            try
            {
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                    return;
                }

                if (Directory.Exists(path))
                {
                    foreach (string child in Directory.GetFileSystemEntries(path))
                    {
                        DeletePathRecursively(child);
                    }

                    Directory.Delete(path, false);
                }
            }
            catch
            {
            }
        }

        private static void TryDeleteFileWithRetry(string path, int attempts, int delayMs)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            for (int i = 0; i < Math.Max(1, attempts); i++)
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        return;
                    }

                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                    return;
                }
                catch
                {
                    if (i + 1 >= attempts)
                    {
                        return;
                    }

                    System.Threading.Thread.Sleep(Math.Max(1, delayMs));
                }
            }
        }

        private static void ScheduleDeleteFile(string path, int delaySeconds)
        {
            try
            {
                string safePath = path.Replace("\"", "\\\"");
                string args = $"/c timeout /t {Math.Max(1, delaySeconds)} /nobreak >nul & del /f /q \"{safePath}\"";
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = args,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch
            {
            }
        }

        private static void ScheduleRenameAndRelaunch(string newExePath, string finalExePath, string cleanupExePath, int waitPid)
        {
            if (string.IsNullOrWhiteSpace(newExePath) || string.IsNullOrWhiteSpace(finalExePath) || waitPid <= 0)
            {
                return;
            }

            try
            {
                string newDir = Path.GetDirectoryName(newExePath) ?? string.Empty;
                string newName = Path.GetFileName(newExePath);
                string finalName = Path.GetFileName(finalExePath);
                string safeCleanup = string.IsNullOrWhiteSpace(cleanupExePath) ? string.Empty : cleanupExePath.Replace("\"", "\\\"");
                string safeDir = newDir.Replace("\"", "\\\"");
                string safeNewName = newName.Replace("\"", "\\\"");
                string safeFinalName = finalName.Replace("\"", "\\\"");
                string safeFinalPath = finalExePath.Replace("\"", "\\\"");
                string args =
                    $"/c taskkill /pid {waitPid} /f >nul 2>nul & " +
                    $"timeout /t 2 /nobreak >nul & " +
                    (string.IsNullOrWhiteSpace(safeCleanup) ? string.Empty : $"del /f /q \"{safeCleanup}\" >nul 2>nul & ") +
                    $"pushd \"{safeDir}\" & " +
                    $"ren \"{safeNewName}\" \"{safeFinalName}\" & " +
                    $"start \"\" \"{safeFinalPath}\"";

                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = args,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch
            {
            }
        }

        private void CheckFirstTimeRunMigration()
        {
            string currentExePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            string currentExeDir = System.IO.Path.GetDirectoryName(currentExePath) ?? string.Empty;

            // Avoid prompting if the current directory is already named "Comic-GMTPC"
            if (currentExeDir.TrimEnd('\\', '/').EndsWith("Comic-GMTPC", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string targetDir = System.IO.Path.Combine(currentExeDir, "Comic-GMTPC");

            string pathRuntimes = System.IO.Path.Combine(currentExeDir, "runtimes");
            string pathPortable = System.IO.Path.Combine(currentExeDir, ".portable");
            string pathRoot = System.IO.Path.Combine(currentExeDir, "root");
            string pathAutosave = System.IO.Path.Combine(currentExeDir, "gallery-list-autosave.md");
            string pathAutosaveTypo = System.IO.Path.Combine(currentExeDir, "gallery-list-aut1osave.md");

            bool hasRuntimes = System.IO.Directory.Exists(pathRuntimes);
            bool hasPortable = System.IO.Directory.Exists(pathPortable);
            bool hasRoot = System.IO.Directory.Exists(pathRoot);
            bool hasAutosave = System.IO.File.Exists(pathAutosave) || System.IO.File.Exists(pathAutosaveTypo);

            if (!hasRuntimes || !hasPortable || !hasRoot || !hasAutosave)
            {
                string message = 
                    "Is this your first time running the tool?\n" +
                    "Đây có phải lần đầu bạn chạy tool?\n\n" +
                    "If Yes, the tool will create the target folder, copy the project, and relaunch from there.\n" +
                    "Nếu Yes, tool sẽ tự tạo thư mục, copy project và khởi động lại từ đó.";
                string title = "First Run / Chạy lần đầu";

                var result = MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        System.IO.Directory.CreateDirectory(targetDir);
                        
                        string sourceDir = AppDomain.CurrentDomain.BaseDirectory;
                        MoveOrCopyDirectoryContents(sourceDir, targetDir, currentExePath);

                        string exeName = System.IO.Path.GetFileName(currentExePath);
                        string exeBaseName = System.IO.Path.GetFileNameWithoutExtension(exeName);
                        string exeExt = System.IO.Path.GetExtension(exeName);
                        string newExeName = $"{exeBaseName}-new{exeExt}";
                        string newExePath = System.IO.Path.Combine(targetDir, newExeName);
                        string finalExePath = System.IO.Path.Combine(targetDir, exeName);
                        string copiedExePath = System.IO.Path.Combine(targetDir, exeName);

                        if (System.IO.File.Exists(newExePath))
                        {
                            try { System.IO.File.Delete(newExePath); } catch { }
                        }

                        if (System.IO.File.Exists(copiedExePath))
                        {
                            try { System.IO.File.Move(copiedExePath, newExePath); } catch { }
                        }

                        if (System.IO.File.Exists(newExePath))
                        {
                            // Create shortcut on the Desktop pointing to newExePath
                            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                            string shortcutPath = System.IO.Path.Combine(desktopPath, "Comic-GMTPC.lnk");
                            CreateShortcut(shortcutPath, newExePath);

                            // Open the new directory in Windows Explorer
                            System.Diagnostics.Process.Start("explorer.exe", $"\"{targetDir}\"");

                            // Relaunch the new exe
                            string launchArgs = $"--migrate-finish --cleanup-source=\"{sourceDir}\" --preserve-dir=\"{targetDir}\" --cleanup-exe=\"{currentExePath}\" --migrate-new-exe=\"{newExePath}\" --migrate-final-exe=\"{finalExePath}\" --kill-pid={Process.GetCurrentProcess().Id}";
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = newExePath,
                                Arguments = launchArgs,
                                UseShellExecute = true
                            });

                            System.Windows.Application.Current.Shutdown();
                            System.Environment.Exit(0);
                        }
                        else
                        {
                            MessageBox.Show(
                                "Could not find relaunch executable.\nKhông tìm thấy file khởi chạy mới.",
                                "Error / Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(
                            $"Migration failed / Lỗi di chuyển: {ex.Message}",
                            "Error / Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private static void MoveOrCopyDirectoryContents(string sourceDir, string destinationDir, string currentExePath)
        {
            System.IO.Directory.CreateDirectory(destinationDir);

            foreach (string file in System.IO.Directory.GetFiles(sourceDir))
            {
                string destFile = System.IO.Path.Combine(destinationDir, System.IO.Path.GetFileName(file));
                if (string.Equals(file, currentExePath, StringComparison.OrdinalIgnoreCase))
                {
                    System.IO.File.Copy(file, destFile, true);
                }
                else
                {
                    try
                    {
                        if (System.IO.File.Exists(destFile))
                        {
                            System.IO.File.Delete(destFile);
                        }
                        System.IO.File.Move(file, destFile);
                    }
                    catch
                    {
                        try { System.IO.File.Copy(file, destFile, true); System.IO.File.Delete(file); } catch {}
                    }
                }
            }

            foreach (string subDir in System.IO.Directory.GetDirectories(sourceDir))
            {
                if (string.Equals(subDir.TrimEnd('\\', '/'), destinationDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string destSubDir = System.IO.Path.Combine(destinationDir, System.IO.Path.GetFileName(subDir));
                try
                {
                    if (System.IO.Directory.Exists(destSubDir))
                    {
                        System.IO.Directory.Delete(destSubDir, true);
                    }
                    System.IO.Directory.Move(subDir, destSubDir);
                }
                catch
                {
                    CopyDirectoryRecursively(subDir, destSubDir);
                    try { System.IO.Directory.Delete(subDir, true); } catch {}
                }
            }
        }

        private static void CopyDirectoryRecursively(string sourceDir, string destinationDir)
        {
            System.IO.Directory.CreateDirectory(destinationDir);

            foreach (string file in System.IO.Directory.GetFiles(sourceDir))
            {
                string destFile = System.IO.Path.Combine(destinationDir, System.IO.Path.GetFileName(file));
                System.IO.File.Copy(file, destFile, true);
            }

            foreach (string subDir in System.IO.Directory.GetDirectories(sourceDir))
            {
                if (string.Equals(subDir.TrimEnd('\\'), destinationDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string destSubDir = System.IO.Path.Combine(destinationDir, System.IO.Path.GetFileName(subDir));
                CopyDirectoryRecursively(subDir, destSubDir);
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetExePath)
        {
            try
            {
                string powershellCmd = $"-NoProfile -Command \"$s = (New-Object -ComObject WScript.Shell).CreateShortcut('{shortcutPath}'); $s.TargetPath = '{targetExePath}'; $s.Save()\"";
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = powershellCmd,
                    CreateNoWindow = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                })?.WaitForExit();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Failed to create shortcut: " + ex.Message);
            }
        }

        private void PromptExtractPortableArchiveOnStartup()
        {
            if (_startupArchivePromptShown)
            {
                return;
            }

            _startupArchivePromptShown = true;

            string archivePath = GetAvailablePortableArchivePath();
            if (!System.IO.File.Exists(archivePath))
            {
                return;
            }

            string fileName = System.IO.Path.GetFileName(archivePath);
            string message =
                $"Found archive file {fileName}.\n" +
                $"Tìm thấy file nén {fileName}.\n\n" +
                "Do you want to extract it now?\n" +
                "Bạn có muốn giải nén ngay bây giờ không?";

            string title = "Extract archive / Giải nén file nén";

            if (MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                BtnExtractBooks_Click(this, new RoutedEventArgs());
            }
        }

        private void TglLanguage_Checked(object sender, RoutedEventArgs e)
        {
            if (e.Source != sender) return;
            if (!IsLoaded) return;
            if (_isVietnameseUi) return;
            _isVietnameseUi = true;
            ApplyCurrentUiLanguage();
        }

        private void TglLanguage_Unchecked(object sender, RoutedEventArgs e)
        {
            if (e.Source != sender) return;
            if (!IsLoaded) return;
            if (!_isVietnameseUi) return;
            _isVietnameseUi = false;
            ApplyCurrentUiLanguage();
        }

        private void TabManga_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.Source != sender) return;
            if (!IsLoaded) return;
            if (ReferenceEquals(sender, tabLightNovel) ||
                (ReferenceEquals(sender, tabDownloadRoot) && IsNovelDownloadTabSelected()))
            {
                EnsureLightNovelDeskInitialized();
            }

            UpdateTruyenqqSpecificActions();
            BuildGlobalDownloadToolbar();
            HandleDownloadMissingChapterTabSelection();
            ApplyUiTextMappings(_isVietnameseUi);
        }

        private void ApplyCurrentUiLanguage()
        {
            LanguageHelper.IsVietnameseUi = _isVietnameseUi;
            Application.Current.Properties["IsVietnameseUi"] = _isVietnameseUi;

            if (_isVietnameseUi)
            {
                ApplyVietnameseUiText();
            }
            else
            {
                ApplyEnglishUiText();
            }

            UpdateTruyenqqSpecificActions();
            _bookmarkHistoryWindowInstance?.ApplyLanguage(_isVietnameseUi);
            RefreshVisibleGalleryLanguage();
            UpdateFoldButtonUi();
            UpdateWorkspaceShellLanguage();
            UpdatePasswordManagerLanguage();
            UpdateSourceSearchLanguage();
            UpdateThemeText();
            UpdateLanguageToggleVisual();
            UpdateDownloadMissingChapterLanguage();
            UpdateLightNovelFloatingControlState();
        }

        private void UpdateLanguageToggleVisual()
        {
            Brush activeBrush = TryFindResource("CyberpunkCyanBrush") as Brush ?? Brushes.Cyan;
            Brush inactiveBrush = TryFindResource("CyberpunkMutedTextBrush") as Brush ?? Brushes.Gray;

            if (tglLanguage != null && tglLanguage.IsChecked != _isVietnameseUi)
            {
                tglLanguage.IsChecked = _isVietnameseUi;
            }

            if (txtLanguageLabel != null)
            {
                txtLanguageLabel.Text = "ENG";
                txtLanguageLabel.Foreground = _isVietnameseUi ? inactiveBrush : activeBrush;
            }

            if (txtLanguageTarget != null)
            {
                txtLanguageTarget.Text = "VI";
                txtLanguageTarget.Foreground = _isVietnameseUi ? activeBrush : inactiveBrush;
            }
        }

        private void RefreshVisibleGalleryLanguage()
        {
            foreach (GalleryItem item in _scrapedItems)
            {
                item?.RefreshDisplayText();
            }
        }

        private void ApplyResultsGridHeaderLanguage(
            string galleryDetailsText,
            string statusText,
            string processText,
            string viewText)
        {
            SetResultsColumnHeaderText(colGalleryDetails, galleryDetailsText);
            SetResultsColumnHeaderText(colStatus, statusText);
            SetResultsColumnHeaderText(colProcess, processText);


        }

        private void SetResultsColumnHeaderText(System.Windows.Controls.DataGridColumn column, string text)
        {
            if (column == null)
            {
                return;
            }

            if (column.Header is TextBlock textBlock)
            {
                textBlock.Text = text;
                return;
            }

            if (column.Header is DependencyObject dependencyObject)
            {
                TextBlock nestedTextBlock = FindHeaderTextBlock(dependencyObject);
                if (nestedTextBlock != null)
                {
                    nestedTextBlock.Text = text;
                    return;
                }
            }

            column.Header = text;
        }

        private TextBlock FindHeaderTextBlock(DependencyObject root)
        {
            if (root == null)
            {
                return null;
            }

            if (root is TextBlock textBlock)
            {
                return textBlock;
            }

            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dependencyChild)
                {
                    TextBlock nested = FindHeaderTextBlock(dependencyChild);
                    if (nested != null)
                    {
                        return nested;
                    }
                }
            }

            return null;
        }

        private void UpdateTruyenqqSpecificActions()
        {
            if (btnSortByLatestChapter == null)
            {
                return;
            }

            bool isVisible =
                tabMangaSourceRootItem != null && tabMangaSourceRootItem.IsSelected &&
                tabTruyenqqItem != null && tabTruyenqqItem.IsSelected;

            btnSortByLatestChapter.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateLatestChapterButtonLabel()
        {
            if (btnSortByLatestChapter == null)
            {
                return;
            }

            string suffix = _lastLatestChapterSortDescending == true
                ? " ↓"
                : _lastLatestChapterSortDescending == false
                    ? " ↑"
                    : " ⇅";

            string baseText = LanguageHelper.Get("LATEST CHAPTER", _isVietnameseUi);
            btnSortByLatestChapter.Content = $"{baseText}{suffix}";
        }

        private void ApplyEnglishUiText()
        {
            ApplyUiLanguageCore(false);
        }

        private void ApplyUiLanguageCore(bool isVietnamese)
        {
            Title = isVietnamese
                ? LanguageHelper.Get("AppTitle_VI", "Comic Downloader GMTPC WPF v1.0 - Tiếng Việt", isVietnamese)
                : LanguageHelper.Get("AppTitle_EN", "Comic Downloader GMTPC WPF v1.0 - English", isVietnamese);

            if (txtHeaderTitle != null) txtHeaderTitle.Text = string.Empty;
            if (txtHeaderSubtitle != null) txtHeaderSubtitle.Text = string.Empty;
            if (txtHeaderStepPrimary != null) txtHeaderStepPrimary.Text = LanguageHelper.Get("STEP 1", isVietnamese);
            if (txtHeaderStepPrimaryTitle != null) txtHeaderStepPrimaryTitle.Text = LanguageHelper.Get("Source", isVietnamese);
            if (txtHeaderStepSecondary != null) txtHeaderStepSecondary.Text = LanguageHelper.Get("STEP 2", isVietnamese);
            if (txtHeaderStepSecondaryTitle != null) txtHeaderStepSecondaryTitle.Text = LanguageHelper.Get("DOWNLOAD", isVietnamese);
            if (txtLanguageLabel != null) txtLanguageLabel.Text = "ENG";
            if (txtLanguageTarget != null) txtLanguageTarget.Text = "VI";
            if (txtTotalBooksLabel != null) txtTotalBooksLabel.Text = LanguageHelper.Get("Total books: ", isVietnamese);
            if (txtSearchBooksLabel != null) txtSearchBooksLabel.Text = LanguageHelper.Get("Search results: ", isVietnamese);
            if (txtBooksCompleteLabel != null) txtBooksCompleteLabel.Text = LanguageHelper.Get("Books complete: ", isVietnamese);
            if (txtErrorBooksLabel != null) txtErrorBooksLabel.Text = LanguageHelper.Get("Error books: ", isVietnamese);
            if (txtResultsHeader != null) txtResultsHeader.Text = LanguageHelper.Get("EXTRACTED GALLERY LINKS", isVietnamese);

            if (btnShutdownMenu != null) btnShutdownMenu.ToolTip = LanguageHelper.Get("Finish options", isVietnamese);
            if (txtShutdownPopupHeader != null) txtShutdownPopupHeader.Text = LanguageHelper.Get("FINISH OPTIONS", isVietnamese);
            if (chkShutdownAfterCompleted != null) chkShutdownAfterCompleted.Content = LanguageHelper.Get("shutdown after completed", isVietnamese);
            if (lblPostDownloadCommand != null) lblPostDownloadCommand.Text = LanguageHelper.Get("RUN COMMAND (Win+R style):", isVietnamese);
            if (lblPostDownloadShortcut != null) lblPostDownloadShortcut.Text = LanguageHelper.Get("RUN SHORTCUT:", isVietnamese);
            if (btnApplyShortcut != null) btnApplyShortcut.Content = LanguageHelper.Get("APPLY", isVietnamese);
            if (btnClearShortcut != null) btnClearShortcut.Content = LanguageHelper.Get("CLEAR", isVietnamese);

            if (txtShutdownCountdownLabel != null) txtShutdownCountdownLabel.Text = LanguageHelper.Get("shutdown in day:hour:minute:second", isVietnamese);
            if (txtShutdownDaysLabel != null) txtShutdownDaysLabel.Text = LanguageHelper.Get("DAY", isVietnamese);
            if (txtShutdownHoursLabel != null) txtShutdownHoursLabel.Text = LanguageHelper.Get("HOUR", isVietnamese);
            if (txtShutdownMinutesLabel != null) txtShutdownMinutesLabel.Text = LanguageHelper.Get("MIN", isVietnamese);
            if (txtShutdownSecondsLabel != null) txtShutdownSecondsLabel.Text = LanguageHelper.Get("SEC", isVietnamese);
            if (txtShutdownPopupHint != null) txtShutdownPopupHint.Text = LanguageHelper.Get("0:1:30:0 = 1 hour 30 minutes. Schedule uses Windows shutdown command.", isVietnamese);
            if (btnScheduleShutdownTimer != null) btnScheduleShutdownTimer.Content = LanguageHelper.Get("SCHEDULE", isVietnamese);
            if (btnCancelShutdownTimer != null) btnCancelShutdownTimer.Content = LanguageHelper.Get("CANCEL", isVietnamese);
            if (btnCloseShutdownPopup != null) btnCloseShutdownPopup.Content = LanguageHelper.Get("CLOSE", isVietnamese);

            ApplyUiTextMappings(isVietnamese);
            ApplyRenameTabLanguage(isVietnamese);
            ApplyResultsGridHeaderLanguage(
                LanguageHelper.Get("GALLERY DETAILS", isVietnamese),
                LanguageHelper.Get("STATUS", isVietnamese),
                LanguageHelper.Get("PROCESS", isVietnamese),
                LanguageHelper.Get("VIEW", isVietnamese));
            if (txtAutoZipCbzLabel != null) txtAutoZipCbzLabel.Text = LanguageHelper.Get("AUTO ZIP CBZ", isVietnamese);

            if (btnSaveList != null) btnSaveList.Content = LanguageHelper.Get("Save default", isVietnamese);
            if (btnLoadList != null) btnLoadList.Content = LanguageHelper.Get("Open default", isVietnamese);
            if (btnNewList != null) btnNewList.Content = LanguageHelper.Get("New list", isVietnamese);
            if (btnSaveCustomList != null) btnSaveCustomList.Content = LanguageHelper.Get("Save as", isVietnamese);
            if (btnLoadCustomList != null) btnLoadCustomList.Content = LanguageHelper.Get("Open file", isVietnamese);
            if (btnWebpCodec != null) btnWebpCodec.Content = LanguageHelper.Get("WebP Codec", isVietnamese);
            if (btnToolbarSortByName != null) btnToolbarSortByName.Content = LanguageHelper.Get("Sort by name", isVietnamese);
            if (btnPopupPreviewToggle != null) btnPopupPreviewToggle.ToolTip = LanguageHelper.Get("POPUP PREVIEW", isVietnamese);
            if (chkCompactRows != null) chkCompactRows.ToolTip = LanguageHelper.Get("COMPACT ROW", isVietnamese);
            if (tglAutoScrollDownloading != null) tglAutoScrollDownloading.ToolTip = LanguageHelper.Get("AUTO SCROLL TO DOWNLOADING", isVietnamese);
            if (lblAutoScrollDownloading != null) lblAutoScrollDownloading.ToolTip = LanguageHelper.Get("AUTO SCROLL TO DOWNLOADING", isVietnamese);
            if (tglClearCookieAndRetry != null) tglClearCookieAndRetry.ToolTip = LanguageHelper.Get("AUTO DOWNLOAD", isVietnamese);
            if (lblClearCookieAndRetry != null) lblClearCookieAndRetry.Text = LanguageHelper.Get("AUTO DOWNLOAD", isVietnamese);
            if (chkHideSettings != null) chkHideSettings.ToolTip = LanguageHelper.Get("HIDE SETTINGS", isVietnamese);
            if (btnShowNewWindow != null) btnShowNewWindow.ToolTip = LanguageHelper.Get("SHOW ON NEW WINDOW", isVietnamese);
            if (lblShowNewWindow != null) lblShowNewWindow.ToolTip = LanguageHelper.Get("SHOW ON NEW WINDOW", isVietnamese);
            if (btnSubPopupPreviewToggle != null) btnSubPopupPreviewToggle.ToolTip = LanguageHelper.Get("POPUP PREVIEW", isVietnamese);
            if (chkSubCompactRows != null) chkSubCompactRows.ToolTip = LanguageHelper.Get("COMPACT ROW", isVietnamese);
            if (chkSubHideSettings != null) chkSubHideSettings.ToolTip = LanguageHelper.Get("HIDE SETTINGS", isVietnamese);
            if (btnSubShowNewWindow != null) btnSubShowNewWindow.ToolTip = LanguageHelper.Get("SHOW ON NEW WINDOW", isVietnamese);
            if (btnSubToolbarSortByName != null) btnSubToolbarSortByName.Content = LanguageHelper.Get("Sort by name", isVietnamese);
            if (btnSubDuplicateName != null) btnSubDuplicateName.Content = LanguageHelper.Get("Duplicate names", isVietnamese);
            if (lblSubAutoDownload != null) lblSubAutoDownload.Text = LanguageHelper.Get("AUTO DOWNLOAD", isVietnamese);
            if (tglSubClearCookieAndRetry != null) tglSubClearCookieAndRetry.ToolTip = LanguageHelper.Get("AUTO DOWNLOAD", isVietnamese);
            if (tglSubAutoScrollDownloading != null) tglSubAutoScrollDownloading.ToolTip = LanguageHelper.Get("AUTO SCROLL TO DOWNLOADING", isVietnamese);
            if (lblSubAutoScrollDownloading != null) lblSubAutoScrollDownloading.ToolTip = LanguageHelper.Get("AUTO SCROLL TO DOWNLOADING", isVietnamese);
            if (btnDuplicateName != null) btnDuplicateName.Content = LanguageHelper.Get("Duplicate names", isVietnamese);
            // if (btnNoLinkViHentai != null) btnNoLinkViHentai.Content = LanguageHelper.Get("No chapters", isVietnamese);
            if (btnReverseOrder != null) btnReverseOrder.Content = LanguageHelper.Get("Reverse order", isVietnamese);
            if (btnClearComplete != null) btnClearComplete.Content = LanguageHelper.Get("Remove completed", isVietnamese);
            if (btnExtractClearCookie != null) btnExtractClearCookie.Content = LanguageHelper.Get("Clear cookie", isVietnamese);
            if (btnMergeParallelSplitChapters != null) btnMergeParallelSplitChapters.Content = LanguageHelper.Get("AUTO MERGE SPLIT CHAPTERS", isVietnamese);
            if (txtWebviewCpuAffinityLabel != null) txtWebviewCpuAffinityLabel.Text = LanguageHelper.Get("WEBVIEW CPU LIMIT", isVietnamese);
            if (txtWebviewCpuPriorityLabel != null) txtWebviewCpuPriorityLabel.Text = LanguageHelper.Get("WEBVIEW CPU PRIORITY", isVietnamese);

            UpdateLatestChapterButtonLabel();
            singleComicFolderToolsView?.ApplyLanguage(isVietnamese);
            autoSplitLongImagesView?.ApplyLanguage(isVietnamese);
        }

        internal MessageBoxResult ShowLocalizedMessageBox(
            string englishMessage,
            string vietnameseMessage,
            string englishTitle,
            string vietnameseTitle,
            MessageBoxButton buttons,
            MessageBoxImage icon)
        {
            return MessageBox.Show(
                _isVietnameseUi ? vietnameseMessage : englishMessage,
                _isVietnameseUi ? vietnameseTitle : englishTitle,
                buttons,
                icon);
        }

        private void ApplyUiTextMappings(bool vietnamese)
        {
            ApplyUiTextMappingsRecursive(this, vietnamese);

            if (popAdvancedFilter?.Child != null)
            {
                ApplyUiTextMappingsRecursive(popAdvancedFilter.Child, vietnamese);
            }

            if (dgResults?.ContextMenu != null)
            {
                ApplyUiTextMappingsRecursive(dgResults.ContextMenu, vietnamese);
            }

            if (btnCopyGroup?.ContextMenu != null)
            {
                ApplyUiTextMappingsRecursive(btnCopyGroup.ContextMenu, vietnamese);
            }

            if (btnMergeGroup?.ContextMenu != null)
            {
                ApplyUiTextMappingsRecursive(btnMergeGroup.ContextMenu, vietnamese);
            }

            if (btnScanGroup?.ContextMenu != null)
            {
                ApplyUiTextMappingsRecursive(btnScanGroup.ContextMenu, vietnamese);
            }

            if (_watchSection != null)
            {
                ApplyUiTextMappingsRecursive(_watchSection, vietnamese);
            }
        }

        private void ApplyUiTextMappingsRecursive(object node, bool vietnamese)
        {
            if (node == null)
            {
                return;
            }

            if (node is TextBlock textBlock && !string.IsNullOrWhiteSpace(textBlock.Text))
            {
                textBlock.Text = TranslateUiText(textBlock.Text, vietnamese);
            }
            else if (node is Button button && button.Content is string buttonText)
            {
                if (button.ToolTip is string stopTooltip && string.Equals(stopTooltip, "Stop download", StringComparison.Ordinal))
                {
                    button.Content = vietnamese ? "DỪNG" : "STOP";
                }
                else
                {
                    button.Content = TranslateUiText(buttonText, vietnamese);
                }

                if (button.ToolTip is string buttonToolTip)
                {
                    button.ToolTip = TranslateUiText(buttonToolTip, vietnamese);
                }
            }
            else if (node is RadioButton radioButton && radioButton.Content is string radioText)
            {
                radioButton.Content = TranslateUiText(radioText, vietnamese);
                if (radioButton.ToolTip is string radioToolTip)
                {
                    radioButton.ToolTip = TranslateUiText(radioToolTip, vietnamese);
                }
            }
            else if (node is MenuItem menuItem && menuItem.Header is string headerText)
            {
                menuItem.Header = TranslateUiText(headerText, vietnamese);
            }
            else if (node is TabItem tabItem && tabItem.Header is string tabHeader)
            {
                tabItem.Header = TranslateUiText(tabHeader, vietnamese);
            }
            else if (node is ComboBoxItem comboBoxItem && comboBoxItem.Content is string comboBoxText)
            {
                comboBoxItem.Content = TranslateUiText(comboBoxText, vietnamese);
            }

            if (node is ItemsControl itemsControl)
            {
                foreach (object item in itemsControl.Items)
                {
                    ApplyUiTextMappingsRecursive(item, vietnamese);
                }
            }

            if (node is DependencyObject dependencyObject)
            {
                foreach (object child in LogicalTreeHelper.GetChildren(dependencyObject))
                {
                    ApplyUiTextMappingsRecursive(child, vietnamese);
                }
            }
        }

        private string TranslateUiText(string currentText, bool vietnamese)
        {
            return LanguageHelper.Translate(currentText, vietnamese);
        }

        private static string NormalizeMojibakeText(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !LooksLikeMojibake(value))
            {
                return value;
            }

            string current = value;
            for (int i = 0; i < 2; i++)
            {
                try
                {
                    string decoded = System.Text.Encoding.UTF8.GetString(System.Text.Encoding.GetEncoding(1252).GetBytes(current));
                    if (CountMojibakeMarkers(decoded) >= CountMojibakeMarkers(current))
                    {
                        break;
                    }

                    current = decoded;
                }
                catch
                {
                    break;
                }
            }

            return current;
        }

        private static bool LooksLikeMojibake(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.IndexOf("Ã", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("Â", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("â", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("ð", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("ï¿½", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("\uFFFD", StringComparison.Ordinal) >= 0;
        }

        private static int CountMojibakeMarkers(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return 0;
            }

            return CountMarker(value, "Ã") +
                   CountMarker(value, "Â") +
                   CountMarker(value, "â") +
                   CountMarker(value, "ð") +
                   CountMarker(value, "ï¿½") +
                   CountMarker(value, "\uFFFD");
        }

        private static int CountMarker(string value, string marker)
        {
            if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(marker))
            {
                return 0;
            }

            int count = 0;
            int index = 0;
            while ((index = value.IndexOf(marker, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += marker.Length;
                if (marker.Length == 0) break;
            }

            return count;
        }
    }
}
