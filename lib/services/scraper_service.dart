import 'dart:convert';
import 'dart:io';

class ScrapedChapter {
  final String number;
  final String title;
  final String url;

  const ScrapedChapter({
    required this.number,
    required this.title,
    required this.url,
  });
}

class ScrapedComic {
  final String title;
  final String coverUrl;
  final String sourceDomain;
  final List<ScrapedChapter> chapters;

  const ScrapedComic({
    required this.title,
    this.coverUrl = '',
    required this.sourceDomain,
    required this.chapters,
  });
}

class ScraperService {
  final HttpClient _client = HttpClient()
    ..connectionTimeout = const Duration(seconds: 15)
    ..userAgent =
        'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36';

  static String getServerFolderName(String domain, String url) {
    final key = '${domain.toLowerCase()} ${url.toLowerCase()}';
    if (key.contains('truyenqq')) return 'truyenqq';
    if (key.contains('nettruyenviet10')) return 'nettruyenviet10';
    if (key.contains('nettruyen')) return 'nettruyen';
    if (key.contains('loppytoonn') || key.contains('loppy')) return 'loppytoonn';
    if (key.contains('daomeoden')) return 'daomeoden';
    if (key.contains('moetruyen')) return 'moetruyen';
    if (key.contains('cuutruyen')) return 'cuutruyen';
    if (key.contains('damconuong') || key.contains('mbpro')) return 'damconuong';
    if (key.contains('mangadex')) return 'mangadex';
    if (key.contains('suicaodex')) return 'suicaodex';
    if (key.contains('sayhentai') || key.contains('truyengg')) return 'sayhentai';
    if (key.contains('vi-hentai') || key.contains('vihentai')) return 'vi-hentai';
    if (key.contains('hentaiforce')) return 'hentaiforce';
    if (key.contains('hentai2read')) return 'hentai2read';
    if (key.contains('hitomi')) return 'hitomi';
    if (key.contains('rule34')) return 'rule34';
    if (key.contains('e-hentai') || key.contains('exhentai')) return 'e-hentai';
    if (key.contains('thuviensach')) return 'thuviensach';
    if (key.contains('comix')) return 'comix.to';
    final uri = Uri.tryParse(url);
    if (uri != null && uri.host.isNotEmpty) {
      final host = uri.host.toLowerCase().replaceFirst('www.', '');
      return host.split('.').first;
    }
    return 'unknown';
  }

  Future<String> _getText(String url, {String? referer}) async {
    final uri = Uri.parse(url);
    final req = await _client.getUrl(uri);
    req.headers.set(HttpHeaders.acceptHeader, 'application/json, text/html, */*');
    if (referer != null) req.headers.set(HttpHeaders.refererHeader, referer);
    final resp = await req.close();
    if (resp.statusCode < 200 || resp.statusCode >= 300) {
      throw HttpException('HTTP ${resp.statusCode}', uri: uri);
    }
    final bytes = await resp.fold<List<int>>([], (a, b) => a..addAll(b));
    return utf8.decode(bytes, allowMalformed: true);
  }

  Future<ScrapedComic> fetchComicInfo(String url, String domain) async {
    final lower = '${domain.toLowerCase()} ${url.toLowerCase()}';
    if (lower.contains('mangadex')) {
      return _fetchMangaDex(url);
    }
    if (lower.contains('truyenqq')) {
      return _fetchTruyenQQ(url);
    }
    return _fetchGenericHtml(url, domain);
  }

