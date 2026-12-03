import 'package:flutter/material.dart';
import 'package:media_kit/media_kit.dart';

import 'core/theme.dart';
import 'state/app_controller.dart';
import 'ui/main_shell.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  MediaKit.ensureInitialized();
  runApp(ComicMediaApp());
}

class ComicMediaApp extends StatelessWidget {
  final AppController controller;

  ComicMediaApp({super.key, AppController? controller})
      : controller = controller ?? AppController();

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'Comic Media GMTPC',
      debugShowCheckedModeBanner: false,
      theme: buildComicMediaTheme(),
      home: MainShell(controller: controller),
    );
  }
}
