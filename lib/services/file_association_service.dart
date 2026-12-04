import 'dart:io';

class FileAssociationStatus {
  final bool imageBookDefault;
  final bool archiveFolderContextMenu;
  final bool mediaDefault;

  const FileAssociationStatus({
    required this.imageBookDefault,
    required this.archiveFolderContextMenu,
    required this.mediaDefault,
  });
}

class FileAssociationService {
  static const List<String> imageBookExts = ['.png', '.jpg', '.jpeg', '.bmp', '.webp', '.pdf', '.mobi'];
  static const List<String> archiveExts = ['.zip', '.cbz', '.pdf'];
  static const List<String> mediaExts = ['.mkv', '.mp4', '.ts', '.webm', '.mp3', '.flac', '.wav', '.aac', '.m4a'];

  static String get _exePath {
    final envRoot = Platform.environment['COMIC_MEDIA_ROOT'];
    if (envRoot != null && envRoot.trim().isNotEmpty) {
      return '${envRoot.trim()}\\comic_media_gmtpc.exe';
    }
    return Platform.resolvedExecutable;
  }

  Future<bool> _regAdd(String key, String valueName, String data, {String type = 'REG_SZ'}) async {
    final args = ['add', key, if (valueName.isEmpty) '/ve' else ...['/v', valueName], '/t', type, '/d', data, '/f'];
    final res = await Process.run('reg', args);
    return res.exitCode == 0;
  }

  Future<void> _regDelete(String key) async {
    await Process.run('reg', ['delete', key, '/f']);
  }

  Future<bool> _regHasValue(String key, String valueName, String containsText) async {
    final args = ['query', key, if (valueName.isEmpty) '/ve' else ...['/v', valueName]];
    final res = await Process.run('reg', args);
    if (res.exitCode != 0) return false;
    return res.stdout.toString().toLowerCase().contains(containsText.toLowerCase());
  }

  Future<FileAssociationStatus> checkStatus() async {
    if (!Platform.isWindows) {
      return const FileAssociationStatus(imageBookDefault: false, archiveFolderContextMenu: false, mediaDefault: false);
    }
    final imgOk = await _regHasValue(r'HKCU\Software\Classes\.jpg', '', 'ComicMediaGMTPC.Document');
    final ctxOk = await _regHasValue(r'HKCU\Software\Classes\Directory\shell\ComicMediaGMTPC\command', '', 'comic_media_gmtpc.exe');
    final mediaOk = await _regHasValue(r'HKCU\Software\Classes\.mp4', '', 'ComicMediaGMTPC.Media');
    return FileAssociationStatus(
      imageBookDefault: imgOk,
      archiveFolderContextMenu: ctxOk,
      mediaDefault: mediaOk,
    );
  }

  Future<void> _registerCapabilities() async {
    const capBase = r'HKCU\Software\ComicMediaGMTPC\Capabilities';
    await _regAdd(capBase, 'ApplicationName', 'Comic Media GMTPC');
    await _regAdd(capBase, 'ApplicationDescription', 'Đọc truyện tranh & phát video/audio tốc độ cao');
    await _regAdd(r'HKCU\Software\RegisteredApplications', 'Comic Media GMTPC', r'Software\ComicMediaGMTPC\Capabilities');
    for (final ext in imageBookExts) {
      await _regAdd('$capBase\\FileAssociations', ext, 'ComicMediaGMTPC.Document');
      await _regAdd('HKCU\\Software\\Classes\\Applications\\comic_media_gmtpc.exe\\SupportedTypes', ext, '');
    }
    for (final ext in mediaExts) {
      await _regAdd('$capBase\\FileAssociations', ext, 'ComicMediaGMTPC.Media');
      await _regAdd('HKCU\\Software\\Classes\\Applications\\comic_media_gmtpc.exe\\SupportedTypes', ext, '');
    }
    await _regAdd('$capBase\\MimeAssociations', 'video/mp4', 'ComicMediaGMTPC.Media');
    await _regAdd('$capBase\\MimeAssociations', 'video/x-matroska', 'ComicMediaGMTPC.Media');
    await _regAdd('$capBase\\MimeAssociations', 'video/webm', 'ComicMediaGMTPC.Media');
    await _regAdd('$capBase\\MimeAssociations', 'audio/mpeg', 'ComicMediaGMTPC.Media');
    await _regAdd(r'HKCU\Software\Classes\Applications\comic_media_gmtpc.exe\shell\open\command', '', '"$_exePath" "%1"');
    await Process.run('ie4uinit.exe', ['-show']);
  }

