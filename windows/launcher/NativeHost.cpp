#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <winhttp.h>
#include <string>
#include <vector>
#include <iostream>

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

static bool ExtractZipWithSystemTar(const std::wstring& zipPath, const std::wstring& destDir) {
    wchar_t sysDir[MAX_PATH] = { 0 };
    UINT len = GetSystemDirectoryW(sysDir, MAX_PATH);
    if (len == 0 || len >= MAX_PATH) return false;

    std::wstring tarExe = std::wstring(sysDir) + L"\\tar.exe";
    if (!FileExists(tarExe)) return false;

    std::wstring cmdLine = L"\"" + tarExe + L"\" -xf \"" + zipPath + L"\" -C \"" + destDir + L"\"";
    std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
    cmdBuf.push_back(0);

    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    ZeroMemory(&si, sizeof(si));
    si.cb = sizeof(si);
    ZeroMemory(&pi, sizeof(pi));

    if (CreateProcessW(tarExe.c_str(), cmdBuf.data(), NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) {
        WaitForSingleObject(pi.hProcess, INFINITE);
        DWORD exitCode = 1;
        GetExitCodeProcess(pi.hProcess, &exitCode);
        CloseHandle(pi.hProcess);
        CloseHandle(pi.hThread);
        return (exitCode == 0);
    }
    return false;
}

static bool ExtractZipWithPowerShell(const std::wstring& zipPath, const std::wstring& destDir) {
    std::wstring psExe = L"powershell.exe";
    std::wstring cmdLine = L"powershell.exe -NoProfile -ExecutionPolicy Bypass -Command \"Expand-Archive -LiteralPath '" + zipPath + L"' -DestinationPath '" + destDir + L"' -Force\"";
    std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
    cmdBuf.push_back(0);

    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    ZeroMemory(&si, sizeof(si));
    si.cb = sizeof(si);
    ZeroMemory(&pi, sizeof(pi));

    if (CreateProcessW(NULL, cmdBuf.data(), NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) {
        WaitForSingleObject(pi.hProcess, INFINITE);
        DWORD exitCode = 1;
        GetExitCodeProcess(pi.hProcess, &exitCode);
        CloseHandle(pi.hProcess);
        CloseHandle(pi.hThread);
        return (exitCode == 0);
    }
    return false;
}

static bool DownloadFileWinHttp(const std::wstring& url, const std::wstring& destPath) {
    URL_COMPONENTS urlComp;
    ZeroMemory(&urlComp, sizeof(urlComp));
    urlComp.dwStructSize = sizeof(urlComp);

    wchar_t hostName[256] = { 0 };
    wchar_t urlPath[2048] = { 0 };
    urlComp.lpszHostName = hostName;
    urlComp.dwHostNameLength = _countof(hostName);
    urlComp.lpszUrlPath = urlPath;
    urlComp.dwUrlPathLength = _countof(urlPath);

    if (!WinHttpCrackUrl(url.c_str(), (DWORD)url.length(), 0, &urlComp)) {
        return false;
    }

    HINTERNET hSession = WinHttpOpen(
        L"ComicMediaGMTPC/2.0",
        WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY,
        WINHTTP_NO_PROXY_NAME,
        WINHTTP_NO_PROXY_BYPASS,
        0);
    if (!hSession) return false;

    HINTERNET hConnect = WinHttpConnect(hSession, hostName, urlComp.nPort, 0);
    if (!hConnect) {
        WinHttpCloseHandle(hSession);
        return false;
    }

    DWORD flags = (urlComp.nScheme == INTERNET_SCHEME_HTTPS) ? WINHTTP_FLAG_SECURE : 0;
    HINTERNET hRequest = WinHttpOpenRequest(
        hConnect,
        L"GET",
        urlPath,
        NULL,
        WINHTTP_NO_REFERER,
        WINHTTP_DEFAULT_ACCEPT_TYPES,
        flags);
    if (!hRequest) {
        WinHttpCloseHandle(hConnect);
        WinHttpCloseHandle(hSession);
        return false;
    }

    DWORD redirectPolicy = WINHTTP_OPTION_REDIRECT_POLICY_ALWAYS;
    WinHttpSetOption(hRequest, WINHTTP_OPTION_REDIRECT_POLICY, &redirectPolicy, sizeof(redirectPolicy));

    bool ok = false;
    if (WinHttpSendRequest(hRequest, WINHTTP_NO_ADDITIONAL_HEADERS, 0, WINHTTP_NO_REQUEST_DATA, 0, 0, 0) &&
        WinHttpReceiveResponse(hRequest, NULL)) {

        DWORD statusCode = 0;
        DWORD statusSize = sizeof(statusCode);
        WinHttpQueryHeaders(
            hRequest,
            WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
            WINHTTP_HEADER_NAME_BY_INDEX,
            &statusCode,
            &statusSize,
            WINHTTP_NO_HEADER_INDEX);

        if (statusCode >= 200 && statusCode < 300) {
            HANDLE hFile = CreateFileW(destPath.c_str(), GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
            if (hFile != INVALID_HANDLE_VALUE) {
                std::vector<BYTE> buffer(65536);
                DWORD bytesRead = 0;
                ULONGLONG totalBytes = 0;
                ULONGLONG lastPrintMB = 0;
                bool writeOk = true;

                while (WinHttpReadData(hRequest, buffer.data(), (DWORD)buffer.size(), &bytesRead) && bytesRead > 0) {
                    DWORD bytesWritten = 0;
                    if (!WriteFile(hFile, buffer.data(), bytesRead, &bytesWritten, NULL) || bytesWritten != bytesRead) {
                        writeOk = false;
                        break;
                    }
                    totalBytes += bytesWritten;
                    ULONGLONG curMB = totalBytes / (1024ULL * 1024ULL);
                    if (curMB > lastPrintMB) {
                        lastPrintMB = curMB;
                        std::wcout << L"\r[*] Da tai: " << curMB << L" MB..." << std::flush;
                    }
                }

                CloseHandle(hFile);
                std::wcout << std::endl;
                if (writeOk && totalBytes >= 1000000ULL) {
                    ok = true;
                } else {
                    DeleteFileW(destPath.c_str());
                }
            }
        }
    }

    WinHttpCloseHandle(hRequest);
    WinHttpCloseHandle(hConnect);
    WinHttpCloseHandle(hSession);
    return ok;
}

static bool DownloadAndExtractRuntime(const std::wstring& appDir, const std::wstring& binDir) {
    AllocConsole();
    SetConsoleOutputCP(CP_UTF8);
    SetConsoleTitleW(L"Comic Media GMTPC - Khoi tao Thu vien Portable");

    std::wcout << L"==============================================================" << std::endl;
    std::wcout << L"  Comic Media GMTPC (Flutter + Rust) - Portable Runtime Setup" << std::endl;
    std::wcout << L"==============================================================" << std::endl;
    std::wcout << L"[*] Phat hien chua co bo thu vien tai: .portable\\bin\\" << std::endl;
    std::wcout << L"[*] Dang tu dong tai tu GitHub Release (material)..." << std::endl;
    std::wcout << L"--------------------------------------------------------------" << std::endl;

    std::wstring tmpDir = appDir + L"\\.portable\\.tmp";
    EnsureDirectoryRecursive(tmpDir);
    std::wstring zipPath = tmpDir + L"\\runtime-flutter-win-x64.zip";

    std::wstring url1 = L"https://github.com/ghostminhtoan/comicmediaGMTPC/releases/download/material/runtime-flutter-win-x64.zip";
    std::wstring url2 = L"https://github.com/ghostminhtoan/comicmediaGMTPC/releases/download/beta-flutter/runtime-flutter-win-x64.zip";

    std::wcout << L"[*] Dang tai: " << url1 << std::endl;
    bool ok = DownloadFileWinHttp(url1, zipPath);

    if (!ok) {
        std::wcout << L"\n[*] Thu tai lai tu may chu du phong (beta-flutter)..." << std::endl;
        ok = DownloadFileWinHttp(url2, zipPath);
    }

    if (!ok || !FileExists(zipPath)) {
        FreeConsole();
        MessageBoxW(NULL, L"Tai bo thu vien Portable khong thanh cong! Vui long kiem tra ket noi mang.", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return false;
    }

    std::wcout << L"[*] Dang giai nen bo thu vien vao .portable\\bin\\..." << std::endl;
    EnsureDirectoryRecursive(binDir);

    bool extracted = ExtractZipWithSystemTar(zipPath, binDir);
    if (!extracted) {
        std::wcout << L"[*] Thu giai nen bang PowerShell Expand-Archive..." << std::endl;
        extracted = ExtractZipWithPowerShell(zipPath, binDir);
    }
    DeleteFileW(zipPath.c_str());
    RemoveDirectoryW(tmpDir.c_str());

    std::wstring targetExe = binDir + L"\\comic_media_gmtpc_app.exe";
    std::wstring flutterDll = binDir + L"\\flutter_windows.dll";
    std::wstring icuDat = binDir + L"\\data\\icudtl.dat";

    if (!extracted || !FileExists(targetExe) || !FileExists(flutterDll) || !FileExists(icuDat)) {
        FreeConsole();
        MessageBoxW(NULL, L"Giai nen thu vien that bai hoac thieu file runtime trong .portable\\bin\\!", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return false;
    }

    std::wcout << L"[*] Khoi tao thu vien hoan tat 100%! Dang mo ung dung..." << std::endl;
    Sleep(400);
    FreeConsole();
    return true;
}

int APIENTRY wWinMain(HINSTANCE hInstance, HINSTANCE hPrevInstance, LPWSTR lpCmdLine, int nCmdShow) {
    wchar_t exePathBuf[MAX_PATH];
    DWORD pathLen = GetModuleFileNameW(NULL, exePathBuf, MAX_PATH);
    if (pathLen == 0 || pathLen >= MAX_PATH) {
        MessageBoxW(NULL, L"Khong the xac dinh duong dan ung dung.", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return 1;
    }

    std::wstring exePath(exePathBuf);
    std::wstring appDir = exePath.substr(0, exePath.find_last_of(L"\\/"));
    std::wstring binDir = appDir + L"\\.portable\\bin";

    std::wstring targetExe = binDir + L"\\comic_media_gmtpc_app.exe";
    std::wstring flutterDll = binDir + L"\\flutter_windows.dll";
    std::wstring icuDat = binDir + L"\\data\\icudtl.dat";

    if (!FileExists(targetExe) || !FileExists(flutterDll) || !FileExists(icuDat)) {
        if (!DownloadAndExtractRuntime(appDir, binDir)) {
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

    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    ZeroMemory(&si, sizeof(si));
    si.cb = sizeof(si);
    ZeroMemory(&pi, sizeof(pi));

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
        MessageBoxW(NULL, L"Khong the khoi chay comic_media_gmtpc_app.exe tu .portable\\bin\\!", L"Comic Media GMTPC", MB_OK | MB_ICONERROR);
        return 1;
    }

    CloseHandle(pi.hProcess);
    CloseHandle(pi.hThread);
    return 0;
}
