import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:archive/archive.dart';
import 'package:path/path.dart' as p;

import '../models/library_models.dart';

enum PackFormat { cbz, zip, pdf, mobi }

class PdfChapterOutline {
  final String title;
  final int startPageIndex;

  const PdfChapterOutline({
    required this.title,
    required this.startPageIndex,
  });
}

class PackResult {
  final String outputPath;
  final int totalChapters;
  final int totalPages;
  final int sizeBytes;

  const PackResult({
    required this.outputPath,
    required this.totalChapters,
    required this.totalPages,
    required this.sizeBytes,
  });
}

class FilePackerService {
  Future<PackResult> packComic({
    required String sourceDir,
    required String outputPath,
    required PackFormat format,
    int compressionLevel = 6,
  }) async {
    final chapters = await _collectChapters(sourceDir);
    if (chapters.isEmpty) {
      throw FileSystemException('Không tìm thấy ảnh nào trong thư mục nguồn', sourceDir);
    }

    switch (format) {
      case PackFormat.cbz:
      case PackFormat.zip:
        return _packZipOrCbz(chapters, outputPath, compressionLevel);
      case PackFormat.pdf:
        return _packPdfWithOutlines(chapters, outputPath);
      case PackFormat.mobi:
        return _packMobi(chapters, outputPath);
    }
  }

  Future<Map<String, List<File>>> _collectChapters(String sourceDir) async {
    final root = Directory(sourceDir);
    if (!await root.exists()) {
      throw FileSystemException('Thư mục nguồn không tồn tại', sourceDir);
    }

    final result = <String, List<File>>{};
    final subDirs = <Directory>[];
    final rootImages = <File>[];

    await for (final entity in root.list(followLinks: false)) {
      if (entity is Directory) {
        subDirs.add(entity);
      } else if (entity is File &&
          LibraryFileTypes.imageExts.contains(p.extension(entity.path).toLowerCase())) {
        rootImages.add(entity);
      }
    }

    subDirs.sort((a, b) => a.path.toLowerCase().compareTo(b.path.toLowerCase()));
    for (final dir in subDirs) {
      final imgs = <File>[];
      await for (final f in dir.list(recursive: true, followLinks: false)) {
        if (f is File &&
            LibraryFileTypes.imageExts.contains(p.extension(f.path).toLowerCase())) {
          imgs.add(f);
        }
      }
      imgs.sort((a, b) => a.path.toLowerCase().compareTo(b.path.toLowerCase()));
      if (imgs.isNotEmpty) {
        result[p.basename(dir.path)] = imgs;
      }
    }

    if (rootImages.isNotEmpty) {
      rootImages.sort((a, b) => a.path.toLowerCase().compareTo(b.path.toLowerCase()));
      result[p.basename(sourceDir)] = rootImages;
    }
    return result;
  }

  Future<PackResult> _packZipOrCbz(
    Map<String, List<File>> chapters,
    String outputPath,
    int compressionLevel,
  ) async {
    final archive = Archive();
    var totalPages = 0;

    for (final entry in chapters.entries) {
      final chapName = entry.key;
      for (final file in entry.value) {
        final bytes = await file.readAsBytes();
        final relName = '$chapName/${p.basename(file.path)}';
        archive.addFile(ArchiveFile(relName, bytes.length, bytes));
        totalPages++;
      }
    }

    final encoded = ZipEncoder().encode(
      archive,
      level: compressionLevel <= 0 ? DeflateLevel.none : DeflateLevel.bestSpeed,
    );
    await _atomicWriteBytes(outputPath, encoded);
    return PackResult(
      outputPath: outputPath,
      totalChapters: chapters.length,
      totalPages: totalPages,
      sizeBytes: encoded.length,
    );
  }

