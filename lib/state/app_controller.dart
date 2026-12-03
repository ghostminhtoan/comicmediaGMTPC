import 'package:flutter/material.dart';

import '../core/i18n.dart';
import '../core/rust_bridge.dart';
import '../models/comic_models.dart';

class AppController extends ChangeNotifier {
  final RustCoreBridge rust = RustCoreBridge();

  AppLanguage _language = AppLanguage.vi;
  int _rootTabIndex = 0;
  int _downloadSubTabIndex = 0;
  int _sourcesSubTabIndex = 0;
  int _toolsSubTabIndex = 0;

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
    addLog('INFO', 'Khởi động Comic Media GMTPC • ${rust.getPlatformInfo()}');
  }

  AppStrings get s => AppStrings(_language);
  AppLanguage get language => _language;
  int get rootTabIndex => _rootTabIndex;
  int get downloadSubTabIndex => _downloadSubTabIndex;
  int get sourcesSubTabIndex => _sourcesSubTabIndex;
  int get toolsSubTabIndex => _toolsSubTabIndex;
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
    _isDownloading = active;
    addLog('INFO', active ? 'Bắt đầu tải hàng chờ ($_cpuThreads luồng)' : 'Đã tạm dừng / dừng tải');
    notifyListeners();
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
