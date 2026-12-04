import 'dart:convert';
import 'dart:io';
import 'dart:isolate';

import 'package:archive/archive_io.dart';
import 'package:path/path.dart' as p;

import '../models/library_models.dart';

class ComicChapterData {
  final String title;
  final List<String> pagePaths;

  const ComicChapterData({
    required this.title,
    required this.pagePaths,
  });
}

class ComicBookData {
  final String title;
  final List<ComicChapterData> chapters;

  const ComicBookData({
    required this.title,
    required this.chapters,
  });

  int get totalPages => chapters.fold(0, (sum, c) => sum + c.pagePaths.length);
}

class ComicArchiveReader {
  static int _naturalCompare(String a, String b) {
    final re = RegExp(r'(\d+)|(\D+)');
    final ma = re.allMatches(a.toLowerCase()).toList();
    final mb = re.allMatches(b.toLowerCase()).toList();
    final len = ma.length < mb.length ? ma.length : mb.length;
    for (var i = 0; i < len; i++) {
      final sa = ma[i].group(0)!;
      final sb = mb[i].group(0)!;
      final na = int.tryParse(sa);
      final nb = int.tryParse(sb);
      if (na != null && nb != null) {
        final cmp = na.compareTo(nb);
        if (cmp != 0) return cmp;
      } else {
        final cmp = sa.compareTo(sb);
        if (cmp != 0) return cmp;
      }
    }
    return ma.length.compareTo(mb.length);
  }

  static Future<ComicBookData> load(String path) async {
    return Isolate.run(() => _loadSync(path));
  }

  static ComicBookData _loadSync(String path) {
    final type = FileSystemEntity.typeSync(path);
    if (type == FileSystemEntityType.directory) {
      return _loadFolderSync(path);
    }

    final ext = p.extension(path).toLowerCase();
    if (ext == '.zip' || ext == '.cbz' || ext == '.mobi') {
      return _loadZipCbzMobiSync(path);
    }
    if (ext == '.pdf') {
      return _loadPdfSync(path);
    }
    if (LibraryFileTypes.imageExts.contains(ext)) {
      return _loadFolderSync(p.dirname(path));
    }

    return ComicBookData(title: p.basename(path), chapters: const []);
  }

  static ComicBookData _loadFolderSync(String dirPath) {
    final root = Directory(dirPath);
    if (!root.existsSync()) {
      return ComicBookData(title: p.basename(dirPath), chapters: const []);
    }

    final chapters = <ComicChapterData>[];
    final subDirs = <Directory>[];
    final rootImages = <String>[];

    for (final entity in root.listSync(followLinks: false)) {
      if (entity is Directory) {
        subDirs.add(entity);
      } else if (entity is File &&
          LibraryFileTypes.imageExts.contains(p.extension(entity.path).toLowerCase())) {
        rootImages.add(entity.path);
      }
    }

    subDirs.sort((a, b) => _naturalCompare(p.basename(a.path), p.basename(b.path)));
    for (final sub in subDirs) {
      final imgs = <String>[];
      for (final f in sub.listSync(recursive: true, followLinks: false)) {
        if (f is File &&
            LibraryFileTypes.imageExts.contains(p.extension(f.path).toLowerCase())) {
          imgs.add(f.path);
        }
      }
      imgs.sort(_naturalCompare);
      if (imgs.isNotEmpty) {
        chapters.add(ComicChapterData(title: p.basename(sub.path), pagePaths: imgs));
      }
    }

    if (rootImages.isNotEmpty) {
      rootImages.sort(_naturalCompare);
      chapters.add(ComicChapterData(title: p.basename(dirPath), pagePaths: rootImages));
    }

    return ComicBookData(title: p.basename(dirPath), chapters: chapters);
  }

