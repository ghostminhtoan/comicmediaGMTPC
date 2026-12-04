import 'dart:io';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:path/path.dart' as p;

import '../../core/theme.dart';
import '../../models/library_models.dart';
import '../../state/app_controller.dart';
import '../widgets/comic_reader_page.dart';
import '../widgets/video_player_page.dart';

class LibraryTab extends StatelessWidget {
  final AppController controller;

  const LibraryTab({super.key, required this.controller});

  Future<void> _pickAndOpenFile(BuildContext context) async {
    final result = await FilePicker.platform.pickFiles(
      type: FileType.custom,
      allowedExtensions: [
        'jpg', 'jpeg', 'png', 'webp', 'bmp', 'gif',
        'mp4', 'mkv', 'webm', 'ts', 'avi', 'mov', 'flv', 'wmv', 'm4v', 'mp3', 'aac', 'ac3',
        'cbz', 'zip', 'cbr', 'rar', 'pdf', 'mobi', 'prc', 'azw', 'azw3',
      ],
    );
    if (result == null || result.files.single.path == null || !context.mounted) return;
    final path = result.files.single.path!;
    final ext = p.extension(path).toLowerCase();
    final kind = LibraryFileTypes.classifyExtension(ext);
    if (kind == LibraryEntryType.video) {
      await Navigator.of(context).push(
        MaterialPageRoute<void>(
          builder: (_) => VideoPlayerPage(controller: controller, filePath: path),
        ),
      );
    } else {
      await Navigator.of(context).push(
        MaterialPageRoute<void>(
          builder: (_) => ComicReaderPage(
            controller: controller,
            comicTitle: p.basename(path),
            folderPath: path,
          ),
        ),
      );
    }
  }

  Future<void> _pickAndPinFolder() async {
    final dir = await FilePicker.platform.getDirectoryPath();
    if (dir == null || dir.isEmpty) return;
    await controller.pinFolder(dir);
    await controller.openDirectoryInLibrary(dir);
  }

  @override
  Widget build(BuildContext context) {
    final isVi = controller.s.isVi;
    final subTabs = [
      '💾 Storage',
      '📂 Directory',
      isVi ? '🕘 History' : '🕘 History',
      isVi ? '🎬 Lịch sử Video' : '🎬 Video History',
      '🔖 Bookmark',
    ];

    return Column(
      children: [
        Container(
          color: AppColors.bgSurface,
          width: double.infinity,
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
          child: Wrap(
            spacing: 6,
            runSpacing: 6,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              ...List.generate(subTabs.length, (i) {
                return ChoiceChip(
                  label: Text(subTabs[i], style: const TextStyle(fontSize: 11.5)),
                  labelPadding: const EdgeInsets.symmetric(horizontal: 6),
                  visualDensity: VisualDensity.compact,
                  selected: controller.librarySubTabIndex == i,
                  onSelected: (_) => controller.setLibrarySubTab(i),
                );
              }),
              OutlinedButton.icon(
                onPressed: () => _pickAndOpenFile(context),
                icon: const Icon(Icons.folder_open, size: 14),
                label: Text(isVi ? 'Mở File / Video' : 'Open File / Video',
                    style: const TextStyle(fontSize: 11)),
              ),
              OutlinedButton.icon(
                onPressed: controller.toggleFloatingPlayer,
                icon: const Icon(Icons.music_note, size: 14),
                label: Text(isVi ? 'Nhạc nền' : 'Media Bar', style: const TextStyle(fontSize: 11)),
              ),
            ],
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: switch (controller.librarySubTabIndex) {
            0 => _buildStorageTab(context),
            1 => _buildDirectoryTab(context),
            2 => _buildReadHistoryTab(context),
            3 => _buildVideoHistoryTab(context),
            _ => _buildBookmarkTab(context),
          },
        ),
      ],
    );
  }

