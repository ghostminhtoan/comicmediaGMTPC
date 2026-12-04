import 'dart:io';

import 'package:flutter/material.dart';
import 'package:path/path.dart' as p;

import '../core/i18n.dart';
import '../core/rust_bridge.dart';
import '../models/comic_models.dart';
import '../models/library_models.dart';
import '../services/download_engine.dart';
import '../services/library_scanner.dart';
import '../services/library_store.dart';
import '../services/portable_config_service.dart';
import '../services/scraper_service.dart';

class AppController extends ChangeNotifier {
  final RustCoreBridge rust = RustCoreBridge();
  final DownloadEngine _downloadEngine = DownloadEngine();
  final LibraryScannerService _libraryScanner = LibraryScannerService();
  final PortableConfigService _portable = PortableConfigService();
  final ScraperService _scraper = ScraperService();
  final ScrollController queueScrollController = ScrollController();

  String _downloadRootDir = Platform.isAndroid
      ? '/storage/emulated/0/Download/ComicMediaGMTPC'
      : p.join(PortableConfigService.resolveAppRootDir(), 'Downloads');

  AppLanguage _language = AppLanguage.vi;
  int _rootTabIndex = 0;
  int _downloadSubTabIndex = 0;
  int _sourcesSubTabIndex = 0;
  int _toolsSubTabIndex = 0;
  int _librarySubTabIndex = 0;

  // Sidebar & Header state (giống Avalonia)
  bool _showSidebar = true;
  double _uiScale = 1.0;
  String _saveMode = 'Truyện đơn';

  // Tab Nguồn state (Lấy truyện hàng loạt)
  String _selectedSourceId = 'truyenqq';
  String _bulkCategoryUrl = 'https://truyenqqko.com/the-loai/action-26';
  int _bulkFromPage = 1;
  int _bulkToPage = 1;
  bool _isBulkCrawling = false;
  bool _cancelBulkCrawl = false;
  String _bulkCrawlStatus = 'Sẵn sàng phân tích.';

  // Tab Tải về — Cài đặt tải & Tùy chọn nâng cao (giống Avalonia)
  bool _showAdvancedSettings = true;
  String _globalSubfolder = '[default]';
  int _concurrentComics = 2;
  int _imageConnections = 3;
  int _autoSplitBatch = 0;
  bool _manualMode = true;
  String _manualDownloadMode = 'Nhúng';
  bool _autoStartDownload = false;
  bool _autoRetry = true;
  bool _addOrderPrefix = false;
  int _orderPrefixStart = 1;
  bool _bubbleMode = false;
  bool _autoDeleteDone = false;
  bool _processWhileDownloading = false;
  bool _autoSliceLong = false;
  String _queueSearchQuery = '';
  String _queueViewMode = 'List + thumbnail column';
  int _gridColumns = 2;
  bool _popupPreviewEnabled = true;
  String _batchSearchPrefill = '';
  int _nextAddedOrder = 1;

  late final LibraryStoreService _libraryStore =
      LibraryStoreService(_portable.metaDir);
  String _currentBrowseDir = '';
  String _librarySearchQuery = '';
  List<StorageRootItem> _storageDrives = const [];
  List<String> _pinnedFolders = [];
  List<DirectoryEntryItem> _directoryEntries = const [];
  List<ReadHistoryEntry> _readHistory = [];
  List<VideoHistoryEntry> _videoHistory = [];
  List<VideoBookmarkEntry> _videoBookmarks = [];

  int _cpuThreads = 4;
  bool _autoPasteClipboard = false;
  bool _isDownloading = false;

  // Floating Media Player state (Shared Video/Audio Player)
  bool _showFloatingPlayer = true;
  bool _isPlayingMedia = false;
  String _currentTrackTitle = 'Ambient OST — Comic Media GMTPC';
  double _mediaVolume = 0.7;

  // Reader settings (cloned from Avalonia ComicReaderControl)
  bool _readerDualPage = false;
  double _readerAutoScrollSpeed = 1.4; // 0.6x - 4.0x
  double _readerAutoScrollSize = 44.0;
  double _readerAutoScrollOpacity = 0.85;

