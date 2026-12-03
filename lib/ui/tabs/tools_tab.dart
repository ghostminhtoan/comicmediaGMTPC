import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';

import '../../core/theme.dart';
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
  final TextEditingController _paramCtrl = TextEditingController(text: 'Chapter_');
  final FilePackerService _packer = FilePackerService();
  PackFormat _packFormat = PackFormat.cbz;
  bool _isPacking = false;
  String _toolOutput = '';

  @override
  void dispose() {
    _dirCtrl.dispose();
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
    setState(() {
      _isPacking = true;
      _toolOutput = '⏳ Đang đóng gói ${_packFormat.name.toUpperCase()}...';
    });
    try {
      final outPath = '$dir.${_packFormat.name}';
      final res = await _packer.packComic(
        sourceDir: dir,
        outputPath: outPath,
        format: _packFormat,
      );
      final mb = (res.sizeBytes / (1024 * 1024)).toStringAsFixed(2);
      setState(() {
        _toolOutput = '✅ Đã đóng gói ${res.outputPath}\n'
            '📚 Số chương: ${res.totalChapters} • 📄 Số trang: ${res.totalPages} • 💾 $mb MB';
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
                      Wrap(
                        spacing: 8,
                        runSpacing: 6,
                        crossAxisAlignment: WrapCrossAlignment.center,
                        children: [
                          const Text('Định dạng xuất:', style: TextStyle(fontSize: 12, color: AppColors.textMuted)),
                          for (final fmt in PackFormat.values)
                            ChoiceChip(
                              label: Text(
                                fmt == PackFormat.pdf ? 'PDF (Có mục lục chương)' : fmt.name.toUpperCase(),
                                style: const TextStyle(fontSize: 11.5),
                              ),
                              selected: _packFormat == fmt,
                              onSelected: (_) => setState(() => _packFormat = fmt),
                            ),
                        ],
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
}
