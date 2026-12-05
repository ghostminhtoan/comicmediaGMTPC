import 'dart:async';
import 'dart:collection';
import 'dart:ffi' as ffi;
import 'dart:io';
import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:ffi/ffi.dart';
import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/theme.dart';
import '../../services/comic_archive_reader.dart';
import '../../state/app_controller.dart';

class ComicReaderPage extends StatefulWidget {
  final AppController controller;
  final String comicTitle;
  final String? folderPath;

  const ComicReaderPage({
    super.key,
    required this.controller,
    required this.comicTitle,
    this.folderPath,
  });

  @override
  State<ComicReaderPage> createState() => _ComicReaderPageState();
}

class _ComicReaderPageState extends State<ComicReaderPage> {
  final ScrollController _scrollController = ScrollController();
  final TransformationController _transformController =
      TransformationController();
  final FocusNode _focusNode = FocusNode();
  final LinkedHashMap<String, Uint8List> _pageCache = LinkedHashMap();

  Timer? _autoScrollTimer;
  bool _isAutoScrolling = false;
  bool _showChrome = true;
  bool _showChapterPanel = false;
  bool _darkFilter = false;
  bool _isHorizontal = false;
  bool _seamlessChapter = true;
  bool _isFullscreen = false;
  bool _isLoadingBook = false;
  int _quarterTurns = 0;
  int _fitMode = 0; // 0: AUTO/FIT W, 1: FIT H, 2: ORIGINAL
  int _toolPage = 0; // 0: 1-7 >, 1: 8-14 <
  bool _showScrollButtons = false;
  bool _showPageButtonArea = false;
  double _zoomScale = 1.0;
  double _scrollSpeed = 1.0;
  double _scrollOpacity = 0.75;
  int _scrollSizeMode = 1; // 0: Nhỏ, 1: Vừa, 2: Lớn
  bool _showSpeedOnScrollBtn = true;
  bool _showFloatIconWhenHidden = true;
  final int _scrollDirectionMode =
      5; // 0:Right, 1:Left, 2:S->Right, 3:<-S Left, 4:R↓, 5:↓L
  final int _pageLayoutMode = 0; // 0:Off, 1:Single, 2:Dual, 3:Auto
  final bool _autoCrop = false;
  bool _isSwitchingChapter = false;
  final List<({int chapterIdx, int pageIdx, String label})> _bookmarks = [];

  List<ComicChapterData> _chapters = const [];
  int _currentChapterIndex = 0;
  int _currentPageIndex = 0;

  List<String> get _imagePages =>
      _chapters.isEmpty ? const [] : _chapters[_currentChapterIndex].pagePaths;

