import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/theme.dart';
import '../../models/comic_models.dart';
import '../../state/app_controller.dart';
import 'comic_reader_page.dart';

void showCoverPreviewDialog(BuildContext context, ComicQueueItem item) {
  showDialog<void>(
    context: context,
    builder: (_) => Dialog(
      backgroundColor: AppColors.bgCard,
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 360),
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (item.coverUrl.isNotEmpty)
                ClipRRect(
                  borderRadius: BorderRadius.circular(8),
                  child: Image.network(
                    item.coverUrl,
                    height: 320,
                    fit: BoxFit.contain,
                    errorBuilder: (_, _, _) => const SizedBox(
                      height: 180,
                      child: Icon(Icons.broken_image, size: 48, color: AppColors.textMuted),
                    ),
                  ),
                )
              else
                const SizedBox(
                  height: 160,
                  child: Center(child: Icon(Icons.menu_book, size: 56, color: AppColors.accent)),
                ),
              const SizedBox(height: 10),
              Text(
                item.title,
                textAlign: TextAlign.center,
                style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 15),
              ),
              const SizedBox(height: 4),
              Text(
                '${item.sourceDomain} • ${item.subfolder} • ${item.totalChapters} chap',
                style: const TextStyle(fontSize: 12, color: AppColors.accent),
              ),
              if (item.latestChapterText.isNotEmpty)
                Text(
                  'Mới nhất: ${item.latestChapterText}',
                  style: const TextStyle(fontSize: 11.5, color: AppColors.textMuted),
                ),
              const SizedBox(height: 8),
              TextButton(onPressed: () => Navigator.pop(context), child: const Text('Đóng')),
            ],
          ),
        ),
      ),
    ),
  );
}

Future<void> showComicContextMenu(
  BuildContext context,
  AppController c,
  ComicQueueItem item,
  Offset globalPos,
) async {
  final overlay = Overlay.of(context).context.findRenderObject() as RenderBox;
  final selected = await showMenu<String>(
    context: context,
    position: RelativeRect.fromRect(
      Rect.fromLTWH(globalPos.dx, globalPos.dy, 1, 1),
      Offset.zero & overlay.size,
    ),
    items: const [
      PopupMenuItem(value: 'check', child: Text('✓ Tích chọn truyện này (Check)')),
      PopupMenuItem(value: 'uncheck', child: Text('✗ Bỏ chọn truyện này (Uncheck)')),
      PopupMenuItem(value: 'toggle', child: Text('⇄ Đảo chọn truyện này (Toggle)')),
      PopupMenuDivider(),
      PopupMenuItem(value: 'check_all', child: Text('☑ Chọn tất cả truyện (Check All)')),
      PopupMenuItem(value: 'uncheck_all', child: Text('☐ Bỏ chọn tất cả (Uncheck All)')),
      PopupMenuItem(value: 'invert_all', child: Text('⇄ Đảo chọn tất cả (Invert All)')),
      PopupMenuDivider(),
      PopupMenuItem(value: 'top', child: Text('▲ Đưa lên đầu hàng đợi (Move to Top)')),
      PopupMenuItem(value: 'bottom', child: Text('▼ Đưa xuống cuối hàng đợi (Move to Bottom)')),
      PopupMenuItem(value: 'sort_az', child: Text('🔤 Sắp xếp theo tên alphabet (A-Z)')),
      PopupMenuItem(value: 'restore_order', child: Text('⏮ Khôi phục thứ tự gốc từ web')),
      PopupMenuItem(value: 'reverse', child: Text('🔃 Đảo ngược toàn bộ danh sách')),
      PopupMenuDivider(),
      PopupMenuItem(value: 'search_tab', child: Text('🔍 Đưa tên truyện vào Tab Search')),
      PopupMenuItem(value: 'browser', child: Text('🌐 Mở link trong trình duyệt (Browser)')),
      PopupMenuItem(value: 'open_folder', child: Text('📁 Mở thư mục truyện (Open Folder)')),
      PopupMenuItem(value: 'pack_cbz', child: Text('📦 Đóng gói truyện này (Pack CBZ)')),
      PopupMenuItem(value: 'read_now', child: Text('📖 Đọc truyện ngay (Open in Reader)')),
      PopupMenuDivider(),
      PopupMenuItem(value: 'copy_link', child: Text('📋 Sao chép link truyện (Copy Link)')),
      PopupMenuItem(value: 'copy_title_link', child: Text('📋 Sao chép Tên + Link truyện')),
      PopupMenuItem(value: 'copy_checked', child: Text('📋 Sao chép toàn bộ link đã tick')),
      PopupMenuDivider(),
      PopupMenuItem(value: 'lock_sub', child: Text('🔒/🔓 Khóa / Mở khóa Subfolder')),
      PopupMenuItem(value: 'split_100', child: Text('🧩 Tách chương song song (100 chap/nhánh)')),
      PopupMenuItem(value: 'clear_stt', child: Text('✖ Xóa STT tên truyện này (Clear STT)')),
      PopupMenuItem(value: 'remove', child: Text('🗑 Xóa khỏi hàng đợi')),
    ],
  );

  if (selected == null || !context.mounted) return;
  switch (selected) {
    case 'check':
      c.toggleQueueCheck(item.id, true);
    case 'uncheck':
      c.toggleQueueCheck(item.id, false);
    case 'toggle':
      c.toggleQueueCheck(item.id, !item.isChecked);
    case 'check_all':
      c.setAllQueueChecked(true);
    case 'uncheck_all':
      c.setAllQueueChecked(false);
    case 'invert_all':
      c.invertQueueChecked();
    case 'top':
      c.moveItemToTop(item.id);
    case 'bottom':
      c.moveItemToBottom(item.id);
    case 'sort_az':
      c.sortQueueByName();
    case 'restore_order':
      c.restoreOriginalOrder();
    case 'reverse':
      c.reverseQueue();
    case 'search_tab':
      c.sendTitleToSearchTab(item.rawTitle);
    case 'browser':
      await c.openUrlInSystemBrowser(item.url);
    case 'open_folder':
      final folder = c.getComicFolderPath(item);
      await c.openDirectoryInLibrary(folder);
      c.setRootTab(3);
    case 'pack_cbz':
      final folder = c.getComicFolderPath(item);
      final ok = c.rust.packCbz(folder, '$folder.cbz');
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ok ? '✅ Đã đóng gói: $folder.cbz' : '⚠️ Thư mục chưa có dữ liệu hoặc Rust DLL chưa nạp')),
        );
      }
    case 'read_now':
      final folder = c.getComicFolderPath(item);
      await Navigator.of(context).push(
        MaterialPageRoute<void>(
          builder: (_) => ComicReaderPage(controller: c, comicTitle: item.title, folderPath: folder),
        ),
      );
    case 'copy_link':
      await Clipboard.setData(ClipboardData(text: item.url));
    case 'copy_title_link':
      await Clipboard.setData(ClipboardData(text: '${item.title}\n${item.url}'));
    case 'copy_checked':
      final links = c.queue.where((e) => e.isChecked).map((e) => e.url).join('\n');
      await Clipboard.setData(ClipboardData(text: links));
    case 'lock_sub':
      c.toggleItemSubfolderLock(item.id);
    case 'split_100':
      c.toggleQueueCheck(item.id, true);
      c.splitSelectedParallel(100);
    case 'clear_stt':
      c.clearItemOrderPrefix(item.id);
    case 'remove':
      c.removeQueueItem(item.id);
  }
}
