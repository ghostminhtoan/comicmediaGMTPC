import 'dart:convert';
import 'dart:io';

import 'package:archive/archive.dart';
import 'package:flutter/services.dart';
import 'package:path/path.dart' as p;

import 'portable_config_service.dart';

class BetaReleaseAsset {
  final String name;
  final String downloadUrl;
  final int sizeBytes;

  const BetaReleaseAsset({
    required this.name,
    required this.downloadUrl,
    required this.sizeBytes,
  });
}

class BetaReleaseInfo {
  final String tagName;
  final String title;
  final String publishedAt;
  final BetaReleaseAsset? targetAsset;

  const BetaReleaseInfo({
    required this.tagName,
    required this.title,
    required this.publishedAt,
    required this.targetAsset,
  });
}

class AppUpdateService {
  static const String repoOwner = 'ghostminhtoan';
  static const String repoName = 'comicmediaGMTPC';
  static const String betaTag = 'beta-flutter';
  static const MethodChannel _androidUpdater = MethodChannel('com.gmtpc.comicmedia/updater');

  final HttpClient _client = HttpClient()
    ..connectionTimeout = const Duration(seconds: 20)
    ..userAgent = 'ComicMediaGMTPC-Updater/2.0';

  String expectedAssetName() {
    if (Platform.isWindows) return 'comic_media_gmtpc.exe';
    if (Platform.isAndroid) return 'ComicMediaGMTPC.apk';
    return 'ComicMediaGMTPC-linux-x64.tar.gz';
  }