  final List<ComicQueueItem> _queue = [];
  final List<LogEntry> _logs = [];
  final List<LibraryComic> _library = [
    const LibraryComic(
      id: 'demo-1',
      title: 'Demo Manga — Comic Media GMTPC',
      folderPath: 'Library/Demo Manga',
      chapterCount: 24,
      lastReadChapter: 3,
      format: 'Folder / CBZ',
    ),
  ];

  AppController() {
    rust.initialize();
    _cpuThreads = rust.setCpuThreads(_cpuThreads);
    _initLibraryStores();
    addLog('INFO', 'Khởi động Comic Media GMTPC • ${rust.getPlatformInfo()}');
  }

  Future<void> _initLibraryStores() async {
    await _portable.ensureInitialized();
    final savedSettings = await _portable.loadSettings();
    if (savedSettings != null) {
      if (savedSettings['language'] == 'en') _language = AppLanguage.en;
      if (savedSettings['downloadRootDir'] is String && (savedSettings['downloadRootDir'] as String).isNotEmpty) {
        _downloadRootDir = savedSettings['downloadRootDir'] as String;
      }
      _globalSubfolder = (savedSettings['globalSubfolder'] ?? _globalSubfolder).toString();
      _cpuThreads = (savedSettings['cpuThreads'] as num?)?.toInt() ?? _cpuThreads;
      _concurrentComics = (savedSettings['concurrentComics'] as num?)?.toInt() ?? _concurrentComics;
      _imageConnections = (savedSettings['imageConnections'] as num?)?.toInt() ?? _imageConnections;
      _autoSplitBatch = (savedSettings['autoSplitBatch'] as num?)?.toInt() ?? _autoSplitBatch;
      _showSidebar = savedSettings['showSidebar'] != false;
      _queueViewMode = (savedSettings['queueViewMode'] ?? _queueViewMode).toString();
      _gridColumns = (savedSettings['gridColumns'] as num?)?.toInt() ?? _gridColumns;
      _popupPreviewEnabled = savedSettings['popupPreviewEnabled'] != false;
    }
    final savedQueue = await _portable.loadQueue();
    if (savedQueue.isNotEmpty) {
      _queue
        ..clear()
        ..addAll(savedQueue);
    }
    _storageDrives = await _libraryScanner.listStorageDrives();
    _pinnedFolders = await _libraryStore.loadPinnedFolders();
    _readHistory = await _libraryStore.loadReadHistory();
    _videoHistory = await _libraryStore.loadVideoHistory();
    _videoBookmarks = await _libraryStore.loadVideoBookmarks();
    _portableReady = true;
    notifyListeners();
    _startHistorySyncTimer();
  }

  void _startHistorySyncTimer() {
    if (!Platform.isWindows && !Platform.isLinux) return;
    Future.doWhile(() async {
      await Future<void>.delayed(const Duration(seconds: 2));
      if (_rootTabIndex == 3 && (_librarySubTabIndex == 2 || _librarySubTabIndex == 3)) {
        await reloadHistoryFromDisk();
      }
      return true;
    });
  }

  Future<void> reloadHistoryFromDisk() async {
    final rh = await _libraryStore.loadReadHistory();
    final vh = await _libraryStore.loadVideoHistory();
    if (rh.length != _readHistory.length ||
        vh.length != _videoHistory.length ||
        (rh.isNotEmpty && _readHistory.isNotEmpty && rh.first.path != _readHistory.first.path) ||
        (vh.isNotEmpty && _videoHistory.isNotEmpty && vh.first.filePath != _videoHistory.first.filePath)) {
      _readHistory = rh;
      _videoHistory = vh;
      notifyListeners();
    }
  }

  bool _portableReady = false;

  @override
  void notifyListeners() {
    super.notifyListeners();
    if (_portableReady) {
      _savePortableAsync();
    }
  }

