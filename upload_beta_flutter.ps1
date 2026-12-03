param(
    [string]$Owner = "ghostminhtoan",
    [string]$Repo = "comicmediaGMTPC",
    [string]$Tag = "beta-flutter",
    [string]$ReleaseTitle = "beta flutter"
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $scriptDir) { $scriptDir = (Get-Location).Path }
$publishDir = Join-Path $scriptDir "publish"

if (-not (Test-Path (Join-Path $publishDir "comic_media_gmtpc.exe"))) {
    throw "Khong tim thay comic_media_gmtpc.exe trong $publishDir"
}

# 1. Dong goi Windows portable zip (chua exe + dlls + data/)
$winZip = Join-Path $publishDir "ComicMediaGMTPC-win-x64.zip"
if (Test-Path $winZip) { Remove-Item -Force $winZip }

$winStage = Join-Path $env:TEMP "gmtpc_win_zip_stage"
if (Test-Path $winStage) { Remove-Item -Recurse -Force $winStage }
New-Item -ItemType Directory -Force -Path $winStage | Out-Null

Get-ChildItem $publishDir | Where-Object { $_.Name -ne "ComicMediaGMTPC.apk" -and $_.Name -ne "Downloads" -and $_.Extension -ne ".zip" } | ForEach-Object {
    Copy-Item -Recurse -Force $_.FullName (Join-Path $winStage $_.Name)
}
Compress-Archive -Path "$winStage\*" -DestinationPath $winZip -CompressionLevel Optimal
Remove-Item -Recurse -Force $winStage
Write-Host "[OK] Created Windows update package: $winZip" -ForegroundColor Green

# 2. Lay GitHub token tu git credential manager
$credOut = ("protocol=https`nhost=github.com`n" | git credential fill)
$tokenLine = ($credOut -split "`n" | Where-Object { $_ -like "password=*" } | Select-Object -First 1)
if (-not $tokenLine) { throw "Khong tim thay GitHub token trong git credential manager." }
$token = $tokenLine.Substring(9).Trim()

$headers = @{
    Authorization = "Bearer $token"
    Accept = "application/vnd.github+json"
    "User-Agent" = "ComicMediaGMTPC-Uploader/2.0"
}

# 3. Lay hoac tao Release tag 'beta-flutter' voi title 'beta flutter'
$release = $null
try {
    $release = Invoke-RestMethod -Method Get -Uri "https://api.github.com/repos/$Owner/$Repo/releases/tags/$Tag" -Headers $headers
} catch {
    $body = @{
        tag_name = $Tag
        target_commitish = "main"
        name = $ReleaseTitle
        body = "Ban Beta tu dong cho Comic Media GMTPC (Flutter + Rust Core)."
        draft = $false
        prerelease = $true
    } | ConvertTo-Json
    $release = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$Owner/$Repo/releases" -Headers $headers -Body $body -ContentType "application/json"
}

Write-Host "[OK] Release ID: $($release.id) ($($release.name))" -ForegroundColor Cyan

# 4. Upload assets (xoa trung ten / giu zbackup rotation)
$filesToUpload = @($winZip)
$apkPath = Join-Path $publishDir "ComicMediaGMTPC.apk"
if (Test-Path $apkPath) { $filesToUpload += $apkPath }

$existingAssets = Invoke-RestMethod -Method Get -Uri "https://api.github.com/repos/$Owner/$Repo/releases/$($release.id)/assets" -Headers $headers

foreach ($filePath in $filesToUpload) {
    $name = [System.IO.Path]::GetFileName($filePath)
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

    $uploadUrl = "https://uploads.github.com/repos/$Owner/$Repo/releases/$($release.id)/assets?name=$([uri]::EscapeDataString($name))"
    $sizeMB = [math]::Round((Get-Item $filePath).Length / 1MB, 2)
    Write-Host "  [UPLOAD] $name ($sizeMB MB)..." -ForegroundColor Cyan
    $bytes = [System.IO.File]::ReadAllBytes($filePath)
    Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $headers -Body $bytes -ContentType "application/octet-stream" | Out-Null
    Write-Host "  [DONE] Uploaded $name" -ForegroundColor Green
}
