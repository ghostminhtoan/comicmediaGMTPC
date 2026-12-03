import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../models/comic_models.dart';
import '../../state/app_controller.dart';

class DownloadTab extends StatefulWidget {
  final AppController controller;

  const DownloadTab({super.key, required this.controller});

  @override
  State<DownloadTab> createState() => _DownloadTabState();
}

class _DownloadTabState extends State<DownloadTab> {
  final TextEditingController _urlController = TextEditingController();

  @override
  void dispose() {
    _urlController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    final s = c.s;
    final subTabs = [s.subQueue, s.subScanMissing, s.subLogs, s.subReverse];

    return Column(
      children: [
        // Action Toolbar
        Container(
          color: AppColors.bgSurface,
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
          child: Column(
            children: [
              Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: _urlController,
                      decoration: InputDecoration(
                        hintText: s.addUrlHint,
                        hintStyle: const TextStyle(color: AppColors.textMuted, fontSize: 12),
                      ),
                      onSubmitted: (v) {
                        c.addUrlToQueue(v);
                        _urlController.clear();
                      },
                    ),
                  ),
                  const SizedBox(width: 8),
                  ElevatedButton.icon(
                    onPressed: () {
                      c.addUrlToQueue(_urlController.text);
                      _urlController.clear();
                    },
                    icon: const Icon(Icons.add, size: 16),
                    label: Text(s.addToQueue, style: const TextStyle(fontSize: 12)),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              Wrap(
                spacing: 6,
                runSpacing: 6,
                children: [
                  FilledButton(
                    onPressed: () => c.setDownloading(!c.isDownloading),
                    child: Text(c.isDownloading ? s.pauseDownload : s.startDownload,
                        style: const TextStyle(fontSize: 12)),
                  ),
                  OutlinedButton(
                    onPressed: () => c.setDownloading(false),
                    child: Text(s.stopDownload, style: const TextStyle(fontSize: 12)),
                  ),
                  OutlinedButton(
                    onPressed: () => c.setAllQueueChecked(true),
                    child: Text(s.checkAll, style: const TextStyle(fontSize: 12)),
                  ),
                  OutlinedButton(
                    onPressed: () => c.setAllQueueChecked(false),
                    child: Text(s.uncheckAll, style: const TextStyle(fontSize: 12)),
                  ),
                  OutlinedButton(
                    onPressed: c.invertQueueChecked,
                    child: Text(s.invertCheck, style: const TextStyle(fontSize: 12)),
                  ),
                  PopupMenuButton<int>(
                    onSelected: c.splitSelectedParallel,
                    itemBuilder: (_) => const [
                      PopupMenuItem(value: 50, child: Text('50 chap / nhánh')),
                      PopupMenuItem(value: 100, child: Text('100 chap / nhánh')),
                      PopupMenuItem(value: 200, child: Text('200 chap / nhánh')),
                      PopupMenuItem(value: 300, child: Text('300 chap / nhánh')),
                      PopupMenuItem(value: 400, child: Text('400 chap / nhánh')),
                    ],
                    child: Container(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 7),
                      decoration: BoxDecoration(
                        border: Border.all(color: AppColors.border),
                        borderRadius: BorderRadius.circular(6),
                      ),
                      child: Text(s.splitParallel, style: const TextStyle(fontSize: 12, color: AppColors.accent)),
                    ),
                  ),
                ],
              ),
            ],
          ),
        ),
        // Sub-tab selector
        Container(
          color: AppColors.bgDeep,
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
          child: SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: List.generate(subTabs.length, (i) {
                final selected = c.downloadSubTabIndex == i;
                return Padding(
                  padding: const EdgeInsets.only(right: 6),
                  child: ChoiceChip(
                    label: Text(subTabs[i], style: const TextStyle(fontSize: 12)),
                    selected: selected,
                    onSelected: (_) => c.setDownloadSubTab(i),
                  ),
                );
              }),
            ),
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: switch (c.downloadSubTabIndex) {
            0 => _buildQueueList(c),
            1 => _buildScanMissingView(c),
            2 => _buildLogsView(c),
            _ => _buildReverseListView(c),
          },
        ),
      ],
    );
  }

  Widget _buildQueueList(AppController c) {
    if (c.queue.isEmpty) {
      return Center(
        child: Text(
          c.s.isVi
              ? 'Hàng chờ trống. Dán URL truyện ở trên để bắt đầu.'
              : 'Queue is empty. Paste a comic URL above to start.',
          style: const TextStyle(color: AppColors.textMuted),
        ),
      );
    }
    return ListView.builder(
      padding: const EdgeInsets.all(8),
      itemCount: c.queue.length,
      itemBuilder: (_, idx) {
        final item = c.queue[idx];
        return Card(
          margin: const EdgeInsets.only(bottom: 6),
          child: ListTile(
            leading: Checkbox(
              value: item.isChecked,
              onChanged: (v) => c.toggleQueueCheck(item.id, v ?? false),
            ),
            title: Text(item.title, style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13)),
            subtitle: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('${item.sourceDomain} • ${item.url}',
                    maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                const SizedBox(height: 4),
                LinearProgressIndicator(value: item.progress, minHeight: 4),
              ],
            ),
            trailing: _statusBadge(item.status),
          ),
        );
      },
    );
  }

  Widget _statusBadge(DownloadStatus status) {
    final (label, color) = switch (status) {
      DownloadStatus.queued => ('Queued', AppColors.textMuted),
      DownloadStatus.downloading => ('Downloading', AppColors.accent),
      DownloadStatus.paused => ('Paused', AppColors.warning),
      DownloadStatus.completed => ('Done', AppColors.success),
      DownloadStatus.error => ('Error', AppColors.danger),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.15),
        borderRadius: BorderRadius.circular(4),
        border: Border.all(color: color.withValues(alpha: 0.5)),
      ),
      child: Text(label, style: TextStyle(fontSize: 11, color: color, fontWeight: FontWeight.w600)),
    );
  }

  Widget _buildScanMissingView(AppController c) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Text(
          c.s.isVi
              ? '🔍 Scan Thiếu Chap: So sánh danh sách chapter Online với thư mục lưu trữ nội bộ (Rust Core Indexer).'
              : '🔍 Scan Missing Chapters: Compare online chapters against local storage (Rust Core Indexer).',
          textAlign: TextAlign.center,
          style: const TextStyle(color: AppColors.textMuted),
        ),
      ),
    );
  }

  Widget _buildLogsView(AppController c) {
    return ListView.builder(
      padding: const EdgeInsets.all(8),
      itemCount: c.logs.length,
      itemBuilder: (_, i) {
        final log = c.logs[i];
        final hh = log.timestamp.hour.toString().padLeft(2, '0');
        final mm = log.timestamp.minute.toString().padLeft(2, '0');
        final ss = log.timestamp.second.toString().padLeft(2, '0');
        return Padding(
          padding: const EdgeInsets.symmetric(vertical: 2),
          child: Text(
            '[$hh:$mm:$ss] [${log.level}] ${log.message}',
            style: const TextStyle(fontFamily: 'monospace', fontSize: 11.5, color: AppColors.textPrimary),
          ),
        );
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
