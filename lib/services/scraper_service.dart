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
  final String sourceDomain;
  final List<ScrapedChapter> chapters;

  const ScrapedComic({
    required this.title,
    required this.sourceDomain,
    required this.chapters,
  });
}

class ScraperService {
  final HttpClient _client = HttpClient()
    ..connectionTimeout = const Duration(seconds: 15)
    ..userAgent = 'ComicMediaGMTPC/2.0 (Flutter; RustCore)';

  Future<String> _getText(String url) async {
    final req = await _client.getUrl(Uri.parse(url));
    req.headers.set(HttpHeaders.acceptHeader, 'application/json, text/html, */*');
    final resp = await req.close();
    if (resp.statusCode < 200 || resp.statusCode >= 300) {
      throw HttpException('HTTP ${resp.statusCode}', uri: Uri.parse(url));
    }
    return utf8.decode(await resp.fold<List<int>>([], (a, b) => a..addAll(b)), allowMalformed: true);
  }

  Future<ScrapedComic> fetchComicInfo(String url, String domain) async {
    if (domain == 'mangadex.org') {
      return _fetchMangaDex(url);
    }
    return _fetchGenericHtml(url, domain);
  }

  Future<ScrapedComic> _fetchMangaDex(String url) async {
    final match = RegExp(r'mangadex\.org/title/([0-9a-fA-F-]+)').firstMatch(url);
    if (match == null) {
      return ScrapedComic(title: 'MangaDex Comic', sourceDomain: 'mangadex.org', chapters: const []);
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

    final html = await _getText(chapterUrl);
    final baseUri = Uri.parse(chapterUrl);
    final imgMatches = RegExp(
      r'''(?:src|data-src|data-original)=["']([^"']+\.(?:jpg|jpeg|png|webp)[^"']*)["']''',
      caseSensitive: false,
    ).allMatches(html);

    final seen = <String>{};
    final urls = <String>[];
    for (final m in imgMatches) {
      final raw = m.group(1);
      if (raw == null || raw.isEmpty) continue;
      final resolved = baseUri.resolve(raw).toString();
      if (seen.add(resolved)) {
        urls.add(resolved);
      }
    }
    return urls;
  }

  Future<void> downloadBinaryAtomic(String url, String destPath, {String? referer}) async {
    final req = await _client.getUrl(Uri.parse(url));
    if (referer != null && referer.startsWith('http')) {
      req.headers.set(HttpHeaders.refererHeader, referer);
    }
    final resp = await req.close();
    if (resp.statusCode < 200 || resp.statusCode >= 300) {
      throw HttpException('HTTP ${resp.statusCode}', uri: Uri.parse(url));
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
