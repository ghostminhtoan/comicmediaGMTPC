# WORKFLOW - COMIC DOWNLOADER GMTPC AVALONIA
> File điều hướng tự động trỏ đến: [workflow-avalonia.md](workflow-avalonia.md)

## 🚨 QUY TẮC BẮT BUỘC TỐI THƯỢNG (PHẢI THỰC HIỆN TỰ ĐỘNG)
1. **QUY TẮC BẮT BUỘC: TRA CỨU BẢN ĐỒ 2 LỚP (MINDMAP KIẾN TRÚC & BẢN ĐỒ MÃ NGUỒN) TRƯỚC KHI ĐỌC/SỬA**:
   - **Lớp 1 - Mindmap Kiến trúc & Phụ thuộc (`graphify-out/GRAPH_REPORT.md`)**: Bắt buộc tham chiếu `GRAPH_REPORT.md` để xác định phạm vi ảnh hưởng (God Nodes, Community, Cross-module bridges) trước khi can thiệp logic. (Không nạp nguyên file `graph.json` để tiết kiệm token; chỉ query lọc khi cần).
   - **Tối ưu Token Terminal (`rtk`)**: Khi chạy lệnh kiểm tra (`git`, `dotnet build`...), ưu tiên dùng `rtk` (ví dụ `rtk git status`, `rtk dotnet build ...`) để lọc log dư thừa.
   - **Lớp 2 - Bản đồ Mã nguồn (`MainWindow.Menu.md`)**: Bắt buộc đọc để tra cứu chính xác File đích và Thẻ neo `[SEC-...]` tương ứng. Tuyệt đối cấm nạp nguyên file lớn (>1000 dòng như `MainView.axaml`, `ComicScraperService.cs`, `MainViewModel.cs`, `MainView.axaml.cs`) khi chưa xác định Section Tag.
2. **Sau khi viết code, chỉnh sửa hoặc sửa lỗi xong**, BẮT BUỘC PHẢI LUÔN LUÔN chạy `build.bat` để đóng gói toàn diện cả 3 hệ điều hành (Windows, Linux, Android) và **TỰ ĐỘNG UPLOAD RELEASE BETA** lên GitHub Release tag `beta`.
3. **KỂ CẢ KHI NGƯỜI DÙNG KHÔNG NHẮC ĐẾN 'upload beta', AGENT CŨNG BẮT BUỘC PHẢI TỰ ĐỘNG THỰC HIỆN! TUYỆT ĐỐI KHÔNG ĐƯỢC BỎ QUA HOẶC CHỜ USER NHẮC!**
4. Luôn tuân thủ đầy đủ tài liệu chi tiết tại [workflow-avalonia.md](workflow-avalonia.md) và danh mục giải pháp [bug-fixes-and-solutions.md](bug-fixes-and-solutions.md).
5. Phân bổ tác vụ và vận hành theo bản đồ 9 Subagent chuyên biệt tại [subagent.md](subagent.md).
6. **CẤU HÌNH CỐ ĐỊNH GIẢ LẬP ANDROID & ADB (TUYỆT ĐỐI KHÔNG TÌM TRONG Ổ C)**:
   - **Thư mục cài đặt**: `T:\Program files\LDPlayer4.0`
   - **Quản lý đa giả lập**: `T:\Program files\LDPlayer4.0\dnmultiplayer.exe`
   - **Giả lập chính**: `T:\Program files\LDPlayer4.0\dnplayer.exe`
   - **Công cụ ADB bắt buộc**: `"T:\Program files\LDPlayer4.0\adb.exe"`
   - Tuyệt đối không tìm trong ổ C. Khi cần install APK hoặc xem logcat Android, gọi trực tiếp `"T:\Program files\LDPlayer4.0\adb.exe"`.
