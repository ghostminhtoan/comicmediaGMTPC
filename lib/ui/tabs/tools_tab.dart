import 'dart:io';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:path/path.dart' as p;

import '../../core/theme.dart';
import '../../services/file_association_service.dart';
import '../../services/file_packer_service.dart';
import '../../state/app_controller.dart';

class ToolsTab extends StatefulWidget {
  final AppController controller;

  const ToolsTab({super.key, required this.controller});

  @override
  State<ToolsTab> createState() => _ToolsTabState();
}

class _ToolsTabState extends State<ToolsTab> {
  final TextEditingController _dirCtrl = TextEditingController();
  final TextEditingController _outDirCtrl = TextEditingController();
  final TextEditingController _paramCtrl = TextEditingController(text: 'Chapter_');
  final FilePackerService _packer = FilePackerService();
  final FileAssociationService _assoc = FileAssociationService();
  FileAssociationStatus _assocStatus = const FileAssociationStatus(
    imageBookDefault: false,
    archiveFolderContextMenu: false,
    mediaDefault: false,
  );
  final Set<PackFormat> _selectedFormats = {PackFormat.cbz, PackFormat.pdf};
  bool _packPerChapter = false;
  bool _isPacking = false;
  String _toolOutput = '';

  @override
  void initState() {
    super.initState();
    _refreshAssocStatus();
  }

  Future<void> _refreshAssocStatus() async {
    final st = await _assoc.checkStatus();
    if (mounted) setState(() => _assocStatus = st);
  }

  @override
  void dispose() {
    _dirCtrl.dispose();
    _outDirCtrl.dispose();
    _paramCtrl.dispose();
    super.dispose();
  }

  void _runActiveTool(int tabIndex) {
    final dir = _dirCtrl.text.trim();
    if (dir.isEmpty) {
      setState(() => _toolOutput = '⚠️ Vui lòng nhập đường dẫn thư mục mục tiêu.');
      return;
    }
    final rust = widget.controller.rust;
    switch (tabIndex) {
      case 0:
        final parts = rust.splitFolder(dir, 50);
        setState(() => _toolOutput = parts >= 0
            ? '✅ Đã tách thư mục thành $parts phần (50 mục/phần).'
            : '❌ Không thể tách thư mục (kiểm tra đường dẫn hoặc Rust DLL).');
      case 3:
        _runPacker(dir);
        return;
      case 5:
        final report = rust.scanMissingChapters(dir);
        setState(() => _toolOutput = '🔍 Kết quả quét Rust Core: $report');
      case 6:
        final count = rust.batchRename(dir, _paramCtrl.text.trim());
        setState(() => _toolOutput = count >= 0
            ? '✅ Đã đổi tên an toàn $count mục theo prefix "${_paramCtrl.text.trim()}".'
            : '❌ Đổi tên thất bại (kiểm tra đường dẫn hoặc Rust DLL).');
      default:
        setState(() => _toolOutput = 'ℹ️ Công cụ đã sẵn sàng qua Rust Core (${rust.getPlatformInfo()}).');
    }
    widget.controller.addLog('INFO', _toolOutput);
  }