  Future<BetaReleaseInfo> fetchLatestBetaInfo() async {
    final url = 'https://api.github.com/repos/$repoOwner/$repoName/releases/tags/$betaTag';
    final req = await _client.getUrl(Uri.parse(url));
    req.headers.set(HttpHeaders.acceptHeader, 'application/vnd.github+json');
    final resp = await req.close();
    if (resp.statusCode < 200 || resp.statusCode >= 300) {
      throw HttpException('GitHub API HTTP ${resp.statusCode}');
    }

    final body = utf8.decode(await resp.fold<List<int>>([], (a, b) => a..addAll(b)));
    final json = jsonDecode(body) as Map<String, dynamic>;
    final assets = (json['assets'] as List<dynamic>? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map((a) => BetaReleaseAsset(
              name: (a['name'] ?? '').toString(),
              downloadUrl: (a['browser_download_url'] ?? '').toString(),
              sizeBytes: (a['size'] as num?)?.toInt() ?? 0,
            ))
        .toList();

    final want = expectedAssetName().toLowerCase();
    final matched = assets.where((a) => a.name.toLowerCase() == want).firstOrNull;

    return BetaReleaseInfo(
      tagName: (json['tag_name'] ?? betaTag).toString(),
      title: (json['name'] ?? 'beta flutter').toString(),
      publishedAt: (json['published_at'] ?? '').toString(),
      targetAsset: matched,
    );
  }

  Future<String> downloadAsset(
    BetaReleaseAsset asset, {
    required void Function(int received, int total, double speedMbps) onProgress,
  }) async {
    final tempDir = Directory(p.join(Directory.systemTemp.path, 'gmtpc_beta_update'));
    await tempDir.create(recursive: true);
    final destPath = p.join(tempDir.path, asset.name);
    final tmpPath = '$destPath.tmp_${DateTime.now().microsecondsSinceEpoch}';

    final req = await _client.getUrl(Uri.parse(asset.downloadUrl));
    final resp = await req.close();
    if (resp.statusCode < 200 || resp.statusCode >= 300) {
      throw HttpException('Download HTTP ${resp.statusCode}');
    }

    final total = resp.contentLength > 0 ? resp.contentLength : asset.sizeBytes;
    var received = 0;
    final sw = Stopwatch()..start();

    final tmpFile = File(tmpPath);
    final sink = tmpFile.openWrite();
    try {
      await for (final chunk in resp) {
        sink.add(chunk);
        received += chunk.length;
        final elapsedSec = sw.elapsedMilliseconds / 1000.0;
        final mbps = elapsedSec > 0.1 ? (received * 8.0) / (elapsedSec * 1000000.0) : 0.0;
        onProgress(received, total, mbps);
      }
      await sink.flush();
      await sink.close();

      final destFile = File(destPath);
      if (await destFile.exists()) await destFile.delete();
      await tmpFile.rename(destPath);
      return destPath;
    } catch (e) {
      await sink.close();
      if (await tmpFile.exists()) {
        try {
          await tmpFile.delete();
        } catch (_) {}
      }
      rethrow;
    }
  }

  Future<void> installDownloadedPackage(String packagePath) async {
    if (Platform.isAndroid) {
      await _androidUpdater.invokeMethod<bool>('installApk', {'path': packagePath});
      return;
    }

    if (Platform.isWindows) {
      if (packagePath.toLowerCase().endsWith('.exe')) {
        await _applyWindowsExeUpdate(packagePath);
      } else {
        await _applyWindowsZipUpdate(packagePath);
      }
      return;
    }

    if (Platform.isLinux) {
      final exeDir = File(Platform.resolvedExecutable).parent.path;
      await Process.run('tar', ['-xzf', packagePath, '-C', exeDir]);
      await Process.start(Platform.resolvedExecutable, [], mode: ProcessStartMode.detached);
      exit(0);
    }
  }

  Future<void> _applyWindowsExeUpdate(String newExePath) async {
    final appRoot = PortableConfigService.resolveAppRootDir();
    final binDir = p.join(appRoot, '.portable ComicMediaGMTPC', 'bin');
    final launcherExe = p.join(appRoot, 'comic_media_gmtpc.exe');
    final batPath = p.join(Directory.systemTemp.path, 'gmtpc_apply_update.bat');

    final batScript = '''@echo off
timeout /t 2 /nobreak >nul
if exist "$binDir" rd /s /q "$binDir"
mkdir "$binDir"
copy /Y "$newExePath" "$launcherExe" >nul
start "" "$launcherExe"
del "%~f0"
''';
    await File(batPath).writeAsString(batScript, flush: true);
    await Process.start('cmd', ['/c', batPath], mode: ProcessStartMode.detached);
    exit(0);
  }

  Future<void> _applyWindowsZipUpdate(String zipPath) async {
    final bytes = await File(zipPath).readAsBytes();
    final archive = ZipDecoder().decodeBytes(bytes);
    final stagingDir = Directory(p.join(Directory.systemTemp.path, 'gmtpc_win_staging'));
    if (await stagingDir.exists()) {
      await stagingDir.delete(recursive: true);
    }
    await stagingDir.create(recursive: true);

    for (final entry in archive) {
      final outPath = p.join(stagingDir.path, entry.name);
      if (entry.isFile) {
        final outFile = File(outPath);
        await outFile.parent.create(recursive: true);
        await outFile.writeAsBytes(entry.content, flush: true);
      } else {
        await Directory(outPath).create(recursive: true);
      }
    }

    final appRoot = PortableConfigService.resolveAppRootDir();
    final binDir = p.join(appRoot, '.portable ComicMediaGMTPC', 'bin');
    final launcherExe = p.join(appRoot, 'comic_media_gmtpc.exe');
    final batPath = p.join(Directory.systemTemp.path, 'gmtpc_apply_update.bat');

    final batScript = '''@echo off
timeout /t 2 /nobreak >nul
if exist "$binDir" rd /s /q "$binDir"
mkdir "$binDir"
xcopy /E /Y /I "${stagingDir.path}\\*" "$appRoot\\" >nul
start "" "$launcherExe"
del "%~f0"
''';
    await File(batPath).writeAsString(batScript, flush: true);
    await Process.start('cmd', ['/c', batPath], mode: ProcessStartMode.detached);
    exit(0);
  }
}