  static ComicBookData _loadZipCbzMobiSync(String archivePath) {
    final grouped = <String, List<String>>{};
    final rootName = p.basenameWithoutExtension(archivePath);

    try {
      final input = InputFileStream(archivePath);
      try {
        final archive = ZipDecoder().decodeStream(input);
        for (final entry in archive) {
          if (!entry.isFile) continue;
          final normName = entry.name.replaceAll('\\', '/');
          final ext = p.extension(normName).toLowerCase();
          if (!LibraryFileTypes.imageExts.contains(ext)) continue;

          final parts = normName.split('/').where((s) => s.isNotEmpty).toList();
          final chapName = parts.length >= 2 ? parts[parts.length - 2] : rootName;
          // Lưu dưới dạng "archive://<archivePath>|<entryName>" để giải nén lười (on-demand)
          grouped.putIfAbsent(chapName, () => []).add('archive://$archivePath|${entry.name}');
        }
      } finally {
        input.closeSync();
      }
    } catch (_) {}

    if (grouped.isEmpty && p.extension(archivePath).toLowerCase() == '.mobi') {
        final cacheRoot = Directory(p.join(
          Directory.systemTemp.path,
          'gmtpc_reader_mobi',
          '${p.basenameWithoutExtension(archivePath)}_${File(archivePath).lengthSync()}',
        ));
        if (!cacheRoot.existsSync() || cacheRoot.listSync().isEmpty) {
          cacheRoot.createSync(recursive: true);
          final bytes = File(archivePath).readAsBytesSync();
          var imgIdx = 0;
          var i = 0;
          while (i + 3 < bytes.length) {
            if (bytes[i] == 0xFF && bytes[i + 1] == 0xD8 && (bytes[i + 2] == 0xFF || bytes[i + 2] == 0xE0)) {
              var end = i + 3;
              while (end + 1 < bytes.length) {
                if (bytes[end] == 0xFF && bytes[end + 1] == 0xD9) {
                  end += 2;
                  break;
                }
                end++;
              }
              if (end - i > 2048 && end <= bytes.length) {
                final outPath = p.join(cacheRoot.path, 'page_${imgIdx.toString().padLeft(5, '0')}.jpg');
                File(outPath).writeAsBytesSync(bytes.sublist(i, end));
                grouped.putIfAbsent(rootName, () => []).add(outPath);
                imgIdx++;
                i = end;
                continue;
              }
            }
            i++;
          }
        } else {
          final existing = cacheRoot.listSync().whereType<File>().map((f) => f.path).toList()..sort(_naturalCompare);
          if (existing.isNotEmpty) {
            grouped[rootName] = existing;
          }
        }
      }

    final chapKeys = grouped.keys.toList()..sort(_naturalCompare);
    final chapters = <ComicChapterData>[];
    for (final k in chapKeys) {
      final pages = grouped[k]!..sort(_naturalCompare);
      chapters.add(ComicChapterData(title: k, pagePaths: pages));
    }

    return ComicBookData(title: rootName, chapters: chapters);
  }

  /// Giải nén đúng 1 trang ảnh từ ZIP/CBZ/MOBI theo yêu cầu (RAM cực thấp, mở tức thì).
  static Future<List<int>?> readPageBytes(String pageRef) async {
    if (!pageRef.startsWith('archive://')) {
      final f = File(pageRef);
      return await f.exists() ? await f.readAsBytes() : null;
    }
    final raw = pageRef.substring('archive://'.length);
    final sep = raw.lastIndexOf('|');
    if (sep <= 0) return null;
    final archivePath = raw.substring(0, sep);
    final entryName = raw.substring(sep + 1);

    return Isolate.run(() {
      final input = InputFileStream(archivePath);
      try {
        final archive = ZipDecoder().decodeStream(input);
        final entry = archive.findFile(entryName);
        if (entry == null) return null;
        return entry.content;
      } finally {
        input.closeSync();
      }
    });
  }

