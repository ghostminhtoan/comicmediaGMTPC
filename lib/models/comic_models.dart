enum DownloadStatus { queued, downloading, paused, completed, error }

enum SourceCategory { manga, english, hentai, novel }

class ComicQueueItem {
  final String id;
  final int addedOrder;
  String title;
  String rawTitle;
  final String url;
  final String sourceDomain;
  String coverUrl;
  String subfolder;
  bool isSubfolderLocked;
  bool hasOrderPrefixApplied;
  int appliedOrderNumber;
  int totalChapters;
  int completedChapters;
  String latestChapterText;
  String missingInfoText;
  String detailProgressText;
  bool isChecked;
  DownloadStatus status;
  String? errorMessage;

  ComicQueueItem({
    required this.id,
    this.addedOrder = 0,
    required this.title,
    String? rawTitle,
    required this.url,
    required this.sourceDomain,
    this.coverUrl = '',
    this.subfolder = '[default]',
    this.isSubfolderLocked = false,
    this.hasOrderPrefixApplied = false,
    this.appliedOrderNumber = 0,
    this.totalChapters = 0,
    this.completedChapters = 0,
    this.latestChapterText = '',
    this.missingInfoText = '',
    this.detailProgressText = 'Sẵn sàng',
    this.isChecked = true,
    this.status = DownloadStatus.queued,
    this.errorMessage,
  }) : rawTitle = rawTitle ?? title;

  double get progress =>
      totalChapters > 0 ? (completedChapters / totalChapters).clamp(0.0, 1.0) : 0.0;
}

class SourceSite {
  final String id;
  final String name;
  final String baseUrl;
  final String defaultCategoryUrl;
  final SourceCategory category;
  final bool requiresAuth;

  const SourceSite({
    required this.id,
    required this.name,
    required this.baseUrl,
    this.defaultCategoryUrl = '',
    required this.category,
    this.requiresAuth = false,
  });
}

class LibraryComic {
  final String id;
  final String title;
  final String folderPath;
  final int chapterCount;
  final int lastReadChapter;
  final String format;

  const LibraryComic({
    required this.id,
    required this.title,
    required this.folderPath,
    required this.chapterCount,
    this.lastReadChapter = 1,
    this.format = 'Folder / CBZ',
  });
}

class LogEntry {
  final DateTime timestamp;
  final String level;
  final String message;

  const LogEntry({
    required this.timestamp,
    required this.level,
    required this.message,
  });
}

const List<SourceSite> kAllSupportedSources = [
  // Manga Source (9)
  SourceSite(
    id: 'truyenqq',
    name: 'truyenqq',
    baseUrl: 'https://truyenqqko.com',
    defaultCategoryUrl: 'https://truyenqqko.com/the-loai/action-26',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'nettruyenviet10',
    name: 'nettruyenviet10.com',
    baseUrl: 'https://nettruyenviet10.com',
    defaultCategoryUrl: 'https://nettruyenviet10.com/tim-truyen',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'loppytoonn',
    name: 'loppytoonn.com',
    baseUrl: 'https://loppytoonn.com',
    defaultCategoryUrl: 'https://loppytoonn.com',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'thuviensach',
    name: 'thuviensach.vn',
    baseUrl: 'https://thuviensach.vn',
    defaultCategoryUrl: 'https://thuviensach.vn',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'mangadex',
    name: 'mangadex.org',
    baseUrl: 'https://mangadex.org',
    defaultCategoryUrl: 'https://mangadex.org/titles',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'suicaodex',
    name: 'suicaodex.com',
    baseUrl: 'https://suicaodex.com',
    defaultCategoryUrl: 'https://suicaodex.com',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'daomeoden',
    name: 'daomeoden',
    baseUrl: 'https://daomeoden.net',
    defaultCategoryUrl: 'https://daomeoden.net',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'moetruyen',
    name: 'moetruyen',
    baseUrl: 'https://moetruyen.net',
    defaultCategoryUrl: 'https://moetruyen.net/manga',
    category: SourceCategory.manga,
  ),
  SourceSite(
    id: 'cuutruyen',
    name: 'cuutruyen',
    baseUrl: 'https://cuutruyen.net',
    defaultCategoryUrl: 'https://cuutruyen.net',
    category: SourceCategory.manga,
  ),
  // English Manga (1)
  SourceSite(
    id: 'comix',
    name: 'comix.to',
    baseUrl: 'https://comix.to',
    defaultCategoryUrl: 'https://comix.to',
    category: SourceCategory.english,
  ),
  // Hentai Source (8)
  SourceSite(id: 'vihentai', name: 'vi-hentai', baseUrl: 'https://vi-hentai.moe', defaultCategoryUrl: 'https://vi-hentai.moe', category: SourceCategory.hentai),
  SourceSite(id: 'damconuong', name: 'damconuong.shop', baseUrl: 'https://damconuong.shop', defaultCategoryUrl: 'https://damconuong.shop', category: SourceCategory.hentai),
  SourceSite(id: 'sayhentai', name: 'sayhentai', baseUrl: 'https://sayhentai.art', defaultCategoryUrl: 'https://sayhentai.art', category: SourceCategory.hentai),
  SourceSite(id: 'hentai2read', name: 'hentai2read', baseUrl: 'https://hentai2read.com', defaultCategoryUrl: 'https://hentai2read.com/hentai-list/', category: SourceCategory.hentai),
  SourceSite(id: 'hitomi', name: 'hitomi.la', baseUrl: 'https://hitomi.la', defaultCategoryUrl: 'https://hitomi.la', category: SourceCategory.hentai),
  SourceSite(id: 'hentaiforce', name: 'hentaiforce', baseUrl: 'https://hentaiforce.net', defaultCategoryUrl: 'https://hentaiforce.net', category: SourceCategory.hentai),
  SourceSite(id: 'rule34lol', name: 'rule34.lol', baseUrl: 'https://rule34.lol', defaultCategoryUrl: 'https://rule34.lol', category: SourceCategory.hentai),
  SourceSite(id: 'ehentai', name: 'e-hentai.org', baseUrl: 'https://e-hentai.org', defaultCategoryUrl: 'https://e-hentai.org', category: SourceCategory.hentai, requiresAuth: true),
  // Novel Source
  SourceSite(id: 'novel', name: 'Novel Universal', baseUrl: 'https://truyenfull.io', defaultCategoryUrl: 'https://truyenfull.io', category: SourceCategory.novel),
];
