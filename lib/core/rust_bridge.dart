import 'dart:ffi';
import 'dart:io';

import 'package:ffi/ffi.dart';
import 'package:path/path.dart' as p;

typedef _VersionNative = Int32 Function();
typedef _VersionDart = int Function();

typedef _InitNative = Int32 Function();
typedef _InitDart = int Function();

typedef _PlatformInfoNative = Pointer<Utf8> Function();
typedef _PlatformInfoDart = Pointer<Utf8> Function();

typedef _SetThreadsNative = Int32 Function(Int32);
typedef _SetThreadsDart = int Function(int);

typedef _DetectSourceNative = Pointer<Utf8> Function(Pointer<Utf8>);
typedef _DetectSourceDart = Pointer<Utf8> Function(Pointer<Utf8>);

typedef _FreeStringNative = Void Function(Pointer<Utf8>);
typedef _FreeStringDart = void Function(Pointer<Utf8>);

typedef _CalcSplitNative = Int32 Function(Int32, Int32);
typedef _CalcSplitDart = int Function(int, int);

typedef _PackCbzNative = Int32 Function(Pointer<Utf8>, Pointer<Utf8>, Int32);
typedef _PackCbzDart = int Function(Pointer<Utf8>, Pointer<Utf8>, int);

typedef _ScanMissingNative = Pointer<Utf8> Function(Pointer<Utf8>);
typedef _ScanMissingDart = Pointer<Utf8> Function(Pointer<Utf8>);

typedef _BatchRenameNative = Int32 Function(Pointer<Utf8>, Pointer<Utf8>, Int32, Int32);
typedef _BatchRenameDart = int Function(Pointer<Utf8>, Pointer<Utf8>, int, int);

typedef _SplitFolderNative = Int32 Function(Pointer<Utf8>, Int32);
typedef _SplitFolderDart = int Function(Pointer<Utf8>, int);

class RustCoreBridge {
  DynamicLibrary? _lib;
  bool _isNativeLoaded = false;

  _VersionDart? _versionFn;
  _InitDart? _initFn;
  _PlatformInfoDart? _platformInfoFn;
  _SetThreadsDart? _setThreadsFn;
  _DetectSourceDart? _detectSourceFn;
  _FreeStringDart? _freeStringFn;
  _CalcSplitDart? _calcSplitFn;
  _PackCbzDart? _packCbzFn;
  _ScanMissingDart? _scanMissingFn;
  _BatchRenameDart? _batchRenameFn;
  _SplitFolderDart? _splitFolderFn;

  bool get isNativeLoaded => _isNativeLoaded;

  void initialize() {
    try {
      final libName = Platform.isWindows
          ? 'comic_core.dll'
          : (Platform.isLinux || Platform.isAndroid
              ? 'libcomic_core.so'
              : 'libcomic_core.dylib');

      final exeDir = File(Platform.resolvedExecutable).parent.path;
      final candidates = <String>[
        p.join(exeDir, libName),
        p.join(Directory.current.path, 'rust_core', 'target', 'release', libName),
        libName,
      ];

      for (final path in candidates) {
        if (path == libName || File(path).existsSync()) {
          try {
            _lib = DynamicLibrary.open(path);
            break;
          } catch (_) {
            // Try next candidate
          }
        }
      }

      if (_lib != null) {
        _versionFn = _lib!.lookupFunction<_VersionNative, _VersionDart>('comic_core_version');
        _initFn = _lib!.lookupFunction<_InitNative, _InitDart>('comic_core_init');
        _platformInfoFn = _lib!.lookupFunction<_PlatformInfoNative, _PlatformInfoDart>('comic_core_platform_info');
        _setThreadsFn = _lib!.lookupFunction<_SetThreadsNative, _SetThreadsDart>('comic_core_set_cpu_threads');
        _detectSourceFn = _lib!.lookupFunction<_DetectSourceNative, _DetectSourceDart>('comic_core_detect_source');
        _freeStringFn = _lib!.lookupFunction<_FreeStringNative, _FreeStringDart>('comic_core_free_string');
        _calcSplitFn = _lib!.lookupFunction<_CalcSplitNative, _CalcSplitDart>('comic_core_calc_split_batches');
        _packCbzFn = _lib!.lookupFunction<_PackCbzNative, _PackCbzDart>('comic_core_pack_cbz');
        _scanMissingFn = _lib!.lookupFunction<_ScanMissingNative, _ScanMissingDart>('comic_core_scan_missing_chapters');
        _batchRenameFn = _lib!.lookupFunction<_BatchRenameNative, _BatchRenameDart>('comic_core_batch_rename');
        _splitFolderFn = _lib!.lookupFunction<_SplitFolderNative, _SplitFolderDart>('comic_core_split_folder');
        _initFn?.call();
        _isNativeLoaded = true;
      }
    } catch (_) {
      _isNativeLoaded = false;
    }
  }

