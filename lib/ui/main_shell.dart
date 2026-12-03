import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/theme.dart';
import '../../state/app_controller.dart';
import 'tabs/batch_search_tab.dart';
import 'tabs/download_tab.dart';
import 'tabs/library_tab.dart';
import 'tabs/sources_tab.dart';
import 'tabs/tools_tab.dart';
import 'widgets/floating_player.dart';

class MainShell extends StatelessWidget {
  final AppController controller;

  const MainShell({super.key, required this.controller});

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: controller,
      builder: (context, _) {
        final s = controller.s;
        final rootTabs = [
          s.tabDownload,
          s.tabSources,
          s.tabTools,
          s.tabLibrary,
          s.tabSearch,
        ];

        return Scaffold(
          body: Stack(
            children: [
              Column(
                children: [
                  _buildHeaderBar(context),
                  Container(
                    color: AppColors.bgSurface,
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                    child: SingleChildScrollView(
                      scrollDirection: Axis.horizontal,
                      child: Row(
                        children: List.generate(rootTabs.length, (i) {
                          final selected = controller.rootTabIndex == i;
                          return Padding(
                            padding: const EdgeInsets.only(right: 6),
                            child: ChoiceChip(
                              label: Text(
                                rootTabs[i],
                                style: TextStyle(
                                  fontSize: 12.5,
                                  fontWeight: selected ? FontWeight.bold : FontWeight.w500,
                                ),
                              ),
                              selected: selected,
                              onSelected: (_) => controller.setRootTab(i),
                            ),
                          );
                        }),
                      ),
                    ),
                  ),
                  const Divider(height: 1, color: AppColors.borderSubtle),
                  Expanded(
                    child: switch (controller.rootTabIndex) {
                      0 => DownloadTab(controller: controller),
                      1 => SourcesTab(controller: controller),
                      2 => ToolsTab(controller: controller),
                      3 => LibraryTab(controller: controller),
                      _ => BatchSearchTab(controller: controller),
                    },
                  ),
                ],
              ),
              Positioned(
                right: 14,
                bottom: 14,
                child: FloatingMediaPlayer(controller: controller),
              ),
            ],
          ),
        );
      },
    );
  }

  Widget _buildHeaderBar(BuildContext context) {
    final s = controller.s;
    return Container(
      color: AppColors.bgSurface,
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
      child: SafeArea(
        bottom: false,
        child: Wrap(
          spacing: 8,
          runSpacing: 6,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                const Icon(Icons.auto_stories, color: AppColors.accent, size: 22),
                const SizedBox(width: 8),
                Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(s.appTitle, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 15)),
                    Text(
                      controller.rust.isNativeLoaded ? s.rustCoreOnline : s.rustCoreFallback,
                      style: TextStyle(
                        fontSize: 10.5,
                        color: controller.rust.isNativeLoaded ? AppColors.success : AppColors.warning,
                      ),
                    ),
                  ],
                ),
              ],
            ),
            ElevatedButton.icon(
              onPressed: () async {
                final data = await Clipboard.getData(Clipboard.kTextPlain);
                if (data?.text != null && data!.text!.trim().isNotEmpty) {
                  controller.addUrlToQueue(data.text!);
                }
              },
              icon: const Icon(Icons.content_paste, size: 14),
              label: Text(s.pasteLink, style: const TextStyle(fontSize: 11.5)),
            ),
            // CPU Threads pill
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
              decoration: BoxDecoration(
                color: AppColors.bgDeep,
                borderRadius: BorderRadius.circular(6),
                border: Border.all(color: AppColors.border),
              ),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Text('⚡ ${s.cpuLabel}: ', style: const TextStyle(fontSize: 11, color: AppColors.textMuted)),
                  InkWell(
                    onTap: () => controller.changeCpuThreads(-1),
                    child: const Padding(
                      padding: EdgeInsets.symmetric(horizontal: 4),
                      child: Text('−', style: TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold)),
                    ),
                  ),
                  Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 6),
                    child: Text('${controller.cpuThreads}',
                        style: const TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold, fontSize: 12)),
                  ),
                  InkWell(
                    onTap: () => controller.changeCpuThreads(1),
                    child: const Padding(
                      padding: EdgeInsets.symmetric(horizontal: 4),
                      child: Text('+', style: TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold)),
                    ),
                  ),
                ],
              ),
            ),
            Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Checkbox(
                  value: controller.autoPasteClipboard,
                  onChanged: (v) => controller.toggleAutoPaste(v ?? false),
                ),
                Text('⚡ ${s.autoPaste}', style: const TextStyle(fontSize: 11.5, color: AppColors.accent)),
              ],
            ),
            OutlinedButton(
              onPressed: controller.toggleLanguage,
              child: Text(s.langLabel, style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.bold)),
            ),
          ],
        ),
      ),
    );
  }
}
