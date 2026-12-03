import 'package:flutter_test/flutter_test.dart';

import 'package:comic_media_gmtpc/main.dart';
import 'package:comic_media_gmtpc/state/app_controller.dart';

void main() {
  testWidgets('Comic Media GMTPC renders all 5 root tabs and switches language', (tester) async {
    final controller = AppController();
    await tester.pumpWidget(ComicMediaApp(controller: controller));

    expect(find.text('Comic Media GMTPC'), findsOneWidget);
    expect(find.text('📥 Tải về'), findsOneWidget);
    expect(find.text('🌐 Nguồn'), findsOneWidget);
    expect(find.text('🛠️ Công cụ'), findsOneWidget);
    expect(find.text('📚 Thư viện'), findsOneWidget);
    expect(find.text('🔍 Tìm truyện'), findsOneWidget);

    await tester.tap(find.text('VI'));
    await tester.pump();
    expect(find.text('EN'), findsOneWidget);
    expect(find.text('📥 Download'), findsOneWidget);
  });
}
