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

class AppController extends ChangeNotifier {
  final RustCoreBridge rust = RustCoreBridge();
  final DownloadEngine _downloadEngine = DownloadEngine();
  final LibraryScannerService _libraryScanner = LibraryScannerService();

  String _downloadRootDir = p.join(Directory.current.path, 'Downloads');

  AppLanguage _language = AppLanguage.vi;
  int _rootTabIndex = 0;
  int _downloadSubTabIndex = 0;
  int _sourcesSubTabIndex = 0;
  int _toolsSubTabIndex = 0;
  int _librarySubTabIndex = 0;

  late final LibraryStoreService _libraryStore =
      LibraryStoreService(p.join(_downloadRootDir, '.gmtpc_meta'));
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
    _storageDrives = await _libraryScanner.listStorageDrives();
    _pinnedFolders = await _libraryStore.loadPinnedFolders();
    _readHistory = await _libraryStore.loadReadHistory();
    _videoHistory = await _libraryStore.loadVideoHistory();
    _videoBookmarks = await _libraryStore.loadVideoBookmarks();
    notifyListeners();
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
  List<ComicQueueItem> get queue => List.unmodifiable(_queue);
  List<LogEntry> get logs => List.unmodifiable(_logs);
  List<LibraryComic> get library => List.unmodifiable(_library);
  String get downloadRootDir => _downloadRootDir;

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
    _readHistory.removeWhere((e) => e.path == path);
    _readHistory.insert(
      0,
      ReadHistoryEntry(
        title: title,
        path: path,
        lastPage: lastPage,
        totalPages: totalPages,
        updatedAt: DateTime.now(),
      ),
    );
    if (_readHistory.length > 100) _readHistory.removeLast();
    await _libraryStore.saveReadHistory(_readHistory);
    notifyListeners();
  }

  Future<void> recordVideoHistory({
    required String filePath,
    required int positionMs,
    required int durationMs,
  }) async {
    _videoHistory.removeWhere((e) => e.filePath == filePath);
    _videoHistory.insert(
      0,
      VideoHistoryEntry(
        fileName: p.basename(filePath),
        filePath: filePath,
        positionMs: positionMs,
        durationMs: durationMs,
        lastPlayedAt: DateTime.now(),
      ),
    );
    if (_videoHistory.length > 100) _videoHistory.removeLast();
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
    _queue.add(
      ComicQueueItem(
        id: '${DateTime.now().microsecondsSinceEpoch}',
        title: slug,
        url: trimmed,
        sourceDomain: domain,
        totalChapters: 120,
      ),
    );
    addLog('INFO', 'Đã thêm vào hàng chờ [$domain]: $trimmed');
    notifyListeners();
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
      maxThreads: _cpuThreads,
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
