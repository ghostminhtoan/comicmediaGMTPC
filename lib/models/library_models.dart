enum LibraryEntryType { folder, image, video, archive, document }

class LibraryFileTypes {
  static const Set<String> imageExts = {
    '.jpg',
    '.jpeg',
    '.png',
    '.webp',
    '.bmp',
    '.gif',
  };

  static const Set<String> videoExts = {
    '.mp4',
    '.mkv',
    '.webm',
    '.ts',
    '.avi',
    '.mov',
    '.flv',
    '.wmv',
    '.m4v',
    '.mp3',
    '.aac',
    '.ac3',
  };

  static const Set<String> archiveExts = {
    '.cbz',
    '.zip',
    '.cbr',
    '.rar',
  };

  static const Set<String> documentExts = {
    '.pdf',
    '.mobi',
    '.prc',
    '.azw',
    '.azw3',
  };

  static LibraryEntryType? classifyExtension(String ext) {
    final lower = ext.toLowerCase();
    if (imageExts.contains(lower)) return LibraryEntryType.image;
    if (videoExts.contains(lower)) return LibraryEntryType.video;
    if (archiveExts.contains(lower)) return LibraryEntryType.archive;
    if (documentExts.contains(lower)) return LibraryEntryType.document;
    return null;
  }
}

class DirectoryEntryItem {
  final String name;
  final String fullPath;
  final LibraryEntryType type;
  final int sizeBytes;
  final String formatBadge;

  const DirectoryEntryItem({
    required this.name,
    required this.fullPath,
    required this.type,
    this.sizeBytes = 0,
    this.formatBadge = '',
  });

  bool get isFolder => type == LibraryEntryType.folder;
  bool get isImage => type == LibraryEntryType.image;
  bool get isVideo => type == LibraryEntryType.video;
  bool get isArchive => type == LibraryEntryType.archive;
  bool get isDocument => type == LibraryEntryType.document;
}

class StorageRootItem {
  final String label;
  final String path;
  final bool isPinned;

  const StorageRootItem({
    required this.label,
    required this.path,
    this.isPinned = false,
  });
}

class ReadHistoryEntry {
  final String title;
  final String path;
  final int lastPage;
  final int totalPages;
  final DateTime updatedAt;

  const ReadHistoryEntry({
    required this.title,
    required this.path,
    required this.lastPage,
    required this.totalPages,
    required this.updatedAt,
  });

  Map<String, dynamic> toJson() => {
        'title': title,
        'path': path,
        'lastPage': lastPage,
        'totalPages': totalPages,
        'updatedAt': updatedAt.toIso8601String(),
      };

  factory ReadHistoryEntry.fromJson(Map<String, dynamic> json) => ReadHistoryEntry(
        title: (json['title'] ?? '').toString(),
        path: (json['path'] ?? '').toString(),
        lastPage: (json['lastPage'] as num?)?.toInt() ?? 0,
        totalPages: (json['totalPages'] as num?)?.toInt() ?? 0,
        updatedAt: DateTime.tryParse((json['updatedAt'] ?? '').toString()) ?? DateTime.now(),
      );
}

class VideoHistoryEntry {
  final String fileName;
  final String filePath;
  final int positionMs;
  final int durationMs;
  final DateTime lastPlayedAt;

  const VideoHistoryEntry({
    required this.fileName,
    required this.filePath,
    required this.positionMs,
    required this.durationMs,
    required this.lastPlayedAt,
  });

  double get progress => durationMs > 0 ? (positionMs / durationMs).clamp(0.0, 1.0) : 0.0;

  Map<String, dynamic> toJson() => {
        'fileName': fileName,
        'filePath': filePath,
        'positionMs': positionMs,
        'durationMs': durationMs,
        'lastPlayedAt': lastPlayedAt.toIso8601String(),
      };

  factory VideoHistoryEntry.fromJson(Map<String, dynamic> json) => VideoHistoryEntry(
        fileName: (json['fileName'] ?? '').toString(),
        filePath: (json['filePath'] ?? '').toString(),
        positionMs: (json['positionMs'] as num?)?.toInt() ?? 0,
        durationMs: (json['durationMs'] as num?)?.toInt() ?? 0,
        lastPlayedAt: DateTime.tryParse((json['lastPlayedAt'] ?? '').toString()) ?? DateTime.now(),
      );
}

class VideoBookmarkEntry {
  final String id;
  final String fileName;
  final String filePath;
  final int positionMs;
  final String note;
  final DateTime createdAt;

  const VideoBookmarkEntry({
    required this.id,
    required this.fileName,
    required this.filePath,
    required this.positionMs,
    required this.note,
    required this.createdAt,
  });

  Map<String, dynamic> toJson() => {
        'id': id,
        'fileName': fileName,
        'filePath': filePath,
        'positionMs': positionMs,
        'note': note,
        'createdAt': createdAt.toIso8601String(),
      };

  factory VideoBookmarkEntry.fromJson(Map<String, dynamic> json) => VideoBookmarkEntry(
        id: (json['id'] ?? '').toString(),
        fileName: (json['fileName'] ?? '').toString(),
        filePath: (json['filePath'] ?? '').toString(),
        positionMs: (json['positionMs'] as num?)?.toInt() ?? 0,
        note: (json['note'] ?? '').toString(),
        createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString()) ?? DateTime.now(),
      );
}