  String get _currentChapterTitle => _chapters.isEmpty
      ? widget.comicTitle
      : _chapters[_currentChapterIndex].title;

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScrollChanged);
    _loadBook();
  }

  String _thumbPathFor(String comicPath) {
    final hash = comicPath.hashCode.abs().toString();
    final base = Directory(
      '${Platform.environment['COMIC_MEDIA_ROOT'] ?? Directory.current.path}\\.portable ComicMediaGMTPC\\meta\\thumbs',
    );
    if (!base.existsSync()) base.createSync(recursive: true);
    return '${base.path}\\$hash.jpg';
  }

  Future<void> _saveThumbIfMissing(
    String comicPath,
    String firstPageRef,
  ) async {
    try {
      final out = File(_thumbPathFor(comicPath));
      if (await out.exists()) return;
      final bytes = await ComicArchiveReader.readPageBytes(firstPageRef);
      if (bytes != null && bytes.isNotEmpty) {
        await out.writeAsBytes(bytes, flush: true);
      }
    } catch (_) {}
  }

  Future<void> _addCoverFromCurrentPage() async {
    final path = widget.folderPath;
    if (path == null || _imagePages.isEmpty) return;
    final bytes = await _getPageBytes(_imagePages[_currentPageIndex]);
    if (bytes != null && bytes.isNotEmpty) {
      await File(_thumbPathFor(path)).writeAsBytes(bytes, flush: true);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('✅ Đã đặt trang hiện tại làm ảnh bìa!')),
        );
      }
    }
  }

  Future<void> _addCoverFromFile() async {
    final path = widget.folderPath;
    if (path == null) return;
    final res = await FilePicker.platform.pickFiles(type: FileType.image);
    final picked = res?.files.single.path;
    if (picked != null && picked.isNotEmpty) {
      await File(picked).copy(_thumbPathFor(path));
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('✅ Đã cập nhật ảnh bìa mới!')),
        );
      }
    }
  }

  void _addToWindowsRecentDocs(String path) {
    if (!Platform.isWindows) return;
    try {
      final shell32 = ffi.DynamicLibrary.open('shell32.dll');
      final fn = shell32
          .lookupFunction<
            ffi.Void Function(ffi.Uint32, ffi.Pointer<Utf16>),
            void Function(int, ffi.Pointer<Utf16>)
          >('SHAddToRecentDocs');
      final ptr = path.toNativeUtf16();
      fn(0x00000003, ptr); // SHARD_PATHW = 3
      calloc.free(ptr);
    } catch (_) {}
  }

  Future<void> _loadBook() async {
    final path = widget.folderPath;
    if (path == null || path.isEmpty) return;
    _addToWindowsRecentDocs(path);
    setState(() => _isLoadingBook = true);
    try {
      final book = await ComicArchiveReader.load(path);
      if (!mounted) return;
      setState(() {
        _chapters = book.chapters;
        _currentChapterIndex = 0;
        _currentPageIndex = 0;
        _isLoadingBook = false;
      });
      if (book.totalPages > 0) {
        _saveThumbIfMissing(path, book.chapters.first.pagePaths.first);
        widget.controller.recordReadHistory(
          title: widget.comicTitle,
          path: path,
          lastPage: 0,
          totalPages: book.totalPages,
        );
      }
    } catch (_) {
      if (mounted) setState(() => _isLoadingBook = false);
    }
  }

  @override
  void dispose() {
    _autoScrollTimer?.cancel();
    _scrollController.removeListener(_onScrollChanged);
    _scrollController.dispose();
    _transformController.dispose();
    _focusNode.dispose();
    _pageCache.clear();
    super.dispose();
  }

  void _preloadAdjacentChapters() {
    if (_chapters.isEmpty) return;
    final total = _imagePages.length;
    if (_currentPageIndex >= total - 3 &&
        _currentChapterIndex + 1 < _chapters.length) {
      final nextPages = _chapters[_currentChapterIndex + 1].pagePaths;
      for (var i = 0; i < 3 && i < nextPages.length; i++) {
        _getPageBytes(nextPages[i]);
      }
    }
    if (_currentPageIndex <= 2 && _currentChapterIndex > 0) {
      final prevPages = _chapters[_currentChapterIndex - 1].pagePaths;
      for (
        var i = prevPages.length - 1;
        i >= 0 && i >= prevPages.length - 3;
        i--
      ) {
        _getPageBytes(prevPages[i]);
      }
    }
  }

  void _onScrollChanged() {
    if (!_scrollController.hasClients || _imagePages.isEmpty) return;
    final maxExt = _scrollController.position.maxScrollExtent;
    if (maxExt <= 0) return;
    final offset = _scrollController.offset;
    final ratio = (offset / maxExt).clamp(0.0, 1.0);
    final idx = (ratio * (_imagePages.length - 1)).round();
    if (idx != _currentPageIndex && mounted) {
      setState(() => _currentPageIndex = idx);
      _preloadAdjacentChapters();
    }
  }

  Future<Uint8List?> _getPageBytes(String ref) async {
    if (_pageCache.containsKey(ref)) {
      return _pageCache[ref];
    }
    final raw = await ComicArchiveReader.readPageBytes(ref);
    if (raw == null) return null;
    final bytes = raw is Uint8List ? raw : Uint8List.fromList(raw);
    _pageCache[ref] = bytes;
    while (_pageCache.length > 14) {
      _pageCache.remove(_pageCache.keys.first);
    }
    return bytes;
  }

  void _selectChapter(int index, {bool jumpToEnd = false}) {
    if (index < 0 || index >= _chapters.length || _isSwitchingChapter) return;
    _isSwitchingChapter = true;
    setState(() {
      _currentChapterIndex = index;
      _currentPageIndex = jumpToEnd && _chapters[index].pagePaths.isNotEmpty
          ? _chapters[index].pagePaths.length - 1
          : 0;
    });
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (_scrollController.hasClients) {
        _scrollController.jumpTo(
          jumpToEnd ? _scrollController.position.maxScrollExtent : 0,
        );
      }
      _isSwitchingChapter = false;
      _preloadAdjacentChapters();
    });
  }

  void _jumpToPage(int pageIdx) {
    if (_imagePages.isEmpty) return;
    final clamped = pageIdx.clamp(0, _imagePages.length - 1);
    setState(() => _currentPageIndex = clamped);
    if (_scrollController.hasClients &&
        _scrollController.position.maxScrollExtent > 0) {
      final ratio = clamped / (_imagePages.length - 1).clamp(1, 999999);
      _scrollController.animateTo(
        ratio * _scrollController.position.maxScrollExtent,
        duration: const Duration(milliseconds: 180),
        curve: Curves.easeOut,
      );
    }
  }

  void _setZoom(double newScale) {
    final s = newScale.clamp(0.5, 4.0);
    setState(() {
      _zoomScale = s;
      _transformController.value = Matrix4.identity()
        ..scaleByDouble(s, s, 1.0, 1.0);
    });
  }

  void _toggleAutoScroll() {
    setState(() => _isAutoScrolling = !_isAutoScrolling);
    _autoScrollTimer?.cancel();
    if (_isAutoScrolling) {
      _autoScrollTimer = Timer.periodic(const Duration(milliseconds: 16), (_) {
        if (!_scrollController.hasClients) return;
        final next = _scrollController.offset + _scrollSpeed * 2.2;
        if (next >= _scrollController.position.maxScrollExtent) {
          if (_seamlessChapter && _currentChapterIndex + 1 < _chapters.length) {
            _selectChapter(_currentChapterIndex + 1);
          } else {
            _toggleAutoScroll();
          }
        } else {
          _scrollController.jumpTo(next);
        }
      });
    }
  }

  void _showScrollSettingsDialog() {
    showDialog<void>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDlg) => AlertDialog(
          backgroundColor: const Color(0xFF0F172A),
          title: const Row(
            children: [
              Icon(Icons.settings, color: AppColors.accent, size: 18),
              SizedBox(width: 8),
              Text('Cài đặt Nút Cuộn', style: TextStyle(fontSize: 15, color: Colors.white)),
            ],
          ),
          content: SizedBox(
            width: 320,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text('Kích thước (Size):', style: TextStyle(fontSize: 12, color: Colors.white70)),
                const SizedBox(height: 6),
                Wrap(
                  spacing: 8,
                  children: [
                    for (final e in [(0, 'Nhỏ'), (1, 'Vừa'), (2, 'Lớn')])
                      ChoiceChip(
                        label: Text(e.$2, style: const TextStyle(fontSize: 11.5)),
                        selected: _scrollSizeMode == e.$1,
                        onSelected: (_) {
                          setState(() => _scrollSizeMode = e.$1);
                          setDlg(() {});
                        },
                      ),
                  ],
                ),
                const SizedBox(height: 10),
                const Text('Độ trong suốt (Opacity):', style: TextStyle(fontSize: 12, color: Colors.white70)),
                const SizedBox(height: 6),
                Wrap(
                  spacing: 8,
                  children: [
                    for (final op in [0.3, 0.5, 0.75, 1.0])
                      ChoiceChip(
                        label: Text('${(op * 100).round()}%', style: const TextStyle(fontSize: 11.5)),
                        selected: (_scrollOpacity - op).abs() < 0.05,
                        onSelected: (_) {
                          setState(() => _scrollOpacity = op);
                          setDlg(() {});
                        },
                      ),
                  ],
                ),
                const SizedBox(height: 10),
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    const Text('Tốc độ cuộn (Speed):', style: TextStyle(fontSize: 12, color: Colors.white70)),
                    Text('${_scrollSpeed.toStringAsFixed(1)}x', style: const TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold)),
                  ],
                ),
                Row(
                  children: [
                    IconButton(
                      icon: const Icon(Icons.remove, color: Colors.white),
                      onPressed: () {
                        setState(() => _scrollSpeed = (_scrollSpeed - 0.2).clamp(0.2, 4.0));
                        setDlg(() {});
                      },
                    ),
                    Expanded(
                      child: Slider(
                        value: _scrollSpeed,
                        min: 0.2,
                        max: 4.0,
                        onChanged: (v) {
                          setState(() => _scrollSpeed = v);
                          setDlg(() {});
                        },
                      ),
                    ),
                    IconButton(
                      icon: const Icon(Icons.add, color: Colors.white),
                      onPressed: () {
                        setState(() => _scrollSpeed = (_scrollSpeed + 0.2).clamp(0.2, 4.0));
                        setDlg(() {});
                      },
                    ),
                  ],
                ),
                Wrap(
                  spacing: 6,
                  children: [
                    for (final sp in [0.2, 0.6, 1.0, 2.0, 4.0])
                      ChoiceChip(
                        label: Text('${sp}x', style: const TextStyle(fontSize: 11)),
                        selected: (_scrollSpeed - sp).abs() < 0.05,
                        onSelected: (_) {
                          setState(() => _scrollSpeed = sp);
                          setDlg(() {});
                        },
                      ),
                  ],
                ),
                const SizedBox(height: 6),
                CheckboxListTile(
                  dense: true,
                  contentPadding: EdgeInsets.zero,
                  controlAffinity: ListTileControlAffinity.leading,
                  value: _showSpeedOnScrollBtn,
                  onChanged: (v) {
                    setState(() => _showSpeedOnScrollBtn = v ?? true);
                    setDlg(() {});
                  },
                  title: const Text('Hiện nút + − tốc độ trên nút cuộn', style: TextStyle(fontSize: 11.5, color: Colors.white70)),
                ),
                CheckboxListTile(
                  dense: true,
                  contentPadding: EdgeInsets.zero,
                  controlAffinity: ListTileControlAffinity.leading,
                  value: _showFloatIconWhenHidden,
                  onChanged: (v) {
                    setState(() => _showFloatIconWhenHidden = v ?? true);
                    setDlg(() {});
                  },
                  title: const Text('Hiện icon thu nhỏ (Float Icon) khi nút cuộn ẩn', style: TextStyle(fontSize: 11.5, color: Colors.white70)),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  void _handleKey(KeyEvent event) {
    if (event is! KeyDownEvent) return;
    final key = event.logicalKey;
    if (key == LogicalKeyboardKey.arrowRight ||
        key == LogicalKeyboardKey.keyD ||
        key == LogicalKeyboardKey.pageDown ||
        key == LogicalKeyboardKey.space) {
      if (_currentPageIndex + 1 < _imagePages.length) {
        _jumpToPage(_currentPageIndex + 1);
      } else if (_seamlessChapter &&
          _currentChapterIndex + 1 < _chapters.length) {
        _selectChapter(_currentChapterIndex + 1);
      }
    } else if (key == LogicalKeyboardKey.arrowLeft ||
        key == LogicalKeyboardKey.keyA ||
        key == LogicalKeyboardKey.pageUp) {
      if (_currentPageIndex > 0) {
        _jumpToPage(_currentPageIndex - 1);
      } else if (_seamlessChapter && _currentChapterIndex > 0) {
        _selectChapter(_currentChapterIndex - 1);
      }
    } else if (key == LogicalKeyboardKey.arrowUp ||
        key == LogicalKeyboardKey.keyW) {
      if (_scrollController.hasClients) {
        _scrollController.animateTo(
          (_scrollController.offset - 220).clamp(
            0.0,
            _scrollController.position.maxScrollExtent,
          ),
          duration: const Duration(milliseconds: 120),
          curve: Curves.easeOut,
        );
      }
    } else if (key == LogicalKeyboardKey.arrowDown ||
        key == LogicalKeyboardKey.keyS) {
      if (_scrollController.hasClients) {
        _scrollController.animateTo(
          (_scrollController.offset + 220).clamp(
            0.0,
            _scrollController.position.maxScrollExtent,
          ),
          duration: const Duration(milliseconds: 120),
          curve: Curves.easeOut,
        );
      }
    } else if (key == LogicalKeyboardKey.equal ||
        key == LogicalKeyboardKey.add) {
      _setZoom(_zoomScale + 0.2);
    } else if (key == LogicalKeyboardKey.minus) {
      _setZoom(_zoomScale - 0.2);
    } else if (key == LogicalKeyboardKey.digit0) {
      _setZoom(1.0);
    } else if (key == LogicalKeyboardKey.keyF ||
        key == LogicalKeyboardKey.f11) {
      setState(() => _isFullscreen = !_isFullscreen);
    } else if (key == LogicalKeyboardKey.escape) {
      if (_isFullscreen) {
        setState(() => _isFullscreen = false);
      } else {
        Navigator.of(context).pop();
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final total = _imagePages.length;
    final pct = total > 0
        ? (((_currentPageIndex + 1) / total) * 100).round()
        : 0;

    return KeyboardListener(
      focusNode: _focusNode,
      autofocus: true,
      onKeyEvent: _handleKey,
      child: Scaffold(
        backgroundColor: Colors.black,
        body: Stack(
          children: [
            // 1. Reader Canvas
            Positioned.fill(
              child: GestureDetector(
                onTap: () => setState(() => _showChrome = !_showChrome),
                child: _isLoadingBook
                    ? const Center(
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            CircularProgressIndicator(),
                            SizedBox(height: 12),
                            Text(
                              'Đang nạp danh sách chương & trang...',
                              style: TextStyle(color: Colors.white70),
                            ),
                          ],
                        ),
                      )
                    : _imagePages.isEmpty
                    ? const Center(
                        child: Text(
                          'Không tìm thấy trang ảnh nào.',
                          style: TextStyle(color: Colors.white70),
                        ),
                      )
                    : Listener(
                        onPointerSignal: (event) {
                          if (event is PointerScrollEvent) {
                            final ctrl =
                                HardwareKeyboard.instance.isControlPressed;
                            if (ctrl) {
                              _setZoom(
                                _zoomScale +
                                    (event.scrollDelta.dy < 0 ? 0.15 : -0.15),
                              );
                            } else if (_scrollController.hasClients) {
                              final delta = event.scrollDelta.dy;
                              final cur = _scrollController.offset;
                              final max =
                                  _scrollController.position.maxScrollExtent;
                              if (delta > 0 &&
                                  cur >= max - 2 &&
                                  _seamlessChapter &&
                                  _currentChapterIndex + 1 < _chapters.length) {
                                _selectChapter(
                                  _currentChapterIndex + 1,
                                  jumpToEnd: false,
                                );
                              } else if (delta < 0 &&
                                  cur <= 2 &&
                                  _seamlessChapter &&
                                  _currentChapterIndex > 0) {
                                _selectChapter(
                                  _currentChapterIndex - 1,
                                  jumpToEnd: true,
                                );
                              } else {
                                _scrollController.jumpTo(
                                  (cur + delta).clamp(0.0, max),
                                );
                              }
                            }
                          }
                        },
                        child: InteractiveViewer(
                          transformationController: _transformController,
                          scaleEnabled: false,
                          minScale: 0.5,
                          maxScale: 4.0,
                          child: ColorFiltered(
                            colorFilter: _darkFilter
                                ? const ColorFilter.matrix([
                                    -1,
                                    0,
                                    0,
                                    0,
                                    255,
                                    0,
                                    -1,
                                    0,
                                    0,
                                    255,
                                    0,
                                    0,
                                    -1,
                                    0,
                                    255,
                                    0,
                                    0,
                                    0,
                                    1,
                                    0,
                                  ])
                                : const ColorFilter.mode(
                                    Colors.transparent,
                                    BlendMode.dst,
                                  ),
                            child: ListView.builder(
                              controller: _scrollController,
                              scrollDirection: _isHorizontal
                                  ? Axis.horizontal
                                  : Axis.vertical,
                              itemCount: _imagePages.length,
                              itemBuilder: (_, i) {
                                final ref = _imagePages[i];
                                return FutureBuilder<Uint8List?>(
                                  future: _getPageBytes(ref),
                                  builder: (ctx, snap) {
                                    if (!snap.hasData || snap.data == null) {
                                      return const SizedBox(
                                        height: 360,
                                        child: Center(
                                          child: CircularProgressIndicator(
                                            strokeWidth: 2,
                                          ),
                                        ),
                                      );
                                    }
                                    return Center(
                                      child: RotatedBox(
                                        quarterTurns: _quarterTurns,
                                        child: Image.memory(
                                          snap.data!,
                                          fit: _fitMode == 1
                                              ? BoxFit.fitHeight
                                              : (_fitMode == 2
                                                    ? BoxFit.none
                                                    : BoxFit.fitWidth),
                                          gaplessPlayback: true,
                                        ),
                                      ),
                                    );
                                  },
                                );
                              },
                            ),
                          ),
                        ),
                      ),
              ),
            ),

            // 2. Top Header + Tool Strip (Avalonia-style)
            if (_showChrome && !_isFullscreen)
              Positioned(
                top: 0,
                left: 0,
                right: 0,
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    // Header
                    Container(
                      height: 46,
                      color: const Color(0xEE0F172A),
                      padding: const EdgeInsets.symmetric(horizontal: 8),
                      child: Row(
                        children: [
                          IconButton(
                            icon: const Icon(
                              Icons.arrow_back,
                              color: Colors.white,
                            ),
                            style: IconButton.styleFrom(
                              backgroundColor: const Color(0xFFDC2626),
                            ),
                            tooltip: 'Quay lại (Esc)',
                            onPressed: () => Navigator.of(context).pop(),
                          ),
                          const SizedBox(width: 6),
                          IconButton(
                            icon: Icon(
                              _showChapterPanel ? Icons.menu_open : Icons.menu,
                              color: Colors.white,
                            ),
                            tooltip: 'Danh sách chương',
                            onPressed: () => setState(
                              () => _showChapterPanel = !_showChapterPanel,
                            ),
                          ),
                          const SizedBox(width: 6),
                          Expanded(
                            child: Column(
                              mainAxisAlignment: MainAxisAlignment.center,
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  widget.comicTitle,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    color: Colors.white,
                                    fontWeight: FontWeight.w700,
                                    fontSize: 13.5,
                                  ),
                                ),
                                Text(
                                  '$_currentChapterTitle • Trang ${_currentPageIndex + 1}/$total',
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    color: Colors.white70,
                                    fontSize: 11,
                                  ),
                                ),
                              ],
                            ),
                          ),
                          IconButton(
                            icon: const Icon(
                              Icons.refresh,
                              color: Colors.white70,
                              size: 18,
                            ),
                            tooltip: 'Làm mới',
                            onPressed: _loadBook,
                          ),
                          PopupMenuButton<String>(
                            icon: const Icon(
                              Icons.more_vert,
                              color: Colors.white70,
                              size: 20,
                            ),
                            tooltip: 'Tùy chọn hiển thị',
                            color: const Color(0xFF0F172A),
                            onSelected: (val) {
                              if (val == 'first') _jumpToPage(0);
                              if (val == 'last') _jumpToPage(total - 1);
                              if (val == 'cover_cur')
                                _addCoverFromCurrentPage();
                              if (val == 'cover_pick') _addCoverFromFile();
                              if (val == 'full') {
                                setState(() => _isFullscreen = !_isFullscreen);
                              }
                              if (val == 'seamless') {
                                setState(
                                  () => _seamlessChapter = !_seamlessChapter,
                                );
                              }
                              if (val == 'pagebtn') {
                                setState(
                                  () => _showPageButtonArea =
                                      !_showPageButtonArea,
                                );
                              }
                              if (val == 'scrollbtn') {
                                _showScrollSettingsDialog();
                              }
                              if (val == 'shortcuts') {
                                showDialog<void>(
                                  context: context,
                                  builder: (_) => const AlertDialog(
                                    title: Text('Phím tắt & Điều khiển'),
                                    content: Text(
                                      '• Lăn chuột: Cuộn trang (tự chuyển chương khi hết)\n'
                                      '• Ctrl + Lăn chuột / + / -: Zoom In/Out (0 để reset)\n'
                                      '• Left / A / PageUp: Trang trước\n'
                                      '• Right / D / PageDown / Space: Trang sau\n'
                                      '• Up / W / Down / S: Cuộn lên / xuống\n'
                                      '• F / F11: Toàn màn hình • Esc: Thoát',
                                    ),
                                  ),
                                );
                              }
                            },
                            itemBuilder: (_) => [
                              PopupMenuItem(
                                enabled: false,
                                child: Row(
                                  children: [
                                    IconButton(
                                      icon: const Icon(
                                        Icons.zoom_out,
                                        size: 18,
                                      ),
                                      onPressed: () =>
                                          _setZoom(_zoomScale - 0.2),
                                    ),
                                    Text(
                                      '${(_zoomScale * 100).round()}%',
                                      style: const TextStyle(
                                        color: Colors.white,
                                      ),
                                    ),
                                    IconButton(
                                      icon: const Icon(Icons.zoom_in, size: 18),
                                      onPressed: () =>
                                          _setZoom(_zoomScale + 0.2),
                                    ),
                                    TextButton(
                                      onPressed: () => _setZoom(1.0),
                                      child: const Text('100%'),
                                    ),
                                  ],
                                ),
                              ),
                              const PopupMenuItem(
                                value: 'first',
                                child: Text('⏮ Trang đầu'),
                              ),
                              const PopupMenuItem(
                                value: 'last',
                                child: Text('Trang cuối ⏭'),
                              ),
                              const PopupMenuItem(
                                value: 'cover_cur',
                                child: Text('🖼 Đặt trang này làm ảnh bìa'),
                              ),
                              const PopupMenuItem(
                                value: 'cover_pick',
                                child: Text('📁 Chọn ảnh bìa từ máy...'),
                              ),
                              const PopupMenuItem(
                                value: 'full',
                                child: Text('⛶ Toàn Màn Hình'),
                              ),
                              PopupMenuItem(
                                value: 'seamless',
                                child: Text(
                                  '${_seamlessChapter ? "☑" : "☐"} Đọc liền mạch (tự qua chương)',
                                ),
                              ),
                              PopupMenuItem(
                                value: 'pagebtn',
                                child: Text(
                                  '${_showPageButtonArea ? "☑" : "☐"} Page button area...',
                                ),
                              ),
                              PopupMenuItem(
                                value: 'scrollbtn',
                                child: Text(
                                  '${_showScrollButtons ? "☑" : "☐"} Cài đặt nút cuộn (Scroll)...',
                                ),
                              ),
                              const PopupMenuItem(
                                value: 'shortcuts',
                                child: Text('⚙ Cài đặt & Phím tắt (F5)...'),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                    // Tool Strip (2 trang: 1-7 > và 8-14 < giống Avalonia)
                    Container(
                      height: 40,
                      color: const Color(0xE6111827),
                      padding: const EdgeInsets.symmetric(horizontal: 8),
                      child: Row(
                        mainAxisAlignment: MainAxisAlignment.spaceEvenly,
                        children: _toolPage == 0
                            ? [
                                _toolChip(
                                  Icons.arrow_downward,
                                  _isAutoScrolling ? 'ON' : '↓L',
                                  _isAutoScrolling,
                                  _toggleAutoScroll,
                                ),
                                _toolChip(
                                  Icons.swap_vert,
                                  _isHorizontal ? 'NGANG' : 'DỌC',
                                  _isHorizontal,
                                  () => setState(
                                    () => _isHorizontal = !_isHorizontal,
                                  ),
                                ),
                                _toolChip(
                                  Icons.fit_screen,
                                  _fitMode == 0
                                      ? 'FIT W'
                                      : (_fitMode == 1 ? 'FIT H' : 'ORIG'),
                                  _fitMode != 0,
                                  () => setState(
                                    () => _fitMode = (_fitMode + 1) % 3,
                                  ),
                                ),
                                _toolChip(
                                  Icons.dark_mode,
                                  _darkFilter ? 'DARK' : 'OFF',
                                  _darkFilter,
                                  () => setState(
                                    () => _darkFilter = !_darkFilter,
                                  ),
                                ),
                                _toolChip(
                                  Icons.vertical_align_center,
                                  'CUỘN',
                                  _showScrollButtons,
                                  () => setState(
                                    () => _showScrollButtons =
                                        !_showScrollButtons,
                                  ),
                                ),
                                _toolChip(
                                  Icons.zoom_out,
                                  '-',
                                  false,
                                  () => _setZoom(_zoomScale - 0.2),
                                ),
                                _toolChip(
                                  Icons.zoom_in,
                                  '${(_zoomScale * 100).round()}%',
                                  _zoomScale != 1.0,
                                  () => _setZoom(_zoomScale + 0.2),
                                ),
                                _toolChip(
                                  Icons.chevron_right,
                                  '1-7 >',
                                  true,
                                  () => setState(() => _toolPage = 1),
                                ),
                              ]
                            : [
                                _toolChip(
                                  Icons.touch_app,
                                  _showPageButtonArea ? 'BẬT' : 'PHÍM',
                                  _showPageButtonArea,
                                  () => setState(
                                    () => _showPageButtonArea =
                                        !_showPageButtonArea,
                                  ),
                                ),
                                _toolChip(Icons.bookmark_add, 'LƯU', false, () {
                                  setState(
                                    () => _bookmarks.add((
                                      chapterIdx: _currentChapterIndex,
                                      pageIdx: _currentPageIndex,
                                      label:
                                          '$_currentChapterTitle • Trang ${_currentPageIndex + 1}',
                                    )),
                                  );
                                  ScaffoldMessenger.of(context).showSnackBar(
                                    const SnackBar(
                                      content: Text('Đã thêm Bookmark!'),
                                      duration: Duration(seconds: 1),
                                    ),
                                  );
                                }),
                                _toolChip(
                                  Icons.bookmarks,
                                  'BM (${_bookmarks.length})',
                                  _bookmarks.isNotEmpty,
                                  () {
                                    showDialog<void>(
                                      context: context,
                                      builder: (ctx) => AlertDialog(
                                        title: const Text('Bookmarks'),
                                        content: SizedBox(
                                          width: 320,
                                          height: 220,
                                          child: _bookmarks.isEmpty
                                              ? const Center(
                                                  child: Text(
                                                    'Chưa có bookmark nào.',
                                                  ),
                                                )
                                              : ListView.builder(
                                                  itemCount: _bookmarks.length,
                                                  itemBuilder: (_, i) =>
                                                      ListTile(
                                                        dense: true,
                                                        title: Text(
                                                          _bookmarks[i].label,
                                                          maxLines: 2,
                                                          overflow: TextOverflow
                                                              .ellipsis,
                                                        ),
                                                        onTap: () {
                                                          Navigator.pop(ctx);
                                                          _selectChapter(
                                                            _bookmarks[i]
                                                                .chapterIdx,
                                                          );
                                                          _jumpToPage(
                                                            _bookmarks[i]
                                                                .pageIdx,
                                                          );
                                                        },
                                                      ),
                                                ),
                                        ),
                                      ),
                                    );
                                  },
                                ),
                                _toolChip(
                                  Icons.link,
                                  'LIÊN MẠCH',
                                  _seamlessChapter,
                                  () => setState(
                                    () => _seamlessChapter = !_seamlessChapter,
                                  ),
                                ),
                                _toolChip(
                                  Icons.rotate_right,
                                  '${_quarterTurns * 90}°',
                                  _quarterTurns != 0,
                                  () => setState(
                                    () =>
                                        _quarterTurns = (_quarterTurns + 1) % 4,
                                  ),
                                ),
                                _toolChip(
                                  Icons.chevron_left,
                                  '8-14 <',
                                  true,
                                  () => setState(() => _toolPage = 0),
                                ),
                              ],
                      ),
                    ),
                  ],
                ),
              ),

            // 3. Left Floating Chapter Panel (Avalonia-style)
            if (_showChrome && _showChapterPanel && !_isFullscreen)
              Positioned(
                top: 92,
                left: 10,
                width: 320,
                child: Container(
                  padding: const EdgeInsets.all(12),
                  decoration: BoxDecoration(
                    color: const Color(0xF20F172A),
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(
                      color: AppColors.accent.withValues(alpha: 0.45),
                    ),
                  ),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const Text(
                        '📚 Danh sách Chương & Điều hướng',
                        style: TextStyle(
                          color: Colors.white,
                          fontWeight: FontWeight.w700,
                          fontSize: 13,
                        ),
                      ),
                      const SizedBox(height: 8),
                      Row(
                        children: [
                          Expanded(
                            child: OutlinedButton(
                              onPressed: _currentChapterIndex > 0
                                  ? () =>
                                        _selectChapter(_currentChapterIndex - 1)
                                  : null,
                              child: const Text(
                                '⏮ Chương trước',
                                style: TextStyle(fontSize: 11.5),
                              ),
                            ),
                          ),
                          const SizedBox(width: 8),
                          Expanded(
                            child: OutlinedButton(
                              onPressed:
                                  _currentChapterIndex + 1 < _chapters.length
                                  ? () =>
                                        _selectChapter(_currentChapterIndex + 1)
                                  : null,
                              child: const Text(
                                'Chương sau ⏭',
                                style: TextStyle(fontSize: 11.5),
                              ),
                            ),
                          ),
                        ],
                      ),
                      CheckboxListTile(
                        dense: true,
                        contentPadding: EdgeInsets.zero,
                        controlAffinity: ListTileControlAffinity.leading,
                        value: _seamlessChapter,
                        onChanged: (v) =>
                            setState(() => _seamlessChapter = v ?? true),
                        title: const Text(
                          'Đọc liền mạch (tự động chuyển chương)',
                          style: TextStyle(
                            fontSize: 11.5,
                            color: Colors.white70,
                          ),
                        ),
                      ),
                      const Text(
                        'Chọn chương:',
                        style: TextStyle(
                          fontSize: 11,
                          color: AppColors.textMuted,
                        ),
                      ),
                      const SizedBox(height: 4),
                      if (_chapters.isNotEmpty)
                        DropdownButtonFormField<int>(
                          isExpanded: true,
                          initialValue: _currentChapterIndex,
                          dropdownColor: const Color(0xFF1E293B),
                          decoration: const InputDecoration(
                            isDense: true,
                            contentPadding: EdgeInsets.symmetric(
                              horizontal: 10,
                              vertical: 8,
                            ),
                          ),
                          items: [
                            for (var i = 0; i < _chapters.length; i++)
                              DropdownMenuItem(
                                value: i,
                                child: Text(
                                  '${_chapters[i].title} (${_chapters[i].pagePaths.length} trang)',
                                  maxLines: 2,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    fontSize: 12,
                                    color: Colors.white,
                                  ),
                                ),
                              ),
                          ],
                          onChanged: (v) {
                            if (v != null) _selectChapter(v);
                          },
                        ),
                      const SizedBox(height: 6),
                      Text(
                        'Đang đọc: Trang ${_currentPageIndex + 1}/$total ($pct%)',
                        style: const TextStyle(
                          fontSize: 11,
                          color: AppColors.accent,
                        ),
                      ),
                    ],
                  ),
                ),
              ),

            // 3.5 Floating Scroll Up/Down & Virtual Page Buttons
            if (_showScrollButtons)
              Positioned(
                right: 16,
                bottom: 92,
                child: Container(
                  padding: const EdgeInsets.all(6),
                  decoration: BoxDecoration(
                    color: const Color(0xD90F172A),
                    borderRadius: BorderRadius.circular(12),
                    border: Border.all(
                      color: AppColors.accent.withValues(alpha: 0.45),
                    ),
                  ),
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          IconButton(
                            icon: const Icon(
                              Icons.keyboard_arrow_up,
                              color: Colors.white,
                            ),
                            tooltip: 'Tự cuộn lên',
                            onPressed: () {
                              _autoScrollTimer?.cancel();
                              setState(() => _isAutoScrolling = true);
                              _autoScrollTimer = Timer.periodic(
                                const Duration(milliseconds: 16),
                                (_) {
                                  if (!_scrollController.hasClients) return;
                                  final next =
                                      _scrollController.offset -
                                      _scrollSpeed * 2.2;
                                  if (next <= 0) {
                                    if (_seamlessChapter &&
                                        _currentChapterIndex > 0) {
                                      _selectChapter(
                                        _currentChapterIndex - 1,
                                        jumpToEnd: true,
                                      );
                                    } else {
                                      _autoScrollTimer?.cancel();
                                      if (mounted)
                                        setState(
                                          () => _isAutoScrolling = false,
                                        );
                                    }
                                  } else {
                                    _scrollController.jumpTo(next);
                                  }
                                },
                              );
                            },
                          ),
                          IconButton(
                            icon: Icon(
                              _isAutoScrolling
                                  ? Icons.pause
                                  : Icons.keyboard_arrow_down,
                              color: _isAutoScrolling
                                  ? AppColors.accent
                                  : Colors.white,
                            ),
                            tooltip: _isAutoScrolling
                                ? 'Dừng tự cuộn'
                                : 'Tự cuộn xuống',
                            onPressed: _toggleAutoScroll,
                          ),
                        ],
                      ),
                      Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          InkWell(
                            onTap: () => setState(
                              () => _scrollSpeed = (_scrollSpeed + 0.2).clamp(
                                0.2,
                                4.0,
                              ),
                            ),
                            child: const Padding(
                              padding: EdgeInsets.all(4),
                              child: Text(
                                '+',
                                style: TextStyle(
                                  color: Colors.white,
                                  fontWeight: FontWeight.bold,
                                ),
                              ),
                            ),
                          ),
                          Text(
                            '${_scrollSpeed.toStringAsFixed(1)}x',
                            style: const TextStyle(
                              color: AppColors.accent,
                              fontSize: 10.5,
                            ),
                          ),
                          InkWell(
                            onTap: () => setState(
                              () => _scrollSpeed = (_scrollSpeed - 0.2).clamp(
                                0.2,
                                4.0,
                              ),
                            ),
                            child: const Padding(
                              padding: EdgeInsets.all(4),
                              child: Text(
                                '−',
                                style: TextStyle(
                                  color: Colors.white,
                                  fontWeight: FontWeight.bold,
                                ),
                              ),
                            ),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
            if (_showPageButtonArea)
              Positioned(
                left: 16,
                right: 16,
                bottom: 92,
                child: Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    OutlinedButton.icon(
                      style: OutlinedButton.styleFrom(
                        backgroundColor: const Color(0xAA0F172A),
                      ),
                      onPressed: _currentPageIndex > 0
                          ? () => _jumpToPage(_currentPageIndex - 1)
                          : null,
                      icon: const Icon(Icons.chevron_left, color: Colors.white),
                      label: const Text(
                        'Trang trước',
                        style: TextStyle(color: Colors.white),
                      ),
                    ),
                    OutlinedButton.icon(
                      style: OutlinedButton.styleFrom(
                        backgroundColor: const Color(0xAA0F172A),
                      ),
                      onPressed: _currentPageIndex + 1 < total
                          ? () => _jumpToPage(_currentPageIndex + 1)
                          : null,
                      icon: const Icon(
                        Icons.chevron_right,
                        color: Colors.white,
                      ),
                      label: const Text(
                        'Trang sau',
                        style: TextStyle(color: Colors.white),
                      ),
                    ),
                  ],
                ),
              ),

            // 4. Bottom Navigation Bar (Avalonia-style)
            if (_showChrome && !_isFullscreen)
              Positioned(
                bottom: 0,
                left: 0,
                right: 0,
                child: Container(
                  color: const Color(0xEE0F172A),
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 6,
                  ),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Row(
                        children: [
                          IconButton(
                            icon: const Icon(
                              Icons.skip_previous,
                              color: Colors.white70,
                              size: 18,
                            ),
                            onPressed: _currentPageIndex > 0
                                ? () => _jumpToPage(_currentPageIndex - 1)
                                : null,
                          ),
                          Expanded(
                            child: Slider(
                              value: total > 1
                                  ? _currentPageIndex.toDouble()
                                  : 0,
                              min: 0,
                              max: total > 1 ? (total - 1).toDouble() : 1,
                              onChanged: total > 1
                                  ? (v) => _jumpToPage(v.round())
                                  : null,
                            ),
                          ),
                          IconButton(
                            icon: const Icon(
                              Icons.skip_next,
                              color: Colors.white70,
                              size: 18,
                            ),
                            onPressed: _currentPageIndex + 1 < total
                                ? () => _jumpToPage(_currentPageIndex + 1)
                                : null,
                          ),
                          Container(
                            padding: const EdgeInsets.symmetric(
                              horizontal: 8,
                              vertical: 3,
                            ),
                            decoration: BoxDecoration(
                              color: AppColors.bgCard,
                              borderRadius: BorderRadius.circular(6),
                              border: Border.all(color: AppColors.border),
                            ),
                            child: Text(
                              '${_currentPageIndex + 1} / $total',
                              style: const TextStyle(
                                color: Colors.white,
                                fontSize: 11.5,
                              ),
                            ),
                          ),
                        ],
                      ),
                      Row(
                        children: [
                          Checkbox(
                            value: _seamlessChapter,
                            visualDensity: VisualDensity.compact,
                            onChanged: (v) =>
                                setState(() => _seamlessChapter = v ?? true),
                          ),
                          const Text(
                            'Đọc liền mạch (Tự động qua chương)',
                            style: TextStyle(
                              color: Colors.white70,
                              fontSize: 11,
                            ),
                          ),
                          const Spacer(),
                          Flexible(
                            child: Text(
                              _currentChapterTitle,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: const TextStyle(
                                color: Colors.white54,
                                fontSize: 11,
                              ),
                            ),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }

  Widget _toolChip(
    IconData icon,
    String label,
    bool active,
    VoidCallback onTap,
  ) {
    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(6),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
        decoration: BoxDecoration(
          color: active
              ? AppColors.accent.withValues(alpha: 0.25)
              : Colors.transparent,
          borderRadius: BorderRadius.circular(6),
          border: Border.all(color: active ? AppColors.accent : Colors.white12),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              icon,
              size: 14,
              color: active ? AppColors.accent : Colors.white70,
            ),
            const SizedBox(width: 4),
            Text(
              label,
              style: TextStyle(
                fontSize: 11,
                color: active ? AppColors.accent : Colors.white70,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