  Future<void> _runPacker(String dir) async {
    if (_selectedFormats.isEmpty) {
      setState(() => _toolOutput = '⚠️ Vui lòng chọn ít nhất 1 định dạng xuất (CBZ / ZIP / PDF / MOBI).');
      return;
    }
    final outRoot = _outDirCtrl.text.trim().isNotEmpty
        ? _outDirCtrl.text.trim()
        : p.join(p.dirname(dir), 'packed');
    setState(() {
      _isPacking = true;
      _toolOutput = '⏳ Đang đóng gói ${_selectedFormats.map((e) => e.name.toUpperCase()).join(', ')}...';
    });
    try {
      final targets = <Directory>[];
      if (_packPerChapter) {
        final subs = Directory(dir).listSync(followLinks: false).whereType<Directory>().toList()
          ..sort((a, b) => a.path.toLowerCase().compareTo(b.path.toLowerCase()));
        targets.addAll(subs);
      }
      if (targets.isEmpty) {
        targets.add(Directory(dir));
      }

      var doneFiles = 0;
      var totalSize = 0;
      var lastOut = '';
      for (final target in targets) {
        final baseName = p.basename(target.path);
        for (final fmt in _selectedFormats) {
          final outPath = _packPerChapter
              ? p.join(outRoot, p.basename(dir), '$baseName.${fmt.name}')
              : p.join(outRoot, '$baseName.${fmt.name}');
          if (mounted) {
            setState(() => _toolOutput = '⏳ Đang đóng gói [${fmt.name.toUpperCase()}] $baseName...');
          }
          final res = await _packer.packComic(
            sourceDir: target.path,
            outputPath: outPath,
            format: fmt,
          );
          doneFiles++;
          totalSize += res.sizeBytes;
          lastOut = res.outputPath;
        }
      }
      final mb = (totalSize / (1024 * 1024)).toStringAsFixed(2);
      setState(() {
        _toolOutput = '✅ Hoàn tất $doneFiles file ($mb MB)\n📁 Lưu tại: $lastOut';
      });
    } catch (e) {
      setState(() => _toolOutput = '❌ Lỗi đóng gói: $e');
    } finally {
      if (mounted) setState(() => _isPacking = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    final s = c.s;
    final tools = [
      (s.toolSplitMerge, 'Chia hoặc gộp nhiều thư mục chương truyện nhanh chóng.'),
      (s.toolSliceLong, 'Cắt ảnh webtoon cuộn dài thành các trang chuẩn theo chiều cao.'),
      (s.toolImageProcess, 'Auto-Crop viền trắng/đen, chỉnh Brightness/Contrast/Saturation bằng Rust Core.'),
      (s.toolPackConvert, 'Đóng gói thư mục truyện sang ZIP / CBZ tốc độ cao.'),
      (s.toolMerger, 'Gộp nhiều file nén hoặc nối nhiều chapter thành tập (Volume).'),
      (s.toolScanOffline, 'Quét phát hiện chapter bị thiếu số thứ tự trên ổ cứng.'),
      (s.toolRename, 'Đổi tên hàng loạt chapter/ảnh theo quy tắc chuẩn.'),
      (s.toolDualSort, 'Dual Picture Sort: So sánh và phân loại ảnh kép chuyên sâu.'),
      (s.toolFileAssoc, 'Đăng ký mở file .cbz / .cbr / .zip bằng Comic Media GMTPC.'),
    ];

    return Column(
      children: [
        Container(
          color: AppColors.bgSurface,
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
          child: SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: List.generate(tools.length, (i) {
                return Padding(
                  padding: const EdgeInsets.only(right: 6),
                  child: ChoiceChip(
                    label: Text(tools[i].$1, style: const TextStyle(fontSize: 12)),
                    selected: c.toolsSubTabIndex == i,
                    onSelected: (_) => c.setToolsSubTab(i),
                  ),
                );
              }),
            ),
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      tools[c.toolsSubTabIndex].$1,
                      style: const TextStyle(fontSize: 17, fontWeight: FontWeight.bold, color: AppColors.accent),
                    ),
                    const SizedBox(height: 6),
                    Text(
                      tools[c.toolsSubTabIndex].$2,
                      style: const TextStyle(fontSize: 12.5, color: AppColors.textMuted),
                    ),
                    const SizedBox(height: 14),
                    if (c.toolsSubTabIndex != 8)
                      Row(
                        children: [
                          Expanded(
                            child: TextField(
                              controller: _dirCtrl,
                              decoration: InputDecoration(
                                labelText: s.isVi ? 'Đường dẫn thư mục mục tiêu' : 'Target Folder Path',
                                hintText: c.downloadRootDir,
                              ),
                            ),
                          ),
                        const SizedBox(width: 8),
                        OutlinedButton.icon(
                          onPressed: () async {
                            final picked = await FilePicker.platform.getDirectoryPath();
                            if (picked != null && picked.isNotEmpty) {
                              _dirCtrl.text = picked;
                            }
                          },
                          icon: const Icon(Icons.folder_open, size: 16),
                          label: const Text('Chọn'),
                        ),
                      ],
                    ),
                    if (c.toolsSubTabIndex == 3) ...[
                      const SizedBox(height: 10),
                      Row(
                        children: [
                          Expanded(
                            child: TextField(
                              controller: _outDirCtrl,
                              decoration: const InputDecoration(
                                labelText: 'Thư mục lưu file đóng gói (mặc định: packed)',
                                isDense: true,
                              ),
                            ),
                          ),
                          const SizedBox(width: 8),
                          OutlinedButton.icon(
                            onPressed: () async {
                              final picked = await FilePicker.platform.getDirectoryPath();
                              if (picked != null && picked.isNotEmpty) {
                                _outDirCtrl.text = picked;
                              }
                            },
                            icon: const Icon(Icons.folder_open, size: 16),
                            label: const Text('Chọn Thư Mục'),
                          ),
                        ],
                      ),
                      const SizedBox(height: 10),
                      Wrap(
                        spacing: 8,
                        runSpacing: 6,
                        crossAxisAlignment: WrapCrossAlignment.center,
                        children: [
                          const Text('Định dạng xuất:', style: TextStyle(fontSize: 12, color: AppColors.textMuted)),
                          for (final fmt in PackFormat.values)
                            FilterChip(
                              label: Text(
                                '${fmt.name.toUpperCase()} (.${fmt.name})',
                                style: const TextStyle(fontSize: 11.5),
                              ),
                              selected: _selectedFormats.contains(fmt),
                              onSelected: (v) {
                                setState(() {
                                  if (v) {
                                    _selectedFormats.add(fmt);
                                  } else {
                                    _selectedFormats.remove(fmt);
                                  }
                                });
                              },
                            ),
                        ],
                      ),
                      const SizedBox(height: 6),
                      CheckboxListTile(
                        dense: true,
                        contentPadding: EdgeInsets.zero,
                        controlAffinity: ListTileControlAffinity.leading,
                        value: _packPerChapter,
                        onChanged: (v) => setState(() => _packPerChapter = v ?? false),
                        title: const Text(
                          'Đóng gói từng thư mục con (Chapter) thành 1 file riêng',
                          style: TextStyle(fontSize: 12),
                        ),
                      ),
                    ],
                    if (c.toolsSubTabIndex == 6) ...[
                      const SizedBox(height: 10),
                      TextField(
                        controller: _paramCtrl,
                        decoration: InputDecoration(
                          labelText: s.isVi ? 'Tiền tố đổi tên (Prefix)' : 'Rename Prefix',
                        ),
                      ),
                    ],
                    if (c.toolsSubTabIndex == 8) ...[
                      const SizedBox(height: 10),
                      _assocCard(
                        title: '1. Mở Mặc Định Tệp Hình Ảnh & Sách Truyện (.png, .jpg, .webp, .pdf, .mobi)',
                        active: _assocStatus.imageBookDefault,
                        onToggle: () async {
                          await _assoc.setImageBookDefault(!_assocStatus.imageBookDefault);
                          await _refreshAssocStatus();
                        },
                      ),
                      const SizedBox(height: 8),
                      _assocCard(
                        title: '2. Menu Chuột Phải Cho Thư Mục & Tệp Nén (.zip, .cbz, .pdf)',
                        active: _assocStatus.archiveFolderContextMenu,
                        onToggle: () async {
                          await _assoc.setArchiveAndFolderContextMenu(!_assocStatus.archiveFolderContextMenu);
                          await _refreshAssocStatus();
                        },
                      ),
                      const SizedBox(height: 8),
                      _assocCard(
                        title: '3. Mở Mặc Định Tệp Video & Audio (.mkv, .mp4, .ts, .webm, .mp3, .flac)',
                        active: _assocStatus.mediaDefault,
                        onToggle: () async {
                          await _assoc.setMediaDefault(!_assocStatus.mediaDefault);
                          await _refreshAssocStatus();
                        },
                      ),
                      const SizedBox(height: 10),
                      Wrap(
                        spacing: 8,
                        children: [
                          FilledButton.icon(
                            onPressed: () async {
                              await _assoc.enableAll();
                              await _refreshAssocStatus();
                            },
                            icon: const Icon(Icons.bolt, size: 16),
                            label: const Text('KÍCH HOẠT TẤT CẢ'),
                          ),
                          OutlinedButton.icon(
                            onPressed: () async {
                              await _assoc.disableAll();
                              await _refreshAssocStatus();
                            },
                            icon: const Icon(Icons.delete_outline, size: 16),
                            label: const Text('GỠ BỎ TẤT CẢ'),
                          ),
                          OutlinedButton.icon(
                            onPressed: _refreshAssocStatus,
                            icon: const Icon(Icons.refresh, size: 16),
                            label: const Text('LÀM MỚI'),
                          ),
                        ],
                      ),
                    ],
                    if (c.toolsSubTabIndex != 8) ...[
                      const SizedBox(height: 12),
                      FilledButton.icon(
                        onPressed: _isPacking ? null : () => _runActiveTool(c.toolsSubTabIndex),
                        icon: const Icon(Icons.play_arrow, size: 16),
                        label: Text(
                          c.toolsSubTabIndex == 3
                              ? (s.isVi ? 'Đóng Gói Ngay' : 'Pack Now')
                              : (s.isVi ? 'Thực thi bằng Rust Core' : 'Execute via Rust Core'),
                        ),
                      ),
                    ],
                    if (_toolOutput.isNotEmpty) ...[
                      const SizedBox(height: 12),
                      Text(_toolOutput, style: const TextStyle(fontSize: 12.5, color: AppColors.success)),
                    ],
                    const Spacer(),
                    Text(
                      c.rust.isNativeLoaded
                          ? '⚡ Rust Core Native Engine: ACTIVE (${c.rust.getPlatformInfo()})'
                          : '⚡ Rust Core Engine: ${s.rustCoreFallback}',
                      style: const TextStyle(fontSize: 11.5, color: AppColors.textMuted),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ],
    );
  }

  Widget _assocCard({
    required String title,
    required bool active,
    required Future<void> Function() onToggle,
  }) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
      decoration: BoxDecoration(
        color: AppColors.bgCard,
        borderRadius: BorderRadius.circular(8),
        border: Border.all(color: active ? AppColors.success : AppColors.border),
      ),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(title, style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600)),
                Text(
                  active ? '● Đang BẬT (Đã liên kết)' : '○ Đang TẮT',
                  style: TextStyle(fontSize: 11, color: active ? AppColors.success : AppColors.textMuted),
                ),
              ],
            ),
          ),
          OutlinedButton(
            onPressed: onToggle,
            child: Text(active ? 'TẮT' : 'BẬT MẶC ĐỊNH', style: const TextStyle(fontSize: 11.5)),
          ),
        ],
      ),
    );
  }
}