  int getVersion() => _versionFn?.call() ?? 200;

  String getPlatformInfo() {
    if (_platformInfoFn != null) {
      return _platformInfoFn!.call().toDartString();
    }
    return 'Dart Fallback (${Platform.operatingSystem})';
  }

  int setCpuThreads(int threads) {
    if (_setThreadsFn != null) {
      return _setThreadsFn!.call(threads);
    }
    return threads.clamp(1, 32);
  }

  String detectSourceDomain(String url) {
    if (_detectSourceFn != null && _freeStringFn != null) {
      final urlPtr = url.toNativeUtf8();
      final resPtr = _detectSourceFn!.call(urlPtr);
      calloc.free(urlPtr);
      if (resPtr != nullptr) {
        final domain = resPtr.toDartString();
        _freeStringFn!.call(resPtr);
        return domain;
      }
    }
    final lower = url.toLowerCase();
    const known = [
      'truyenqq',
      'nettruyenviet10.com',
      'loppytoonn.com',
      'thuviensach.vn',
      'mangadex.org',
      'suicaodex.com',
      'daomeoden',
      'moetruyen',
      'cuutruyen',
      'comix.to',
      'vi-hentai',
      'damconuong.shop',
      'sayhentai',
      'hentai2read',
      'hitomi.la',
      'hentaiforce',
      'rule34.lol',
      'e-hentai.org',
    ];
    for (final d in known) {
      if (lower.contains(d)) return d;
    }
    return 'unknown';
  }

  int calcSplitBatches(int totalChapters, int chunkSize) {
    if (_calcSplitFn != null) {
      return _calcSplitFn!.call(totalChapters, chunkSize);
    }
    if (totalChapters <= 0 || chunkSize <= 0) return 0;
    return (totalChapters + chunkSize - 1) ~/ chunkSize;
  }

  bool packCbz(String folderPath, String outputZipPath, {int compressionLevel = 6}) {
    if (_packCbzFn == null) return false;
    final fPtr = folderPath.toNativeUtf8();
    final oPtr = outputZipPath.toNativeUtf8();
    final res = _packCbzFn!.call(fPtr, oPtr, compressionLevel);
    calloc.free(fPtr);
    calloc.free(oPtr);
    return res == 1;
  }

  String scanMissingChapters(String dirPath) {
    if (_scanMissingFn != null && _freeStringFn != null) {
      final dPtr = dirPath.toNativeUtf8();
      final resPtr = _scanMissingFn!.call(dPtr);
      calloc.free(dPtr);
      if (resPtr != nullptr) {
        final report = resPtr.toDartString();
        _freeStringFn!.call(resPtr);
        return report;
      }
    }
    return 'ERR:NATIVE_NOT_LOADED';
  }

  int batchRename(String dirPath, String prefix, {int startIndex = 1, int zeroPad = 3}) {
    if (_batchRenameFn == null) return -1;
    final dPtr = dirPath.toNativeUtf8();
    final pPtr = prefix.toNativeUtf8();
    final res = _batchRenameFn!.call(dPtr, pPtr, startIndex, zeroPad);
    calloc.free(dPtr);
    calloc.free(pPtr);
    return res;
  }

  int splitFolder(String dirPath, int chunkSize) {
    if (_splitFolderFn == null) return -1;
    final dPtr = dirPath.toNativeUtf8();
    final res = _splitFolderFn!.call(dPtr, chunkSize);
    calloc.free(dPtr);
    return res;
  }
}
