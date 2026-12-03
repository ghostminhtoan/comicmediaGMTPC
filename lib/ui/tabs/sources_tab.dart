import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../models/comic_models.dart';
import '../../state/app_controller.dart';

class SourcesTab extends StatefulWidget {
  final AppController controller;

  const SourcesTab({super.key, required this.controller});

  @override
  State<SourcesTab> createState() => _SourcesTabState();
}

class _SourcesTabState extends State<SourcesTab> {
  final TextEditingController _catUrlCtrl = TextEditingController();
  final TextEditingController _directUrlCtrl = TextEditingController();

  @override
  void initState() {
    super.initState();
    _catUrlCtrl.text = widget.controller.bulkCategoryUrl;
  }

  @override
  void dispose() {
    _catUrlCtrl.dispose();
    _directUrlCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    final s = c.s;
    final subTabs = [
      s.srcManga,
      s.srcEnglish,
      s.srcHentai,
      s.srcNovel,
      s.srcSearch,
      s.srcPassword,
    ];

    return Column(
      children: [
        Container(
          color: AppColors.bgSurface,
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
          child: SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: List.generate(subTabs.length, (i) {
                return Padding(
                  padding: const EdgeInsets.only(right: 6),
                  child: ChoiceChip(
                    label: Text(subTabs[i], style: const TextStyle(fontSize: 12)),
                    selected: c.sourcesSubTabIndex == i,
                    onSelected: (_) => c.setSourcesSubTab(i),
                  ),
                );
              }),
            ),
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: switch (c.sourcesSubTabIndex) {
            0 => _buildSourceWorkspace(SourceCategory.manga),
            1 => _buildSourceWorkspace(SourceCategory.english),
            2 => _buildSourceWorkspace(SourceCategory.hentai),
            3 => _buildSourceWorkspace(SourceCategory.novel),
            4 => _buildSourceSearch(),
            _ => _buildSourcePasswords(),
          },
        ),
      ],
    );
  }

  Widget _buildSourceWorkspace(SourceCategory category) {
    final c = widget.controller;
    final sites = kAllSupportedSources.where((e) => e.category == category).toList();
    final activeSite = sites.firstWhere(
      (e) => e.id == c.selectedSourceId,
      orElse: () => sites.first,
    );

    return ListView(
      padding: const EdgeInsets.all(12),
      children: [
        // Thanh chọn nguồn ngang giống Avalonia
        Wrap(
          spacing: 6,
          runSpacing: 6,
          children: sites.map((site) {
            final selected = site.id == activeSite.id;
            return ChoiceChip(
              label: Text(site.name, style: const TextStyle(fontSize: 11.5)),
              selected: selected,
              onSelected: (_) {
                c.selectSourceSite(site);
                _catUrlCtrl.text = c.bulkCategoryUrl;
              },
            );
          }).toList(),
        ),
        const SizedBox(height: 10),
        // Hàng nút nhanh giống Avalonia
        Wrap(
          spacing: 8,
          runSpacing: 6,
          children: [
            OutlinedButton.icon(
              onPressed: () => c.addLog('INFO', 'Mở web: ${activeSite.baseUrl}'),
              icon: const Icon(Icons.language, size: 15),
              label: const Text('Mở Web', style: TextStyle(fontSize: 11.5)),
            ),
            OutlinedButton.icon(
              onPressed: () {
                _catUrlCtrl.text = activeSite.defaultCategoryUrl;
                c.setBulkCategoryUrl(activeSite.defaultCategoryUrl);
              },
              icon: const Icon(Icons.restore, size: 15),
              label: const Text('Khôi phục Tag mặc định', style: TextStyle(fontSize: 11.5)),
            ),
            OutlinedButton.icon(
              onPressed: () {
                c.setRootTab(3);
                c.setLibrarySubTab(2);
              },
              icon: const Icon(Icons.history, size: 15),
              label: const Text('Lịch sử duyệt', style: TextStyle(fontSize: 11.5)),
            ),
            OutlinedButton.icon(
              onPressed: () {
                c.setRootTab(3);
                c.setLibrarySubTab(4);
              },
              icon: const Icon(Icons.star, size: 15, color: AppColors.warning),
              label: const Text('Lưu Bookmark', style: TextStyle(fontSize: 11.5)),
            ),
          ],
        ),
        const SizedBox(height: 12),
        // Khối 1: Lấy Truyện Hàng Loạt (giống Ảnh 1 mục 3)
        Card(
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '📚 Lấy Truyện Hàng Loạt (${activeSite.name}):',
                  style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 13.5, color: AppColors.accent),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: _catUrlCtrl,
                  onChanged: c.setBulkCategoryUrl,
                  style: const TextStyle(fontSize: 12.5),
                  decoration: const InputDecoration(
                    hintText: 'https://truyenqqko.com/the-loai/action-26',
                  ),
                ),
                const SizedBox(height: 10),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    ElevatedButton.icon(
                      style: ElevatedButton.styleFrom(backgroundColor: AppColors.accentHover, foregroundColor: Colors.white),
                      onPressed: () => c.setBulkPageRange(fromPage: 1, toPage: 1),
                      icon: const Icon(Icons.search, size: 15),
                      label: const Text('PHÂN TÍCH', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                    ),
                    _pageStepper('Từ:', c.bulkFromPage, (d) => c.setBulkPageRange(fromPage: c.bulkFromPage + d)),
                    _pageStepper('Đến:', c.bulkToPage, (d) => c.setBulkPageRange(toPage: c.bulkToPage + d)),
                    ElevatedButton(
                      style: ElevatedButton.styleFrom(backgroundColor: AppColors.success, foregroundColor: Colors.black),
                      onPressed: c.isBulkCrawling ? null : () => c.startBulkCrawl(append: false),
                      child: const Text('🟢 CÀO MỚI', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                    ),
                    ElevatedButton(
                      style: ElevatedButton.styleFrom(backgroundColor: Colors.teal, foregroundColor: Colors.white),
                      onPressed: c.isBulkCrawling ? null : () => c.startBulkCrawl(append: true),
                      child: const Text('+ CÀO THÊM', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                    ),
                    OutlinedButton(
                      onPressed: c.isBulkCrawling ? c.stopBulkCrawl : null,
                      child: const Text('⏹ Dừng cào', style: TextStyle(fontSize: 11.5)),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Text(c.bulkCrawlStatus, style: const TextStyle(fontSize: 11.5, color: AppColors.success)),
              ],
            ),
          ),
        ),
        const SizedBox(height: 10),
        // Khối 2: Dán Link Truyện Trực Tiếp Để Tải Từng Bộ
        Card(
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text(
                  '⚡ Hoặc Dán Link Truyện Trực Tiếp Để Tải Từng Bộ:',
                  style: TextStyle(fontWeight: FontWeight.bold, fontSize: 13, color: AppColors.warning),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: _directUrlCtrl,
                  style: const TextStyle(fontSize: 12.5),
                  decoration: InputDecoration(
                    hintText: 'Dán link truyện ${activeSite.name}...',
                  ),
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  children: [
                    ElevatedButton.icon(
                      style: ElevatedButton.styleFrom(backgroundColor: AppColors.accentHover, foregroundColor: Colors.white),
                      onPressed: () {
                        c.addUrlToQueue(_directUrlCtrl.text);
                        _directUrlCtrl.clear();
                        c.setRootTab(0);
                      },
                      icon: const Icon(Icons.search, size: 15),
                      label: const Text('LẤY LINK & XEM TIẾN TRÌNH', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                    ),
                    ElevatedButton(
                      style: ElevatedButton.styleFrom(backgroundColor: AppColors.success, foregroundColor: Colors.black),
                      onPressed: () {
                        c.addUrlToQueue(_directUrlCtrl.text);
                        _directUrlCtrl.clear();
                      },
                      child: const Text('+ Thêm vào Queue', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ],
    );
  }

  Widget _pageStepper(String label, int val, void Function(int) onStep) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 3),
      decoration: BoxDecoration(
        color: AppColors.bgDeep,
        borderRadius: BorderRadius.circular(6),
        border: Border.all(color: AppColors.border),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text('$label ', style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
          InkWell(
            onTap: () => onStep(-1),
            child: const Padding(padding: EdgeInsets.symmetric(horizontal: 4), child: Text('▼', style: TextStyle(fontSize: 10, color: AppColors.accent))),
          ),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 4),
            child: Text('$val', style: const TextStyle(fontSize: 12, fontWeight: FontWeight.bold)),
          ),
          InkWell(
            onTap: () => onStep(1),
            child: const Padding(padding: EdgeInsets.symmetric(horizontal: 4), child: Text('▲', style: TextStyle(fontSize: 10, color: AppColors.accent))),
          ),
        ],
      ),
    );
  }

  Widget _buildSourceSearch() {
    return Center(
      child: Text(
        widget.controller.s.isVi
            ? '🔍 Tìm Kiếm trực tiếp trên 18+ nguồn truyện (Manga, English, Hentai, Novel).'
            : '🔍 Direct search across 18+ comic sources.',
        style: const TextStyle(color: AppColors.textMuted),
      ),
    );
  }

  Widget _buildSourcePasswords() {
    return Center(
      child: Text(
        widget.controller.s.isVi
            ? '🔑 Quản lý Cookie / Tài khoản đăng nhập nguồn (e-hentai.org, daomeoden, FlareSolverr).'
            : '🔑 Manage Source Cookies / Auth Credentials.',
        style: const TextStyle(color: AppColors.textMuted),
      ),
    );
  }
}