  static String _decodePdfTitle(String raw) {
    final trimmed = raw.trim();
    if (trimmed.startsWith('<') && trimmed.endsWith('>')) {
      final hex = trimmed.substring(1, trimmed.length - 1).replaceAll(RegExp(r'\s+'), '');
      if (hex.length >= 4 && hex.toUpperCase().startsWith('FEFF')) {
        final codeUnits = <int>[];
        for (var i = 4; i + 3 < hex.length; i += 4) {
          final cu = int.tryParse(hex.substring(i, i + 4), radix: 16);
          if (cu != null) codeUnits.add(cu);
        }
        return String.fromCharCodes(codeUnits);
      }
      return trimmed;
    }

    // Giải mã PDF literal string (...) có thể chứa octal \000 hoặc UTF-16BE BOM (þÿ / 0xFE 0xFF)
    final bytes = <int>[];
    for (var i = 0; i < trimmed.length; i++) {
      final ch = trimmed.codeUnitAt(i);
      if (ch == 0x5C && i + 1 < trimmed.length) {
        final next = trimmed.codeUnitAt(i + 1);
        if (next >= 0x30 && next <= 0x37) {
          var oct = next - 0x30;
          var adv = 1;
          if (i + 2 < trimmed.length && trimmed.codeUnitAt(i + 2) >= 0x30 && trimmed.codeUnitAt(i + 2) <= 0x37) {
            oct = (oct << 3) | (trimmed.codeUnitAt(i + 2) - 0x30);
            adv = 2;
            if (i + 3 < trimmed.length && trimmed.codeUnitAt(i + 3) >= 0x30 && trimmed.codeUnitAt(i + 3) <= 0x37) {
              oct = (oct << 3) | (trimmed.codeUnitAt(i + 3) - 0x30);
              adv = 3;
            }
          }
          bytes.add(oct & 0xFF);
          i += adv;
          continue;
        }
        bytes.add(next);
        i++;
      } else {
        bytes.add(ch & 0xFF);
      }
    }

    if (bytes.length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) {
      final codeUnits = <int>[];
      for (var i = 2; i + 1 < bytes.length; i += 2) {
        codeUnits.add((bytes[i] << 8) | bytes[i + 1]);
      }
      return String.fromCharCodes(codeUnits);
    }
    return utf8.decode(bytes, allowMalformed: true);
  }