  void _savePortableAsync() {
    _portable.saveSettings({
      'language': _language.name,
      'downloadRootDir': _downloadRootDir,
      'globalSubfolder': _globalSubfolder,
      'cpuThreads': _cpuThreads,
      'concurrentComics': _concurrentComics,
      'imageConnections': _imageConnections,
      'autoSplitBatch': _autoSplitBatch,
      'showSidebar': _showSidebar,
      'queueViewMode': _queueViewMode,
      'gridColumns': _gridColumns,
      'popupPreviewEnabled': _popupPreviewEnabled,
    });
    _portable.saveQueue(_queue);
  }

  AppStrings get s => AppStrings(_language);
  AppLanguage get language => _language;
  int get rootTabIndex => _rootTabIndex;
  int get downloadSubTabIndex => _downloadSubTabIndex;
  int get sourcesSubTabIndex => _sourcesSubTabIndex;
  int get toolsSubTabIndex => _toolsSubTabIndex;
  int get librarySubTabIndex => _librarySubTabIndex;
  String get currentBrowseDir => _currentBrowseDir;
  String get librarySearchQuery => _librarySearchQuery;
  List<StorageRootItem> get storageDrives => _storageDrives;
  List<String> get pinnedFolders => List.unmodifiable(_pinnedFolders);
  List<DirectoryEntryItem> get directoryEntries {
    if (_librarySearchQuery.isEmpty) return _directoryEntries;
    final q = _librarySearchQuery.toLowerCase();
    return _directoryEntries.where((e) => e.name.toLowerCase().contains(q)).toList();
  }
  List<ReadHistoryEntry> get readHistory => List.unmodifiable(_readHistory);
  List<VideoHistoryEntry> get videoHistory => List.unmodifiable(_videoHistory);
  List<VideoBookmarkEntry> get videoBookmarks => List.unmodifiable(_videoBookmarks);
  int get cpuThreads => _cpuThreads;
  bool get autoPasteClipboard => _autoPasteClipboard;
  bool get isDownloading => _isDownloading;
  bool get showFloatingPlayer => _showFloatingPlayer;
  bool get isPlayingMedia => _isPlayingMedia;
  String get currentTrackTitle => _currentTrackTitle;
  double get mediaVolume => _mediaVolume;
  bool get readerDualPage => _readerDualPage;
  double get readerAutoScrollSpeed => _readerAutoScrollSpeed;
  double get readerAutoScrollSize => _readerAutoScrollSize;
  double get readerAutoScrollOpacity => _readerAutoScrollOpacity;
  List<ComicQueueItem> get queue {
    if (_queueSearchQuery.isEmpty) return List.unmodifiable(_queue);
    final q = _queueSearchQuery.toLowerCase();
    return _queue
        .where((e) =>
            e.title.toLowerCase().contains(q) ||
            e.url.toLowerCase().contains(q) ||
            e.subfolder.toLowerCase().contains(q))
        .toList();
  }
  List<LogEntry> get logs => List.unmodifiable(_logs);
  List<LibraryComic> get library => List.unmodifiable(_library);
  String get downloadRootDir => _downloadRootDir;

  bool get showSidebar => _showSidebar;
  double get uiScale => _uiScale;
  String get saveMode => _saveMode;
  String get selectedSourceId => _selectedSourceId;
  String get bulkCategoryUrl => _bulkCategoryUrl;
  int get bulkFromPage => _bulkFromPage;
  int get bulkToPage => _bulkToPage;
  bool get isBulkCrawling => _isBulkCrawling;
  String get bulkCrawlStatus => _bulkCrawlStatus;
  bool get showAdvancedSettings => _showAdvancedSettings;
  String get globalSubfolder => _globalSubfolder;
  int get concurrentComics => _concurrentComics;
  int get imageConnections => _imageConnections;
  int get autoSplitBatch => _autoSplitBatch;
  bool get manualMode => _manualMode;
  String get manualDownloadMode => _manualDownloadMode;
  bool get autoStartDownload => _autoStartDownload;
  bool get autoRetry => _autoRetry;
  bool get addOrderPrefix => _addOrderPrefix;
  int get orderPrefixStart => _orderPrefixStart;
  bool get bubbleMode => _bubbleMode;
  bool get autoDeleteDone => _autoDeleteDone;
  bool get processWhileDownloading => _processWhileDownloading;
  bool get autoSliceLong => _autoSliceLong;
  String get queueSearchQuery => _queueSearchQuery;
  String get queueViewMode => _queueViewMode;
  int get gridColumns => _gridColumns;
  bool get popupPreviewEnabled => _popupPreviewEnabled;
  String get batchSearchPrefill => _batchSearchPrefill;

