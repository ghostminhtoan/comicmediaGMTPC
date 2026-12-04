import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/theme.dart';
import '../../models/comic_models.dart';
import '../../state/app_controller.dart';
import 'tabs/batch_search_tab.dart';
import 'tabs/download_tab.dart';
import 'tabs/library_tab.dart';
import 'tabs/sources_tab.dart';
import 'tabs/tools_tab.dart';
import 'widgets/floating_player.dart';
import 'widgets/update_beta_dialog.dart';

class MainShell extends StatefulWidget {
  final AppController controller;

  const MainShell({super.key, required this.controller});

  @override
  State<MainShell> createState() => _MainShellState();
}

class _MainShellState extends State<MainShell> {
  final TextEditingController _quickUrlCtrl = TextEditingController();
  final GlobalKey<ScaffoldState> _scaffoldKey = GlobalKey<ScaffoldState>();
  bool _quickMenuExpanded = false;
  double _floatRight = 10.0;
  double _floatBottom = 92.0;

  @override
  void dispose() {
    _quickUrlCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    return AnimatedBuilder(
      animation: c,
      builder: (context, _) {
        final s = c.s;
        final size = MediaQuery.of(context).size;
        final isCompact = size.width < 680 || size.height > size.width;
        final rootTabs = [
          (s.tabDownload, 'Ctrl+Shift+D', Icons.download_rounded),
          (s.tabSources, 'Ctrl+Shift+S', Icons.public),
          (s.tabTools, 'Ctrl+Shift+T', Icons.build),
          (s.tabLibrary, 'Ctrl+Shift+W', Icons.menu_book),
          (s.tabSearch, 'Ctrl+Shift+F', Icons.search),
        ];

        final total = c.queue.length;
        final downloading = c.queue.where((e) => e.status == DownloadStatus.downloading).length;
        final done = c.queue.where((e) => e.status == DownloadStatus.completed).length;
        final err = c.queue.where((e) => e.status == DownloadStatus.error).length;

        return Scaffold(
          key: _scaffoldKey,
          drawer: isCompact ? Drawer(width: 170, child: _buildSidebar(context, rootTabs)) : null,
          body: Stack(
            children: [
              Row(
                children: [
                  if (c.showSidebar && !isCompact) _buildSidebar(context, rootTabs),
                  Expanded(
                    child: Column(
                      children: [
                        _buildHeaderBar(context),
                        _buildQuickUrlBar(context),
                        Container(
                          color: AppColors.bgSurface,
                          width: double.infinity,
                          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                          child: Wrap(
                            spacing: 4,
                            runSpacing: 4,
                            children: List.generate(rootTabs.length, (i) {
                              final selected = c.rootTabIndex == i;
                              return ChoiceChip(
                                label: Text(
                                  rootTabs[i].$1,
                                  style: TextStyle(
                                    fontSize: 11.5,
                                    fontWeight: selected ? FontWeight.bold : FontWeight.w500,
                                  ),
                                ),
                                labelPadding: const EdgeInsets.symmetric(horizontal: 6),
                                visualDensity: VisualDensity.compact,
                                selected: selected,
                                onSelected: (_) => c.setRootTab(i),
                              );
                            }),
                          ),
                        ),
                        const Divider(height: 1, color: AppColors.borderSubtle),
                        Expanded(
                          child: switch (c.rootTabIndex) {
                            0 => DownloadTab(controller: c),
                            1 => SourcesTab(controller: c),
                            2 => ToolsTab(controller: c),
                            3 => LibraryTab(controller: c),
                            _ => BatchSearchTab(controller: c),
                          },
                        ),
                        // Footer status bar giống Avalonia
                        Container(
                          width: double.infinity,
                          color: AppColors.bgSurface,
                          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 4),
                          child: Wrap(
                            spacing: 14,
                            children: [
                              Text('Tổng: $total', style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                              Text('Đang tải: $downloading', style: const TextStyle(fontSize: 11, color: AppColors.accent)),
                              Text('Hoàn tất: $done', style: const TextStyle(fontSize: 11, color: AppColors.success)),
                              Text('Lỗi: $err', style: const TextStyle(fontSize: 11, color: AppColors.danger)),
                            ],
                          ),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              // Quick Float Button bên phải giống Avalonia (Moveable + Expand/Collapse)
              Positioned(
                right: _floatRight,
                bottom: _floatBottom,
                child: _buildQuickFloatMenu(c),
              ),
              // Floating Media Player
              Positioned(
                right: 14,
                bottom: 26,
                child: FloatingMediaPlayer(controller: c),
              ),
            ],
          ),
        );
      },
    );
  }

  Widget _buildSidebar(BuildContext context, List<(String, String, IconData)> rootTabs) {
    final c = widget.controller;
    return Container(
      width: 128,
      color: AppColors.bgSurface,
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 8),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const Text(
            'COMIC MEDIA\nGMTPC',
            textAlign: TextAlign.center,
            style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold, color: AppColors.accent),
          ),
          const SizedBox(height: 6),
          OutlinedButton(
            onPressed: c.toggleSidebar,
            style: OutlinedButton.styleFrom(padding: const EdgeInsets.symmetric(vertical: 4)),
            child: const Text('× Đóng', style: TextStyle(fontSize: 11)),
          ),
          const SizedBox(height: 8),
          Expanded(
            child: ListView(
              children: [
                ...List.generate(rootTabs.length, (i) {
                  final selected = c.rootTabIndex == i;
                  return Padding(
                    padding: const EdgeInsets.only(bottom: 5),
                    child: InkWell(
                      onTap: () => c.setRootTab(i),
                      borderRadius: BorderRadius.circular(8),
                      child: Container(
                        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 8),
                        decoration: BoxDecoration(
                          color: selected ? AppColors.accent.withValues(alpha: 0.18) : AppColors.bgCard,
                          borderRadius: BorderRadius.circular(8),
                          border: Border.all(color: selected ? AppColors.accent : AppColors.border),
                        ),
                        child: Column(
                          children: [
                            Text(rootTabs[i].$1,
                                textAlign: TextAlign.center,
                                style: TextStyle(
                                  fontSize: 11.5,
                                  fontWeight: FontWeight.bold,
                                  color: selected ? AppColors.accent : AppColors.textPrimary,
                                )),
                            Text(rootTabs[i].$2,
                                style: const TextStyle(fontSize: 9.5, color: AppColors.textMuted)),
                          ],
                        ),
                      ),
                    ),
                  );
                }),
                const Divider(height: 14, color: AppColors.borderSubtle),
                _sideActionBtn('☁️ Drive Cloud', () => _showInfoSnack(context, 'Google Drive Sync sẵn sàng')),
                _sideActionBtn('💾 Sao lưu (.MD)', () async {
                  await c.saveAutosaveNow();
                  if (context.mounted) _showInfoSnack(context, 'Đã sao lưu autosave.md');
                }),
                _sideActionBtn('📂 Phục hồi (.MD)', () => _showInfoSnack(context, 'Phục hồi autosave.md')),
                _sideActionBtn('📁 Mở thư mục', () {
                  c.openDirectoryInLibrary(c.downloadRootDir);
                  c.setRootTab(3);
                }),
                _sideActionBtn('💬 Bong bóng', () => c.toggleBubbleMode(!c.bubbleMode)),
                const SizedBox(height: 6),
                Container(
                  padding: const EdgeInsets.all(6),
                  decoration: BoxDecoration(
                    color: AppColors.bgDeep,
                    borderRadius: BorderRadius.circular(6),
                    border: Border.all(color: AppColors.border),
                  ),
                  child: Column(
                    children: [
                      const Text('TỶ LỆ HIỂN THỊ', style: TextStyle(fontSize: 9.5, color: AppColors.textMuted)),
                      Row(
                        mainAxisAlignment: MainAxisAlignment.center,
                        children: [
                          InkWell(
                            onTap: () => c.changeUiScale(-0.05),
                            child: const Padding(padding: EdgeInsets.all(4), child: Text('−', style: TextStyle(color: AppColors.accent))),
                          ),
                          Text('${(c.uiScale * 100).round()}%', style: const TextStyle(fontSize: 11, fontWeight: FontWeight.bold)),
                          InkWell(
                            onTap: () => c.changeUiScale(0.05),
                            child: const Padding(padding: EdgeInsets.all(4), child: Text('+', style: TextStyle(color: AppColors.accent))),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 6),
                _sideActionBtn('🌐 Ngôn ngữ: ${c.s.langLabel}', c.toggleLanguage),
                ElevatedButton(
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppColors.danger.withValues(alpha: 0.85),
                    foregroundColor: Colors.white,
                    padding: const EdgeInsets.symmetric(vertical: 6),
                  ),
                  onPressed: () => exit(0),
                  child: const Text('⏻ Thoát app', style: TextStyle(fontSize: 11)),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _sideActionBtn(String label, VoidCallback onTap) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 4),
      child: OutlinedButton(
        onPressed: onTap,
        style: OutlinedButton.styleFrom(
          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 6),
          alignment: Alignment.centerLeft,
        ),
        child: Text(label, style: const TextStyle(fontSize: 10.5), overflow: TextOverflow.ellipsis),
      ),
    );
  }

  Widget _buildHeaderBar(BuildContext context) {
    final c = widget.controller;
    final s = c.s;
    return Container(
      color: AppColors.bgSurface,
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      child: SafeArea(
        bottom: false,
        child: Wrap(
          spacing: 6,
          runSpacing: 6,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            const Icon(Icons.bolt, color: AppColors.warning, size: 18),
            Text(s.appTitle, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 14)),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
              decoration: BoxDecoration(
                color: AppColors.accent.withValues(alpha: 0.2),
                borderRadius: BorderRadius.circular(4),
              ),
              child: const Text('MULTI-OS', style: TextStyle(fontSize: 9.5, color: AppColors.accent, fontWeight: FontWeight.bold)),
            ),
            DropdownButton<String>(
              value: c.saveMode,
              isDense: true,
              underline: const SizedBox.shrink(),
              items: const [
                DropdownMenuItem(value: 'Truyện đơn', child: Text('Truyện đơn', style: TextStyle(fontSize: 11.5))),
                DropdownMenuItem(value: 'Nhiều truyện', child: Text('Nhiều truyện', style: TextStyle(fontSize: 11.5))),
              ],
              onChanged: (v) {
                if (v != null) c.setSaveMode(v);
              },
            ),
            FilledButton.tonal(
              onPressed: () {
                final size = MediaQuery.of(context).size;
                if (size.width < 680 || size.height > size.width) {
                  _scaffoldKey.currentState?.openDrawer();
                } else {
                  c.toggleSidebar();
                }
              },
              style: FilledButton.styleFrom(padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3)),
              child: Text('SIDEBAR [${c.showSidebar ? "ON" : "OFF"}]', style: const TextStyle(fontSize: 10.5)),
            ),
            OutlinedButton(
              onPressed: c.toggleLanguage,
              style: OutlinedButton.styleFrom(padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4)),
              child: Text(s.langLabel, style: const TextStyle(fontSize: 11, fontWeight: FontWeight.bold)),
            ),
            OutlinedButton(
              onPressed: () => _showInfoSnack(context, 'Google Drive Cloud Sync'),
              style: OutlinedButton.styleFrom(padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4)),
              child: const Text('☁️ DRIVE', style: TextStyle(fontSize: 11)),
            ),
            ElevatedButton(
              style: ElevatedButton.styleFrom(
                backgroundColor: AppColors.success,
                foregroundColor: Colors.black,
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
              ),
              onPressed: () => _showInfoSnack(context, 'Kiểm tra phiên bản Release mới nhất...'),
              child: const Text('🚀 CẬP NHẬT RELEASE', style: TextStyle(fontSize: 10.5, fontWeight: FontWeight.bold)),
            ),
            ElevatedButton(
              style: ElevatedButton.styleFrom(
                backgroundColor: AppColors.warning,
                foregroundColor: Colors.black,
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
              ),
              onPressed: () => showUpdateBetaDialog(context),
              child: const Text('🧪 CẬP NHẬT BETA', style: TextStyle(fontSize: 10.5, fontWeight: FontWeight.bold)),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildQuickUrlBar(BuildContext context) {
    final c = widget.controller;
    final s = c.s;
    return Container(
      color: AppColors.bgDeep,
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      child: Column(
        children: [
          Row(
            children: [
              Expanded(
                child: TextField(
                  controller: _quickUrlCtrl,
                  style: const TextStyle(fontSize: 12),
                  decoration: InputDecoration(
                    isDense: true,
                    hintText: s.addUrlHint,
                    hintStyle: const TextStyle(color: AppColors.textMuted, fontSize: 11.5),
                    prefixIcon: const Icon(Icons.bolt, size: 16, color: AppColors.warning),
                  ),
                  onSubmitted: (v) {
                    c.addUrlToQueue(v);
                    _quickUrlCtrl.clear();
                  },
                ),
              ),
              const SizedBox(width: 6),
              OutlinedButton(
                onPressed: () => _quickUrlCtrl.clear(),
                child: const Text('✕ Xóa', style: TextStyle(fontSize: 11)),
              ),
            ],
          ),
          const SizedBox(height: 6),
          Wrap(
            spacing: 6,
            runSpacing: 6,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              ElevatedButton(
                style: ElevatedButton.styleFrom(backgroundColor: AppColors.accentHover, foregroundColor: Colors.white),
                onPressed: () {
                  c.clearQueue();
                  c.addUrlToQueue(_quickUrlCtrl.text);
                  _quickUrlCtrl.clear();
                  c.setRootTab(0);
                },
                child: const Text('🔍 Xóa queue và lấy link', style: TextStyle(fontSize: 11.5)),
              ),
              ElevatedButton(
                style: ElevatedButton.styleFrom(backgroundColor: AppColors.success, foregroundColor: Colors.black),
                onPressed: () async {
                  final data = await Clipboard.getData(Clipboard.kTextPlain);
                  final url = _quickUrlCtrl.text.trim().isNotEmpty ? _quickUrlCtrl.text : (data?.text ?? '');
                  c.addUrlToQueue(url);
                  _quickUrlCtrl.clear();
                  c.setRootTab(0);
                },
                child: const Text('+ Tự dán và thêm', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
              ),
              OutlinedButton.icon(
                onPressed: () async {
                  final data = await Clipboard.getData(Clipboard.kTextPlain);
                  if (data?.text != null && data!.text!.trim().isNotEmpty) {
                    c.addUrlToQueue(data.text!);
                  }
                },
                icon: const Icon(Icons.content_paste, size: 14),
                label: Text(s.pasteLink, style: const TextStyle(fontSize: 11.5)),
              ),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                decoration: BoxDecoration(
                  color: AppColors.bgSurface,
                  borderRadius: BorderRadius.circular(6),
                  border: Border.all(color: AppColors.border),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text('⚡ ${s.cpuLabel}: ', style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                    InkWell(
                      onTap: () => c.changeCpuThreads(-1),
                      child: const Padding(padding: EdgeInsets.symmetric(horizontal: 4), child: Text('−', style: TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold))),
                    ),
                    Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 4),
                      child: Text('${c.cpuThreads}', style: const TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold, fontSize: 11.5)),
                    ),
                    InkWell(
                      onTap: () => c.changeCpuThreads(1),
                      child: const Padding(padding: EdgeInsets.symmetric(horizontal: 4), child: Text('+', style: TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold))),
                    ),
                  ],
                ),
              ),
              Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Checkbox(
                    value: c.autoPasteClipboard,
                    onChanged: (v) => c.toggleAutoPaste(v ?? false),
                  ),
                  Text('⚡ ${s.autoPaste}', style: const TextStyle(fontSize: 11.5, color: AppColors.accent)),
                ],
              ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _buildQuickFloatMenu(AppController c) {
    return Container(
      padding: const EdgeInsets.all(4),
      decoration: BoxDecoration(
        color: AppColors.bgCard.withValues(alpha: 0.92),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.accent.withValues(alpha: 0.55)),
        boxShadow: const [BoxShadow(color: Colors.black54, blurRadius: 10)],
      ),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          GestureDetector(
            onPanUpdate: (d) {
              setState(() {
                _floatRight = (_floatRight - d.delta.dx).clamp(4.0, 260.0);
                _floatBottom = (_floatBottom - d.delta.dy).clamp(20.0, 480.0);
              });
            },
            onTap: () => setState(() => _quickMenuExpanded = !_quickMenuExpanded),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
              child: Icon(_quickMenuExpanded ? Icons.drag_handle : Icons.menu_open, size: 16, color: AppColors.textMuted),
            ),
          ),
          if (_quickMenuExpanded) ...[
            _quickBtn('📋 DÁN LINK', () => _pasteLink(c)),
            _quickBtn('${c.autoPasteClipboard ? "☑" : "☐"} Tự dán', () => c.toggleAutoPaste(!c.autoPasteClipboard)),
            _quickBtn('⚡ Part 1', () => c.setDownloading(!c.isDownloading)),
            _quickBtn(c.isDownloading ? '⏹ DỪNG' : '⬇ TẢI', () => c.setDownloading(!c.isDownloading)),
            _quickBtn('⏸ T.DỪNG', () => c.setDownloading(false)),
          ],
          _quickBtn('⬆ TOP', c.scrollQueueToTop),
          _quickBtn('⬇ BOT', c.scrollQueueToBottom),
          _quickBtn('🧭 SIDEBAR', c.toggleSidebar),
          _quickBtn('🕒 GẦN ĐÂY', () => _showRecentOptions(context, c)),
        ],
      ),
    );
  }

  Future<void> _pasteLink(AppController c) async {
    final data = await Clipboard.getData(Clipboard.kTextPlain);
    final text = data?.text?.trim() ?? '';
    if (text.isNotEmpty) {
      c.addUrlToQueue(text);
    }
  }

  void _showRecentOptions(BuildContext context, AppController c) {
    showDialog<void>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('🕒 Gần đây'),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading: const Icon(Icons.menu_book),
              title: const Text('Truyện gần đây'),
              onTap: () {
                Navigator.pop(ctx);
                c.setRootTab(3);
                c.setLibrarySubTab(2);
              },
            ),
            ListTile(
              leading: const Icon(Icons.video_library),
              title: const Text('Video gần đây'),
              onTap: () {
                Navigator.pop(ctx);
                c.setRootTab(3);
                c.setLibrarySubTab(3);
              },
            ),
          ],
        ),
      ),
    );
  }

  Widget _quickBtn(String label, VoidCallback onTap) {
    return Padding(
      padding: const EdgeInsets.only(top: 3),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(6),
        child: Container(
          width: 76,
          padding: const EdgeInsets.symmetric(vertical: 5, horizontal: 6),
          decoration: BoxDecoration(
            color: AppColors.bgDeep,
            borderRadius: BorderRadius.circular(6),
            border: Border.all(color: AppColors.border),
          ),
          child: Text(label, textAlign: TextAlign.center, style: const TextStyle(fontSize: 10, fontWeight: FontWeight.bold, color: AppColors.accent)),
        ),
      ),
    );
  }

  void _showInfoSnack(BuildContext context, String text) {
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(text), duration: const Duration(seconds: 2)));
  }
}
