import 'package:flutter/material.dart';
import 'package:media_kit/media_kit.dart';
import 'package:path/path.dart' as p;

import 'core/theme.dart';
import 'services/file_association_service.dart';
import 'state/app_controller.dart';
import 'ui/main_shell.dart';
import 'ui/widgets/comic_reader_page.dart';
import 'ui/widgets/video_player_page.dart';

void main(List<String> args) {
  WidgetsFlutterBinding.ensureInitialized();
  MediaKit.ensureInitialized();
  runApp(ComicMediaApp(
    initialPath: args.isNotEmpty ? args.first : null,
  ));
}

class ComicMediaApp extends StatelessWidget {
  final AppController controller;
  final String? initialPath;

  ComicMediaApp({super.key, AppController? controller, this.initialPath})
      : controller = controller ?? AppController();

  @override
  Widget build(BuildContext context) {
    Widget home = MainShell(controller: controller);
    if (initialPath != null && initialPath!.trim().isNotEmpty) {
      final target = initialPath!.trim();
      final ext = p.extension(target).toLowerCase();
      if (FileAssociationService.mediaExts.contains(ext)) {
        home = VideoPlayerPage(controller: controller, filePath: target);
      } else {
        home = ComicReaderPage(
          controller: controller,
          comicTitle: p.basenameWithoutExtension(target),
          folderPath: target,
        );
      }
    }
    return MaterialApp(
      title: 'Comic Media GMTPC',
      debugShowCheckedModeBanner: false,
      theme: buildComicMediaTheme(),
      home: home,
    );
  }
}
