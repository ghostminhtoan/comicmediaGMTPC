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

  static String makeSafeFilename(String input, {int maxLen = 80}) {
    var clean = input
        .replaceAll(RegExp(r'[<>:"/\\|?*\x00-\x1F]'), '_')
        .replaceAll(RegExp(r'\s+'), ' ')
        .trim();
    if (clean.length > maxLen) {
      clean = clean.substring(0, maxLen).trim();
    }
    return clean.isEmpty ? 'untitled' : clean;
  }

  Future<void> saveAutosaveQueue(String workspaceDir, List<ComicQueueItem> queue) async {
    final file = File(p.join(workspaceDir, 'autosave.md'));
    final tmp = File('${file.path}.tmp');
    final buf = StringBuffer('# Comic Media GMTPC Autosave Queue\n\n');
    for (final item in queue) {
      buf.writeln('- [${item.isChecked ? "x" : " "}] ${item.title} | ${item.url} | ${item.subfolder} | ${item.status.name}');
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
    required bool addOrderPrefix,
    required int orderPrefixStart,
    required void Function(String level, String msg) onLog,
    required void Function() onProgress,
  }) async {
    _cancelRequested = false;

    for (var queueIdx = 0; queueIdx < items.length; queueIdx++) {
      final item = items[queueIdx];
      if (_cancelRequested) break;
      if (!item.isChecked || item.status == DownloadStatus.completed) continue;

      item.status = DownloadStatus.downloading;
      item.errorMessage = null;
      item.detailProgressText = 'Đang lấy thông tin truyện...';
      onProgress();

      try {
        onLog('INFO', 'Đang phân tích nguồn [${item.sourceDomain}]: ${item.url}');
        final scraped = await _scraper.fetchComicInfo(item.url, item.sourceDomain);
        if (scraped.coverUrl.isNotEmpty) item.coverUrl = scraped.coverUrl;
        if (scraped.title.isNotEmpty) {
          item.rawTitle = scraped.title;
          item.title = scraped.title;
        }

        if (addOrderPrefix && !item.hasOrderPrefixApplied) {
          final orderNum = queueIdx + (orderPrefixStart > 0 ? orderPrefixStart : 1);
          final prefix = '${orderNum.toString().padLeft(3, '0')}. ';
          item.hasOrderPrefixApplied = true;
          item.appliedOrderNumber = orderNum;
          item.title = '$prefix${item.rawTitle}';
        }

        item.totalChapters = scraped.chapters.length;
        item.completedChapters = 0;
        if (scraped.chapters.isNotEmpty) {
          item.latestChapterText = scraped.chapters.last.title;
        }
        onProgress();

        if (scraped.chapters.isEmpty) {
          onLog('WARN', 'Không tìm thấy chapter nào cho "${item.title}"');
          item.status = DownloadStatus.error;
          item.errorMessage = '0 chapters found';
          item.detailProgressText = 'Lỗi: 0 chương';
          onProgress();
          continue;
        }

        // Cấu trúc thư mục chuẩn Avalonia: <DownloadRoot>/<serverFolder>/<subFolder>/<safeBookName>/<safeChapterName>
        final serverFolder = ScraperService.getServerFolderName(item.sourceDomain, item.url);
        final rawSub = item.subfolder.trim().isEmpty ? '[default]' : item.subfolder.trim();
        final subFolder = makeSafeFilename(rawSub, maxLen: 50);
        final safeBookName = makeSafeFilename(item.title, maxLen: 80);
        final comicDir = p.join(outputRootDir, serverFolder, subFolder, safeBookName);
        await Directory(comicDir).create(recursive: true);

        for (var i = 0; i < scraped.chapters.length; i++) {
          if (_cancelRequested) {
            item.status = DownloadStatus.paused;
            item.detailProgressText = 'Tạm dừng tại ${i + 1}/${scraped.chapters.length}';
            onProgress();
            return;
          }
          final chap = scraped.chapters[i];
          final chapDir = p.join(comicDir, makeSafeFilename(chap.title, maxLen: 80));
          final images = await _scraper.fetchChapterImages(chap.url);
          item.detailProgressText =
              '${chap.title} (${i + 1}/${scraped.chapters.length} • ${images.length} trang)';
          onProgress();

          await _downloadImagesPooled(
            images: images,
            chapDir: chapDir,
            referer: chap.url,
            concurrency: maxThreads.clamp(1, 16),
          );
          item.completedChapters = i + 1;
          onProgress();
        }

        item.status = DownloadStatus.completed;
        item.detailProgressText = 'Hoàn tất (${item.totalChapters} chap)';
        onLog('INFO', 'Hoàn tất tải "${item.title}" -> $comicDir');
      } catch (e) {
        item.status = DownloadStatus.error;
        item.errorMessage = e.toString();
        item.detailProgressText = 'Lỗi: $e';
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
