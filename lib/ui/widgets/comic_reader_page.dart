import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';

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
  final TransformationController _transformController = TransformationController();
  Timer? _autoScrollTimer;
  bool _isAutoScrolling = false;
  bool _showToolbar = true;
  bool _darkFilter = false;
  bool _autoCrop = false;
  int _quarterTurns = 0;
  Offset? _doubleTapLocalPos;
  List<ComicChapterData> _chapters = const [];
  int _currentChapterIndex = 0;
  bool _isLoadingBook = false;
  bool _seamlessChapter = true;

  List<String> get _imagePages =>
      _chapters.isEmpty ? const [] : _chapters[_currentChapterIndex].pagePaths;

  @override
  void initState() {
    super.initState();
    final path = widget.folderPath;
    if (path != null && path.isNotEmpty) {
      _isLoadingBook = true;
      ComicArchiveReader.load(path).then((book) {
        if (!mounted) return;
        setState(() {
          _chapters = book.chapters;
          _currentChapterIndex = 0;
          _isLoadingBook = false;
        });
        if (book.totalPages > 0) {
          widget.controller.recordReadHistory(
            title: widget.comicTitle,
            path: path,
            lastPage: 0,
            totalPages: book.totalPages,
          );
        }
      }).catchError((_) {
        if (mounted) setState(() => _isLoadingBook = false);
      });
    }
  }

  void _selectChapter(int index) {
    if (index < 0 || index >= _chapters.length) return;
    setState(() => _currentChapterIndex = index);
    if (_scrollController.hasClients) {
      _scrollController.jumpTo(0);
    }
  }

  @override
  void dispose() {
    _autoScrollTimer?.cancel();
    _scrollController.dispose();
    _transformController.dispose();
    super.dispose();
  }

  void _toggleAutoScroll() {
    setState(() => _isAutoScrolling = !_isAutoScrolling);
    _autoScrollTimer?.cancel();
    if (_isAutoScrolling) {
      _autoScrollTimer = Timer.periodic(const Duration(milliseconds: 16), (_) {
        if (!_scrollController.hasClients) return;
        final next = _scrollController.offset + widget.controller.readerAutoScrollSpeed * 1.5;
        if (next >= _scrollController.position.maxScrollExtent) {
          _toggleAutoScroll();
        } else {
          _scrollController.jumpTo(next);
        }
      });
    }
  }

  void _handleDoubleTap() {
    final curScale = _transformController.value.getMaxScaleOnAxis();
    if (curScale > 1.2) {
      _transformController.value = Matrix4.identity();
    } else {
      final pos = _doubleTapLocalPos ?? Offset.zero;
      const zoom = 2.2;
      _transformController.value = Matrix4.identity()
        ..translateByDouble(-pos.dx * (zoom - 1), -pos.dy * (zoom - 1), 0, 1)
        ..scaleByDouble(zoom, zoom, 1, 1);
    }
  }

  void _zoomBy(double factor) {
    final cur = _transformController.value.getMaxScaleOnAxis();
    final next = (cur * factor).clamp(0.8, 5.0);
    _transformController.value = Matrix4.identity()..scaleByDouble(next, next, 1, 1);
  }

  void _resetZoom() {
    _transformController.value = Matrix4.identity();
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    return AnimatedBuilder(
      animation: c,
      builder: (context, _) {
        return Scaffold(
          backgroundColor: Colors.black,
          appBar: _showToolbar
              ? AppBar(
                  title: Text(widget.comicTitle, style: const TextStyle(fontSize: 14)),
                  actions: [
                    IconButton(
                      tooltip: 'Toàn màn hình',
                      icon: const Icon(Icons.fullscreen),
                      onPressed: () => setState(() => _showToolbar = false),
                    ),
                  ],
                )
              : null,
          body: Stack(
            children: [
              GestureDetector(
                onTap: () => setState(() => _showToolbar = !_showToolbar),
                onDoubleTapDown: (d) => _doubleTapLocalPos = d.localPosition,
                onDoubleTap: _handleDoubleTap,
                child: InteractiveViewer(
                  transformationController: _transformController,
                  minScale: 0.8,
                  maxScale: 5.0,
                  child: RotatedBox(
                    quarterTurns: _quarterTurns,
                    child: ColorFiltered(
                      colorFilter: _darkFilter
                          ? const ColorFilter.matrix([
                              0.82, 0, 0, 0, -10,
                              0, 0.82, 0, 0, -10,
                              0, 0, 0.82, 0, -10,
                              0, 0, 0, 1, 0,
                            ])
                          : const ColorFilter.mode(Colors.transparent, BlendMode.dst),
                      child: ListView.builder(
                        controller: _scrollController,
                        itemCount: _imagePages.isNotEmpty ? _imagePages.length : 12,
                        itemBuilder: (_, idx) {
                          if (_imagePages.isNotEmpty) {
                            return Padding(
                              padding: EdgeInsets.symmetric(
                                vertical: _autoCrop ? 0 : 2,
                                horizontal: _autoCrop ? 0 : 8,
                              ),
                              child: Image.file(
                                File(_imagePages[idx]),
                                fit: BoxFit.contain,
                              ),
                            );
                          }
                          return Container(
                            height: 360,
                            margin: const EdgeInsets.symmetric(vertical: 4, horizontal: 16),
                            decoration: BoxDecoration(
                              color: AppColors.bgCard,
                              border: Border.all(color: AppColors.border),
                              borderRadius: BorderRadius.circular(6),
                            ),
                            child: Center(
                              child: Text(
                                'Page ${idx + 1} • ${c.readerDualPage ? "Dual-Page Mode" : "Webtoon Mode"}',
                                style: const TextStyle(color: AppColors.textMuted),
                              ),
                            ),
                          );
                        },
                      ),
                    ),
                  ),
                ),
              ),
              // Hàng công cụ 12 công cụ chuẩn Avalonia
              if (_showToolbar)
                Positioned(
                  left: 8,
                  right: 8,
                  bottom: 14,
                  child: Container(
                    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
                    decoration: BoxDecoration(
                      color: AppColors.bgSurface.withValues(alpha: 0.94),
                      borderRadius: BorderRadius.circular(10),
                      border: Border.all(color: AppColors.border),
                    ),
                    child: SingleChildScrollView(
                      scrollDirection: Axis.horizontal,
                      child: Row(
                        children: [
                          _toolBtn(Icons.skip_previous, 'Chap trước', () => _scrollController.jumpTo(0)),
                          _toolBtn(Icons.skip_next, 'Chap sau', () {
                            if (_scrollController.hasClients) {
                              _scrollController.jumpTo(_scrollController.position.maxScrollExtent);
                            }
                          }),
                          _toolBtn(Icons.list_alt, 'Mục lục', () => _showChapterOutlineDialog(context)),
                          _toolBtn(Icons.view_day, 'Webtoon', () => c.setReaderDualPage(false), active: !c.readerDualPage),
                          _toolBtn(Icons.chrome_reader_mode, '2 Trang', () => c.setReaderDualPage(true), active: c.readerDualPage),
                          _toolBtn(Icons.zoom_in, 'Phóng to', () => _zoomBy(1.25)),
                          _toolBtn(Icons.zoom_out, 'Thu nhỏ', () => _zoomBy(0.8)),
                          _toolBtn(Icons.center_focus_strong, 'Reset Zoom', _resetZoom),
                          _toolBtn(Icons.brightness_6, 'Lọc tối', () => setState(() => _darkFilter = !_darkFilter), active: _darkFilter),
                          _toolBtn(Icons.crop, 'Auto-Crop', () => setState(() => _autoCrop = !_autoCrop), active: _autoCrop),
                          _toolBtn(Icons.rotate_right, 'Xoay 90°', () => setState(() => _quarterTurns = (_quarterTurns + 1) % 4)),
                          _toolBtn(Icons.tune, 'Cài đặt cuộn', () => _showAutoScrollSettings(context)),
                        ],
                      ),
                    ),
                  ),
                ),
              // Nút cuộn tự động (Auto-Scroll)
              Positioned(
                right: 16,
                bottom: _showToolbar ? 78 : 24,
                child: Opacity(
                  opacity: c.readerAutoScrollOpacity,
                  child: SizedBox(
                    width: c.readerAutoScrollSize,
                    height: c.readerAutoScrollSize,
                    child: FloatingActionButton(
                      onPressed: _toggleAutoScroll,
                      backgroundColor: _isAutoScrolling ? AppColors.success : AppColors.accent,
                      child: Icon(
                        _isAutoScrolling ? Icons.pause : Icons.play_arrow,
                        color: AppColors.bgDeep,
                      ),
                    ),
                  ),
                ),
              ),
            ],
          ),
        );
      },
    );
  }

  Widget _toolBtn(IconData icon, String tip, VoidCallback onTap, {bool active = false}) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 2),
      child: IconButton(
        tooltip: tip,
        icon: Icon(icon, size: 20, color: active ? AppColors.accent : AppColors.textPrimary),
        onPressed: onTap,
      ),
    );
  }

  void _showChapterOutlineDialog(BuildContext context) {
    showDialog<void>(
      context: context,
      builder: (_) => AlertDialog(
        title: const Text('📑 Mục Lục Chương', style: TextStyle(fontSize: 15)),
        content: SizedBox(
          width: 340,
          height: 300,
          child: _chapters.isNotEmpty
              ? ListView.builder(
                  itemCount: _chapters.length,
                  itemBuilder: (_, i) => ListTile(
                    dense: true,
                    selected: i == _currentChapterIndex,
                    title: Text(_chapters[i].title, maxLines: 1, overflow: TextOverflow.ellipsis),
                    subtitle: Text('${_chapters[i].pagePaths.length} trang', style: const TextStyle(fontSize: 11)),
                    onTap: () {
                      Navigator.pop(context);
                      _selectChapter(i);
                    },
                  ),
                )
              : Center(
                  child: _isLoadingBook
                      ? const CircularProgressIndicator()
                      : const Text('Không tìm thấy chương/ảnh nào.'),
                ),
        ),
        actions: [TextButton(onPressed: () => Navigator.pop(context), child: const Text('Đóng'))],
      ),
    );
  }

  void _showAutoScrollSettings(BuildContext context) {
    final c = widget.controller;
    showDialog<void>(
      context: context,
      builder: (_) => AlertDialog(
        title: const Text('Auto-Scroll Settings', style: TextStyle(fontSize: 15)),
        content: AnimatedBuilder(
          animation: c,
          builder: (_, _) => Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Text('Speed: ${c.readerAutoScrollSpeed.toStringAsFixed(1)}x'),
              Slider(
                min: 0.6,
                max: 4.0,
                value: c.readerAutoScrollSpeed,
                onChanged: (v) => c.setReaderAutoScroll(speed: v),
              ),
              Text('Button Size: ${c.readerAutoScrollSize.round()} px'),
              Slider(
                min: 28,
                max: 72,
                value: c.readerAutoScrollSize,
                onChanged: (v) => c.setReaderAutoScroll(size: v),
              ),
              Text('Opacity: ${(c.readerAutoScrollOpacity * 100).round()}%'),
              Slider(
                min: 0.2,
                max: 1.0,
                value: c.readerAutoScrollOpacity,
                onChanged: (v) => c.setReaderAutoScroll(opacity: v),
              ),
            ],
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('OK')),
        ],
      ),
    );
  }
}
