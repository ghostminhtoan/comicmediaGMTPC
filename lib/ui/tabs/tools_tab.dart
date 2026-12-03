import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../state/app_controller.dart';

class ToolsTab extends StatelessWidget {
  final AppController controller;

  const ToolsTab({super.key, required this.controller});

  @override
  Widget build(BuildContext context) {
    final s = controller.s;
    final tools = [
      (s.toolSplitMerge, 'Chia hoặc gộp nhiều thư mục chương truyện nhanh chóng.'),
      (s.toolSliceLong, 'Cắt ảnh webtoon cuộn dài thành các trang chuẩn theo chiều cao.'),
      (s.toolImageProcess, 'Auto-Crop viền trắng/đen, chỉnh Brightness/Contrast/Saturation bằng Rust Core.'),
      (s.toolPackConvert, 'Đóng gói thư mục truyện sang ZIP / CBZ / PDF tốc độ cao.'),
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
                    selected: controller.toolsSubTabIndex == i,
                    onSelected: (_) => controller.setToolsSubTab(i),
                  ),
                );
              }),
            ),
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: Padding(
            padding: const EdgeInsets.all(20),
            child: Card(
              child: Padding(
                padding: const EdgeInsets.all(20),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      tools[controller.toolsSubTabIndex].$1,
                      style: const TextStyle(fontSize: 18, fontWeight: FontWeight.bold, color: AppColors.accent),
                    ),
                    const SizedBox(height: 8),
                    Text(
                      tools[controller.toolsSubTabIndex].$2,
                      style: const TextStyle(fontSize: 13, color: AppColors.textMuted),
                    ),
                    const SizedBox(height: 16),
                    Text(
                      controller.rust.isNativeLoaded
                          ? '⚡ Rust Core Native Engine: ACTIVE (${controller.rust.getPlatformInfo()})'
                          : '⚡ Rust Core Engine: ${controller.s.rustCoreFallback}',
                      style: const TextStyle(fontSize: 12, color: AppColors.success),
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