  Widget _buildStorageTab(BuildContext context) {
    final isVi = controller.s.isVi;
    return ListView(
      padding: const EdgeInsets.all(12),
      children: [
        Row(
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            Text(
              isVi ? '📌 Thư Mục Đã Ghim (Pinned)' : '📌 Pinned Folders',
              style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 13.5, color: AppColors.accent),
            ),
            FilledButton.icon(
              onPressed: _pickAndPinFolder,
              icon: const Icon(Icons.add, size: 16),
              label: Text(isVi ? 'Thêm Thư Mục' : 'Add Folder', style: const TextStyle(fontSize: 12)),
            ),
          ],
        ),
        const SizedBox(height: 8),
        if (controller.pinnedFolders.isEmpty)
          Card(
            child: ListTile(
              leading: const Icon(Icons.folder_special, color: AppColors.textMuted),
              title: Text(controller.downloadRootDir, style: const TextStyle(fontSize: 13)),
              subtitle: Text(isVi ? 'Thư mục tải mặc định' : 'Default download folder',
                  style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
              onTap: () => controller.openDirectoryInLibrary(controller.downloadRootDir),
            ),
          )
        else
          ...controller.pinnedFolders.map((dir) => Card(
                margin: const EdgeInsets.only(bottom: 6),
                child: ListTile(
                  leading: const Icon(Icons.push_pin, color: AppColors.accent),
                  title: Text(p.basename(dir), style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13)),
                  subtitle: Text(dir, style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                  trailing: IconButton(
                    icon: const Icon(Icons.close, size: 16),
                    onPressed: () => controller.unpinFolder(dir),
                  ),
                  onTap: () => controller.openDirectoryInLibrary(dir),
                ),
              )),
        const SizedBox(height: 16),
        Text(
          isVi ? '💻 Thiết Bị & Ổ Đĩa (Device Drives)' : '💻 Device Drives',
          style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 13.5, color: AppColors.accent),
        ),
        const SizedBox(height: 8),
        Wrap(
          spacing: 10,
          runSpacing: 10,
          children: controller.storageDrives.map((d) {
            return SizedBox(
              width: 220,
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.storage, color: AppColors.accent),
                  title: Text(d.label, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 13)),
                  subtitle: Text(d.path, style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                  onTap: () => controller.openDirectoryInLibrary(d.path),
                ),
              ),
            );
          }).toList(),
        ),
      ],
    );
  }

  Widget _buildDirectoryTab(BuildContext context) {
    final entries = controller.directoryEntries;
    return Column(
      children: [
        Container(
          color: AppColors.bgDeep,
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
          child: Row(
            children: [
              IconButton(
                tooltip: 'Lên thư mục cha',
                icon: const Icon(Icons.arrow_upward, size: 18),
                onPressed: controller.navigateUpDirectory,
              ),
              IconButton(
                tooltip: 'Quét lại',
                icon: const Icon(Icons.refresh, size: 18),
                onPressed: () {
                  if (controller.currentBrowseDir.isNotEmpty) {
                    controller.openDirectoryInLibrary(controller.currentBrowseDir);
                  }
                },
              ),
              Expanded(
                child: Text(
                  controller.currentBrowseDir.isEmpty
                      ? 'Chọn ổ đĩa hoặc thư mục ở tab Storage'
                      : controller.currentBrowseDir,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(fontSize: 12, color: AppColors.textMuted),
                ),
              ),
              const SizedBox(width: 8),
              SizedBox(
                width: 200,
                child: TextField(
                  decoration: const InputDecoration(
                    hintText: 'Tìm file / folder...',
                    isDense: true,
                    prefixIcon: Icon(Icons.search, size: 16),
                  ),
                  onChanged: controller.setLibrarySearchQuery,
                ),
              ),
              if (controller.currentBrowseDir.isNotEmpty) ...[
                const SizedBox(width: 6),
                IconButton(
                  tooltip: 'Ghim thư mục này',
                  icon: const Icon(Icons.push_pin_outlined, size: 18, color: AppColors.accent),
                  onPressed: () => controller.pinFolder(controller.currentBrowseDir),
                ),
                FilledButton.icon(
                  onPressed: () => Navigator.of(context).push(
                    MaterialPageRoute<void>(
                      builder: (_) => ComicReaderPage(
                        controller: controller,
                        comicTitle: p.basename(controller.currentBrowseDir),
                        folderPath: controller.currentBrowseDir,
                      ),
                    ),
                  ),
                  icon: const Icon(Icons.menu_book, size: 15),
                  label: const Text('Đọc thư mục', style: TextStyle(fontSize: 11.5)),
                ),
              ],
            ],
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: entries.isEmpty
              ? const Center(child: Text('Thư mục trống hoặc không có file Media/Comic hỗ trợ.', style: TextStyle(color: AppColors.textMuted)))
              : ListView.builder(
                  padding: const EdgeInsets.all(8),
                  itemCount: entries.length,
                  itemBuilder: (_, idx) {
                    final item = entries[idx];
                    final icon = switch (item.type) {
                      LibraryEntryType.folder => const Icon(Icons.folder, color: AppColors.warning),
                      LibraryEntryType.image => const Icon(Icons.image, color: AppColors.success),
                      LibraryEntryType.video => const Icon(Icons.play_circle_fill, color: AppColors.accent),
                      LibraryEntryType.archive => const Icon(Icons.archive, color: Colors.purpleAccent),
                      LibraryEntryType.document => const Icon(Icons.picture_as_pdf, color: Colors.redAccent),
                    };
                    return Card(
                      margin: const EdgeInsets.only(bottom: 4),
                      child: ListTile(
                        dense: true,
                        leading: icon,
                        title: Text(item.name, style: const TextStyle(fontSize: 13)),
                        trailing: Container(
                          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
                          decoration: BoxDecoration(
                            color: AppColors.bgDeep,
                            borderRadius: BorderRadius.circular(4),
                            border: Border.all(color: AppColors.border),
                          ),
                          child: Text(item.formatBadge, style: const TextStyle(fontSize: 10.5, color: AppColors.accent)),
                        ),
                        onTap: () {
                          if (item.isFolder) {
                            controller.openDirectoryInLibrary(item.fullPath);
                          } else if (item.isVideo) {
                            Navigator.of(context).push(
                              MaterialPageRoute<void>(
                                builder: (_) => VideoPlayerPage(controller: controller, filePath: item.fullPath),
                              ),
                            );
                          } else {
                            Navigator.of(context).push(
                              MaterialPageRoute<void>(
                                builder: (_) => ComicReaderPage(
                                  controller: controller,
                                  comicTitle: item.name,
                                  folderPath: item.fullPath,
                                ),
                              ),
                            );
                          }
                        },
                      ),
                    );
                  },
                ),
        ),
      ],
    );
  }

  String? _findComicThumb(String path) {
    try {
      final hash = path.hashCode.abs().toString();
      final customThumb = File(
        '${Platform.environment['COMIC_MEDIA_ROOT'] ?? Directory.current.path}\\.portable ComicMediaGMTPC\\meta\\thumbs\\$hash.jpg',
      );
      if (customThumb.existsSync()) return customThumb.path;
      final f = File(path);
      if (f.existsSync()) {
        final pdfCache = Directory('${Directory.systemTemp.path}\\gmtpc_reader_pdf\\${f.uri.pathSegments.last.replaceAll(RegExp(r'\.[^.]+$'), '')}_${f.lengthSync()}');
        if (pdfCache.existsSync()) {
          final first = pdfCache.listSync().whereType<File>().firstOrNull;
          if (first != null) return first.path;
        }
      }
      final d = Directory(path);
      if (d.existsSync()) {
        for (final e in d.listSync(recursive: true, followLinks: false)) {
          if (e is File && (e.path.toLowerCase().endsWith('.jpg') || e.path.toLowerCase().endsWith('.png') || e.path.toLowerCase().endsWith('.webp'))) {
            return e.path;
          }
        }
      }
    } catch (_) {}
    return null;
  }

  Widget _buildReadHistoryTab(BuildContext context) {
    final list = controller.readHistory;
    if (list.isEmpty) {
      return const Center(child: Text('Chưa có lịch sử đọc truyện.', style: TextStyle(color: AppColors.textMuted)));
    }
    return ListView.builder(
      padding: const EdgeInsets.all(10),
      itemCount: list.length,
      itemBuilder: (_, idx) {
        final h = list[idx];
        final thumb = _findComicThumb(h.path);
        return Card(
          margin: const EdgeInsets.only(bottom: 6),
          child: ListTile(
            leading: ClipRRect(
              borderRadius: BorderRadius.circular(4),
              child: Container(
                width: 40,
                height: 54,
                color: AppColors.bgDeep,
                child: thumb != null
                    ? Image.file(File(thumb), fit: BoxFit.cover)
                    : const Icon(Icons.menu_book, color: AppColors.accent, size: 20),
              ),
            ),
            title: Text(h.title, style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13)),
            subtitle: Text('${h.path} • Trang ${h.lastPage + 1}/${h.totalPages}',
                style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
            onTap: () => Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) => ComicReaderPage(
                  controller: controller,
                  comicTitle: h.title,
                  folderPath: h.path,
                ),
              ),
            ),
          ),
        );
      },
    );
  }

  Widget _buildVideoHistoryTab(BuildContext context) {
    final list = controller.videoHistory;
    if (list.isEmpty) {
      return const Center(child: Text('Chưa có lịch sử xem Video.', style: TextStyle(color: AppColors.textMuted)));
    }
    return ListView.builder(
      padding: const EdgeInsets.all(10),
      itemCount: list.length,
      itemBuilder: (_, idx) {
        final v = list[idx];
        return Card(
          margin: const EdgeInsets.only(bottom: 6),
          child: ListTile(
            leading: ClipRRect(
              borderRadius: BorderRadius.circular(4),
              child: Container(
                width: 60,
                height: 40,
                color: AppColors.bgDeep,
                child: const Icon(Icons.play_circle_filled, color: AppColors.accent, size: 22),
              ),
            ),
            title: Text(v.fileName, style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13)),
            subtitle: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(v.filePath, maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                const SizedBox(height: 4),
                LinearProgressIndicator(value: v.progress, minHeight: 4),
              ],
            ),
            trailing: Text('${(v.progress * 100).round()}%', style: const TextStyle(fontSize: 12, color: AppColors.accent)),
            onTap: () => Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) => VideoPlayerPage(
                  controller: controller,
                  filePath: v.filePath,
                  initialPositionMs: v.positionMs,
                ),
              ),
            ),
          ),
        );
      },
    );
  }

  Widget _buildBookmarkTab(BuildContext context) {
    final list = controller.videoBookmarks;
    if (list.isEmpty) {
      return const Center(child: Text('Chưa có Bookmark Video nào.', style: TextStyle(color: AppColors.textMuted)));
    }
    return ListView.builder(
      padding: const EdgeInsets.all(10),
      itemCount: list.length,
      itemBuilder: (_, idx) {
        final b = list[idx];
        return Card(
          margin: const EdgeInsets.only(bottom: 6),
          child: ListTile(
            leading: const Icon(Icons.bookmark, color: AppColors.warning),
            title: Text(b.fileName, style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13)),
            subtitle: Text('${b.note} • ${b.filePath}',
                maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
            trailing: IconButton(
              icon: const Icon(Icons.delete_outline, size: 18),
              onPressed: () => controller.removeVideoBookmark(b.id),
            ),
            onTap: () => Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) => VideoPlayerPage(
                  controller: controller,
                  filePath: b.filePath,
                  initialPositionMs: b.positionMs,
                ),
              ),
            ),
          ),
        );
      },
    );
  }
}
