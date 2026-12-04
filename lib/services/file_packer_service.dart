import 'dart:convert';
import 'dart:io';
import 'dart:isolate';
import 'dart:typed_data';

import 'package:archive/archive_io.dart';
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

class _JpegInfo {
  final int width;
  final int height;
  final int components;

  const _JpegInfo(this.width, this.height, this.components);
}

class FilePackerService {
  static Future<List<PdfChapterOutline>> parsePdfOutlines(String pdfPath) async {
    final file = File(pdfPath);
    if (!await file.exists()) return const [];
    final bytes = await file.readAsBytes();
    final text = latin1.decode(bytes, allowInvalid: true);
    final regex = RegExp(r'/Title\s*\(([^)]+)\)\s*/Parent\s+\d+\s+0\s+R');
    final outlines = <PdfChapterOutline>[];
    var idx = 0;
    for (final m in regex.allMatches(text)) {
      outlines.add(PdfChapterOutline(title: m.group(1) ?? 'Chapter ${idx + 1}', startPageIndex: idx));
      idx++;
    }
    return outlines;
  }

  Future<PackResult> packComic({
    required String sourceDir,
    required String outputPath,
    required PackFormat format,
    int compressionLevel = 6,
  }) async {
    return Isolate.run(() => _packComicSync(
          sourceDir: sourceDir,
          outputPath: outputPath,
          format: format,
          compressionLevel: compressionLevel,
        ));
  }

  static PackResult _packComicSync({
    required String sourceDir,
    required String outputPath,
    required PackFormat format,
    int compressionLevel = 6,
  }) {
    final chapters = _collectChaptersSync(sourceDir);
    if (chapters.isEmpty) {
      throw FileSystemException('Không tìm thấy ảnh nào trong thư mục nguồn', sourceDir);
    }

    switch (format) {
      case PackFormat.cbz:
      case PackFormat.zip:
        return _packZipOrCbzStreaming(chapters, outputPath, compressionLevel);
      case PackFormat.pdf:
        return _packPdfStreamingWithOutlines(chapters, outputPath);
      case PackFormat.mobi:
        return _packMobiSync(chapters, outputPath);
    }
  }

