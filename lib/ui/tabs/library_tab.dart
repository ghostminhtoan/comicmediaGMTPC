import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../state/app_controller.dart';
import '../widgets/comic_reader_page.dart';

class LibraryTab extends StatelessWidget {
  final AppController controller;

  const LibraryTab({super.key, required this.controller});

  @override
  Widget build(BuildContext context) {
    final s = controller.s;
    return Column(
      children: [
        Container(
          color: AppColors.bgSurface,
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
          child: Row(
            children: [
              const Icon(Icons.video_library_outlined, size: 18, color: AppColors.accent),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  s.isVi
                      ? 'Shared Media Engine & Kho Truyện Offline (${controller.library.length})'
                      : 'Shared Media Engine & Offline Library (${controller.library.length})',
                  style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13),
                ),
              ),
              OutlinedButton.icon(
                onPressed: controller.toggleFloatingPlayer,
                icon: const Icon(Icons.music_note, size: 16),
                label: Text(s.isVi ? 'Nhạc nền' : 'Media Bar', style: const TextStyle(fontSize: 12)),
              ),
            ],
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: ListView.builder(
            padding: const EdgeInsets.all(12),
            itemCount: controller.library.length,
            itemBuilder: (_, idx) {
              final comic = controller.library[idx];
              return Card(
                margin: const EdgeInsets.only(bottom: 8),
                child: ListTile(
                  leading: const Icon(Icons.menu_book_rounded, color: AppColors.accent, size: 30),
                  title: Text(comic.title, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 14)),
                  subtitle: Text(
                    '${comic.folderPath} • ${comic.chapterCount} chaps • Last: Ch.${comic.lastReadChapter}',
                    style: const TextStyle(fontSize: 12, color: AppColors.textMuted),
                  ),
                  trailing: FilledButton.icon(
                    onPressed: () {
                      Navigator.of(context).push(
                        MaterialPageRoute<void>(
                          builder: (_) => ComicReaderPage(
                            controller: controller,
                            comicTitle: comic.title,
                          ),
                        ),
                      );
                    },
                    icon: const Icon(Icons.chrome_reader_mode, size: 16),
                    label: Text(s.openReader, style: const TextStyle(fontSize: 12)),
                  ),
                ),
              );
            },
          ),
        ),
      ],
    );
  }
}
