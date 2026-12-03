import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';

import '../../core/theme.dart';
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
  Timer? _autoScrollTimer;
  bool _isAutoScrolling = false;
  List<String> _imagePages = const [];

  @override
  void initState() {
    super.initState();
    final path = widget.folderPath;
    if (path != null && path.isNotEmpty) {
      widget.controller.loadReaderPages(path).then((pages) {
        if (mounted && pages.isNotEmpty) {
          setState(() => _imagePages = pages);
          widget.controller.recordReadHistory(
            title: widget.comicTitle,
            path: path,
            lastPage: 0,
            totalPages: pages.length,
          );
        }
      });
    }
  }

  @override
  void dispose() {
    _autoScrollTimer?.cancel();
    _scrollController.dispose();
    super.dispose();
  }

  void _toggleAutoScroll() {
    setState(() {
      _isAutoScrolling = !_isAutoScrolling;
    });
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

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    return AnimatedBuilder(
      animation: c,
      builder: (context, _) {
        return Scaffold(
          backgroundColor: Colors.black,
          appBar: AppBar(
            title: Text(widget.comicTitle, style: const TextStyle(fontSize: 14)),
            actions: [
              IconButton(
                tooltip: c.readerDualPage ? 'Dual Page' : 'Webtoon',
                icon: Icon(c.readerDualPage ? Icons.chrome_reader_mode : Icons.view_day),
                onPressed: () => c.setReaderDualPage(!c.readerDualPage),
              ),
              IconButton(
                icon: const Icon(Icons.tune),
                onPressed: () => _showAutoScrollSettings(context),
              ),
            ],
          ),
          body: Stack(
            children: [
              InteractiveViewer(
                minScale: 0.8,
                maxScale: 4.0,
                child: ListView.builder(
                  controller: _scrollController,
                  itemCount: _imagePages.isNotEmpty ? _imagePages.length : 12,
                  itemBuilder: (_, idx) {
                    if (_imagePages.isNotEmpty) {
                      return Padding(
                        padding: const EdgeInsets.symmetric(vertical: 2, horizontal: 8),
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
              Positioned(
                right: 16,
                bottom: 24,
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
