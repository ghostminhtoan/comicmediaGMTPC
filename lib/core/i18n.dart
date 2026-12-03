enum AppLanguage { vi, en }

class AppStrings {
  final AppLanguage lang;

  const AppStrings(this.lang);

  bool get isVi => lang == AppLanguage.vi;

  String get appTitle => 'Comic Media GMTPC';
  String get subtitle => isVi
      ? 'Flutter Đa Nền Tảng • Rust Core Toàn Diện'
      : 'Cross-Platform Flutter • Full Rust Core';

  // Header controls
  String get pasteLink => isVi ? 'Dán link' : 'Paste Link';
  String get cpuLabel => 'CPU';
  String get autoPaste => isVi ? 'Tự dán' : 'Auto Paste';
  String get driveSync => isVi ? 'Google Drive' : 'Google Drive';
  String get updateBeta => isVi ? 'Cập nhật Beta' : 'Update Beta';
  String get langLabel => isVi ? 'VI' : 'EN';

  // Root 5 Tabs
  String get tabDownload => isVi ? '📥 Tải về' : '📥 Download';
  String get tabSources => isVi ? '🌐 Nguồn' : '🌐 Sources';
  String get tabTools => isVi ? '🛠️ Công cụ' : '🛠️ Tools';
  String get tabLibrary => isVi ? '📚 Thư viện' : '📚 Library';
  String get tabSearch => isVi ? '🔍 Tìm truyện' : '🔍 Search';

  // Download Sub-tabs (4)
  String get subQueue => isVi ? '📋 Hàng Chờ' : '📋 Queue';
  String get subScanMissing => isVi ? '🔍 Scan Thiếu Chap' : '🔍 Scan Missing';
  String get subLogs => isVi ? '📜 Nhật Ký' : '📜 Logs';
  String get subReverse => isVi ? '🔃 Đảo Ngược Danh Sách' : '🔃 Reverse List';

  // Sources Sub-tabs (6)
  String get srcManga => isVi ? '📖 Manga Source' : '📖 Manga Source';
  String get srcEnglish => isVi ? '🌐 Source Manga English' : '🌐 English Manga';
  String get srcHentai => isVi ? '🔞 Source Hentai' : '🔞 Hentai Source';
  String get srcNovel => isVi ? '📚 Novel Source' : '📚 Novel Source';
  String get srcSearch => isVi ? '🔍 Tìm Kiếm' : '🔍 Search';
  String get srcPassword => isVi ? '🔑 Password' : '🔑 Password';

  // Tools Sub-tabs (9)
  String get toolSplitMerge => isVi ? '📁 Tách / Gộp Thư Mục' : '📁 Split / Merge Folders';
  String get toolSliceLong => isVi ? '✂️ Cắt Ảnh Dài' : '✂️ Slice Long Images';
  String get toolImageProcess => isVi ? '🎨 Xử Lý Ảnh' : '🎨 Image Processing';
  String get toolPackConvert => isVi ? '📦 Đóng Gói & Chuyển Đổi' : '📦 Pack & Convert';
  String get toolMerger => isVi ? '📚 Gộp File / Nối Chap' : '📚 File & Chapter Merger';
  String get toolScanOffline => isVi ? '🔍 Quét Chap Thiếu Offline' : '🔍 Offline Missing Scan';
  String get toolRename => isVi ? '🏷️ Đổi Tên (Rename)' : '🏷️ Batch Rename';
  String get toolDualSort => isVi ? '🖼️ Dual Picture Sort' : '🖼️ Dual Picture Sort';
  String get toolFileAssoc => isVi ? '🔗 Liên Kết Tệp' : '🔗 File Association';

  // Actions
  String get addUrlHint => isVi
      ? 'Nhập hoặc dán URL truyện / chapter (hỗ trợ 18+ nguồn)...'
      : 'Enter or paste comic / chapter URL (18+ sources supported)...';
  String get addToQueue => isVi ? 'Thêm vào hàng chờ' : 'Add to Queue';
  String get startDownload => isVi ? '▶ Bắt đầu tải' : '▶ Start';
  String get pauseDownload => isVi ? '⏸ Tạm dừng' : '⏸ Pause';
  String get stopDownload => isVi ? '⏹ Dừng' : '⏹ Stop';
  String get retryErrors => isVi ? '🔄 Tải lại lỗi' : '🔄 Retry Errors';
  String get checkAll => isVi ? '☑ Chọn tất cả' : '☑ Check All';
  String get uncheckAll => isVi ? '☐ Bỏ chọn' : '☐ Uncheck';
  String get invertCheck => isVi ? '⇄ Đảo chọn' : '⇄ Invert';
  String get splitParallel => isVi ? '🧩 Tách chap song song' : '🧩 Parallel Split';
  String get openReader => isVi ? '📖 Đọc truyện' : '📖 Open Reader';
  String get rustCoreOnline => isVi ? 'Rust Core: Sẵn sàng' : 'Rust Core: Ready';
  String get rustCoreFallback => isVi ? 'Rust Core: Chờ biên dịch DLL/SO (Dart Fallback)' : 'Rust Core: Pending Native Build (Dart Fallback)';
}