  void toggleLanguage() {
    _language = _language == AppLanguage.vi ? AppLanguage.en : AppLanguage.vi;
    notifyListeners();
  }

  void setRootTab(int index) {
    _rootTabIndex = index;
    notifyListeners();
  }

  void setDownloadSubTab(int index) {
    _downloadSubTabIndex = index;
    notifyListeners();
  }

  void setSourcesSubTab(int index) {
    _sourcesSubTabIndex = index;
    notifyListeners();
  }

  void setToolsSubTab(int index) {
    _toolsSubTabIndex = index;
    notifyListeners();
  }

  void setLibrarySubTab(int index) {
    _librarySubTabIndex = index;
    notifyListeners();
  }

  void setLibrarySearchQuery(String q) {
    _librarySearchQuery = q.trim();
    notifyListeners();
  }

  Future<void> openDirectoryInLibrary(String dirPath) async {
    _currentBrowseDir = dirPath;
    _librarySubTabIndex = 1; // Switch to Directory tab
    _directoryEntries = await _libraryScanner.listDirectory(dirPath);
    notifyListeners();
  }

  Future<void> navigateUpDirectory() async {
    if (_currentBrowseDir.isEmpty) return;
    final parent = p.dirname(_currentBrowseDir);
    if (parent == _currentBrowseDir) {
      _librarySubTabIndex = 0;
      notifyListeners();
      return;
    }
    await openDirectoryInLibrary(parent);
  }

  Future<void> pinFolder(String dirPath) async {
    if (dirPath.isEmpty || _pinnedFolders.contains(dirPath)) return;
    _pinnedFolders.insert(0, dirPath);
    await _libraryStore.savePinnedFolders(_pinnedFolders);
    notifyListeners();
  }

  Future<void> unpinFolder(String dirPath) async {
    _pinnedFolders.remove(dirPath);
    await _libraryStore.savePinnedFolders(_pinnedFolders);
    notifyListeners();
  }

  Future<void> recordReadHistory({
    required String title,
    required String path,
    required int lastPage,
    required int totalPages,
  }) async {
    await _portable.ensureInitialized();
    final diskList = List<ReadHistoryEntry>.from(await _libraryStore.loadReadHistory());
    diskList.removeWhere((e) => e.path == path);
    diskList.insert(
      0,
      ReadHistoryEntry(
        title: title,
        path: path,
        lastPage: lastPage,
        totalPages: totalPages,
        updatedAt: DateTime.now(),
      ),
    );
    if (diskList.length > 100) diskList.removeLast();
    _readHistory = diskList;
    await _libraryStore.saveReadHistory(_readHistory);
    notifyListeners();
  }

  Future<void> recordVideoHistory({
    required String filePath,
    required int positionMs,
    required int durationMs,
  }) async {
    await _portable.ensureInitialized();
    final diskList = List<VideoHistoryEntry>.from(await _libraryStore.loadVideoHistory());
    diskList.removeWhere((e) => e.filePath == filePath);
    diskList.insert(
      0,
      VideoHistoryEntry(
        fileName: p.basename(filePath),
        filePath: filePath,
        positionMs: positionMs,
        durationMs: durationMs,
        lastPlayedAt: DateTime.now(),
      ),
    );
    if (diskList.length > 100) diskList.removeLast();
    _videoHistory = diskList;
    await _libraryStore.saveVideoHistory(_videoHistory);
    notifyListeners();
  }

  Future<void> addVideoBookmark({
    required String filePath,
    required int positionMs,
    required String note,
  }) async {
    _videoBookmarks.insert(
      0,
      VideoBookmarkEntry(
        id: '${DateTime.now().microsecondsSinceEpoch}',
        fileName: p.basename(filePath),
        filePath: filePath,
        positionMs: positionMs,
        note: note,
        createdAt: DateTime.now(),
      ),
    );
    await _libraryStore.saveVideoBookmarks(_videoBookmarks);
    notifyListeners();
  }

