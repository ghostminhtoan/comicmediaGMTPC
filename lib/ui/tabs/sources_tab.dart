import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../models/comic_models.dart';
import '../../state/app_controller.dart';

class SourcesTab extends StatelessWidget {
  final AppController controller;

  const SourcesTab({super.key, required this.controller});

  @override
  Widget build(BuildContext context) {
    final s = controller.s;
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
                    selected: controller.sourcesSubTabIndex == i,
                    onSelected: (_) => controller.setSourcesSubTab(i),
                  ),
                );
              }),
            ),
          ),
        ),
        const Divider(height: 1, color: AppColors.borderSubtle),
        Expanded(
          child: switch (controller.sourcesSubTabIndex) {
            0 => _buildSourceGrid(SourceCategory.manga),
            1 => _buildSourceGrid(SourceCategory.english),
            2 => _buildSourceGrid(SourceCategory.hentai),
            3 => _buildSourceGrid(SourceCategory.novel),
            4 => _buildSourceSearch(),
            _ => _buildSourcePasswords(),
          },
        ),
      ],
    );
  }

  Widget _buildSourceGrid(SourceCategory category) {
    final sites = kAllSupportedSources.where((e) => e.category == category).toList();
    return GridView.builder(
      padding: const EdgeInsets.all(12),
      gridDelegate: const SliverGridDelegateWithMaxCrossAxisExtent(
        maxCrossAxisExtent: 260,
        mainAxisExtent: 112,
        crossAxisSpacing: 10,
        mainAxisSpacing: 10,
      ),
      itemCount: sites.length,
      itemBuilder: (_, idx) {
        final site = sites[idx];
        return Card(
          child: Padding(
            padding: const EdgeInsets.all(10),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    const Icon(Icons.public, size: 16, color: AppColors.accent),
                    const SizedBox(width: 6),
                    Expanded(
                      child: Text(site.name,
                          style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 13),
                          overflow: TextOverflow.ellipsis),
                    ),
                    if (site.requiresAuth)
                      const Icon(Icons.key, size: 14, color: AppColors.warning),
                  ],
                ),
                const SizedBox(height: 4),
                Text(site.baseUrl,
                    style: const TextStyle(fontSize: 11, color: AppColors.textMuted),
                    overflow: TextOverflow.ellipsis),
                const Spacer(),
                Align(
                  alignment: Alignment.bottomRight,
                  child: TextButton(
                    onPressed: () {
                      controller.addUrlToQueue(site.baseUrl);
                      controller.setRootTab(0);
                    },
                    child: Text(controller.s.isVi ? 'Nạp mẫu vào Hàng chờ' : 'Send to Queue',
                        style: const TextStyle(fontSize: 11)),
                  ),
                ),
              ],
            ),
          ),
        );
      },
    );
  }

  Widget _buildSourceSearch() {
    return Center(
      child: Text(
        controller.s.isVi
            ? '🔍 Tìm Kiếm trực tiếp trên 18+ nguồn truyện (Manga, English, Hentai, Novel).'
            : '🔍 Direct search across 18+ comic sources.',
        style: const TextStyle(color: AppColors.textMuted),
      ),
    );
  }

  Widget _buildSourcePasswords() {
    return Center(
      child: Text(
        controller.s.isVi
            ? '🔑 Quản lý Cookie / Tài khoản đăng nhập nguồn (e-hentai.org, daomeoden, FlareSolverr).'
            : '🔑 Manage Source Cookies / Auth Credentials.',
        style: const TextStyle(color: AppColors.textMuted),
      ),
    );
  }
}
