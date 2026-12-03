import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/theme.dart';
import '../../models/comic_models.dart';
import '../../state/app_controller.dart';
import '../widgets/comic_reader_page.dart';
import '../widgets/queue_context_menu.dart';

class DownloadTab extends StatefulWidget {
  final AppController controller;

  const DownloadTab({super.key, required this.controller});

  @override
  State<DownloadTab> createState() => _DownloadTabState();
}

class _DownloadTabState extends State<DownloadTab> {
  final TextEditingController _subfolderCtrl = TextEditingController();

  @override
  void initState() {
    super.initState();
    _subfolderCtrl.text = widget.controller.globalSubfolder;
  }

  @override
  void dispose() {
    _subfolderCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    final s = c.s;
    final subTabs = [s.subQueue, s.subScanMissing, s.subLogs, s.subReverse];

    return ListView(
      controller: c.queueScrollController,
      children: [
        // 1. Hàng nút điều khiển chính + Dropdown TIỆN ÍCH (giống Ảnh 2)
        Container(
          color: AppColors.bgSurface,
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Wrap(
                spacing: 6,
                runSpacing: 6,
                children: [
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(backgroundColor: AppColors.danger, foregroundColor: Colors.white),
                    onPressed: () => c.setDownloading(false),
                    child: const Text('⏹ DỪNG', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                  ),
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(backgroundColor: AppColors.success, foregroundColor: Colors.black),
                    onPressed: () => c.setDownloading(true),
                    child: Text(c.isDownloading ? '⏳ ĐANG TẢI' : '+ TẢI TIẾP',
                        style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                  ),
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(backgroundColor: AppColors.warning, foregroundColor: Colors.black),
                    onPressed: () => c.setDownloading(false),
                    child: const Text('⏸ TẠM DỪNG', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                  ),
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(backgroundColor: Colors.deepPurpleAccent, foregroundColor: Colors.white),
                    onPressed: c.retryErrorItems,
                    child: const Text('🔄 THỬ LẠI', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                  ),
                  OutlinedButton(
                    onPressed: c.clearQueue,
                    child: const Text('⚡ XÓA QUEUE', style: TextStyle(fontSize: 11.5)),
                  ),
                  OutlinedButton(
                    onPressed: c.reverseQueue,
                    child: const Text('🔃 ĐẢO NGƯỢC', style: TextStyle(fontSize: 11.5)),
                  ),
                  PopupMenuButton<String>(
                    onSelected: (val) async {
                      if (val == 'save_md') {
                        await c.saveAutosaveNow();
                      }
                      if (context.mounted) {
                        ScaffoldMessenger.of(context).showSnackBar(
                          SnackBar(content: Text('Tiện ích: $val'), duration: const Duration(seconds: 2)),
                        );
                      }
                    },
                    itemBuilder: (_) => const [
                      PopupMenuItem(value: 'save_md', child: Text('💾 Sao lưu Hàng chờ (Cục bộ autosave.md)')),
                      PopupMenuItem(value: 'save_drive', child: Text('☁️ Sao lưu lên Google Drive')),
                      PopupMenuItem(value: 'restore_md', child: Text('📂 Phục hồi Hàng chờ (Cục bộ autosave.md)')),
                      PopupMenuItem(value: 'restore_drive', child: Text('☁️ Phục hồi từ Google Drive')),
                      PopupMenuItem(value: 'drive_cfg', child: Text('☁️ Cài đặt đồng bộ Google Drive...')),
                      PopupMenuItem(value: 'cache_cfg', child: Text('💾 Quản lý bộ nhớ đệm...')),
                    ],
                    child: Container(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 7),
                      decoration: BoxDecoration(
                        color: AppColors.bgCard,
                        borderRadius: BorderRadius.circular(6),
                        border: Border.all(color: AppColors.accent.withValues(alpha: 0.6)),
                      ),
                      child: const Text('🛠️ TIỆN ÍCH ▾', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold, color: AppColors.accent)),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              // 2. Thư mục lưu & Subfolder (giống Ảnh 3)
              Wrap(
                spacing: 6,
                runSpacing: 6,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  const Text('📁 Thư mục lưu:', style: TextStyle(fontSize: 11.5, color: AppColors.textMuted)),
                  Container(
                    constraints: const BoxConstraints(maxWidth: 340),
                    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                    decoration: BoxDecoration(
                      color: AppColors.bgDeep,
                      borderRadius: BorderRadius.circular(4),
                      border: Border.all(color: AppColors.border),
                    ),
                    child: Text(c.downloadRootDir, maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 11.5)),
                  ),
                  OutlinedButton(
                    onPressed: () {
                      c.openDirectoryInLibrary(c.downloadRootDir);
                      c.setRootTab(3);
                    },
                    child: const Text('📁 Mở', style: TextStyle(fontSize: 11)),
                  ),
                  OutlinedButton(
                    onPressed: () async {
                      final dir = await FilePicker.platform.getDirectoryPath();
                      if (dir != null && dir.isNotEmpty) c.setDownloadRootDir(dir);
                    },
                    child: const Text('📝 Đổi', style: TextStyle(fontSize: 11)),
                  ),
                  OutlinedButton(
                    onPressed: () => Clipboard.setData(ClipboardData(text: c.downloadRootDir)),
                    child: const Text('📋 Chép', style: TextStyle(fontSize: 11)),
                  ),
                ],
              ),
              const SizedBox(height: 6),
              Wrap(
                spacing: 6,
                runSpacing: 6,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  const Text('📂 Subfolder:', style: TextStyle(fontSize: 11.5, color: AppColors.textMuted)),
                  SizedBox(
                    width: 140,
                    child: TextField(
                      controller: _subfolderCtrl,
                      onChanged: c.setGlobalSubfolder,
                      style: const TextStyle(fontSize: 11.5),
                      decoration: const InputDecoration(isDense: true),
                    ),
                  ),
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(backgroundColor: AppColors.bgCard),
                    onPressed: c.applySubfolderToNew,
                    child: const Text('Áp truyện mới', style: TextStyle(fontSize: 11)),
                  ),
                  ElevatedButton(
                    style: ElevatedButton.styleFrom(backgroundColor: AppColors.success, foregroundColor: Colors.black),
                    onPressed: c.applySubfolderAllAndLock,
                    child: const Text('Áp tất cả & khóa', style: TextStyle(fontSize: 11, fontWeight: FontWeight.bold)),
                  ),
                ],
              ),
              const SizedBox(height: 6),
              // 3. Tùy chọn nâng cao (Collapsible giống Ảnh 3)
              InkWell(
                onTap: c.toggleAdvancedSettings,
                child: Row(
                  children: [
                    Text(
                      c.showAdvancedSettings ? '▾ Thu gọn cài đặt tải' : '▸ Mở rộng cài đặt tải',
                      style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold, color: AppColors.accent),
                    ),
                    const SizedBox(width: 10),
                    Text(
                      '⚡ ${c.concurrentComics} truyện • 🌐 ${c.imageConnections} conn • Tách: ${c.autoSplitBatch == 0 ? "OFF" : "${c.autoSplitBatch}"}',
                      style: const TextStyle(fontSize: 11, color: AppColors.warning),
                    ),
                  ],
                ),
              ),
              if (c.showAdvancedSettings) _buildAdvancedSettingsPanel(c),
            ],
          ),
        ),
        // 4. Sub-tabs Hàng Chờ / Scan Thiếu Chap / Nhật Ký / Đảo Ngược Danh Sách
        Container(
          color: AppColors.bgDeep,
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 5),
          child: SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: List.generate(subTabs.length, (i) {
                return Padding(
                  padding: const EdgeInsets.only(right: 6),
                  child: ChoiceChip(
                    label: Text(subTabs[i], style: const TextStyle(fontSize: 12)),
                    selected: c.downloadSubTabIndex == i,
                    onSelected: (_) => c.setDownloadSubTab(i),
                  ),
                );
              }),
            ),
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        switch (c.downloadSubTabIndex) {
          0 => _buildQueueView(c),
          1 => _buildScanMissingView(c),
          2 => _buildLogsView(c),
          _ => _buildReverseListView(c),
        },
      ],
    );
  }

  Widget _buildAdvancedSettingsPanel(AppController c) {
    return Container(
      margin: const EdgeInsets.only(top: 6),
      padding: const EdgeInsets.all(8),
      decoration: BoxDecoration(
        color: AppColors.bgDeep,
        borderRadius: BorderRadius.circular(6),
        border: Border.all(color: AppColors.borderSubtle),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Wrap(
            spacing: 10,
            runSpacing: 6,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              _miniCounter('⚡ Số truyện cùng lúc:', c.concurrentComics, c.setConcurrentComics),
              _miniCounter('🌐 Connection tải ảnh:', c.imageConnections, c.setImageConnections),
              Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  const Text('⚡ TỰ ĐỘNG TÁCH CHƯƠNG: ', style: TextStyle(fontSize: 11, color: AppColors.warning)),
                  DropdownButton<int>(
                    value: c.autoSplitBatch,
                    isDense: true,
                    items: const [
                      DropdownMenuItem(value: 0, child: Text('OFF', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 50, child: Text('50 chap', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 100, child: Text('100 chap', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 200, child: Text('200 chap', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 300, child: Text('300 chap', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 400, child: Text('400 chap', style: TextStyle(fontSize: 11))),
                    ],
                    onChanged: (v) {
                      if (v != null) c.setAutoSplitBatch(v);
                    },
                  ),
                  const SizedBox(width: 4),
                  OutlinedButton(
                    onPressed: () {
                      if (c.autoSplitBatch > 0) c.splitSelectedParallel(c.autoSplitBatch);
                    },
                    child: const Text('ÁP', style: TextStyle(fontSize: 10.5)),
                  ),
                ],
              ),
              Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Checkbox(value: c.manualMode, onChanged: (v) => c.toggleManualMode(v ?? true)),
                  const Text('🛠️ Tải thủ công ', style: TextStyle(fontSize: 11)),
                  DropdownButton<String>(
                    value: c.manualDownloadMode,
                    isDense: true,
                    items: const [
                      DropdownMenuItem(value: 'Nhúng', child: Text('Nhúng', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 'Trình duyệt', child: Text('Trình duyệt', style: TextStyle(fontSize: 11))),
                    ],
                    onChanged: (v) {
                      if (v != null) c.setManualDownloadMode(v);
                    },
                  ),
                ],
              ),
            ],
          ),
          const SizedBox(height: 4),
          Wrap(
            spacing: 10,
            runSpacing: 4,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              _miniCheck('⚡ Tự động tải', c.autoStartDownload, c.toggleAutoStart),
              _miniCheck('🔄 Tự thử lại', c.autoRetry, c.toggleAutoRetry),
              _miniCheck('🔢 Đánh STT tên truyện từ:', c.addOrderPrefix, c.toggleOrderPrefix),
              _miniCounter('', c.orderPrefixStart, c.setOrderPrefixStart),
              ElevatedButton(
                style: ElevatedButton.styleFrom(backgroundColor: AppColors.danger, foregroundColor: Colors.white),
                onPressed: c.clearOrderPrefix,
                child: const Text('✖ Xóa STT', style: TextStyle(fontSize: 10.5)),
              ),
              _miniCheck('💬 Bong bóng', c.bubbleMode, c.toggleBubbleMode),
              _miniCheck('🧹 Tự xóa đã xong', c.autoDeleteDone, c.toggleAutoDeleteDone),
              _miniCheck('✨ Process images while downloading', c.processWhileDownloading, c.toggleProcessWhileDownloading),
              _miniCheck('✂️ Tự cắt ảnh dài', c.autoSliceLong, c.toggleAutoSliceLong),
            ],
          ),
        ],
      ),
    );
  }

  Widget _miniCounter(String label, int val, void Function(int) onStep) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        if (label.isNotEmpty) Text('$label ', style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
        Container(
          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
          decoration: BoxDecoration(
            color: AppColors.bgSurface,
            borderRadius: BorderRadius.circular(4),
            border: Border.all(color: AppColors.border),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              InkWell(onTap: () => onStep(-1), child: const Text(' − ', style: TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold))),
              Text(' $val ', style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
              InkWell(onTap: () => onStep(1), child: const Text(' + ', style: TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold))),
            ],
          ),
        ),
      ],
    );
  }

  Widget _miniCheck(String label, bool val, void Function(bool) onChanged) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Checkbox(value: val, onChanged: (v) => onChanged(v ?? false), visualDensity: VisualDensity.compact),
        Text(label, style: const TextStyle(fontSize: 11)),
      ],
    );
  }

  Widget _buildQueueView(AppController c) {
    return Column(
      children: [
        // Filter & Action Toolbar của Queue (giống Ảnh 2)
        Container(
          color: AppColors.bgSurface,
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Wrap(
                spacing: 6,
                runSpacing: 6,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  SizedBox(
                    width: 190,
                    child: TextField(
                      onChanged: c.setQueueSearchQuery,
                      style: const TextStyle(fontSize: 11.5),
                      decoration: const InputDecoration(
                        isDense: true,
                        hintText: 'Tìm tên, link, tag...',
                        prefixIcon: Icon(Icons.search, size: 15),
                      ),
                    ),
                  ),
                  OutlinedButton(onPressed: c.sortQueueByName, child: const Text('🔤 Sắp xếp theo tên', style: TextStyle(fontSize: 11))),
                  PopupMenuButton<String>(
                    onSelected: (v) {
                      if (v == 'all') c.setAllQueueChecked(true);
                      if (v == 'none') c.setAllQueueChecked(false);
                      if (v == 'invert') c.invertQueueChecked();
                    },
                    itemBuilder: (_) => const [
                      PopupMenuItem(value: 'all', child: Text('✓ Chọn tất cả')),
                      PopupMenuItem(value: 'none', child: Text('✗ Bỏ chọn tất cả')),
                      PopupMenuItem(value: 'invert', child: Text('⇄ Đảo chọn')),
                    ],
                    child: Container(
                      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
                      decoration: BoxDecoration(
                        border: Border.all(color: AppColors.border),
                        borderRadius: BorderRadius.circular(6),
                      ),
                      child: const Text('☑ Chọn hàng ▾', style: TextStyle(fontSize: 11, color: AppColors.accent)),
                    ),
                  ),
                  OutlinedButton(onPressed: c.reverseQueue, child: const Text('🔃 Đảo ngược', style: TextStyle(fontSize: 11))),
                  OutlinedButton(onPressed: c.applySubfolderAllAndLock, child: const Text('🔒 Khóa Subfolder', style: TextStyle(fontSize: 11))),
                  // VIEW MODE: List + thumbnail / Mobile Name Card / Grid
                  DropdownButton<String>(
                    value: c.queueViewMode,
                    isDense: true,
                    items: const [
                      DropdownMenuItem(value: 'List + thumbnail column', child: Text('VIEW: List + Thumb', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 'Mobile Name Card', child: Text('VIEW: Mobile Name Card', style: TextStyle(fontSize: 11))),
                      DropdownMenuItem(value: 'Grid', child: Text('VIEW: Grid', style: TextStyle(fontSize: 11))),
                    ],
                    onChanged: (v) {
                      if (v != null) c.setQueueViewMode(v);
                    },
                  ),
                  FilledButton.tonal(
                    onPressed: () => c.setQueueViewMode(c.queueViewMode == 'Grid' ? 'List + thumbnail column' : 'Grid'),
                    style: FilledButton.styleFrom(padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4)),
                    child: const Text('⊞ Lưới', style: TextStyle(fontSize: 11)),
                  ),
                  for (final cols in [2, 3, 4])
                    InkWell(
                      onTap: () => c.setGridColumns(cols),
                      child: Container(
                        padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 4),
                        decoration: BoxDecoration(
                          color: c.queueViewMode == 'Grid' && c.gridColumns == cols
                              ? AppColors.accent.withValues(alpha: 0.25)
                              : AppColors.bgDeep,
                          borderRadius: BorderRadius.circular(4),
                          border: Border.all(
                            color: c.queueViewMode == 'Grid' && c.gridColumns == cols ? AppColors.accent : AppColors.border,
                          ),
                        ),
                        child: Text('$cols', style: const TextStyle(fontSize: 11, fontWeight: FontWeight.bold)),
                      ),
                    ),
                  OutlinedButton(
                    onPressed: c.togglePopupPreview,
                    child: Text('POPUP PREVIEW: ${c.popupPreviewEnabled ? "BẬT" : "TẮT"}', style: const TextStyle(fontSize: 10.5)),
                  ),
                ],
              ),
            ],
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        if (c.queue.isEmpty)
          Padding(
            padding: const EdgeInsets.all(24),
            child: Center(
              child: Text(
                c.s.isVi ? 'Hàng chờ trống. Dán URL truyện ở trên để bắt đầu.' : 'Queue is empty.',
                style: const TextStyle(color: AppColors.textMuted),
              ),
            ),
          )
        else if (c.queueViewMode == 'Grid')
          GridView.builder(
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            padding: const EdgeInsets.all(8),
            gridDelegate: SliverGridDelegateWithFixedCrossAxisCount(
              crossAxisCount: c.gridColumns,
              mainAxisSpacing: 8,
              crossAxisSpacing: 8,
              childAspectRatio: 0.68,
            ),
            itemCount: c.queue.length,
            itemBuilder: (_, idx) => _buildGridCard(context, c, c.queue[idx], idx + 1),
          )
        else if (c.queueViewMode == 'Mobile Name Card')
          ListView.builder(
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            padding: const EdgeInsets.all(8),
            itemCount: c.queue.length,
            itemBuilder: (_, idx) => _buildMobileNameCard(context, c, c.queue[idx], idx + 1),
          )
        else
          ListView.builder(
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            padding: const EdgeInsets.all(8),
            itemCount: c.queue.length,
            itemBuilder: (_, idx) => _buildQueueCard(context, c, c.queue[idx], idx + 1),
          ),
      ],
    );
  }

  Widget _buildQueueCard(BuildContext context, AppController c, ComicQueueItem item, int rowNum) {
    final pct = (item.progress * 100).toStringAsFixed(1);
    return GestureDetector(
      onSecondaryTapDown: (d) => showComicContextMenu(context, c, item, d.globalPosition),
      onLongPressStart: (d) => showComicContextMenu(context, c, item, d.globalPosition),
      child: Card(
        margin: const EdgeInsets.only(bottom: 6),
        child: Padding(
          padding: const EdgeInsets.all(8),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              _coverThumbnailWithPreview(context, c, item, width: 52, height: 70),
              const SizedBox(width: 8),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Checkbox(
                          value: item.isChecked,
                          onChanged: (v) => c.toggleQueueCheck(item.id, v ?? false),
                          visualDensity: VisualDensity.compact,
                        ),
                        Text('#$rowNum ', style: const TextStyle(fontSize: 12, color: AppColors.textMuted)),
                        Expanded(
                          child: Text(
                            item.title,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 13.5),
                          ),
                        ),
                        _statusBadge(item.status),
                      ],
                    ),
                    Text(
                      '${item.sourceDomain} • ${item.subfolder}${item.isSubfolderLocked ? " 🔒" : ""} • ${item.totalChapters} chap'
                      '${item.latestChapterText.isNotEmpty ? " • Mới nhất: ${item.latestChapterText}" : ""}',
                      style: const TextStyle(fontSize: 11, color: AppColors.accent),
                    ),
                    const SizedBox(height: 3),
                    Text(
                      '${item.detailProgressText} • $pct%',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 11, color: AppColors.success),
                    ),
                    const SizedBox(height: 4),
                    LinearProgressIndicator(value: item.progress, minHeight: 4),
                    const SizedBox(height: 4),
                    Wrap(
                      spacing: 6,
                      children: [
                        _iconMiniBtn(Icons.arrow_upward, () => c.moveQueueItem(item.id, -1)),
                        _iconMiniBtn(Icons.arrow_downward, () => c.moveQueueItem(item.id, 1)),
                        _iconMiniBtn(Icons.menu_book, () {
                          Navigator.of(context).push(MaterialPageRoute<void>(
                            builder: (_) => ComicReaderPage(
                              controller: c,
                              comicTitle: item.title,
                              folderPath: c.getComicFolderPath(item),
                            ),
                          ));
                        }),
                        Builder(
                          builder: (btnCtx) => _iconMiniBtn(Icons.more_vert, () {
                            final box = btnCtx.findRenderObject() as RenderBox;
                            final pos = box.localToGlobal(Offset.zero);
                            showComicContextMenu(context, c, item, pos);
                          }),
                        ),
                        _iconMiniBtn(Icons.close, () => c.removeQueueItem(item.id), color: AppColors.danger),
                      ],
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _buildMobileNameCard(BuildContext context, AppController c, ComicQueueItem item, int rowNum) {
    final pct = (item.progress * 100).toStringAsFixed(1);
    return GestureDetector(
      onSecondaryTapDown: (d) => showComicContextMenu(context, c, item, d.globalPosition),
      onLongPressStart: (d) => showComicContextMenu(context, c, item, d.globalPosition),
      child: Card(
        margin: const EdgeInsets.only(bottom: 8),
        child: Padding(
          padding: const EdgeInsets.all(10),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  _coverThumbnailWithPreview(context, c, item, width: 62, height: 84),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Checkbox(
                              value: item.isChecked,
                              onChanged: (v) => c.toggleQueueCheck(item.id, v ?? false),
                              visualDensity: VisualDensity.compact,
                            ),
                            Text('#$rowNum', style: const TextStyle(fontSize: 12, fontWeight: FontWeight.bold, color: AppColors.textMuted)),
                            const Spacer(),
                            _statusBadge(item.status),
                          ],
                        ),
                        Text(
                          item.title,
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 14.5),
                        ),
                        const SizedBox(height: 4),
                        Wrap(
                          spacing: 6,
                          runSpacing: 4,
                          children: [
                            _miniPill(item.sourceDomain, AppColors.accent),
                            _miniPill('${item.subfolder}${item.isSubfolderLocked ? " 🔒" : ""}', AppColors.warning),
                            _miniPill('${item.totalChapters} chap', AppColors.success),
                          ],
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              LinearProgressIndicator(value: item.progress, minHeight: 5),
              const SizedBox(height: 6),
              Row(
                children: [
                  Expanded(
                    child: Text(
                      '${item.detailProgressText} • $pct%',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 11.5, color: AppColors.success),
                    ),
                  ),
                  FilledButton.tonalIcon(
                    onPressed: () {
                      Navigator.of(context).push(MaterialPageRoute<void>(
                        builder: (_) => ComicReaderPage(
                          controller: c,
                          comicTitle: item.title,
                          folderPath: c.getComicFolderPath(item),
                        ),
                      ));
                    },
                    icon: const Icon(Icons.menu_book, size: 15),
                    label: const Text('Đọc', style: TextStyle(fontSize: 11)),
                  ),
                  const SizedBox(width: 6),
                  Builder(
                    builder: (btnCtx) => IconButton(
                      icon: const Icon(Icons.more_vert, color: AppColors.accent),
                      onPressed: () {
                        final box = btnCtx.findRenderObject() as RenderBox;
                        showComicContextMenu(context, c, item, box.localToGlobal(Offset.zero));
                      },
                    ),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _buildGridCard(BuildContext context, AppController c, ComicQueueItem item, int rowNum) {
    final pct = (item.progress * 100).toStringAsFixed(0);
    return GestureDetector(
      onSecondaryTapDown: (d) => showComicContextMenu(context, c, item, d.globalPosition),
      onLongPressStart: (d) => showComicContextMenu(context, c, item, d.globalPosition),
      child: Card(
        clipBehavior: Clip.antiAlias,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Expanded(
              child: Stack(
                fit: StackFit.expand,
                children: [
                  _coverThumbnailWithPreview(context, c, item, width: double.infinity, height: double.infinity),
                  Positioned(
                    top: 4,
                    left: 4,
                    child: Container(
                      decoration: BoxDecoration(
                        color: Colors.black.withValues(alpha: 0.65),
                        borderRadius: BorderRadius.circular(4),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Checkbox(
                            value: item.isChecked,
                            onChanged: (v) => c.toggleQueueCheck(item.id, v ?? false),
                            visualDensity: VisualDensity.compact,
                          ),
                          Padding(
                            padding: const EdgeInsets.only(right: 6),
                            child: Text('#$rowNum', style: const TextStyle(fontSize: 11, fontWeight: FontWeight.bold)),
                          ),
                        ],
                      ),
                    ),
                  ),
                  Positioned(
                    top: 4,
                    right: 4,
                    child: _statusBadge(item.status),
                  ),
                ],
              ),
            ),
            Padding(
              padding: const EdgeInsets.all(6),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    item.title,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 12),
                  ),
                  const SizedBox(height: 2),
                  Text(
                    '${item.sourceDomain} • ${item.totalChapters} chap • $pct%',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(fontSize: 10.5, color: AppColors.accent),
                  ),
                  const SizedBox(height: 4),
                  LinearProgressIndicator(value: item.progress, minHeight: 3.5),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _coverThumbnailWithPreview(
    BuildContext context,
    AppController c,
    ComicQueueItem item, {
    required double width,
    required double height,
  }) {
    final child = item.coverUrl.isNotEmpty
        ? ClipRRect(
            borderRadius: BorderRadius.circular(4),
            child: Image.network(
              item.coverUrl,
              width: width,
              height: height,
              fit: BoxFit.cover,
              errorBuilder: (_, _, _) => _placeholderCover(width: width, height: height),
            ),
          )
        : _placeholderCover(width: width, height: height);

    return InkWell(
      onTap: c.popupPreviewEnabled ? () => showCoverPreviewDialog(context, item) : null,
      child: Tooltip(
        message: c.popupPreviewEnabled ? 'Bấm để xem Preview ảnh bìa (${item.title})' : '',
        child: child,
      ),
    );
  }

  Widget _miniPill(String text, Color color) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.14),
        borderRadius: BorderRadius.circular(4),
        border: Border.all(color: color.withValues(alpha: 0.45)),
      ),
      child: Text(text, style: TextStyle(fontSize: 10.5, color: color, fontWeight: FontWeight.w600)),
    );
  }

  Widget _placeholderCover({double width = 52, double height = 70}) {
    return Container(
      width: width,
      height: height,
      decoration: BoxDecoration(
        color: AppColors.bgDeep,
        borderRadius: BorderRadius.circular(4),
        border: Border.all(color: AppColors.border),
      ),
      child: const Icon(Icons.menu_book, size: 22, color: AppColors.textMuted),
    );
  }

  Widget _iconMiniBtn(IconData icon, VoidCallback onTap, {Color? color}) {
    return InkWell(
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.all(4),
        decoration: BoxDecoration(
          color: AppColors.bgDeep,
          borderRadius: BorderRadius.circular(4),
          border: Border.all(color: AppColors.border),
        ),
        child: Icon(icon, size: 13, color: color ?? AppColors.textMuted),
      ),
    );
  }

  Widget _statusBadge(DownloadStatus status) {
    final (label, color) = switch (status) {
      DownloadStatus.queued => ('Sẵn sàng', AppColors.textMuted),
      DownloadStatus.downloading => ('Đang tải', AppColors.accent),
      DownloadStatus.paused => ('Tạm dừng', AppColors.warning),
      DownloadStatus.completed => ('Hoàn tất', AppColors.success),
      DownloadStatus.error => ('Lỗi', AppColors.danger),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.15),
        borderRadius: BorderRadius.circular(4),
        border: Border.all(color: color.withValues(alpha: 0.5)),
      ),
      child: Text(label, style: TextStyle(fontSize: 10.5, color: color, fontWeight: FontWeight.w600)),
    );
  }

  Widget _buildScanMissingView(AppController c) {
    return const Center(
      child: Text('🔍 Scan Thiếu Chap: đối soát chapter trên web với thư mục ổ cứng.', style: TextStyle(color: AppColors.textMuted)),
    );
  }

  Widget _buildLogsView(AppController c) {
    return ListView.builder(
      shrinkWrap: true,
      physics: const NeverScrollableScrollPhysics(),
      padding: const EdgeInsets.all(8),
      itemCount: c.logs.length,
      itemBuilder: (_, i) {
        final log = c.logs[i];
        final hh = log.timestamp.hour.toString().padLeft(2, '0');
        final mm = log.timestamp.minute.toString().padLeft(2, '0');
        final ss = log.timestamp.second.toString().padLeft(2, '0');
        return Text('[$hh:$mm:$ss] [${log.level}] ${log.message}',
            style: const TextStyle(fontFamily: 'monospace', fontSize: 11.5));
      },
    );
  }

  Widget _buildReverseListView(AppController c) {
    return Center(
      child: ElevatedButton.icon(
        onPressed: c.reverseQueue,
        icon: const Icon(Icons.swap_vert),
        label: Text(c.s.subReverse),
      ),
    );
  }
}