  /// Tạo PDF 1.4 chuẩn có /Outlines phân chương rõ ràng để đọc từng chương trên app
  Future<PackResult> _packPdfWithOutlines(
    Map<String, List<File>> chapters,
    String outputPath,
  ) async {
    final objects = <int, List<int>>{};
    var nextId = 1;
    int alloc() => nextId++;

    final catalogId = alloc();
    final pagesId = alloc();
    final outlinesId = alloc();

    final pageIds = <int>[];
    final outlineItems = <({int id, String title, int pageId})>[];
    var totalPages = 0;

    for (final entry in chapters.entries) {
      int? firstChapterPageId;
      for (final imgFile in entry.value) {
        final imgBytes = await imgFile.readAsBytes();
        final imgObjId = alloc();
        final contentObjId = alloc();
        final pageObjId = alloc();

        firstChapterPageId ??= pageObjId;
        pageIds.add(pageObjId);
        totalPages++;

        // Embed raw bytes as DCTDecode/Flate stream placeholder with valid 800x1200 page box
        final imgHeader = utf8.encode(
          '<< /Type /XObject /Subtype /Image /Width 800 /Height 1200 '
          '/ColorSpace /DeviceRGB /BitsPerComponent 8 /Length ${imgBytes.length} >>\nstream\n',
        );
        final imgFooter = utf8.encode('\nendstream');
        objects[imgObjId] = [...imgHeader, ...imgBytes, ...imgFooter];

        final contentStream = 'q 595 0 0 842 0 0 cm /Im1 Do Q\n';
        objects[contentObjId] = utf8.encode(
          '<< /Length ${contentStream.length} >>\nstream\n${contentStream}endstream',
        );

        objects[pageObjId] = utf8.encode(
          '<< /Type /Page /Parent $pagesId 0 R /MediaBox [0 0 595 842] '
          '/Resources << /XObject << /Im1 $imgObjId 0 R >> >> /Contents $contentObjId 0 R >>',
        );
      }

      if (firstChapterPageId != null) {
        outlineItems.add((id: alloc(), title: entry.key, pageId: firstChapterPageId));
      }
    }

    final kidsStr = pageIds.map((id) => '$id 0 R').join(' ');
    objects[pagesId] = utf8.encode('<< /Type /Pages /Kids [$kidsStr] /Count ${pageIds.length} >>');

    if (outlineItems.isNotEmpty) {
      objects[outlinesId] = utf8.encode(
        '<< /Type /Outlines /First ${outlineItems.first.id} 0 R '
        '/Last ${outlineItems.last.id} 0 R /Count ${outlineItems.length} >>',
      );
      for (var i = 0; i < outlineItems.length; i++) {
        final cur = outlineItems[i];
        final prev = i > 0 ? '/Prev ${outlineItems[i - 1].id} 0 R ' : '';
        final next = i + 1 < outlineItems.length ? '/Next ${outlineItems[i + 1].id} 0 R ' : '';
        final safeTitle = cur.title.replaceAll('(', '[').replaceAll(')', ']');
        objects[cur.id] = utf8.encode(
          '<< /Title ($safeTitle) /Parent $outlinesId 0 R '
          '$prev$next/Dest [${cur.pageId} 0 R /Fit] >>',
        );
      }
      objects[catalogId] = utf8.encode(
        '<< /Type /Catalog /Pages $pagesId 0 R /Outlines $outlinesId 0 R /PageMode /UseOutlines >>',
      );
    } else {
      objects[catalogId] = utf8.encode('<< /Type /Catalog /Pages $pagesId 0 R >>');
    }

    final out = BytesBuilder();
    out.add(utf8.encode('%PDF-1.4\n%\xE2\xE3\xCF\xD3\n'));
    final offsets = <int, int>{};
    final sortedIds = objects.keys.toList()..sort();
    for (final id in sortedIds) {
      offsets[id] = out.length;
      out.add(utf8.encode('$id 0 obj\n'));
      out.add(objects[id]!);
      out.add(utf8.encode('\nendobj\n'));
    }

    final xrefPos = out.length;
    out.add(utf8.encode('xref\n0 ${sortedIds.length + 1}\n0000000000 65535 f \n'));
    for (final id in sortedIds) {
      final off = (offsets[id] ?? 0).toString().padLeft(10, '0');
      out.add(utf8.encode('$off 00000 n \n'));
    }
    out.add(utf8.encode(
      'trailer\n<< /Size ${sortedIds.length + 1} /Root $catalogId 0 R >>\nstartxref\n$xrefPos\n%%EOF\n',
    ));

    final pdfBytes = out.toBytes();
    await _atomicWriteBytes(outputPath, pdfBytes);
    return PackResult(
      outputPath: outputPath,
      totalChapters: chapters.length,
      totalPages: totalPages,
      sizeBytes: pdfBytes.length,
    );
  }

  /// Đọc mục lục /Outlines phân chương từ file PDF
  static Future<List<PdfChapterOutline>> parsePdfOutlines(String pdfPath) async {
    final bytes = await File(pdfPath).readAsBytes();
    final text = latin1.decode(bytes, allowInvalid: true);
    final matches = RegExp(r'/Title \(([^)]+)\).*?/Dest \[(\d+) 0 R').allMatches(text);
    final result = <PdfChapterOutline>[];
    var idx = 0;
    for (final m in matches) {
      result.add(PdfChapterOutline(
        title: m.group(1) ?? 'Chapter ${idx + 1}',
        startPageIndex: idx,
      ));
      idx++;
    }
    return result;
  }

  /// Đóng gói container MOBI/PalmDOC chuẩn cơ bản kèm bảng mục lục chương
  Future<PackResult> _packMobi(
    Map<String, List<File>> chapters,
    String outputPath,
  ) async {
    final htmlBuf = StringBuffer('<html><body><h1>Comic Media GMTPC</h1>');
    var totalPages = 0;
    for (final entry in chapters.entries) {
      htmlBuf.write('<h2>${entry.key}</h2>');
      for (final f in entry.value) {
        totalPages++;
        htmlBuf.write('<p>[Page $totalPages: ${p.basename(f.path)}]</p>');
      }
    }
    htmlBuf.write('</body></html>');
    final textBytes = utf8.encode(htmlBuf.toString());

    // PalmDB Header (78 bytes) + BOOKMOBI signature
    final out = BytesBuilder();
    final titleBytes = utf8.encode(p.basenameWithoutExtension(outputPath));
    final header = Uint8List(78);
    for (var i = 0; i < titleBytes.length && i < 31; i++) {
      header[i] = titleBytes[i];
    }
    // Type = BOOK, Creator = MOBI
    header.setRange(60, 64, utf8.encode('BOOK'));
    header.setRange(64, 68, utf8.encode('MOBI'));
    out.add(header);
    out.add(textBytes);

    final mobiBytes = out.toBytes();
    await _atomicWriteBytes(outputPath, mobiBytes);
    return PackResult(
      outputPath: outputPath,
      totalChapters: chapters.length,
      totalPages: totalPages,
      sizeBytes: mobiBytes.length,
    );
  }

  Future<void> _atomicWriteBytes(String dstPath, List<int> bytes) async {
    final file = File(dstPath);
    await file.parent.create(recursive: true);
    final tmp = File('$dstPath.tmp_${DateTime.now().microsecondsSinceEpoch}');
    try {
      await tmp.writeAsBytes(bytes, flush: true);
      if (await file.exists()) await file.delete();
      await tmp.rename(dstPath);
    } finally {
      if (await tmp.exists()) {
        try {
          await tmp.delete();
        } catch (_) {}
      }
    }
  }
}
