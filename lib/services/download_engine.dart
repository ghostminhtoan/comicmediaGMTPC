import 'dart:async';
import 'dart:io';

import 'package:path/path.dart' as p;

import '../models/comic_models.dart';
import 'scraper_service.dart';

class DownloadEngine {
  final ScraperService _scraper = ScraperService();
  bool _cancelRequested = false;

  void requestStop() {
    _cancelRequested = true;
  }

  String sanitizeFileName(String input) {
    return input
        .replaceAll(RegExp(r'[<>:"/\\|?*]'), '_')
        .replaceAll(RegExp(r'\s+'), ' ')
        .trim();
  }

  Future<void> saveAutosaveQueue(String workspaceDir, List<ComicQueueItem> queue) async {
    final file = File(p.join(workspaceDir, 'autosave.md'));
    final tmp = File('${file.path}.tmp');
    final buf = StringBuffer('# Comic Media GMTPC Autosave Queue\n\n');
    for (final item in queue) {
      buf.writeln('- [${item.isChecked ? "x" : " "}] ${item.title} | ${item.url} | ${item.status.name}');
    }
    await file.parent.create(recursive: true);
    await tmp.writeAsString(buf.toString(), flush: true);
    if (await file.exists()) await file.delete();
    await tmp.rename(file.path);
  }

  Future<void> runQueue({
    required List<ComicQueueItem> items,
    required String outputRootDir,
    required int maxThreads,
    required void Function(String level, String msg) onLog,
    required void Function() onProgress,
  }) async {
    _cancelRequested = false;

    for (final item in items) {
      if (_cancelRequested) break;
      if (!item.isChecked || item.status == DownloadStatus.completed) continue;

      item.status = DownloadStatus.downloading;
      item.errorMessage = null;
      onProgress();

      try {
        onLog('INFO', 'Đang phân tích nguồn [${item.sourceDomain}]: ${item.url}');
        final scraped = await _scraper.fetchComicInfo(item.url, item.sourceDomain);
        final comicTitle = sanitizeFileName(scraped.title.isEmpty ? item.title : scraped.title);
        item.totalChapters = scraped.chapters.length;
        item.completedChapters = 0;
        onProgress();

        if (scraped.chapters.isEmpty) {
          onLog('WARN', 'Không tìm thấy chapter nào cho "$comicTitle"');
          item.status = DownloadStatus.error;
          item.errorMessage = '0 chapters found';
          onProgress();
          continue;
        }

        final comicDir = p.join(outputRootDir, comicTitle);
        await Directory(comicDir).create(recursive: true);

        for (var i = 0; i < scraped.chapters.length; i++) {
          if (_cancelRequested) {
            item.status = DownloadStatus.paused;
            onProgress();
            return;
          }
          final chap = scraped.chapters[i];
          final chapDir = p.join(comicDir, sanitizeFileName(chap.title));
          final images = await _scraper.fetchChapterImages(chap.url);
          await _downloadImagesPooled(
            images: images,
            chapDir: chapDir,
            referer: item.url,
            concurrency: maxThreads.clamp(1, 16),
          );
          item.completedChapters = i + 1;
          onProgress();
        }

        item.status = DownloadStatus.completed;
        onLog('INFO', 'Hoàn tất tải "$comicTitle" (${item.totalChapters} chapters)');
      } catch (e) {
        item.status = DownloadStatus.error;
        item.errorMessage = e.toString();
        onLog('ERROR', 'Lỗi tải "${item.title}": $e');
      }
      onProgress();
    }
  }

  Future<void> _downloadImagesPooled({
    required List<String> images,
    required String chapDir,
    required String referer,
    required int concurrency,
  }) async {
    var cursor = 0;
    Future<void> worker() async {
      while (true) {
        if (_cancelRequested) return;
        final idx = cursor++;
        if (idx >= images.length) return;
        final imgUrl = images[idx];
        final ext = p.extension(Uri.parse(imgUrl).path).isEmpty
            ? '.jpg'
            : p.extension(Uri.parse(imgUrl).path);
        final fileName = '${(idx + 1).toString().padLeft(3, '0')}$ext';
        final dest = p.join(chapDir, fileName);
        if (!File(dest).existsSync()) {
          await _scraper.downloadBinaryAtomic(imgUrl, dest, referer: referer);
        }
      }
    }

    await Future.wait(List.generate(concurrency, (_) => worker()));
  }
}