  Future<void> removeVideoBookmark(String id) async {
    _videoBookmarks.removeWhere((e) => e.id == id);
    await _libraryStore.saveVideoBookmarks(_videoBookmarks);
    notifyListeners();
  }

  void changeCpuThreads(int delta) {
    _cpuThreads = rust.setCpuThreads((_cpuThreads + delta).clamp(1, 16));
    addLog('INFO', 'CPU threads -> $_cpuThreads');
    notifyListeners();
  }

  void toggleAutoPaste(bool value) {
    _autoPasteClipboard = value;
    notifyListeners();
  }

  void addUrlToQueue(String rawUrl) {
    final trimmed = rawUrl.trim();
    if (trimmed.isEmpty) return;
    final domain = rust.detectSourceDomain(trimmed);
    final uri = Uri.tryParse(trimmed);
    final slug = (uri != null && uri.pathSegments.isNotEmpty)
        ? uri.pathSegments.lastWhere((e) => e.isNotEmpty, orElse: () => domain)
        : trimmed;
    final item = ComicQueueItem(
      id: '${DateTime.now().microsecondsSinceEpoch}',
      addedOrder: _nextAddedOrder++,
      title: slug,
      url: trimmed,
      sourceDomain: domain,
      subfolder: _globalSubfolder.isEmpty ? '[default]' : _globalSubfolder,
      detailProgressText: 'Đang lấy thông tin...',
    );
    _queue.add(item);
    addLog('INFO', 'Đã thêm vào hàng chờ [$domain]: $trimmed');
    notifyListeners();
    _fetchMetadataForItem(item);
  }

  Future<void> _fetchMetadataForItem(ComicQueueItem item) async {
    try {
      final info = await _scraper.fetchComicInfo(item.url, item.sourceDomain);
      if (info.title.isNotEmpty) {
        item.rawTitle = info.title;
        item.title = info.title;
      }
      if (info.coverUrl.isNotEmpty) item.coverUrl = info.coverUrl;
      item.totalChapters = info.chapters.length;
      if (info.chapters.isNotEmpty) {
        item.latestChapterText = info.chapters.last.title;
      }
      item.detailProgressText =
          item.totalChapters > 0 ? 'Đủ ${item.totalChapters} chap • Sẵn sàng' : 'Sẵn sàng';
      notifyListeners();
    } catch (e) {
      item.detailProgressText = 'Chờ tải ($e)';
      notifyListeners();
    }
  }

  void toggleSidebar() {
    _showSidebar = !_showSidebar;
    notifyListeners();
  }

  void changeUiScale(double delta) {
    _uiScale = (_uiScale + delta).clamp(0.8, 1.3);
    notifyListeners();
  }

  void setSaveMode(String mode) {
    _saveMode = mode;
    notifyListeners();
  }

  void selectSourceSite(SourceSite site) {
    _selectedSourceId = site.id;
    if (site.defaultCategoryUrl.isNotEmpty) {
      _bulkCategoryUrl = site.defaultCategoryUrl;
    }
    notifyListeners();
  }

  void setBulkCategoryUrl(String url) {
    _bulkCategoryUrl = url.trim();
    notifyListeners();
  }

  void setBulkPageRange({int? fromPage, int? toPage}) {
    if (fromPage != null) _bulkFromPage = fromPage.clamp(1, 999);
    if (toPage != null) _bulkToPage = toPage.clamp(1, 999);
    notifyListeners();
  }

