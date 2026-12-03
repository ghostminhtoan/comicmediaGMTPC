import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'package:comic_media_gmtpc/main.dart';
import 'package:comic_media_gmtpc/services/download_engine.dart';
import 'package:comic_media_gmtpc/services/file_packer_service.dart';
import 'package:comic_media_gmtpc/services/scraper_service.dart';
import 'package:comic_media_gmtpc/state/app_controller.dart';
import 'package:comic_media_gmtpc/ui/widgets/comic_reader_page.dart';

void main() {
  testWidgets('Comic Media GMTPC renders Sidebar, 5 root tabs, and switches language', (tester) async {
    final controller = AppController();
    await tester.pumpWidget(ComicMediaApp(controller: controller));

    expect(find.text('Comic Media GMTPC'), findsOneWidget);
    expect(find.text('📥 Tải về'), findsWidgets);
    expect(find.text('🌐 Nguồn'), findsWidgets);
    expect(find.text('🛠️ Công cụ'), findsWidgets);
    expect(find.text('📚 Thư viện'), findsWidgets);
    expect(find.text('🔍 Tìm truyện'), findsWidgets);
    expect(find.text('SIDEBAR [ON]'), findsOneWidget);

    await tester.tap(find.text('VI'));
    await tester.pump();
    expect(find.text('EN'), findsOneWidget);
    expect(find.text('📥 Download'), findsWidgets);
  });

  test('Avalonia folder structure & title naming rules', () {
    expect(
      ScraperService.getServerFolderName('truyenqq', 'https://truyenqqko.com/truyen-tranh/nga-lao-ma-than-10514'),
      'truyenqq',
    );
    expect(DownloadEngine.makeSafeFilename('Ngã Lão Ma Thần: Chương 1?'), 'Ngã Lão Ma Thần_ Chương 1_');
  });

  test('FilePackerService packs .cbz, .zip, .mobi, and .pdf with multi-chapter outlines', () async {
    final tmpRoot = await Directory.systemTemp.createTemp('gmtpc_pack_test_');
    try {
      final ch1 = Directory('${tmpRoot.path}/Chapter_01')..createSync();
      final ch2 = Directory('${tmpRoot.path}/Chapter_02')..createSync();
      File('${ch1.path}/001.jpg').writeAsBytesSync([0xFF, 0xD8, 0xFF, 0xD9]);
      File('${ch2.path}/001.jpg').writeAsBytesSync([0xFF, 0xD8, 0xFF, 0xD9]);

      final packer = FilePackerService();
      for (final fmt in PackFormat.values) {
        final outPath = '${tmpRoot.path}/out.${fmt.name}';
        final res = await packer.packComic(sourceDir: tmpRoot.path, outputPath: outPath, format: fmt);
        expect(File(outPath).existsSync(), isTrue);
        expect(res.totalChapters, 2);
        expect(res.totalPages, 2);
      }

      final outlines = await FilePackerService.parsePdfOutlines('${tmpRoot.path}/out.pdf');
      expect(outlines.length, 2);
      expect(outlines[0].title, 'Chapter_01');
      expect(outlines[1].title, 'Chapter_02');
    } finally {
      await tmpRoot.delete(recursive: true);
    }
  });

  testWidgets('ComicReaderPage renders InteractiveViewer, 12-tool bar, and auto-scroll button', (tester) async {
    final controller = AppController();
    await tester.pumpWidget(
      MaterialApp(
        home: ComicReaderPage(controller: controller, comicTitle: 'Test Comic'),
      ),
    );

    expect(find.byType(InteractiveViewer), findsOneWidget);
    expect(find.byType(FloatingActionButton), findsOneWidget);
    expect(find.byTooltip('Chap trước'), findsOneWidget);
    expect(find.byTooltip('Chap sau'), findsOneWidget);
    expect(find.byTooltip('Mục lục'), findsOneWidget);
    expect(find.byTooltip('Webtoon'), findsOneWidget);
    expect(find.byTooltip('2 Trang'), findsOneWidget);
    expect(find.byTooltip('Phóng to'), findsOneWidget);
    expect(find.byTooltip('Thu nhỏ'), findsOneWidget);
    expect(find.byTooltip('Reset Zoom'), findsOneWidget);
    expect(find.byTooltip('Lọc tối'), findsOneWidget);
    expect(find.byTooltip('Auto-Crop'), findsOneWidget);
    expect(find.byTooltip('Xoay 90°'), findsOneWidget);
    expect(find.byTooltip('Cài đặt cuộn'), findsOneWidget);
  });
}