  static Map<String, List<File>> _collectChaptersSync(String sourceDir) {
    final root = Directory(sourceDir);
    if (!root.existsSync()) {
      throw FileSystemException('Thư mục nguồn không tồn tại', sourceDir);
    }

    final result = <String, List<File>>{};
    final subDirs = <Directory>[];
    final rootImages = <File>[];

    for (final entity in root.listSync(followLinks: false)) {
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
      for (final f in dir.listSync(recursive: true, followLinks: false)) {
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

  /// Streaming ZIP/CBZ: ghi trực tiếp từng file ra đĩa, không nạp toàn bộ ảnh vào RAM.
  static PackResult _packZipOrCbzStreaming(
    Map<String, List<File>> chapters,
    String outputPath,
    int compressionLevel,
  ) {
    final outFile = File(outputPath);
    outFile.parent.createSync(recursive: true);
    final tmpPath = '$outputPath.tmp_${DateTime.now().microsecondsSinceEpoch}';

    final encoder = ZipFileEncoder();
    encoder.create(tmpPath, level: compressionLevel <= 0 ? DeflateLevel.none : DeflateLevel.bestSpeed);
    var totalPages = 0;
    try {
      for (final entry in chapters.entries) {
        final chapName = entry.key;
        for (final file in entry.value) {
          final relName = '$chapName/${p.basename(file.path)}';
          encoder.addFileSync(file, relName);
          totalPages++;
        }
      }
    } finally {
      encoder.closeSync();
    }

    final tmpFile = File(tmpPath);
    if (outFile.existsSync()) outFile.deleteSync();
    tmpFile.renameSync(outputPath);

    return PackResult(
      outputPath: outputPath,
      totalChapters: chapters.length,
      totalPages: totalPages,
      sizeBytes: File(outputPath).lengthSync(),
    );
  }

  static _JpegInfo? _parseJpegHeader(Uint8List bytes) {
    if (bytes.length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8) return null;
    var i = 2;
    while (i + 3 < bytes.length) {
      if (bytes[i] != 0xFF) {
        i++;
        continue;
      }
      final marker = bytes[i + 1];
      i += 2;
      if (marker == 0xD8 || marker == 0xD9 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) {
        continue;
      }
      if (i + 1 >= bytes.length) break;
      final segLen = (bytes[i] << 8) | bytes[i + 1];
      if (segLen < 2 || i + segLen > bytes.length) break;

      // SOF0 (0xC0), SOF1 (0xC1), SOF2 (0xC2)
      if (marker == 0xC0 || marker == 0xC1 || marker == 0xC2) {
        if (segLen >= 8) {
          final height = (bytes[i + 3] << 8) | bytes[i + 4];
          final width = (bytes[i + 5] << 8) | bytes[i + 6];
          final components = bytes[i + 7];
          if (width > 0 && height > 0) {
            return _JpegInfo(width, height, components);
          }
        }
        break;
      }
      i += segLen;
    }
    return null;
  }

  /// Streaming PDF 1.4 chuẩn với /Filter /DCTDecode & /Outlines, RAM cực thấp (~20MB).
  static PackResult _packPdfStreamingWithOutlines(
    Map<String, List<File>> chapters,
    String outputPath,
  ) {
    final outFile = File(outputPath);
    outFile.parent.createSync(recursive: true);
    final tmpPath = '$outputPath.tmp_${DateTime.now().microsecondsSinceEpoch}';
    final tmpFile = File(tmpPath);
    final raf = tmpFile.openSync(mode: FileMode.write);

    var cursor = 0;
    void writeBytes(List<int> data) {
      raf.writeFromSync(data);
      cursor += data.length;
    }

    void writeStr(String s) => writeBytes(utf8.encode(s));

    final offsets = <int, int>{};
    var nextId = 1;
    int alloc() => nextId++;

    final catalogId = alloc();
    final pagesId = alloc();
    final outlinesId = alloc();

    final pageIds = <int>[];
    final outlineItems = <({int id, String title, int pageId})>[];
    var totalPages = 0;

    try {
      writeBytes(utf8.encode('%PDF-1.4\n%\xE2\xE3\xCF\xD3\n'));

      for (final entry in chapters.entries) {
        int? firstChapterPageId;
        for (final imgFile in entry.value) {
          final imgBytes = imgFile.readAsBytesSync();
          final jpeg = _parseJpegHeader(imgBytes);
          if (jpeg == null) {
            // Bỏ qua ảnh không phải JPEG hợp lệ để tránh hỏng PDF stream
            continue;
          }

          final imgObjId = alloc();
          final contentObjId = alloc();
          final pageObjId = alloc();

          firstChapterPageId ??= pageObjId;
          pageIds.add(pageObjId);
          totalPages++;

          final colorSpace = jpeg.components == 1
              ? '/DeviceGray'
              : (jpeg.components == 4 ? '/DeviceCMYK' : '/DeviceRGB');

          const pageW = 595.0;
          final pageH = (pageW * jpeg.height / jpeg.width);
          final pageHStr = pageH.toStringAsFixed(2);

          offsets[imgObjId] = cursor;
          writeStr(
            '$imgObjId 0 obj\n'
            '<< /Type /XObject /Subtype /Image /Width ${jpeg.width} /Height ${jpeg.height} '
            '/ColorSpace $colorSpace /BitsPerComponent 8 /Filter /DCTDecode '
            '/Length ${imgBytes.length} >>\nstream\n',
          );
          writeBytes(imgBytes);
          writeStr('\nendstream\nendobj\n');

          final contentStream = 'q 595 0 0 $pageHStr 0 0 cm /Im1 Do Q\n';
          offsets[contentObjId] = cursor;
          writeStr(
            '$contentObjId 0 obj\n'
            '<< /Length ${contentStream.length} >>\nstream\n${contentStream}endstream\nendobj\n',
          );

          offsets[pageObjId] = cursor;
          writeStr(
            '$pageObjId 0 obj\n'
            '<< /Type /Page /Parent $pagesId 0 R /MediaBox [0 0 595 $pageHStr] '
            '/Resources << /XObject << /Im1 $imgObjId 0 R >> >> /Contents $contentObjId 0 R >>\nendobj\n',
          );
        }

        if (firstChapterPageId != null) {
          outlineItems.add((id: alloc(), title: entry.key, pageId: firstChapterPageId));
        }
      }

      if (totalPages == 0) {
        throw const FormatException('Không tìm thấy ảnh JPEG hợp lệ để tạo PDF.');
      }

      final kidsStr = pageIds.map((id) => '$id 0 R').join(' ');
      offsets[pagesId] = cursor;
      writeStr('$pagesId 0 obj\n<< /Type /Pages /Kids [$kidsStr] /Count ${pageIds.length} >>\nendobj\n');

      if (outlineItems.isNotEmpty) {
        offsets[outlinesId] = cursor;
        writeStr(
          '$outlinesId 0 obj\n<< /Type /Outlines /First ${outlineItems.first.id} 0 R '
          '/Last ${outlineItems.last.id} 0 R /Count ${outlineItems.length} >>\nendobj\n',
        );
        for (var i = 0; i < outlineItems.length; i++) {
          final cur = outlineItems[i];
          final prev = i > 0 ? '/Prev ${outlineItems[i - 1].id} 0 R ' : '';
          final next = i + 1 < outlineItems.length ? '/Next ${outlineItems[i + 1].id} 0 R ' : '';
          final safeTitle = cur.title.replaceAll('(', '[').replaceAll(')', ']');
          offsets[cur.id] = cursor;
          writeStr(
            '$cur.id 0 obj\n<< /Title ($safeTitle) /Parent $outlinesId 0 R '
            '$prev$next/Dest [${cur.pageId} 0 R /Fit] >>\nendobj\n',
          );
        }
        offsets[catalogId] = cursor;
        writeStr(
          '$catalogId 0 obj\n<< /Type /Catalog /Pages $pagesId 0 R /Outlines $outlinesId 0 R /PageMode /UseOutlines >>\nendobj\n',
        );
      } else {
        offsets[catalogId] = cursor;
        writeStr('$catalogId 0 obj\n<< /Type /Catalog /Pages $pagesId 0 R >>\nendobj\n');
      }

      final xrefPos = cursor;
      final totalObjs = nextId;
      writeStr('xref\n0 $totalObjs\n0000000000 65535 f \n');
      for (var id = 1; id < totalObjs; id++) {
        final off = (offsets[id] ?? 0).toString().padLeft(10, '0');
        writeStr('$off 00000 n \n');
      }
      writeStr('trailer\n<< /Size $totalObjs /Root $catalogId 0 R >>\nstartxref\n$xrefPos\n%%EOF\n');
    } finally {
      raf.closeSync();
    }

    if (outFile.existsSync()) outFile.deleteSync();
    tmpFile.renameSync(outputPath);

    return PackResult(
      outputPath: outputPath,
      totalChapters: chapters.length,
      totalPages: totalPages,
      sizeBytes: File(outputPath).lengthSync(),
    );
  }

  /// Tạo gói MOBI/HTML-bundle nhẹ nhàng (streaming).
  static PackResult _packMobiSync(
    Map<String, List<File>> chapters,
    String outputPath,
  ) {
    final outFile = File(outputPath);
    outFile.parent.createSync(recursive: true);
    final tmpPath = '$outputPath.tmp_${DateTime.now().microsecondsSinceEpoch}';
    final encoder = ZipFileEncoder();
    encoder.create(tmpPath, level: DeflateLevel.bestSpeed);

    var totalPages = 0;
    final opf = StringBuffer()
      ..writeln('<?xml version="1.0" encoding="utf-8"?>')
      ..writeln('<package xmlns="http://www.idpf.org/2007/opf" version="2.0">')
      ..writeln('  <metadata><dc:title xmlns:dc="http://purl.org/dc/elements/1.1/">${p.basenameWithoutExtension(outputPath)}</dc:title></metadata>')
      ..writeln('  <manifest>');

    try {
      for (final entry in chapters.entries) {
        for (final file in entry.value) {
          final rel = '${entry.key}/${p.basename(file.path)}';
          encoder.addFileSync(file, rel);
          opf.writeln('    <item id="p$totalPages" href="$rel" media-type="image/jpeg"/>');
          totalPages++;
        }
      }
      opf.writeln('  </manifest></package>');
      encoder.addArchiveFile(ArchiveFile('content.opf', opf.length, utf8.encode(opf.toString())));
    } finally {
      encoder.closeSync();
    }

    final tmpFile = File(tmpPath);
    if (outFile.existsSync()) outFile.deleteSync();
    tmpFile.renameSync(outputPath);

    return PackResult(
      outputPath: outputPath,
      totalChapters: chapters.length,
      totalPages: totalPages,
      sizeBytes: File(outputPath).lengthSync(),
    );
  }
}