  Future<ScrapedComic> _fetchTruyenQQ(String url) async {
    final html = await _getText(url, referer: url);
    final baseUri = Uri.parse(url);

    // 1. Title theo chuẩn Avalonia: <h1 itemprop="name">...</h1> hoặc <meta itemprop="name" content="...">
    String title = '';
    final h1Match = RegExp(
      r'''<h1[^>]*itemprop=["']name["'][^>]*>(.*?)</h1>''',
      caseSensitive: false,
      dotAll: true,
    ).firstMatch(html);
    if (h1Match != null) {
      title = h1Match.group(1)!.replaceAll(RegExp(r'<[^>]+>'), '').trim();
    }
    if (title.isEmpty) {
      final metaName = RegExp(
        r'''<meta[^>]+itemprop=["']name["'][^>]+content=["']([^"']+)["']''',
        caseSensitive: false,
      ).firstMatch(html);
      title = metaName?.group(1)?.trim() ?? '';
    }
    if (title.isEmpty) {
      final tMatch = RegExp(r'<title[^>]*>(.*?)</title>', caseSensitive: false, dotAll: true).firstMatch(html);
      title = (tMatch?.group(1) ?? 'TruyenQQ Comic')
          .replaceAll(RegExp(r'^Truyện\s+', caseSensitive: false), '')
          .replaceAll(RegExp(r'\s*Chương Mới Nhất.*$', caseSensitive: false), '')
          .trim();
    }

    // 2. Cover thumbnail
    String coverUrl = '';
    final coverMatch = RegExp(
      r'''<meta[^>]+(?:itemprop=["']image["']|property=["']og:image["'])[^>]+content=["']([^"']+)["']''',
      caseSensitive: false,
    ).firstMatch(html);
    if (coverMatch != null) {
      coverUrl = baseUri.resolve(coverMatch.group(1)!.trim()).toString();
    }

    // 3. Chapters từ <div class="works-chapter-item">...<a href="...">Chương X</a>
    final chapterMatches = RegExp(
      r'''<div[^>]*class=["'][^"']*works-chapter-item[^"']*["'][^>]*>.*?<a[^>]+href=["']([^"']+)["'][^>]*>(.*?)</a>''',
      caseSensitive: false,
      dotAll: true,
    ).allMatches(html);

    final seen = <String>{};
    final chapters = <ScrapedChapter>[];
    for (final m in chapterMatches) {
      final href = m.group(1)?.trim() ?? '';
      final rawName = (m.group(2) ?? '').replaceAll(RegExp(r'<[^>]+>'), '').trim();
      if (href.isEmpty) continue;
      final fullUrl = baseUri.resolve(href).toString();
      if (seen.add(fullUrl)) {
        final numMatch = RegExp(r'(\d+(?:\.\d+)?)').firstMatch(rawName);
        chapters.add(ScrapedChapter(
          number: numMatch?.group(1) ?? '${chapters.length + 1}',
          title: rawName.isEmpty ? 'Chương ${chapters.length + 1}' : rawName,
          url: fullUrl,
        ));
      }
    }

    // TruyenQQ liệt kê chương mới nhất ở trên cùng -> đảo ngược để tải từ Chương 1 -> Chương mới nhất
    final ordered = chapters.reversed.toList();
    return ScrapedComic(
      title: title,
      coverUrl: coverUrl,
      sourceDomain: 'truyenqq',
      chapters: ordered,
    );
  }

  Future<ScrapedComic> _fetchMangaDex(String url) async {
    final match = RegExp(r'mangadex\.org/title/([0-9a-fA-F-]+)').firstMatch(url);
    if (match == null) {
      return const ScrapedComic(title: 'MangaDex Comic', sourceDomain: 'mangadex.org', chapters: []);
    }
    final mangaId = match.group(1)!;
    final metaJson = jsonDecode(await _getText('https://api.mangadex.org/manga/$mangaId')) as Map<String, dynamic>;
    final attrs = (metaJson['data'] as Map<String, dynamic>)['attributes'] as Map<String, dynamic>;
    final titles = attrs['title'] as Map<String, dynamic>;
    final title = (titles['vi'] ?? titles['en'] ?? titles.values.firstOrNull ?? 'MangaDex $mangaId').toString();

    final feedJson = jsonDecode(
      await _getText('https://api.mangadex.org/manga/$mangaId/feed?limit=100&order[chapter]=asc'),
    ) as Map<String, dynamic>;
    final dataList = (feedJson['data'] as List<dynamic>?) ?? const [];
    final chapters = <ScrapedChapter>[];
    for (final entry in dataList) {
      final map = entry as Map<String, dynamic>;
      final id = map['id'].toString();
      final cAttrs = map['attributes'] as Map<String, dynamic>;
      final numStr = (cAttrs['chapter'] ?? '0').toString();
      final cTitle = (cAttrs['title'] ?? '').toString();
      chapters.add(ScrapedChapter(
        number: numStr,
        title: cTitle.isEmpty ? 'Chapter $numStr' : 'Chapter $numStr - $cTitle',
        url: 'mangadex://chapter/$id',
      ));
    }
    return ScrapedComic(title: title, sourceDomain: 'mangadex.org', chapters: chapters);
  }

  Future<ScrapedComic> _fetchGenericHtml(String url, String domain) async {
    final html = await _getText(url);
    final titleMatch = RegExp(r'<title[^>]*>(.*?)</title>', caseSensitive: false, dotAll: true).firstMatch(html);
    final rawTitle = titleMatch?.group(1)?.replaceAll(RegExp(r'\s+'), ' ').trim() ?? domain;

    final linkMatches = RegExp(
      r'''href=["']([^"']*(?:chap|chapter|chuong)[^"']*)["']''',
      caseSensitive: false,
    ).allMatches(html);

    final baseUri = Uri.parse(url);
    final seen = <String>{};
    final chapters = <ScrapedChapter>[];
    var idx = 1;
    for (final m in linkMatches) {
      final href = m.group(1);
      if (href == null || href.isEmpty) continue;
      final resolved = baseUri.resolve(href).toString();
      if (seen.add(resolved)) {
        chapters.add(ScrapedChapter(number: '$idx', title: 'Chapter $idx', url: resolved));
        idx++;
      }
    }
    return ScrapedComic(title: rawTitle, sourceDomain: domain, chapters: chapters);
  }

