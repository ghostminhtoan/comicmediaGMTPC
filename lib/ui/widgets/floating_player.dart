import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../state/app_controller.dart';

class FloatingMediaPlayer extends StatelessWidget {
  final AppController controller;

  const FloatingMediaPlayer({super.key, required this.controller});

  @override
  Widget build(BuildContext context) {
    if (!controller.showFloatingPlayer) return const SizedBox.shrink();
    return Material(
      color: Colors.transparent,
      child: Container(
        width: 280,
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
        decoration: BoxDecoration(
          color: AppColors.bgCard.withValues(alpha: 0.95),
          borderRadius: BorderRadius.circular(10),
          border: Border.all(color: AppColors.accent.withValues(alpha: 0.6)),
          boxShadow: const [BoxShadow(color: Colors.black54, blurRadius: 12)],
        ),
        child: Row(
          children: [
            IconButton(
              icon: Icon(
                controller.isPlayingMedia ? Icons.pause_circle_filled : Icons.play_circle_filled,
                color: AppColors.accent,
              ),
              onPressed: controller.togglePlayMedia,
            ),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                mainAxisSize: MainAxisSize.min,
                children: [
                  Text(
                    controller.currentTrackTitle,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.w600),
                  ),
                  SliderTheme(
                    data: SliderTheme.of(context).copyWith(thumbShape: const RoundSliderThumbShape(enabledThumbRadius: 5)),
                    child: Slider(
                      value: controller.mediaVolume,
                      onChanged: controller.setMediaVolume,
                    ),
                  ),
                ],
              ),
            ),
            IconButton(
              icon: const Icon(Icons.close, size: 16, color: AppColors.textMuted),
              onPressed: controller.toggleFloatingPlayer,
            ),
          ],
        ),
      ),
    );
  }
}
