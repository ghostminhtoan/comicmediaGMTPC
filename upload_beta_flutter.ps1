param(
    [string]$Owner = "ghostminhtoan",
    [string]$Repo = "comicmediaGMTPC",
    [string]$Tag = "beta-flutter",
    [string]$ReleaseTitle = "beta flutter",
    [string]$MaterialTag = "material",
    [string]$MaterialTitle = "material"
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $scriptDir) { $scriptDir = (Get-Location).Path }
$publishDir = Join-Path $scriptDir "publish"
$launcherExe = Join-Path $publishDir "comic_media_gmtpc.exe"
$binDir = Join-Path $publishDir ".portable\bin"
$runtimeZip = Join-Path $publishDir "runtime-flutter-win-x64.zip"

if (-not (Test-Path $launcherExe)) {
    throw "Khong tim thay comic_media_gmtpc.exe trong $publishDir"
}

# 1. Dong goi runtime-flutter-win-x64.zip tu .portable\bin\ (neu co .portable\bin\)
if (Test-Path $binDir) {
    if (Test-Path $runtimeZip) { Remove-Item -Force $runtimeZip }
    $binFiles = Get-ChildItem $binDir
    if ($binFiles.Count -gt 0) {
        Compress-Archive -Path "$binDir\*" -DestinationPath $runtimeZip -CompressionLevel Optimal
        Write-Host "[OK] Created runtime package: $runtimeZip" -ForegroundColor Green
    }
}

# 2. Dong goi Windows beta zip (chi chua launcher comic_media_gmtpc.exe; khi update beta app se tu xoa .portable\bin\ va tai lai runtime tu material)
$winZip = Join-Path $publishDir "ComicMediaGMTPC-win-x64.zip"
if (Test-Path $winZip) { Remove-Item -Force $winZip }

$winStage = Join-Path $env:TEMP "gmtpc_win_zip_stage"
if (Test-Path $winStage) { Remove-Item -Recurse -Force $winStage }
New-Item -ItemType Directory -Force -Path $winStage | Out-Null
Copy-Item -Force $launcherExe (Join-Path $winStage "comic_media_gmtpc.exe")
Compress-Archive -Path "$winStage\*" -DestinationPath $winZip -CompressionLevel Optimal
Remove-Item -Recurse -Force $winStage
Write-Host "[OK] Created Windows beta package (launcher only): $winZip" -ForegroundColor Green

# 3. Lay GitHub token tu git credential manager
$credOut = ("protocol=https`nhost=github.com`n" | git credential fill)
$tokenLine = ($credOut -split "`n" | Where-Object { $_ -like "password=*" } | Select-Object -First 1)
if (-not $tokenLine) { throw "Khong tim thay GitHub token trong git credential manager." }
$token = $tokenLine.Substring(9).Trim()

$headers = @{
    Authorization = "Bearer $token"
    Accept = "application/vnd.github+json"
    "User-Agent" = "ComicMediaGMTPC-Uploader/2.0"
}

function Get-OrCreateRelease {
    param([string]$RelTag, [string]$RelTitle, [string]$RelBody)
    try {
        return Invoke-RestMethod -Method Get -Uri "https://api.github.com/repos/$Owner/$Repo/releases/tags/$RelTag" -Headers $headers
    } catch {
        $body = @{
            tag_name = $RelTag
            target_commitish = "main"
            name = $RelTitle
            body = $RelBody
            draft = $false
            prerelease = $true
        } | ConvertTo-Json
        return Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$Owner/$Repo/releases" -Headers $headers -Body $body -ContentType "application/json"
    }
}

function Upload-ReleaseAsset {
    param([int64]$ReleaseId, [string]$FilePath, [bool]$RotateBackup)
    $name = [System.IO.Path]::GetFileName($FilePath)
    $existingAssets = Invoke-RestMethod -Method Get -Uri "https://api.github.com/repos/$Owner/$Repo/releases/$ReleaseId/assets" -Headers $headers

    if ($RotateBackup) {
        $backupName = "zbackup.$name"
        $oldBackup = $existingAssets | Where-Object { $_.name -eq $backupName }
        if ($oldBackup) {
            Invoke-RestMethod -Method Delete -Uri "https://api.github.com/repos/$Owner/$Repo/releases/assets/$($oldBackup.id)" -Headers $headers | Out-Null
        }
        $current = $existingAssets | Where-Object { $_.name -eq $name }
        if ($current) {
            $renameBody = @{ name = $backupName } | ConvertTo-Json
            Invoke-RestMethod -Method Patch -Uri "https://api.github.com/repos/$Owner/$Repo/releases/assets/$($current.id)" -Headers $headers -Body $renameBody -ContentType "application/json" | Out-Null
            Write-Host "  [BACKUP] $name -> $backupName" -ForegroundColor Yellow
        }
    } else {
        $current = $existingAssets | Where-Object { $_.name -eq $name }
        if ($current) {
            Invoke-RestMethod -Method Delete -Uri "https://api.github.com/repos/$Owner/$Repo/releases/assets/$($current.id)" -Headers $headers | Out-Null
            Write-Host "  [CLEAN] Removed old $name" -ForegroundColor DarkYellow
        }
    }

    $uploadUrl = "https://uploads.github.com/repos/$Owner/$Repo/releases/$ReleaseId/assets?name=$([uri]::EscapeDataString($name))"
    $sizeMB = [math]::Round((Get-Item $FilePath).Length / 1MB, 2)
    Write-Host "  [UPLOAD] $name ($sizeMB MB)..." -ForegroundColor Cyan
    $bytes = [System.IO.File]::ReadAllBytes($FilePath)
    Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $headers -Body $bytes -ContentType "application/octet-stream" | Out-Null
    Write-Host "  [DONE] Uploaded $name" -ForegroundColor Green
}

# 4. Upload runtime-flutter-win-x64.zip len Release 'material' cua repo Flutter
if (Test-Path $runtimeZip) {
    $matRelease = Get-OrCreateRelease -RelTag $MaterialTag -RelTitle $MaterialTitle -RelBody "Runtime Portable dependencies cho Comic Media GMTPC (Flutter + Rust Core)."
    Write-Host "[OK] Material Release ID: $($matRelease.id) ($($matRelease.name))" -ForegroundColor Cyan
    Upload-ReleaseAsset -ReleaseId $matRelease.id -FilePath $runtimeZip -RotateBackup $false
}

# 5. Upload Beta assets len Release 'beta-flutter'
$betaRelease = Get-OrCreateRelease -RelTag $Tag -RelTitle $ReleaseTitle -RelBody "Ban Beta tu dong cho Comic Media GMTPC (Flutter + Rust Core)."
Write-Host "[OK] Beta Release ID: $($betaRelease.id) ($($betaRelease.name))" -ForegroundColor Cyan

$filesToUpload = @($winZip)
$apkPath = Join-Path $publishDir "ComicMediaGMTPC.apk"
if (Test-Path $apkPath) { $filesToUpload += $apkPath }

foreach ($filePath in $filesToUpload) {
    Upload-ReleaseAsset -ReleaseId $betaRelease.id -FilePath $filePath -RotateBackup $true
}