  Future<void> startBulkCrawl({required bool append}) async {
    if (_isBulkCrawling || _bulkCategoryUrl.isEmpty) return;
    _isBulkCrawling = true;
    _cancelBulkCrawl = false;
    if (!append) _queue.clear();
    _bulkCrawlStatus = 'Đang phân tích & cào danh sách truyện...';
    notifyListeners();

    var added = 0;
    try {
      for (var page = _bulkFromPage; page <= _bulkToPage; page++) {
        if (_cancelBulkCrawl) break;
        _bulkCrawlStatus = 'Đang cào trang $page/$_bulkToPage...';
        notifyListeners();
        final links = await _scraper.fetchCategoryComicLinks(_bulkCategoryUrl, page);
        for (final link in links) {
          if (_cancelBulkCrawl) break;
          if (_queue.any((q) => q.url == link)) continue;
          addUrlToQueue(link);
          added++;
        }
      }
      _bulkCrawlStatus = 'Hoàn tất cào: đã thêm $added truyện vào Hàng Chờ.';
    } catch (e) {
      _bulkCrawlStatus = 'Lỗi cào hàng loạt: $e';
    } finally {
      _isBulkCrawling = false;
      notifyListeners();
    }
  }

  void stopBulkCrawl() {
    _cancelBulkCrawl = true;
    _bulkCrawlStatus = 'Đã dừng cào hàng loạt.';
    notifyListeners();
  }

  void toggleAdvancedSettings() {
    _showAdvancedSettings = !_showAdvancedSettings;
    notifyListeners();
  }

  void setDownloadRootDir(String path) {
    if (path.trim().isEmpty) return;
    _downloadRootDir = path.trim();
    notifyListeners();
  }

  void setGlobalSubfolder(String sub) {
    _globalSubfolder = sub.trim().isEmpty ? '[default]' : sub.trim();
    notifyListeners();
  }

  void applySubfolderToNew() {
    for (final item in _queue) {
      if (!item.isSubfolderLocked && item.status == DownloadStatus.queued) {
        item.subfolder = _globalSubfolder;
      }
    }
    notifyListeners();
  }

  void applySubfolderAllAndLock() {
    for (final item in _queue) {
      item.subfolder = _globalSubfolder;
      item.isSubfolderLocked = true;
    }
    notifyListeners();
  }

  void setConcurrentComics(int delta) {
    _concurrentComics = (_concurrentComics + delta).clamp(1, 8);
    notifyListeners();
  }

  void setImageConnections(int delta) {
    _imageConnections = (_imageConnections + delta).clamp(1, 16);
    notifyListeners();
  }

  void setAutoSplitBatch(int value) {
    _autoSplitBatch = value;
    notifyListeners();
  }

  void toggleManualMode(bool v) {
    _manualMode = v;
    notifyListeners();
  }

  void setManualDownloadMode(String mode) {
    _manualDownloadMode = mode;
    notifyListeners();
  }

  void toggleAutoStart(bool v) {
    _autoStartDownload = v;
    notifyListeners();
  }

  void toggleAutoRetry(bool v) {
    _autoRetry = v;
    notifyListeners();
  }

  void toggleOrderPrefix(bool v) {
    _addOrderPrefix = v;
    notifyListeners();
  }

  void setOrderPrefixStart(int delta) {
    _orderPrefixStart = (_orderPrefixStart + delta).clamp(1, 9999);
    notifyListeners();
  }

  void clearOrderPrefix() {
    _addOrderPrefix = false;
    for (final item in _queue) {
      if (item.hasOrderPrefixApplied) {
        item.title = item.rawTitle;
        item.hasOrderPrefixApplied = false;
        item.appliedOrderNumber = 0;
      }
    }
    notifyListeners();
  }

  void toggleBubbleMode(bool v) {
    _bubbleMode = v;
    notifyListeners();
  }

  void toggleAutoDeleteDone(bool v) {
    _autoDeleteDone = v;
    notifyListeners();
  }

  void toggleProcessWhileDownloading(bool v) {
    _processWhileDownloading = v;
    notifyListeners();
  }

  void toggleAutoSliceLong(bool v) {
    _autoSliceLong = v;
    notifyListeners();
  }

  void setQueueSearchQuery(String q) {
    _queueSearchQuery = q.trim();
    notifyListeners();
  }

  void setQueueViewMode(String mode) {
    _queueViewMode = mode;
    notifyListeners();
  }

  void setGridColumns(int cols) {
    _gridColumns = cols.clamp(2, 4);
    _queueViewMode = 'Grid';
    notifyListeners();
  }

  void togglePopupPreview() {
    _popupPreviewEnabled = !_popupPreviewEnabled;
    notifyListeners();
  }

