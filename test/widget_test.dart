import 'package:flutter_test/flutter_test.dart';

import 'package:comic_media_gmtpc/main.dart';
import 'package:comic_media_gmtpc/services/download_engine.dart';
import 'package:comic_media_gmtpc/services/scraper_service.dart';
import 'package:comic_media_gmtpc/state/app_controller.dart';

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
}
