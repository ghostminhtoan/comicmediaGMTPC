import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../state/app_controller.dart';

class BatchSearchTab extends StatefulWidget {
  final AppController controller;

  const BatchSearchTab({super.key, required this.controller});

  @override
  State<BatchSearchTab> createState() => _BatchSearchTabState();
}

class _BatchSearchTabState extends State<BatchSearchTab> {
  final TextEditingController _queryCtrl = TextEditingController();

  @override
  void initState() {
    super.initState();
    if (widget.controller.batchSearchPrefill.isNotEmpty) {
      _queryCtrl.text = widget.controller.batchSearchPrefill;
    }
  }

  @override
  void dispose() {
    _queryCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.controller.s;
    return Padding(
      padding: const EdgeInsets.all(12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            s.isVi
                ? '🔍 Tìm Truyện Hàng Loạt (Nhập mỗi dòng 1 tên truyện)'
                : '🔍 Batch Comic Search (One title per line)',
            style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 14, color: AppColors.accent),
          ),
          const SizedBox(height: 8),
          TextField(
            controller: _queryCtrl,
            maxLines: 4,
            decoration: InputDecoration(
              hintText: s.isVi ? 'Ví dụ:\nOne Piece\nSolo Leveling' : 'Example:\nOne Piece\nSolo Leveling',
            ),
          ),
          const SizedBox(height: 8),
          FilledButton.icon(
            onPressed: () {
              final lines = _queryCtrl.text
                  .split('\n')
                  .map((e) => e.trim())
                  .where((e) => e.isNotEmpty)
                  .toList();
              widget.controller.addLog('INFO', 'Tìm truyện hàng loạt: ${lines.length} từ khóa');
            },
            icon: const Icon(Icons.search, size: 16),
            label: Text(s.isVi ? 'Quét đa nguồn' : 'Search All Sources'),
          ),
        ],
      ),
    );
  }
}