  void sortQueueByName() {
    _queue.sort((a, b) => a.title.toLowerCase().compareTo(b.title.toLowerCase()));
    notifyListeners();
  }

  void restoreOriginalOrder() {
    _queue.sort((a, b) => a.addedOrder.compareTo(b.addedOrder));
    notifyListeners();
  }

  void moveItemToTop(String id) {
    final idx = _queue.indexWhere((e) => e.id == id);
    if (idx > 0) {
      final item = _queue.removeAt(idx);
      _queue.insert(0, item);
      notifyListeners();
    }
  }

  void moveItemToBottom(String id) {
    final idx = _queue.indexWhere((e) => e.id == id);
    if (idx >= 0 && idx < _queue.length - 1) {
      final item = _queue.removeAt(idx);
      _queue.add(item);
      notifyListeners();
    }
  }

  void toggleItemSubfolderLock(String id) {
    final idx = _queue.indexWhere((e) => e.id == id);
    if (idx >= 0) {
      _queue[idx].isSubfolderLocked = !_queue[idx].isSubfolderLocked;
      notifyListeners();
    }
  }

  void clearItemOrderPrefix(String id) {
    final idx = _queue.indexWhere((e) => e.id == id);
    if (idx >= 0 && _queue[idx].hasOrderPrefixApplied) {
      _queue[idx].title = _queue[idx].rawTitle;
      _queue[idx].hasOrderPrefixApplied = false;
      _queue[idx].appliedOrderNumber = 0;
      notifyListeners();
    }
  }

  void sendTitleToSearchTab(String title) {
    _batchSearchPrefill = title;
    _rootTabIndex = 4;
    notifyListeners();
  }

  String getComicFolderPath(ComicQueueItem item) {
    final serverFolder = ScraperService.getServerFolderName(item.sourceDomain, item.url);
    final rawSub = item.subfolder.trim().isEmpty ? '[default]' : item.subfolder.trim();
    final subFolder = DownloadEngine.makeSafeFilename(rawSub, maxLen: 50);
    final safeBookName = DownloadEngine.makeSafeFilename(item.title, maxLen: 80);
    return p.join(_downloadRootDir, serverFolder, subFolder, safeBookName);
  }

  Future<void> openUrlInSystemBrowser(String url) async {
    if (Platform.isWindows) {
      await Process.start('cmd', ['/c', 'start', '', url]);
    } else if (Platform.isLinux) {
      await Process.start('xdg-open', [url]);
    }
  }

  void clearQueue() {
    _queue.clear();
    addLog('INFO', 'Đã xóa sạch hàng chờ');
    notifyListeners();
  }

  void retryErrorItems() {
    for (final item in _queue) {
      if (item.status == DownloadStatus.error || item.status == DownloadStatus.paused) {
        item.status = DownloadStatus.queued;
        item.errorMessage = null;
      }
    }
    setDownloading(true);
  }

  void removeQueueItem(String id) {
    _queue.removeWhere((e) => e.id == id);
    notifyListeners();
  }

  void moveQueueItem(String id, int delta) {
    final idx = _queue.indexWhere((e) => e.id == id);
    if (idx < 0) return;
    final next = (idx + delta).clamp(0, _queue.length - 1);
    if (next == idx) return;
    final item = _queue.removeAt(idx);
    _queue.insert(next, item);
    notifyListeners();
  }

  Future<void> saveAutosaveNow() async {
    await _downloadEngine.saveAutosaveQueue(_downloadRootDir, _queue);
    addLog('INFO', 'Đã sao lưu autosave.md vào $_downloadRootDir');
    notifyListeners();
  }

  void scrollQueueToTop() {
    if (queueScrollController.hasClients) {
      queueScrollController.animateTo(0, duration: const Duration(milliseconds: 250), curve: Curves.easeOut);
    }
  }

  void scrollQueueToBottom() {
    if (queueScrollController.hasClients) {
      queueScrollController.animateTo(
        queueScrollController.position.maxScrollExtent,
        duration: const Duration(milliseconds: 250),
        curve: Curves.easeOut,
      );
    }
  }

