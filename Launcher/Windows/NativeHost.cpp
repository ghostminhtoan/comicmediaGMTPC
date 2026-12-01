#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <winhttp.h>
#include <string>
#include <vector>
#include <iostream>

typedef int (__cdecl *hostfxr_main_fn)(const int argc, const wchar_t** argv);

static bool FileExists(const std::wstring& path) {
    DWORD dwAttrib = GetFileAttributesW(path.c_str());
    return (dwAttrib != INVALID_FILE_ATTRIBUTES && !(dwAttrib & FILE_ATTRIBUTE_DIRECTORY));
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
        L"ComicDownloaderGMTPC/1.0",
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
                bool writeOk = true;

                while (WinHttpReadData(hRequest, buffer.data(), (DWORD)buffer.size(), &bytesRead) && bytesRead > 0) {
                    DWORD bytesWritten = 0;
                    if (!WriteFile(hFile, buffer.data(), bytesRead, &bytesWritten, NULL) || bytesWritten != bytesRead) {
                        writeOk = false;
                        break;
                    }
                    totalBytes += bytesWritten;
                }

                CloseHandle(hFile);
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

static bool DownloadAndExtractRuntime(const std::wstring& appDir, const std::wstring& netAvaloniaDir) {
    AllocConsole();
    SetConsoleOutputCP(CP_UTF8);
    SetConsoleTitleW(L"Comic Downloader GMTPC - Khoi tao Thu vien Portable");

    std::wcout << L"==============================================================" << std::endl;
    std::wcout << L"  Comic Downloader GMTPC - Khoi tao Thu vien .NET Avalonia 10" << std::endl;
    std::wcout << L"==============================================================" << std::endl;
    std::wcout << L"[*] Phat hien chua co bo thu vien tai:" << std::endl;
    std::wcout << L"    .portable\\bin\\net avalonia\\" << std::endl;
    std::wcout << L"[*] Dang tu dong tai bo thu vien Portable tu GitHub Release..." << std::endl;
    std::wcout << L"--------------------------------------------------------------" << std::endl;

    std::wstring tmpDir = appDir + L"\\.tmp";
    CreateDirectoryW(tmpDir.c_str(), NULL);
    std::wstring zipPath = tmpDir + L"\\runtime-net10-win-x64.zip";

    std::wstring url1 = L"https://github.com/ghostminhtoan/comic.downloader-GMTPC-MultiOS/releases/download/material/runtime-net10-win-x64.zip";
    std::wstring url2 = L"https://github.com/ghostminhtoan/comic.downloader-GMTPC-MultiOS/releases/download/beta/runtime-net10-win-x64.zip";

    std::wcout << L"[*] Dang tai: " << url1 << std::endl;
    bool ok = DownloadFileWinHttp(url1, zipPath);

    if (!ok) {
        std::wcout << L"\n[*] Thu tai lai tu may chu du phong (Release Beta)..." << std::endl;
        ok = DownloadFileWinHttp(url2, zipPath);
    }

    if (!ok || !FileExists(zipPath)) {
        FreeConsole();
        MessageBoxW(NULL, L"Tai bo thu vien Portable khong thanh cong! Vui long kiem tra ket noi mang.", L"Comic Downloader GMTPC", MB_OK | MB_ICONERROR);
        return false;
    }

    std::wcout << L"\n[*] Dang giai nen bo thu vien vao .portable\\bin\\net avalonia\\..." << std::endl;
    CreateDirectoryW((appDir + L"\\.portable").c_str(), NULL);
    CreateDirectoryW((appDir + L"\\.portable\\bin").c_str(), NULL);
    CreateDirectoryW(netAvaloniaDir.c_str(), NULL);

    ExtractZipWithSystemTar(zipPath, netAvaloniaDir);
    DeleteFileW(zipPath.c_str());

    std::wstring fxrCheck = netAvaloniaDir + L"\\hostfxr.dll";
    if (!FileExists(fxrCheck)) {
        FreeConsole();
        MessageBoxW(NULL, L"Giai nen thu vien that bai hoac thieu file hostfxr.dll!", L"Comic Downloader GMTPC", MB_OK | MB_ICONERROR);
        return false;
    }

    std::wcout << L"[*] Khoi tao thu vien hoan tat 100%!" << std::endl;
    Sleep(500);
    FreeConsole();
    return true;
}

int APIENTRY wWinMain(HINSTANCE hInstance, HINSTANCE hPrevInstance, LPWSTR lpCmdLine, int nCmdShow) {
    wchar_t exePathBuf[MAX_PATH];
    GetModuleFileNameW(NULL, exePathBuf, MAX_PATH);
    std::wstring exePath(exePathBuf);
    std::wstring appDir = exePath.substr(0, exePath.find_last_of(L"\\/"));

    std::wstring netAvaloniaDir = appDir + L"\\.portable\\bin\\net avalonia";
    std::wstring appDll = netAvaloniaDir + L"\\net avalonia runtimes.dll";
    std::wstring fxrDll = netAvaloniaDir + L"\\hostfxr.dll";

    if (!FileExists(appDll)) {
        std::wstring altDll = netAvaloniaDir + L"\\ComicDownloaderGMTPC.Desktop.dll";
        if (FileExists(altDll)) {
            appDll = altDll;
        }
    }

    if (!FileExists(appDll) || !FileExists(fxrDll)) {
        if (!DownloadAndExtractRuntime(appDir, netAvaloniaDir)) {
            return 1;
        }
        if (!FileExists(appDll)) {
            std::wstring altDll = netAvaloniaDir + L"\\ComicDownloaderGMTPC.Desktop.dll";
            if (FileExists(altDll)) {
                appDll = altDll;
            }
        }
    }

    SetEnvironmentVariableW(L"COMIC_DOWNLOADER_ROOT", appDir.c_str());
    SetEnvironmentVariableW(L"DOTNET_ROOT", netAvaloniaDir.c_str());

    SetDllDirectoryW(netAvaloniaDir.c_str());
    HMODULE hFxr = LoadLibraryExW(fxrDll.c_str(), NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!hFxr) {
        hFxr = LoadLibraryW(fxrDll.c_str());
    }
    if (!hFxr) {
        MessageBoxW(NULL, L"Khong the nap hostfxr.dll tu thu muc .portable\\bin\\net avalonia\\", L"Loi khoi dong Comic Downloader GMTPC", MB_OK | MB_ICONERROR);
        return 1;
    }

    hostfxr_main_fn pfnHostFxrMain = (hostfxr_main_fn)GetProcAddress(hFxr, "hostfxr_main");
    if (!pfnHostFxrMain) {
        MessageBoxW(NULL, L"Khong tim thay ham hostfxr_main trong hostfxr.dll", L"Loi khoi dong Comic Downloader GMTPC", MB_OK | MB_ICONERROR);
        return 1;
    }

    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);

    std::vector<const wchar_t*> hostArgv;
    hostArgv.push_back(exePath.c_str());
    hostArgv.push_back(appDll.c_str());
    for (int i = 1; i < argc; ++i) {
        hostArgv.push_back(argv[i]);
    }

    int exitCode = pfnHostFxrMain((int)hostArgv.size(), hostArgv.data());
    LocalFree(argv);
    return exitCode;
}