  Future<void> setImageBookDefault(bool enable) async {
    if (!Platform.isWindows) return;
    const progId = 'ComicMediaGMTPC.Document';
    if (enable) {
      await _registerCapabilities();
      await _regAdd('HKCU\\Software\\Classes\\$progId', '', 'Comic Media GMTPC Document');
      await _regAdd('HKCU\\Software\\Classes\\$progId\\DefaultIcon', '', '"$_exePath",0');
      await _regAdd('HKCU\\Software\\Classes\\$progId\\shell\\open\\command', '', '"$_exePath" "%1"');
      for (final ext in imageBookExts) {
        await _regAdd('HKCU\\Software\\Classes\\$ext', '', progId);
      }
    } else {
      for (final ext in imageBookExts) {
        await _regDelete('HKCU\\Software\\Classes\\$ext');
      }
      await _regDelete('HKCU\\Software\\Classes\\$progId');
    }
  }

  Future<void> setArchiveAndFolderContextMenu(bool enable) async {
    if (!Platform.isWindows) return;
    const label = 'Đọc truyện bằng Comic Media GMTPC';
    final cmd = '"$_exePath" "%1"';

    if (enable) {
      await _regAdd(r'HKCU\Software\Classes\Directory\shell\ComicMediaGMTPC', '', label);
      await _regAdd(r'HKCU\Software\Classes\Directory\shell\ComicMediaGMTPC', 'Icon', '"$_exePath",0');
      await _regAdd(r'HKCU\Software\Classes\Directory\shell\ComicMediaGMTPC\command', '', cmd);

      for (final ext in archiveExts) {
        await _regAdd('HKCU\\Software\\Classes\\SystemFileAssociations\\$ext\\shell\\ComicMediaGMTPC', '', label);
        await _regAdd('HKCU\\Software\\Classes\\SystemFileAssociations\\$ext\\shell\\ComicMediaGMTPC', 'Icon', '"$_exePath",0');
        await _regAdd('HKCU\\Software\\Classes\\SystemFileAssociations\\$ext\\shell\\ComicMediaGMTPC\\command', '', cmd);
      }
    } else {
      await _regDelete(r'HKCU\Software\Classes\Directory\shell\ComicMediaGMTPC');
      for (final ext in archiveExts) {
        await _regDelete('HKCU\\Software\\Classes\\SystemFileAssociations\\$ext\\shell\\ComicMediaGMTPC');
      }
    }
  }

  Future<void> setMediaDefault(bool enable) async {
    if (!Platform.isWindows) return;
    const progId = 'ComicMediaGMTPC.Media';
    if (enable) {
      await _registerCapabilities();
      await _regAdd('HKCU\\Software\\Classes\\$progId', '', 'Comic Media GMTPC Video/Audio');
      await _regAdd('HKCU\\Software\\Classes\\$progId\\DefaultIcon', '', '"$_exePath",0');
      await _regAdd('HKCU\\Software\\Classes\\$progId\\shell\\open\\command', '', '"$_exePath" "%1"');
      for (final ext in mediaExts) {
        await _regAdd('HKCU\\Software\\Classes\\$ext', '', progId);
      }
    } else {
      for (final ext in mediaExts) {
        await _regDelete('HKCU\\Software\\Classes\\$ext');
      }
      await _regDelete('HKCU\\Software\\Classes\\$progId');
    }
  }

  Future<void> enableAll() async {
    await setImageBookDefault(true);
    await setArchiveAndFolderContextMenu(true);
    await setMediaDefault(true);
  }

  Future<void> disableAll() async {
    await setImageBookDefault(false);
    await setArchiveAndFolderContextMenu(false);
    await setMediaDefault(false);
  }
}