  static ComicBookData _loadPdfSync(String pdfPath) {
    final file = File(pdfPath);
    final fileLen = file.lengthSync();
    final cacheRoot = Directory(p.join(
      Directory.systemTemp.path,
      'gmtpc_reader_pdf',
      '${p.basenameWithoutExtension(pdfPath)}_$fileLen',
    ));

    final raf = file.openSync(mode: FileMode.read);
    final outlines = <({String title, int destObjId, String destName})>[];
    final namedDests = <String, int>{};
    final pagePaths = <String>[];
    final pageObjIds = <int>[];

    try {
      // Streaming trích xuất ảnh JPEG + thu thập /Outlines & /Type /Page theo từng chunk 8MB (RAM cực thấp)
      final cacheEmpty = !cacheRoot.existsSync() || cacheRoot.listSync().isEmpty;
      if (cacheEmpty) cacheRoot.createSync(recursive: true);

      const chunkSize = 8 * 1024 * 1024;
      var pos = 0;
      var imgIndex = 0;
      final outlineRe = RegExp(r'<<[\s\S]{0,400}?/Title\s*(\([^)]+\)|<[0-9A-Fa-f\s]+>)[\s\S]{0,200}?/Dest\s*\[(\d+)\s+0\s+R');
      final iTextOutlineRe = RegExp(r'/Dest\(([^)]+)\)[^>]*?/Title\((\([^)]+\)|[^)]+)\)');
      final iTextDestMapRe = RegExp(r'\((iText\d+)\)\s*\[(\d+)\s+0\s+R');
      final pageObjRe = RegExp(r'(\d+)\s+0\s+obj\s*<<[^>]*?/Type\s*/Page\b');
      while (pos < fileLen) {
        final readLen = (pos + chunkSize > fileLen) ? (fileLen - pos) : chunkSize;
        raf.setPositionSync(pos);
        final buf = raf.readSync(readLen);
        final text = latin1.decode(buf, allowInvalid: true);

        for (final m in outlineRe.allMatches(text)) {
          var t = m.group(1) ?? '';
          if (t.startsWith('(') && t.endsWith(')')) {
            t = _decodePdfTitle(t.substring(1, t.length - 1));
          } else {
            t = _decodePdfTitle(t);
          }
          final destId = int.tryParse(m.group(2) ?? '') ?? 0;
          if (t.isNotEmpty && !outlines.any((o) => o.destObjId == destId && o.title == t)) {
            outlines.add((title: t, destObjId: destId, destName: ''));
          }
        }
        for (final m in iTextOutlineRe.allMatches(text)) {
          final dName = m.group(1) ?? '';
          final t = _decodePdfTitle(m.group(2) ?? '');
          if (t.isNotEmpty && dName.isNotEmpty && !outlines.any((o) => o.destName == dName)) {
            outlines.add((title: t, destObjId: 0, destName: dName));
          }
        }
        for (final m in iTextDestMapRe.allMatches(text)) {
          final dName = m.group(1) ?? '';
          final pid = int.tryParse(m.group(2) ?? '') ?? 0;
          if (dName.isNotEmpty && pid > 0) namedDests[dName] = pid;
        }

        for (final pm in pageObjRe.allMatches(text)) {
          final pid = int.tryParse(pm.group(1) ?? '') ?? 0;
          if (pid > 0 && (pageObjIds.isEmpty || pageObjIds.last != pid)) {
            pageObjIds.add(pid);
          }
        }

        if (cacheEmpty) {
          var searchPos = 0;
          var lastConsumed = 0;
          while (true) {
            final dctPos = text.indexOf('/DCTDecode', searchPos);
            if (dctPos == -1) break;
            final streamPos = text.indexOf('stream', dctPos);
            if (streamPos == -1) break;
            var dataStart = streamPos + 6;
            if (dataStart < buf.length && buf[dataStart] == 0x0D) dataStart++;
            if (dataStart < buf.length && buf[dataStart] == 0x0A) dataStart++;

            final endStreamPos = text.indexOf('endstream', dataStart);
            if (endStreamPos == -1) break;

            var dataEnd = endStreamPos;
            while (dataEnd > dataStart && (buf[dataEnd - 1] == 0x0A || buf[dataEnd - 1] == 0x0D)) {
              dataEnd--;
            }

            if (dataEnd > dataStart + 4 && buf[dataStart] == 0xFF && buf[dataStart + 1] == 0xD8) {
              final outPath = p.join(cacheRoot.path, 'page_${imgIndex.toString().padLeft(5, '0')}.jpg');
              File(outPath).writeAsBytesSync(buf.sublist(dataStart, dataEnd));
              pagePaths.add(outPath);
              imgIndex++;
            }
            lastConsumed = endStreamPos + 9;
            searchPos = lastConsumed;
          }
          if (pos + readLen >= fileLen) break;
          pos += lastConsumed > 0 ? lastConsumed : (readLen - 65536).clamp(1, readLen);
        } else {
          if (pos + readLen >= fileLen) break;
          pos += (readLen - 65536).clamp(1, readLen);
        }
      }

      if (!cacheEmpty) {
        for (final f in cacheRoot.listSync().whereType<File>()) {
          pagePaths.add(f.path);
        }
        pagePaths.sort(_naturalCompare);
      }
    } finally {
      raf.closeSync();
    }

    if (pagePaths.isEmpty) {
      return ComicBookData(title: p.basenameWithoutExtension(pdfPath), chapters: const []);
    }

    if (outlines.length <= 1) {
      return ComicBookData(
        title: p.basenameWithoutExtension(pdfPath),
        chapters: [
          ComicChapterData(
            title: outlines.isNotEmpty ? outlines.first.title : p.basenameWithoutExtension(pdfPath),
            pagePaths: pagePaths,
          ),
        ],
      );
    }

    // Map chính xác từng /Dest [PageObjId 0 R] sang chỉ số trang thực tế
    final objIdToPageIdx = <int, int>{};
    for (var i = 0; i < pageObjIds.length && i < pagePaths.length; i++) {
      objIdToPageIdx[pageObjIds[i]] = i;
    }

    final chapters = <ComicChapterData>[];
    for (var i = 0; i < outlines.length; i++) {
      final pid = outlines[i].destObjId > 0
          ? outlines[i].destObjId
          : (namedDests[outlines[i].destName] ?? 0);
      final nextPid = (i + 1 < outlines.length)
          ? (outlines[i + 1].destObjId > 0
              ? outlines[i + 1].destObjId
              : (namedDests[outlines[i + 1].destName] ?? 0))
          : 0;
      final start = objIdToPageIdx[pid] ?? ((i * pagePaths.length) ~/ outlines.length);
      final nextStart = (i + 1 < outlines.length)
          ? (objIdToPageIdx[nextPid] ?? (((i + 1) * pagePaths.length) ~/ outlines.length))
          : pagePaths.length;
      final s = start.clamp(0, pagePaths.length);
      final e = nextStart.clamp(s, pagePaths.length);
      if (e > s) {
        chapters.add(ComicChapterData(title: outlines[i].title, pagePaths: pagePaths.sublist(s, e)));
      }
    }

    return ComicBookData(
      title: p.basenameWithoutExtension(pdfPath),
      chapters: chapters,
    );
  }
}
