import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../services/app_update_service.dart';

Future<void> showUpdateBetaDialog(BuildContext context) {
  return showDialog<void>(
    context: context,
    barrierDismissible: false,
    builder: (_) => const _UpdateBetaDialog(),
  );
}

class _UpdateBetaDialog extends StatefulWidget {
  const _UpdateBetaDialog();

  @override
  State<_UpdateBetaDialog> createState() => _UpdateBetaDialogState();
}

class _UpdateBetaDialogState extends State<_UpdateBetaDialog> {
  final AppUpdateService _updater = AppUpdateService();
  BetaReleaseInfo? _info;
  String _status = 'Đang kiểm tra bản Beta từ GitHub Release "beta flutter"...';
  String? _error;
  bool _loadingInfo = true;
  bool _downloading = false;
  double _progress = 0.0;
  double _speedMbps = 0.0;

  @override
  void initState() {
    super.initState();
    _checkRelease();
  }

  Future<void> _checkRelease() async {
    try {
      final info = await _updater.fetchLatestBetaInfo();
      if (!mounted) return;
      setState(() {
        _info = info;
        _loadingInfo = false;
        if (info.targetAsset == null) {
          _status = 'Không tìm thấy gói ${_updater.expectedAssetName()} trên release "${info.title}".';
        } else {
          final mb = (info.targetAsset!.sizeBytes / (1024 * 1024)).toStringAsFixed(1);
          _status = 'Sẵn sàng cập nhật ${info.targetAsset!.name} ($mb MB)\nNgày phát hành: ${info.publishedAt}';
        }
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _loadingInfo = false;
        _error = 'Lỗi kiểm tra cập nhật: $e';
      });
    }
  }

  Future<void> _startAutoUpdate() async {
    final asset = _info?.targetAsset;
    if (asset == null) return;
    setState(() {
      _downloading = true;
      _error = null;
      _status = 'Đang tải trực tiếp ${asset.name}...';
    });

    try {
      final filePath = await _updater.downloadAsset(
        asset,
        onProgress: (rec, total, mbps) {
          if (!mounted) return;
          setState(() {
            _progress = total > 0 ? (rec / total).clamp(0.0, 1.0) : 0.0;
            _speedMbps = mbps;
            final recMb = (rec / (1024 * 1024)).toStringAsFixed(1);
            final totMb = (total / (1024 * 1024)).toStringAsFixed(1);
            _status = 'Đang tải $recMb / $totMb MB (${mbps.toStringAsFixed(1)} Mbps)...';
          });
        },
      );
      if (!mounted) return;
      setState(() => _status = 'Đang tự động cài đặt & khởi động lại...');
      await _updater.installDownloadedPackage(filePath);
      if (mounted) {
        setState(() {
          _downloading = false;
          _status = 'Đã kích hoạt trình cài đặt gói mới!';
        });
      }
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _downloading = false;
        _error = 'Lỗi cập nhật tự động: $e';
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final hasAsset = _info?.targetAsset != null;
    return AlertDialog(
      backgroundColor: AppColors.bgCard,
      title: const Text('🧪 Cập Nhật Beta Tự Động', style: TextStyle(fontSize: 16, fontWeight: FontWeight.bold)),
      content: SizedBox(
        width: 380,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Release: beta flutter (${AppUpdateService.betaTag})',
              style: const TextStyle(fontSize: 12, color: AppColors.accent, fontWeight: FontWeight.w600),
            ),
            const SizedBox(height: 10),
            if (_loadingInfo) const LinearProgressIndicator(),
            if (_error != null)
              Text(_error!, style: const TextStyle(color: AppColors.danger, fontSize: 12.5))
            else
              Text(_status, style: const TextStyle(fontSize: 12.5)),
            if (_downloading) ...[
              const SizedBox(height: 10),
              LinearProgressIndicator(value: _progress),
              const SizedBox(height: 4),
              Text(
                '${(_progress * 100).toStringAsFixed(1)}% • ${_speedMbps.toStringAsFixed(1)} Mbps',
                style: const TextStyle(fontSize: 11, color: AppColors.textMuted),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _downloading ? null : () => Navigator.of(context).pop(),
          child: const Text('Đóng'),
        ),
        if (hasAsset && !_downloading)
          FilledButton.icon(
            onPressed: _startAutoUpdate,
            icon: const Icon(Icons.system_update, size: 16),
            label: const Text('Tải & Cài Đặt Tự Động'),
          ),
      ],
    );
  }
}
