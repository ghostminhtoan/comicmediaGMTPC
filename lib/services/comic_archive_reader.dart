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
    final cacheRoot = Directory(p.join(
      Directory.systemTemp.path,
      'gmtpc_reader_cache',
      '${p.basenameWithoutExtension(archivePath)}_${File(archivePath).lengthSync()}',
    ));

    if (!cacheRoot.existsSync() || cacheRoot.listSync().isEmpty) {
      cacheRoot.createSync(recursive: true);
      final input = InputFileStream(archivePath);
      try {
        final archive = ZipDecoder().decodeStream(input);
        for (final entry in archive) {
          if (!entry.isFile) continue;
          final normName = entry.name.replaceAll('\\', '/');
          final ext = p.extension(normName).toLowerCase();
          if (!LibraryFileTypes.imageExts.contains(ext)) continue;

          final outPath = p.joinAll([cacheRoot.path, ...normName.split('/').where((s) => s.isNotEmpty && s != '..')]);
          final outFile = File(outPath);
          outFile.parent.createSync(recursive: true);
          final outStream = OutputFileStream(outPath);
          entry.writeContent(outStream);
          outStream.closeSync();
        }
      } finally {
        input.closeSync();
      }
    }

    final book = _loadFolderSync(cacheRoot.path);
    return ComicBookData(
      title: p.basenameWithoutExtension(archivePath),
      chapters: book.chapters,
    );
  }

  static ComicBookData _loadPdfSync(String pdfPath) {
    final cacheRoot = Directory(p.join(
      Directory.systemTemp.path,
      'gmtpc_reader_pdf',
      '${p.basenameWithoutExtension(pdfPath)}_${File(pdfPath).lengthSync()}',
    ));

    final bytes = File(pdfPath).readAsBytesSync();
    final text = latin1.decode(bytes, allowInvalid: true);

    // 1. Parse chapter outlines (/Title (...) /Parent ... /Dest [N 0 R /Fit])
    final outlineRegex = RegExp(r'/Title\s*\(([^)]+)\)\s*/Parent\s+\d+\s+0\s+R[^\n]*?/Dest\s*\[(\d+)\s+0\s+R');
    final outlineTitles = <String>[];
    for (final m in outlineRegex.allMatches(text)) {
      outlineTitles.add(m.group(1) ?? 'Chương ${outlineTitles.length + 1}');
    }

    // 2. Extract embedded JPEG streams (/Filter /DCTDecode ... stream ... endstream)
    final pagePaths = <String>[];
    if (!cacheRoot.existsSync() || cacheRoot.listSync().isEmpty) {
      cacheRoot.createSync(recursive: true);
      var imgIndex = 0;
      var searchPos = 0;
      while (true) {
        final dctPos = text.indexOf('/DCTDecode', searchPos);
        if (dctPos == -1) break;
        final streamPos = text.indexOf('stream', dctPos);
        if (streamPos == -1) break;
        var dataStart = streamPos + 6;
        if (dataStart < bytes.length && bytes[dataStart] == 0x0D) dataStart++;
        if (dataStart < bytes.length && bytes[dataStart] == 0x0A) dataStart++;

        final endStreamPos = text.indexOf('endstream', dataStart);
        if (endStreamPos == -1) break;

        var dataEnd = endStreamPos;
        while (dataEnd > dataStart && (bytes[dataEnd - 1] == 0x0A || bytes[dataEnd - 1] == 0x0D)) {
          dataEnd--;
        }

        if (dataEnd > dataStart + 4 && bytes[dataStart] == 0xFF && bytes[dataStart + 1] == 0xD8) {
          final outPath = p.join(cacheRoot.path, 'page_${imgIndex.toString().padLeft(5, '0')}.jpg');
          File(outPath).writeAsBytesSync(bytes.sublist(dataStart, dataEnd));
          pagePaths.add(outPath);
          imgIndex++;
        }
        searchPos = endStreamPos + 9;
      }
    } else {
      for (final f in cacheRoot.listSync().whereType<File>()) {
        pagePaths.add(f.path);
      }
      pagePaths.sort(_naturalCompare);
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
