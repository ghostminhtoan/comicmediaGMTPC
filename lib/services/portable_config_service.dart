import 'dart:convert';
import 'dart:io';

import 'package:path/path.dart' as p;

import '../models/comic_models.dart';

class PortableConfigService {
  late final String portableDir;

  static String resolveAppRootDir() {
    if (Platform.isWindows || Platform.isLinux) {
      final envRoot = Platform.environment['COMIC_MEDIA_ROOT'];
      if (envRoot != null && envRoot.trim().isNotEmpty) {
        return envRoot.trim();
      }
      final exeDir = File(Platform.resolvedExecutable).parent.path;
      if (p.basename(exeDir).toLowerCase() == 'bin' &&
          p.basename(p.dirname(exeDir)).toLowerCase() == '.portable ComicMediaGMTPC') {
        return p.dirname(p.dirname(exeDir));
      }
      return exeDir;
    }
    return Directory.current.path;
  }

  PortableConfigService() {
    if (Platform.isWindows || Platform.isLinux) {
      portableDir = p.join(resolveAppRootDir(), '.portable ComicMediaGMTPC');
    } else {
      portableDir = p.join(Directory.systemTemp.path, 'comic_media_gmtpc_portable');
    }
  }

  String get metaDir => p.join(portableDir, 'meta');
  String get settingsPath => p.join(portableDir, 'settings.json');
  String get queuePath => p.join(portableDir, 'queue.json');

  Future<void> ensureInitialized() async {
    await Directory(portableDir).create(recursive: true);
    await Directory(metaDir).create(recursive: true);
  }

  Future<void> _atomicWriteJson(String path, Object data) async {
    final file = File(path);
    await file.parent.create(recursive: true);
    final tmp = File('$path.tmp_${DateTime.now().microsecondsSinceEpoch}');
    try {
      await tmp.writeAsString(const JsonEncoder.withIndent('  ').convert(data), flush: true);
      if (await file.exists()) await file.delete();
      await tmp.rename(path);
    } finally {
      if (await tmp.exists()) {
        try {
          await tmp.delete();
        } catch (_) {}
      }
    }
  }

  Future<Map<String, dynamic>?> loadSettings() async {
    final f = File(settingsPath);
    if (!await f.exists()) return null;
    try {
      final decoded = jsonDecode(await f.readAsString());
      return decoded is Map<String, dynamic> ? decoded : null;
    } catch (_) {
      return null;
    }
  }

  Future<void> saveSettings(Map<String, dynamic> settings) =>
      _atomicWriteJson(settingsPath, settings);

  Future<List<ComicQueueItem>> loadQueue() async {
    final f = File(queuePath);
    if (!await f.exists()) return const [];
    try {
      final decoded = jsonDecode(await f.readAsString());
      if (decoded is! List) return const [];
      return decoded.whereType<Map<String, dynamic>>().map((m) {
        final statusName = (m['status'] ?? 'queued').toString();
        final status = DownloadStatus.values.where((e) => e.name == statusName).firstOrNull ??
            DownloadStatus.queued;
        return ComicQueueItem(
          id: (m['id'] ?? '${DateTime.now().microsecondsSinceEpoch}').toString(),
          addedOrder: (m['addedOrder'] as num?)?.toInt() ?? 0,
          title: (m['title'] ?? '').toString(),
          rawTitle: (m['rawTitle'] ?? m['title'] ?? '').toString(),
          url: (m['url'] ?? '').toString(),
          sourceDomain: (m['sourceDomain'] ?? 'unknown').toString(),
          coverUrl: (m['coverUrl'] ?? '').toString(),
          subfolder: (m['subfolder'] ?? '[default]').toString(),
          isSubfolderLocked: m['isSubfolderLocked'] == true,
          hasOrderPrefixApplied: m['hasOrderPrefixApplied'] == true,
          appliedOrderNumber: (m['appliedOrderNumber'] as num?)?.toInt() ?? 0,
          totalChapters: (m['totalChapters'] as num?)?.toInt() ?? 0,
          completedChapters: (m['completedChapters'] as num?)?.toInt() ?? 0,
          latestChapterText: (m['latestChapterText'] ?? '').toString(),
          detailProgressText: (m['detailProgressText'] ?? 'Sẵn sàng').toString(),
          isChecked: m['isChecked'] != false,
          status: status == DownloadStatus.downloading ? DownloadStatus.paused : status,
        );
      }).toList();
    } catch (_) {
      return const [];
    }
  }

  Future<void> saveQueue(List<ComicQueueItem> items) {
    final payload = items
        .map((e) => {
              'id': e.id,
              'addedOrder': e.addedOrder,
              'title': e.title,
              'rawTitle': e.rawTitle,
              'url': e.url,
              'sourceDomain': e.sourceDomain,
              'coverUrl': e.coverUrl,
              'subfolder': e.subfolder,
              'isSubfolderLocked': e.isSubfolderLocked,
              'hasOrderPrefixApplied': e.hasOrderPrefixApplied,
              'appliedOrderNumber': e.appliedOrderNumber,
              'totalChapters': e.totalChapters,
              'completedChapters': e.completedChapters,
              'latestChapterText': e.latestChapterText,
              'detailProgressText': e.detailProgressText,
              'isChecked': e.isChecked,
              'status': e.status.name,
            })
        .toList();
    return _atomicWriteJson(queuePath, payload);
  }
}
