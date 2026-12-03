import 'dart:convert';
import 'dart:io';

import 'package:path/path.dart' as p;

import '../models/library_models.dart';

class LibraryStoreService {
  final String storeDir;

  LibraryStoreService(this.storeDir);

  Future<void> _atomicWriteJson(String fileName, Object payload) async {
    final target = File(p.join(storeDir, fileName));
    await target.parent.create(recursive: true);
    final tmp = File('${target.path}.tmp_${DateTime.now().microsecondsSinceEpoch}');
    try {
      await tmp.writeAsString(jsonEncode(payload), flush: true);
      if (await target.exists()) await target.delete();
      await tmp.rename(target.path);
    } finally {
      if (await tmp.exists()) {
        try {
          await tmp.delete();
        } catch (_) {}
      }
    }
  }

  Future<List<dynamic>?> _readJsonList(String fileName) async {
    final file = File(p.join(storeDir, fileName));
    if (!await file.exists()) return null;
    try {
      final raw = await file.readAsString();
      final decoded = jsonDecode(raw);
      return decoded is List<dynamic> ? decoded : null;
    } catch (_) {
      return null;
    }
  }

  Future<List<String>> loadPinnedFolders() async {
    final list = await _readJsonList('pinned_folders.json');
    if (list == null) return const [];
    return list.map((e) => e.toString()).where((e) => e.isNotEmpty).toList();
  }

  Future<void> savePinnedFolders(List<String> folders) =>
      _atomicWriteJson('pinned_folders.json', folders);

  Future<List<ReadHistoryEntry>> loadReadHistory() async {
    final list = await _readJsonList('read_history.json');
    if (list == null) return const [];
    return list
        .whereType<Map<String, dynamic>>()
        .map(ReadHistoryEntry.fromJson)
        .toList();
  }

  Future<void> saveReadHistory(List<ReadHistoryEntry> items) =>
      _atomicWriteJson('read_history.json', items.map((e) => e.toJson()).toList());

  Future<List<VideoHistoryEntry>> loadVideoHistory() async {
    final list = await _readJsonList('video_history.json');
    if (list == null) return const [];
    return list
        .whereType<Map<String, dynamic>>()
        .map(VideoHistoryEntry.fromJson)
        .toList();
  }

  Future<void> saveVideoHistory(List<VideoHistoryEntry> items) =>
      _atomicWriteJson('video_history.json', items.map((e) => e.toJson()).toList());

  Future<List<VideoBookmarkEntry>> loadVideoBookmarks() async {
    final list = await _readJsonList('video_bookmarks.json');
    if (list == null) return const [];
    return list
        .whereType<Map<String, dynamic>>()
        .map(VideoBookmarkEntry.fromJson)
        .toList();
  }

  Future<void> saveVideoBookmarks(List<VideoBookmarkEntry> items) =>
      _atomicWriteJson('video_bookmarks.json', items.map((e) => e.toJson()).toList());
}
