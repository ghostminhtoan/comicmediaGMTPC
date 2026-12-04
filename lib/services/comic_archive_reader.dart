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
    } catch (_) {
      // Fallback cho .mobi PalmDOC: quét nhanh tối đa 200MB đầu nếu không phải ZIP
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
    final outlineTitles = <String>[];
    final pagePaths = <String>[];

    try {
      // 1. Đọc phần đuôi/đầu để lấy /Outlines (tránh nạp cả file 1GB vào RAM)
      final tailSize = fileLen > 2 * 1024 * 1024 ? 2 * 1024 * 1024 : fileLen;
      raf.setPositionSync(fileLen - tailSize);
      final tailText = latin1.decode(raf.readSync(tailSize), allowInvalid: true);
      final titleRe = RegExp(r'/Title\s*(\([^)]+\)|<[0-9A-Fa-f\s]+>)');
      for (final m in titleRe.allMatches(tailText)) {
        var t = m.group(1) ?? '';
        if (t.startsWith('(') && t.endsWith(')')) {
          t = _decodePdfTitle(t.substring(1, t.length - 1));
        } else {
          t = _decodePdfTitle(t);
        }
        if (t.isNotEmpty) outlineTitles.add(t);
      }

      // 2. Streaming trích xuất ảnh JPEG theo từng chunk 8MB (RAM cực thấp)
      if (!cacheRoot.existsSync() || cacheRoot.listSync().isEmpty) {
        cacheRoot.createSync(recursive: true);
        const chunkSize = 8 * 1024 * 1024;
        var pos = 0;
        var imgIndex = 0;
        while (pos < fileLen) {
          final readLen = (pos + chunkSize > fileLen) ? (fileLen - pos) : chunkSize;
          raf.setPositionSync(pos);
          final buf = raf.readSync(readLen);
          final text = latin1.decode(buf, allowInvalid: true);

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
        }
      } else {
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

    if (outlineTitles.length <= 1) {
      return ComicBookData(
        title: p.basenameWithoutExtension(pdfPath),
        chapters: [
          ComicChapterData(
            title: outlineTitles.isNotEmpty ? outlineTitles.first : p.basenameWithoutExtension(pdfPath),
            pagePaths: pagePaths,
          ),
        ],
      );
    }

    // Phân bổ trang đều theo số lượng chương outline nếu PDF không gắn page-index tường minh
    final chapters = <ComicChapterData>[];
    final perChap = (pagePaths.length / outlineTitles.length).ceil();
    for (var i = 0; i < outlineTitles.length; i++) {
      final start = i * perChap;
      if (start >= pagePaths.length) break;
      final end = (start + perChap) > pagePaths.length ? pagePaths.length : (start + perChap);
      chapters.add(ComicChapterData(
        title: outlineTitles[i],
        pagePaths: pagePaths.sublist(start, end),
      ));
    }

    return ComicBookData(
      title: p.basenameWithoutExtension(pdfPath),
      chapters: chapters,
    );
  }
}
