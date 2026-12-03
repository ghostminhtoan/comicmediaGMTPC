import 'dart:io';

import 'package:archive/archive.dart';
import 'package:path/path.dart' as p;

import '../models/comic_models.dart';
import '../models/library_models.dart';

class LibraryScannerService {
  Future<List<StorageRootItem>> listStorageDrives() async {
    final items = <StorageRootItem>[];
    if (Platform.isWindows) {
      for (var code = 65; code <= 90; code++) {
        final letter = String.fromCharCode(code);
        final root = '$letter:\\';
        try {
          if (Directory(root).existsSync()) {
            items.add(StorageRootItem(label: 'Ổ đĩa $letter:', path: root));
          }
        } catch (_) {}
      }
    } else if (Platform.isAndroid) {
      for (final candidate in ['/storage/emulated/0', '/sdcard']) {
        if (Directory(candidate).existsSync()) {
          items.add(StorageRootItem(label: 'Internal Storage', path: candidate));
          break;
        }
      }
    } else {
      final home = Platform.environment['HOME'];
      if (home != null && Directory(home).existsSync()) {
        items.add(StorageRootItem(label: 'Home', path: home));
      }
      items.add(const StorageRootItem(label: 'Root /', path: '/'));
    }
    return items;
  }

  Future<List<DirectoryEntryItem>> listDirectory(String dirPath) async {
    final dir = Directory(dirPath);
    if (!await dir.exists()) return const [];

    final folders = <DirectoryEntryItem>[];
    final files = <DirectoryEntryItem>[];

    try {
      await for (final entity in dir.list(followLinks: false)) {
        final name = p.basename(entity.path);
        if (name.startsWith('.') || name == r'$RECYCLE.BIN' || name == 'System Volume Information') {
          continue;
        }
        if (entity is Directory) {
          folders.add(DirectoryEntryItem(
            name: name,
            fullPath: entity.path,
            type: LibraryEntryType.folder,
            formatBadge: 'DIR',
          ));
        } else if (entity is File) {
          final ext = p.extension(entity.path).toLowerCase();
          final kind = LibraryFileTypes.classifyExtension(ext);
          if (kind != null) {
            var size = 0;
            try {
              size = await entity.length();
            } catch (_) {}
            files.add(DirectoryEntryItem(
              name: name,
              fullPath: entity.path,
              type: kind,
              sizeBytes: size,
              formatBadge: ext.replaceFirst('.', '').toUpperCase(),
            ));
          }
        }
      }
    } catch (_) {}

    folders.sort((a, b) => a.name.toLowerCase().compareTo(b.name.toLowerCase()));
    files.sort((a, b) => a.name.toLowerCase().compareTo(b.name.toLowerCase()));
    return [...folders, ...files];
  }

  Future<List<LibraryComic>> scanDirectory(String rootDir) async {
    final dir = Directory(rootDir);
    if (!await dir.exists()) return const [];

    final comics = <LibraryComic>[];
    await for (final entity in dir.list(followLinks: false)) {
      if (entity is Directory) {
        var chapCount = 0;
        await for (final sub in entity.list(followLinks: false)) {
          final ext = p.extension(sub.path).toLowerCase();
          if (sub is Directory || LibraryFileTypes.archiveExts.contains(ext)) {
            chapCount++;
          }
        }
        comics.add(LibraryComic(
          id: entity.path,
          title: p.basename(entity.path),
          folderPath: entity.path,
          chapterCount: chapCount,
          format: 'Folder / CBZ',
        ));
      }
    }
    comics.sort((a, b) => a.title.compareTo(b.title));
    return comics;
  }

  Future<List<String>> loadComicImagePages(String targetPath) async {
    final ext = p.extension(targetPath).toLowerCase();
    if (ext == '.cbz' || ext == '.zip') {
      return _extractZipImages(targetPath);
    }

    final file = File(targetPath);
    if (await file.exists() && LibraryFileTypes.imageExts.contains(ext)) {
      return _listImagesInSingleDir(file.parent);
    }

    final dir = Directory(targetPath);
    if (!await dir.exists()) return const [];

    final pages = <String>[];
    await for (final entity in dir.list(recursive: true, followLinks: false)) {
      if (entity is File) {
        final fExt = p.extension(entity.path).toLowerCase();
        if (LibraryFileTypes.imageExts.contains(fExt)) {
          pages.add(entity.path);
        }
      }
    }
    pages.sort((a, b) => a.toLowerCase().compareTo(b.toLowerCase()));
    return pages;
  }

  Future<List<String>> _listImagesInSingleDir(Directory dir) async {
    final pages = <String>[];
    await for (final entity in dir.list(followLinks: false)) {
      if (entity is File) {
        final fExt = p.extension(entity.path).toLowerCase();
        if (LibraryFileTypes.imageExts.contains(fExt)) {
          pages.add(entity.path);
        }
      }
    }
    pages.sort((a, b) => a.toLowerCase().compareTo(b.toLowerCase()));
    return pages;
  }

  Future<List<String>> _extractZipImages(String zipPath) async {
    try {
      final bytes = await File(zipPath).readAsBytes();
      final archive = ZipDecoder().decodeBytes(bytes);
      final cacheDir = Directory(
        p.join(Directory.systemTemp.path, 'gmtpc_cbz_${zipPath.hashCode.abs()}'),
      );
      await cacheDir.create(recursive: true);

      final outPaths = <String>[];
      for (final entry in archive) {
        if (!entry.isFile) continue;
        final ext = p.extension(entry.name).toLowerCase();
        if (!LibraryFileTypes.imageExts.contains(ext)) continue;
        final safeName = p.basename(entry.name);
        final outFile = File(p.join(cacheDir.path, safeName));
        if (!await outFile.exists()) {
          final data = entry.content as List<int>;
          await outFile.writeAsBytes(data, flush: true);
        }
        outPaths.add(outFile.path);
      }
      outPaths.sort((a, b) => a.toLowerCase().compareTo(b.toLowerCase()));
      return outPaths;
    } catch (_) {
      return const [];
    }
  }
}