  void toggleQueueCheck(String id, bool checked) {
    final idx = _queue.indexWhere((e) => e.id == id);
    if (idx != -1) {
      _queue[idx].isChecked = checked;
      notifyListeners();
    }
  }

  void setAllQueueChecked(bool checked) {
    for (final item in _queue) {
      item.isChecked = checked;
    }
    notifyListeners();
  }

  void invertQueueChecked() {
    for (final item in _queue) {
      item.isChecked = !item.isChecked;
    }
    notifyListeners();
  }

  void reverseQueue() {
    final reversed = _queue.reversed.toList();
    _queue
      ..clear()
      ..addAll(reversed);
    addLog('INFO', 'Đã đảo ngược danh sách hàng chờ (${_queue.length} mục)');
    notifyListeners();
  }

  void splitSelectedParallel(int chunkSize) {
    final selected = _queue.where((e) => e.isChecked).toList();
    if (selected.isEmpty) return;
    for (final item in selected) {
      final batches = rust.calcSplitBatches(item.totalChapters > 0 ? item.totalChapters : 100, chunkSize);
      addLog('INFO', 'Tách song song "${item.title}" thành $batches nhánh ($chunkSize chap/nhánh)');
    }
    notifyListeners();
  }

  void setDownloading(bool active) {
    if (!active) {
      _downloadEngine.requestStop();
      _isDownloading = false;
      addLog('INFO', 'Đã yêu cầu dừng tải hàng chờ');
      notifyListeners();
      return;
    }
    if (_isDownloading) return;
    _isDownloading = true;
    addLog('INFO', 'Bắt đầu tải hàng chờ ($_cpuThreads luồng) -> $_downloadRootDir');
    notifyListeners();

    _downloadEngine
        .runQueue(
      items: _queue,
      outputRootDir: _downloadRootDir,
      maxThreads: _imageConnections,
      addOrderPrefix: _addOrderPrefix,
      orderPrefixStart: _orderPrefixStart,
      onLog: (lvl, msg) {
        addLog(lvl, msg);
        notifyListeners();
      },
      onProgress: notifyListeners,
    )
        .whenComplete(() {
      _isDownloading = false;
      _downloadEngine.saveAutosaveQueue(_downloadRootDir, _queue);
      notifyListeners();
    });
  }

  Future<void> refreshLibraryFromDisk([String? customDir]) async {
    if (customDir != null && customDir.trim().isNotEmpty) {
      _downloadRootDir = customDir.trim();
    }
    final scanned = await _libraryScanner.scanDirectory(_downloadRootDir);
    _library
      ..clear()
      ..addAll(scanned);
    addLog('INFO', 'Quét thư viện "$_downloadRootDir": tìm thấy ${_library.length} truyện');
    notifyListeners();
  }

  Future<List<String>> loadReaderPages(String folderPath) {
    return _libraryScanner.loadComicImagePages(folderPath);
  }

  void toggleFloatingPlayer() {
    _showFloatingPlayer = !_showFloatingPlayer;
    notifyListeners();
  }

  void togglePlayMedia() {
    _isPlayingMedia = !_isPlayingMedia;
    notifyListeners();
  }

  void setMediaVolume(double v) {
    _mediaVolume = v.clamp(0.0, 1.0);
    notifyListeners();
  }

  void setTrackTitle(String title) {
    _currentTrackTitle = title;
    notifyListeners();
  }

  void setReaderDualPage(bool dual) {
    _readerDualPage = dual;
    notifyListeners();
  }

  void setReaderAutoScroll({double? speed, double? size, double? opacity}) {
    if (speed != null) _readerAutoScrollSpeed = speed.clamp(0.6, 4.0);
    if (size != null) _readerAutoScrollSize = size.clamp(28.0, 72.0);
    if (opacity != null) _readerAutoScrollOpacity = opacity.clamp(0.2, 1.0);
    notifyListeners();
  }

  void addLog(String level, String message) {
    _logs.insert(
      0,
      LogEntry(timestamp: DateTime.now(), level: level, message: message),
    );
    if (_logs.length > 500) {
      _logs.removeLast();
    }
  }
}
