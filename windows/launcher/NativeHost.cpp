#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <commctrl.h>
#include <shellapi.h>
#include <winhttp.h>
#include <string>
#include <vector>
#include <cstdio>

#pragma comment(lib, "comctl32.lib")

static bool FileExists(const std::wstring& path) {
    DWORD dwAttrib = GetFileAttributesW(path.c_str());
    return (dwAttrib != INVALID_FILE_ATTRIBUTES && !(dwAttrib & FILE_ATTRIBUTE_DIRECTORY));
}

static bool EnsureDirectoryRecursive(const std::wstring& dirPath) {
    if (dirPath.empty()) return false;
    DWORD attr = GetFileAttributesW(dirPath.c_str());
    if (attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_DIRECTORY)) {
        return true;
    }
    size_t pos = dirPath.find_last_of(L"\\/");
    if (pos != std::wstring::npos && pos > 2) {
        EnsureDirectoryRecursive(dirPath.substr(0, pos));
    }
    return CreateDirectoryW(dirPath.c_str(), NULL) != 0 || GetLastError() == ERROR_ALREADY_EXISTS;
}

// ============================================================================
// Win32 GUI Progress Window (No CMD / No Console)
// ============================================================================
static HWND g_hWnd = NULL;
static HWND g_hStatus = NULL;
static HWND g_hProgress = NULL;
static HWND g_hDetail = NULL;

static LRESULT CALLBACK ProgressWndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
        case WM_CLOSE:
            return 0; // Prevent accidental close during setup
        case WM_DESTROY:
            return 0;
        default:
            return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}

static void CreateProgressWindow(HINSTANCE hInst) {
    INITCOMMONCONTROLSEX icex;
    icex.dwSize = sizeof(icex);
    icex.dwICC = ICC_PROGRESS_CLASS;
    InitCommonControlsEx(&icex);

    WNDCLASSEXW wc = { 0 };
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = ProgressWndProc;
    wc.hInstance = hInst;
    wc.hbrBackground = (HBRUSH)(COLOR_WINDOW + 1);
    wc.lpszClassName = L"ComicMediaProgressWnd";
    wc.hCursor = LoadCursorW(NULL, MAKEINTRESOURCEW(32512));
    RegisterClassExW(&wc);

    int w = 460, h = 155;
    int sx = GetSystemMetrics(SM_CXSCREEN);
    int sy = GetSystemMetrics(SM_CYSCREEN);
    int x = (sx - w) / 2;
    int y = (sy - h) / 2;

    g_hWnd = CreateWindowExW(
        WS_EX_TOPMOST,
        L"ComicMediaProgressWnd",
        L"Comic Media GMTPC - Khởi tạo Portable",
        WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU,
        x, y, w, h,
        NULL, NULL, hInst, NULL);

    HFONT hFont = CreateFontW(16, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY,
        DEFAULT_PITCH | FF_SWISS, L"Segoe UI");

    g_hStatus = CreateWindowExW(0, L"STATIC", L"Đang kết nối máy chủ GitHub Release (material)...",
        WS_CHILD | WS_VISIBLE | SS_LEFT,
        18, 16, 410, 22, g_hWnd, NULL, hInst, NULL);
    SendMessageW(g_hStatus, WM_SETFONT, (WPARAM)hFont, TRUE);

    g_hProgress = CreateWindowExW(0, PROGRESS_CLASSW, NULL,
        WS_CHILD | WS_VISIBLE | PBS_SMOOTH,
        18, 46, 410, 22, g_hWnd, NULL, hInst, NULL);
    SendMessageW(g_hProgress, PBM_SETRANGE, 0, MAKELPARAM(0, 1000));
    SendMessageW(g_hProgress, PBM_SETPOS, 0, 0);

    g_hDetail = CreateWindowExW(0, L"STATIC", L"0.0 / 0.0 MB (0%) | 0.0 MB/s (16 connections)",
        WS_CHILD | WS_VISIBLE | SS_LEFT,
        18, 78, 410, 22, g_hWnd, NULL, hInst, NULL);
    SendMessageW(g_hDetail, WM_SETFONT, (WPARAM)hFont, TRUE);

    ShowWindow(g_hWnd, SW_SHOW);
    UpdateWindow(g_hWnd);
}

static void PumpMessages() {
    MSG msg;
    while (PeekMessageW(&msg, NULL, 0, 0, PM_REMOVE)) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
}