  Future<List<String>> fetchChapterImages(String chapterUrl) async {
    if (chapterUrl.startsWith('mangadex://chapter/')) {
      final chapId = chapterUrl.replaceFirst('mangadex://chapter/', '');
      final json = jsonDecode(await _getText('https://api.mangadex.org/at-home/server/$chapId')) as Map<String, dynamic>;
      final baseUrl = json['baseUrl'].toString();
      final chapData = json['chapter'] as Map<String, dynamic>;
      final hash = chapData['hash'].toString();
      final files = (chapData['data'] as List<dynamic>).map((e) => e.toString()).toList();
      return files.map((f) => '$baseUrl/data/$hash/$f').toList();
    }

    final html = await _getText(chapterUrl, referer: chapterUrl);
    final baseUri = Uri.parse(chapterUrl);

    // Strip comment_list để không lấy ảnh avatar/meme trong bình luận (giống Avalonia StripCommentElements)
    final cleanHtml = html.replaceAll(
      RegExp(r'<div[^>]*id=["\x27]comment_list["\x27][^>]*>.*$', caseSensitive: false, dotAll: true),
      '',
    );

    // TruyenQQ / Manga chuẩn: <div id="page_X" class="page-chapter"><img .../></div>
    final pageBlocks = RegExp(
      r'''<div[^>]+id=["']page_\d+["'][^>]*class=["'][^"']*page-chapter[^"']*["'][^>]*>.*?</div>''',
      caseSensitive: false,
      dotAll: true,
    ).allMatches(cleanHtml);

    final scope = pageBlocks.isNotEmpty
        ? pageBlocks.map((m) => m.group(0)!).join('\n')
        : cleanHtml;

    final imgMatches = RegExp(
      r'''(?:data-original|data-src|src)=["']([^"']+\.(?:jpg|jpeg|png|webp|gif)[^"']*)["']''',
      caseSensitive: false,
    ).allMatches(scope);

    final seen = <String>{};
    final urls = <String>[];
    for (final m in imgMatches) {
      final raw = m.group(1);
      if (raw == null || raw.isEmpty) continue;
      final lower = raw.toLowerCase();
      if (lower.contains('logo') || lower.contains('avatar') || lower.contains('icon')) continue;
      final resolved = baseUri.resolve(raw.trim()).toString();
      if (seen.add(resolved)) {
        urls.add(resolved);
      }
    }
    return urls;
  }

  Future<List<String>> fetchCategoryComicLinks(String categoryUrl, int page) async {
    final target = page <= 1
        ? categoryUrl
        : (categoryUrl.contains('?') ? '$categoryUrl&page=$page' : '$categoryUrl/trang-$page.html');
    final html = await _getText(target, referer: categoryUrl);
    final baseUri = Uri.parse(categoryUrl);

    final matches = RegExp(
      r'''href=["']([^"']*(?:/truyen-tranh/|/manga/|/comic/|/title/|/g/)[^"']*)["']''',
      caseSensitive: false,
    ).allMatches(html);

    final seen = <String>{};
    final links = <String>[];
    for (final m in matches) {
      final href = m.group(1)?.trim() ?? '';
      if (href.isEmpty || href.contains('-chap-') || href.contains('/chapter/')) continue;
      final resolved = baseUri.resolve(href).toString();
      if (seen.add(resolved)) {
        links.add(resolved);
      }
    }
    return links;
  }

  Future<void> downloadBinaryAtomic(String url, String destPath, {String? referer}) async {
    final uri = Uri.parse(url);
    final req = await _client.getUrl(uri);
    if (referer != null && referer.startsWith('http')) {
      req.headers.set(HttpHeaders.refererHeader, referer);
    }
    final resp = await req.close();
    if (resp.statusCode < 200 || resp.statusCode >= 300) {
      throw HttpException('HTTP ${resp.statusCode}', uri: uri);
    }

    final destFile = File(destPath);
    await destFile.parent.create(recursive: true);
    final tmpFile = File('$destPath.tmp_${DateTime.now().microsecondsSinceEpoch}');
    try {
      final sink = tmpFile.openWrite();
      await resp.pipe(sink);
      final stat = await tmpFile.stat();
      if (stat.size <= 0) {
        throw const FileSystemException('Downloaded 0-byte image');
      }
      if (await destFile.exists()) {
        await destFile.delete();
      }
      await tmpFile.rename(destPath);
    } finally {
      if (await tmpFile.exists()) {
        try {
          await tmpFile.delete();
        } catch (_) {}
      }
    }
  }
}
