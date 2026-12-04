@echo off
setlocal enabledelayedexpansion

title Comic Media GMTPC Flutter - Build and Package Portable

echo ========================================================
echo   Building Comic Media GMTPC (Flutter + Rust Core)
echo   1. Rust comic_core.dll (Windows x64)
echo   2. Flutter Windows Release -^> .portable ComicMediaGMTPC\bin\
echo   3. Native Host Launcher (comic_media_gmtpc.exe, /MT)
echo   4. Runtime zip (runtime-flutter-win-x64.zip)
echo ========================================================

cd /d "%~dp0"

if not exist "publish" mkdir "publish"

echo.
echo [1/4] Compiling Rust Core (comic_core.dll)...
where cargo >nul 2>&1
if %ERRORLEVEL% EQU 0 (
    cargo build --release --manifest-path "rust_core\Cargo.toml"
    if !ERRORLEVEL! NEQ 0 (
        echo [ERROR] Rust comic_core build failed!
        exit /b !ERRORLEVEL!
    )
) else (
    echo [WARNING] Cargo khong co trong PATH, bo qua bien dich Rust Core.
)

echo.
echo [2/4] Building Flutter Windows Release...
if exist "R:\cm_build" rmdir "R:\cm_build" >nul 2>&1
mklink /J "R:\cm_build" "%CD%" >nul
if exist "R:\cm_build\build\windows\x64\CMakeCache.txt" (
    findstr /I /C:"R:/cm_build/build/windows/x64" "R:\cm_build\build\windows\x64\CMakeCache.txt" >nul 2>&1
    if !ERRORLEVEL! NEQ 0 (
        rd /s /q "R:\cm_build\build\windows" >nul 2>&1
    )
)
pushd "R:\cm_build"
call flutter build windows --release
set "FLUTTER_ERR=%ERRORLEVEL%"
popd
if exist "R:\cm_build" rmdir "R:\cm_build" >nul 2>&1
if %FLUTTER_ERR% NEQ 0 (
    echo [ERROR] Flutter Windows build failed!
    exit /b %FLUTTER_ERR%
)

echo.
echo [3/4] Staging runtime files into publish\.portable ComicMediaGMTPC\bin\...
taskkill /F /IM comic_media_gmtpc_app.exe >nul 2>&1
taskkill /F /IM flutter_runtime.bin >nul 2>&1
if exist "publish\.portable ComicMediaGMTPC\bin" rd /s /q "publish\.portable ComicMediaGMTPC\bin"
mkdir "publish\.portable ComicMediaGMTPC\bin"

xcopy /E /Y /I /Q "build\windows\x64\runner\Release\*" "publish\.portable ComicMediaGMTPC\bin\" >nul
if exist "publish\.portable ComicMediaGMTPC\bin\comic_media_gmtpc.exe" (
    move /y "publish\.portable ComicMediaGMTPC\bin\comic_media_gmtpc.exe" "publish\.portable ComicMediaGMTPC\bin\flutter_runtime.bin" >nul
)

if exist "rust_core\target\release\comic_core.dll" (
    copy /y "rust_core\target\release\comic_core.dll" "publish\.portable ComicMediaGMTPC\bin\" >nul
)

for %%D in (vcruntime140.dll vcruntime140_1.dll msvcp140.dll concrt140.dll) do (
    if not exist "publish\.portable ComicMediaGMTPC\bin\%%D" (
        if exist "publish\%%D" (
            copy /y "publish\%%D" "publish\.portable ComicMediaGMTPC\bin\" >nul
        ) else if exist "%SystemRoot%\System32\%%D" (
            copy /y "%SystemRoot%\System32\%%D" "publish\.portable ComicMediaGMTPC\bin\" >nul
        )
    )
)

echo  -^> Creating runtime-flutter-win-x64.zip...
if exist "publish\runtime-flutter-win-x64.zip" del /f /q "publish\runtime-flutter-win-x64.zip"
powershell -NoProfile -Command "Compress-Archive -Path 'publish\.portable ComicMediaGMTPC\bin\*' -DestinationPath 'publish\runtime-flutter-win-x64.zip' -CompressionLevel Optimal -Force"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Failed to create runtime-flutter-win-x64.zip!
    exit /b %ERRORLEVEL%
)

echo.
echo [4/4] Compiling Standalone Native Host Launcher (comic_media_gmtpc.exe)...
set "VCVARS="
if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" (
    for /f "usebackq delims=" %%I in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -prerelease -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do (
        if exist "%%I\VC\Auxiliary\Build\vcvars64.bat" set "VCVARS=%%I\VC\Auxiliary\Build\vcvars64.bat"
    )
)
if not defined VCVARS (
    for %%P in (
        "C:\Program Files\Microsoft Visual Studio\18\Insiders\VC\Auxiliary\Build\vcvars64.bat"
        "C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat"
        "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat"
    ) do (
        if exist %%P set "VCVARS=%%~P"
    )
)
if defined VCVARS call "!VCVARS!" >nul 2>&1

rc.exe /nologo /fo "windows\launcher\NativeHost.res" "windows\launcher\NativeHost.rc"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Resource compilation failed!
    exit /b %ERRORLEVEL%
)

if exist "publish\comic_media_gmtpc.exe" (
    del /f /q "publish\comic_media_gmtpc.exe.old" >nul 2>&1
    move /y "publish\comic_media_gmtpc.exe" "publish\comic_media_gmtpc.exe.old" >nul 2>&1
)

cl.exe /nologo /O2 /EHsc /W3 /MT /utf-8 /guard:cf "windows\launcher\NativeHost.cpp" "windows\launcher\NativeHost.res" /Fe:"publish\comic_media_gmtpc.exe" /link /SUBSYSTEM:WINDOWS /DYNAMICBASE /NXCOMPAT /GUARD:CF user32.lib gdi32.lib shell32.lib winhttp.lib comctl32.lib
set "CL_ERR=%ERRORLEVEL%"
del /f /q "NativeHost.obj" >nul 2>&1
del /f /q "windows\launcher\NativeHost.obj" >nul 2>&1
del /f /q "windows\launcher\NativeHost.res" >nul 2>&1
if %CL_ERR% NEQ 0 (
    echo [ERROR] Native Host compilation failed!
    exit /b %CL_ERR%
)

:: Don sach cac file DLL/data thua o thu muc goc publish\ (chi giu trong .portable ComicMediaGMTPC\bin\)
del /f /q "publish\*.dll" >nul 2>&1
del /f /q "publish\*.pdb" >nul 2>&1
del /f /q "publish\*.xml" >nul 2>&1
del /f /q "publish\native_assets.json" >nul 2>&1
del /f /q "publish\*.old" >nul 2>&1
if exist "publish\data" rd /s /q "publish\data"

echo.
echo [OK] Build Flutter Portable hoan tat!
echo      -^> Launcher EXE: publish\comic_media_gmtpc.exe
echo      -^> Runtime Dir:  publish\.portable ComicMediaGMTPC\bin\
echo      -^> Runtime Zip:  publish\runtime-flutter-win-x64.zip

set "DO_UPLOAD=1"
for %%I in (%*) do (
    if /I "%%~I"=="--no-upload" set "DO_UPLOAD=0"
    if /I "%%~I"=="--skip-upload" set "DO_UPLOAD=0"
)

if "%DO_UPLOAD%"=="1" (
    echo.
    echo [UPLOAD] Dang upload Release Material va Beta-Flutter...
    powershell -ExecutionPolicy Bypass -File "%~dp0upload_beta_flutter.ps1"
)

endlocal