static void UpdateProgressUI(const std::wstring& status, int permille, const std::wstring& detail) {
    if (!g_hWnd) return;
    if (!status.empty()) SetWindowTextW(g_hStatus, status.c_str());
    if (permille >= 0) SendMessageW(g_hProgress, PBM_SETPOS, (WPARAM)permille, 0);
    if (!detail.empty()) SetWindowTextW(g_hDetail, detail.c_str());
    PumpMessages();
}

static void CloseProgressWindow() {
    if (g_hWnd) {
        DestroyWindow(g_hWnd);
        g_hWnd = NULL;
    }
}

// ============================================================================
// Extraction (Silent, No CMD Window)
// ============================================================================
static bool ExtractZipWithSystemTar(const std::wstring& zipPath, const std::wstring& destDir) {
    wchar_t sysDir[MAX_PATH] = { 0 };
    UINT len = GetSystemDirectoryW(sysDir, MAX_PATH);
    if (len == 0 || len >= MAX_PATH) return false;

    std::wstring tarExe = std::wstring(sysDir) + L"\\tar.exe";
    if (!FileExists(tarExe)) return false;

    std::wstring cmdLine = L"\"" + tarExe + L"\" -xf \"" + zipPath + L"\" -C \"" + destDir + L"\"";
    std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
    cmdBuf.push_back(0);

    STARTUPINFOW si = { 0 };
    PROCESS_INFORMATION pi = { 0 };
    si.cb = sizeof(si);

    if (CreateProcessW(tarExe.c_str(), cmdBuf.data(), NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) {
        while (WaitForSingleObject(pi.hProcess, 50) == WAIT_TIMEOUT) {
            PumpMessages();
        }
        DWORD exitCode = 1;
        GetExitCodeProcess(pi.hProcess, &exitCode);
        CloseHandle(pi.hProcess);
        CloseHandle(pi.hThread);
        return (exitCode == 0);
    }
    return false;
}

static bool ExtractZipWithPowerShell(const std::wstring& zipPath, const std::wstring& destDir) {
    std::wstring cmdLine = L"powershell.exe -NoProfile -ExecutionPolicy Bypass -Command \"Expand-Archive -LiteralPath '" + zipPath + L"' -DestinationPath '" + destDir + L"' -Force\"";
    std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
    cmdBuf.push_back(0);

    STARTUPINFOW si = { 0 };
    PROCESS_INFORMATION pi = { 0 };
    si.cb = sizeof(si);

    if (CreateProcessW(NULL, cmdBuf.data(), NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) {
        while (WaitForSingleObject(pi.hProcess, 50) == WAIT_TIMEOUT) {
            PumpMessages();
        }
        DWORD exitCode = 1;
        GetExitCodeProcess(pi.hProcess, &exitCode);
        CloseHandle(pi.hProcess);
        CloseHandle(pi.hThread);
        return (exitCode == 0);
    }
    return false;
}

// ============================================================================
// 16-Connection Parallel WinHTTP Downloader
// ============================================================================
struct ChunkTask {
    std::wstring url;
    ULONGLONG start;
    ULONGLONG end;
    HANDLE hFile;
    CRITICAL_SECTION* pCs;
    volatile LONG64* pDownloaded;
    bool ok;
};

static bool ProbeRemoteFile(const std::wstring& url, ULONGLONG& outSize, std::wstring& outFinalUrl) {
    outSize = 0;
    outFinalUrl = url;

    URL_COMPONENTS urlComp = { 0 };
    urlComp.dwStructSize = sizeof(urlComp);
    wchar_t hostName[256] = { 0 };
    wchar_t urlPath[2048] = { 0 };
    urlComp.lpszHostName = hostName;
    urlComp.dwHostNameLength = _countof(hostName);
    urlComp.lpszUrlPath = urlPath;
    urlComp.dwUrlPathLength = _countof(urlPath);
    if (!WinHttpCrackUrl(url.c_str(), (DWORD)url.length(), 0, &urlComp)) return false;

    HINTERNET hSession = WinHttpOpen(L"ComicMediaGMTPC/2.0", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    if (!hSession) return false;
    HINTERNET hConnect = WinHttpConnect(hSession, hostName, urlComp.nPort, 0);
    if (!hConnect) { WinHttpCloseHandle(hSession); return false; }

    DWORD flags = (urlComp.nScheme == INTERNET_SCHEME_HTTPS) ? WINHTTP_FLAG_SECURE : 0;
    HINTERNET hRequest = WinHttpOpenRequest(hConnect, L"HEAD", urlPath, NULL, WINHTTP_NO_REFERER, WINHTTP_DEFAULT_ACCEPT_TYPES, flags);
    if (!hRequest) { WinHttpCloseHandle(hConnect); WinHttpCloseHandle(hSession); return false; }

    DWORD redirectPolicy = WINHTTP_OPTION_REDIRECT_POLICY_ALWAYS;
    WinHttpSetOption(hRequest, WINHTTP_OPTION_REDIRECT_POLICY, &redirectPolicy, sizeof(redirectPolicy));

    bool ok = false;
    if (WinHttpSendRequest(hRequest, WINHTTP_NO_ADDITIONAL_HEADERS, 0, WINHTTP_NO_REQUEST_DATA, 0, 0, 0) &&
        WinHttpReceiveResponse(hRequest, NULL)) {
        DWORD statusCode = 0, statusSize = sizeof(statusCode);
        WinHttpQueryHeaders(hRequest, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_HEADER_NAME_BY_INDEX, &statusCode, &statusSize, WINHTTP_NO_HEADER_INDEX);
        if (statusCode >= 200 && statusCode < 300) {
            wchar_t lenBuf[64] = { 0 };
            DWORD lenSize = sizeof(lenBuf);
            if (WinHttpQueryHeaders(hRequest, WINHTTP_QUERY_CONTENT_LENGTH, WINHTTP_HEADER_NAME_BY_INDEX, lenBuf, &lenSize, WINHTTP_NO_HEADER_INDEX)) {
                outSize = _wcstoui64(lenBuf, NULL, 10);
                ok = (outSize > 0);
            }
            wchar_t finalUrlBuf[2048] = { 0 };
            DWORD finalUrlSize = sizeof(finalUrlBuf);
            if (WinHttpQueryOption(hRequest, WINHTTP_OPTION_URL, finalUrlBuf, &finalUrlSize)) {
                outFinalUrl = finalUrlBuf;
            }
        }
    }

    WinHttpCloseHandle(hRequest);
    WinHttpCloseHandle(hConnect);
    WinHttpCloseHandle(hSession);
    return ok;
}

static DWORD WINAPI DownloadChunkThread(LPVOID param) {
    ChunkTask* task = (ChunkTask*)param;
    task->ok = false;

    URL_COMPONENTS urlComp = { 0 };
    urlComp.dwStructSize = sizeof(urlComp);
    wchar_t hostName[256] = { 0 };
    wchar_t urlPath[2048] = { 0 };
    urlComp.lpszHostName = hostName;
    urlComp.dwHostNameLength = _countof(hostName);
    urlComp.lpszUrlPath = urlPath;
    urlComp.dwUrlPathLength = _countof(urlPath);
    if (!WinHttpCrackUrl(task->url.c_str(), (DWORD)task->url.length(), 0, &urlComp)) return 1;

    HINTERNET hSession = WinHttpOpen(L"ComicMediaGMTPC/2.0", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    if (!hSession) return 1;
    HINTERNET hConnect = WinHttpConnect(hSession, hostName, urlComp.nPort, 0);
    if (!hConnect) { WinHttpCloseHandle(hSession); return 1; }

    DWORD flags = (urlComp.nScheme == INTERNET_SCHEME_HTTPS) ? WINHTTP_FLAG_SECURE : 0;
    HINTERNET hRequest = WinHttpOpenRequest(hConnect, L"GET", urlPath, NULL, WINHTTP_NO_REFERER, WINHTTP_DEFAULT_ACCEPT_TYPES, flags);
    if (!hRequest) { WinHttpCloseHandle(hConnect); WinHttpCloseHandle(hSession); return 1; }

    DWORD redirectPolicy = WINHTTP_OPTION_REDIRECT_POLICY_ALWAYS;
    WinHttpSetOption(hRequest, WINHTTP_OPTION_REDIRECT_POLICY, &redirectPolicy, sizeof(redirectPolicy));

    wchar_t rangeHeader[128];
    swprintf_s(rangeHeader, L"Range: bytes=%llu-%llu\r\n", task->start, task->end);

    if (WinHttpSendRequest(hRequest, rangeHeader, (DWORD)-1, WINHTTP_NO_REQUEST_DATA, 0, 0, 0) &&
        WinHttpReceiveResponse(hRequest, NULL)) {
        DWORD statusCode = 0, statusSize = sizeof(statusCode);
        WinHttpQueryHeaders(hRequest, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_HEADER_NAME_BY_INDEX, &statusCode, &statusSize, WINHTTP_NO_HEADER_INDEX);
        if (statusCode == 206 || statusCode == 200) {
            std::vector<BYTE> buffer(65536);
            DWORD bytesRead = 0;
            ULONGLONG offset = task->start;
            bool writeOk = true;
            while (WinHttpReadData(hRequest, buffer.data(), (DWORD)buffer.size(), &bytesRead) && bytesRead > 0) {
                EnterCriticalSection(task->pCs);
                LARGE_INTEGER li;
                li.QuadPart = (LONGLONG)offset;
                SetFilePointerEx(task->hFile, li, NULL, FILE_BEGIN);
                DWORD written = 0;
                if (!WriteFile(task->hFile, buffer.data(), bytesRead, &written, NULL) || written != bytesRead) {
                    writeOk = false;
                }
                LeaveCriticalSection(task->pCs);
                if (!writeOk) break;
                offset += bytesRead;
                InterlockedAdd64(task->pDownloaded, (LONGLONG)bytesRead);
            }
            task->ok = writeOk;
        }
    }

    WinHttpCloseHandle(hRequest);
    WinHttpCloseHandle(hConnect);
    WinHttpCloseHandle(hSession);
    return task->ok ? 0 : 1;
}

static bool DownloadFileWinHttp16(const std::wstring& url, const std::wstring& destPath) {
    ULONGLONG totalSize = 0;
    std::wstring finalUrl;
    if (!ProbeRemoteFile(url, totalSize, finalUrl) || totalSize < 1000000ULL) {
        return false;
    }

    HANDLE hFile = CreateFileW(destPath.c_str(), GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (hFile == INVALID_HANDLE_VALUE) return false;

    LARGE_INTEGER liSize;
    liSize.QuadPart = (LONGLONG)totalSize;
    SetFilePointerEx(hFile, liSize, NULL, FILE_BEGIN);
    SetEndOfFile(hFile);

    const int NUM_CONNS = 16;
    CRITICAL_SECTION cs;
    InitializeCriticalSection(&cs);
    volatile LONG64 downloadedBytes = 0;

    std::vector<ChunkTask> tasks(NUM_CONNS);
    std::vector<HANDLE> threads(NUM_CONNS);
    ULONGLONG chunkSize = totalSize / NUM_CONNS;

    for (int i = 0; i < NUM_CONNS; ++i) {
        tasks[i].url = finalUrl;
        tasks[i].start = (ULONGLONG)i * chunkSize;
        tasks[i].end = (i == NUM_CONNS - 1) ? (totalSize - 1) : ((ULONGLONG)(i + 1) * chunkSize - 1);
        tasks[i].hFile = hFile;
        tasks[i].pCs = &cs;
        tasks[i].pDownloaded = &downloadedBytes;
        tasks[i].ok = false;
        threads[i] = CreateThread(NULL, 0, DownloadChunkThread, &tasks[i], 0, NULL);
    }

    ULONGLONG startTick = GetTickCount64();
    while (true) {
        DWORD waitRes = WaitForMultipleObjects(NUM_CONNS, threads.data(), TRUE, 120);
        LONG64 cur = downloadedBytes;
        double elapsedSec = (GetTickCount64() - startTick) / 1000.0;
        double speedMBs = (elapsedSec > 0.1) ? ((double)cur / (1024.0 * 1024.0)) / elapsedSec : 0.0;
        double curMB = (double)cur / (1024.0 * 1024.0);
        double totalMB = (double)totalSize / (1024.0 * 1024.0);
        int permille = (totalSize > 0) ? (int)((cur * 1000LL) / (LONGLONG)totalSize) : 0;
        if (permille > 1000) permille = 1000;
        int pct = permille / 10;

        wchar_t detailBuf[160];
        swprintf_s(detailBuf, L"%.1f / %.1f MB (%d%%) | %.2f MB/s (16 connections)", curMB, totalMB, pct, speedMBs);
        UpdateProgressUI(L"Đang tải thư viện Portable (16 luồng)...", permille, detailBuf);

        if (waitRes != WAIT_TIMEOUT) break;
    }

    bool allOk = true;
    for (int i = 0; i < NUM_CONNS; ++i) {
        CloseHandle(threads[i]);
        if (!tasks[i].ok) allOk = false;
    }

    DeleteCriticalSection(&cs);
    CloseHandle(hFile);

    if (!allOk) {
        DeleteFileW(destPath.c_str());
    }
    return allOk;
}

static bool DownloadAndExtractRuntime(HINSTANCE hInst, const std::wstring& appDir, const std::wstring& binDir) {
    CreateProgressWindow(hInst);

    std::wstring tmpDir = appDir + L"\\.portable ComicMediaGMTPC\\.tmp";
    EnsureDirectoryRecursive(tmpDir);
    std::wstring zipPath = tmpDir + L"\\runtime-flutter-win-x64.zip";

    std::wstring url1 = L"https://github.com/ghostminhtoan/comicmediaGMTPC/releases/download/material/runtime-flutter-win-x64.zip";
    std::wstring url2 = L"https://github.com/ghostminhtoan/comicmediaGMTPC/releases/download/beta-flutter/runtime-flutter-win-x64.zip";

    UpdateProgressUI(L"Đang kết nối GitHub Release (material)...", 0, L"Đang chuẩn bị 16 luồng tải...");
    bool ok = DownloadFileWinHttp16(url1, zipPath);

    if (!ok) {
        UpdateProgressUI(L"Thử tải từ máy chủ dự phòng (beta-flutter)...", 0, L"Đang kết nối...");
        ok = DownloadFileWinHttp16(url2, zipPath);
    }

    if (!ok || !FileExists(zipPath)) {
        CloseProgressWindow();
        MessageBoxW(NULL, L"Tải bộ thư viện Portable không thành công! Vui lòng kiểm tra kết nối mạng.", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return false;
    }

    UpdateProgressUI(L"Đang giải nén thư viện vào .portable ComicMediaGMTPC\\bin\\...", 1000, L"Vui lòng chờ trong giây lát...");
    EnsureDirectoryRecursive(binDir);

    bool extracted = ExtractZipWithSystemTar(zipPath, binDir);
    if (!extracted) {
        extracted = ExtractZipWithPowerShell(zipPath, binDir);
    }
    DeleteFileW(zipPath.c_str());
    RemoveDirectoryW(tmpDir.c_str());

    std::wstring targetExe = binDir + L"\\flutter_runtime.bin";
    std::wstring flutterDll = binDir + L"\\flutter_windows.dll";
    std::wstring icuDat = binDir + L"\\data\\icudtl.dat";

    if (!extracted || !FileExists(targetExe) || !FileExists(flutterDll) || !FileExists(icuDat)) {
        CloseProgressWindow();
        MessageBoxW(NULL, L"Giải nén thư viện thất bại hoặc thiếu file runtime trong .portable ComicMediaGMTPC\\bin\\!", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return false;
    }

    CloseProgressWindow();
    return true;
}

int APIENTRY wWinMain(HINSTANCE hInstance, HINSTANCE hPrevInstance, LPWSTR lpCmdLine, int nCmdShow) {
    wchar_t exePathBuf[MAX_PATH];
    DWORD pathLen = GetModuleFileNameW(NULL, exePathBuf, MAX_PATH);
    if (pathLen == 0 || pathLen >= MAX_PATH) {
        MessageBoxW(NULL, L"Không thể xác định đường dẫn ứng dụng.", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return 1;
    }

    std::wstring exePath(exePathBuf);
    std::wstring appDir = exePath.substr(0, exePath.find_last_of(L"\\/"));
    std::wstring binDir = appDir + L"\\.portable ComicMediaGMTPC\\bin";

    std::wstring targetExe = binDir + L"\\flutter_runtime.bin";
    std::wstring flutterDll = binDir + L"\\flutter_windows.dll";
    std::wstring icuDat = binDir + L"\\data\\icudtl.dat";

    if (!FileExists(targetExe) || !FileExists(flutterDll) || !FileExists(icuDat)) {
        if (!DownloadAndExtractRuntime(hInstance, appDir, binDir)) {
            return 1;
        }
    }

    SetEnvironmentVariableW(L"COMIC_MEDIA_ROOT", appDir.c_str());

    std::wstring cmdLine = L"\"" + targetExe + L"\"";
    if (lpCmdLine && lpCmdLine[0] != L'\0') {
        cmdLine += L" ";
        cmdLine += lpCmdLine;
    }
    std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
    cmdBuf.push_back(0);

    STARTUPINFOW si = { 0 };
    PROCESS_INFORMATION pi = { 0 };
    si.cb = sizeof(si);

    if (!CreateProcessW(
            targetExe.c_str(),
            cmdBuf.data(),
            NULL,
            NULL,
            FALSE,
            0,
            NULL,
            binDir.c_str(),
            &si,
            &pi)) {
        MessageBoxW(NULL, L"Không thể khởi chạy flutter_runtime.bin từ .portable ComicMediaGMTPC\\bin\\!", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return 1;
    }

    CloseHandle(pi.hProcess);
    CloseHandle(pi.hThread);
    return 0;
}
