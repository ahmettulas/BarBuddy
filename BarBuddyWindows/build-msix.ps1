# BarBuddy Windows paketleme: x64 + ARM64 MSIX -> tek .msixbundle (Microsoft
# Store'a yüklenecek dosya) ve test için taşınabilir x64 zip.
#
# Windows'ta çalışır (.NET 10 SDK + Windows SDK gerekir; GitHub Actions
# windows-latest ikisini de içeriyor). Örnek:
#   ./build-msix.ps1 -IdentityName "12345Ad.BarBuddy" -Publisher "CN=XXXX-..." `
#                    -PublisherDisplayName "Ad Soyad" -Version 1.0.1.0
#
# Store paketi kendisi imzalıyor: buradaki paketler imzasız, sadece Store'a
# yüklemek içindir. Çift tıklayıp kurmak için imza gerekir (bkz. README).

param(
    [string]$IdentityName = $env:MSIX_IDENTITY_NAME,
    [string]$Publisher = $env:MSIX_PUBLISHER,
    [string]$PublisherDisplayName = $env:MSIX_PUBLISHER_DISPLAY_NAME,
    [string]$Version = "1.0.0.0"
)

$ErrorActionPreference = "Stop"

# Partner Center değerleri henüz yoksa da derlensin (Store'a yüklenemez).
if (-not $IdentityName) { $IdentityName = "BarBuddy.Dev" }
if (-not $Publisher) { $Publisher = "CN=BarBuddyDev" }
if (-not $PublisherDisplayName) { $PublisherDisplayName = "BarBuddy" }

# Store kuralı: dört parçalı sürüm, son parça 0.
if ($Version -notmatch '^\d+\.\d+\.\d+\.0$') { throw "Sürüm 'a.b.c.0' biçiminde olmalı: $Version" }

$root = $PSScriptRoot
$dist = Join-Path $root "dist"
$msixDir = Join-Path $dist "msix"
Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $msixDir | Out-Null

$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeappx) { throw "makeappx.exe bulunamadı. Windows SDK kurulu olmalı." }

$template = Get-Content (Join-Path $root "Package\AppxManifest.template.xml") -Raw -Encoding UTF8

foreach ($arch in @("x64", "arm64")) {
    $publish = Join-Path $dist "publish-$arch"
    # Self-contained: kullanıcının .NET kurmasına gerek yok.
    dotnet publish (Join-Path $root "BarBuddy.csproj") -c Release -r "win-$arch" --self-contained true `
        -p:Version=$Version -o $publish
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız ($arch)" }

    Copy-Item (Join-Path $root "Package\Assets") (Join-Path $publish "Assets") -Recurse -Force
    Remove-Item (Join-Path $publish "Assets\StoreListing300.png") -ErrorAction SilentlyContinue
    Get-ChildItem $publish -Filter *.pdb | Remove-Item

    $manifest = $template.Replace("__IDENTITY_NAME__", $IdentityName).
        Replace("__PUBLISHER__", [Security.SecurityElement]::Escape($Publisher)).
        Replace("__PUBLISHER_DISPLAY_NAME__", [Security.SecurityElement]::Escape($PublisherDisplayName)).
        Replace("__VERSION__", $Version).
        Replace("__ARCH__", $arch)
    [IO.File]::WriteAllText((Join-Path $publish "AppxManifest.xml"), $manifest, (New-Object Text.UTF8Encoding $false))

    & $makeappx.FullName pack /d $publish /p (Join-Path $msixDir "BarBuddy_${Version}_$arch.msix") /o
    if ($LASTEXITCODE -ne 0) { throw "makeappx pack başarısız ($arch)" }
}

$bundle = Join-Path $dist "BarBuddy_$Version.msixbundle"
& $makeappx.FullName bundle /d $msixDir /p $bundle /bv $Version /o
if ($LASTEXITCODE -ne 0) { throw "makeappx bundle başarısız" }

# Test için: zip'i aç, BarBuddy.exe'yi çalıştır (kurulum yok). ARM64:
# Apple Silicon Mac'te sanal makinedeki Windows 11 ARM ve ARM dizüstüler.
foreach ($arch in @("x64", "arm64")) {
    $portable = Join-Path $dist "publish-$arch"
    Remove-Item (Join-Path $portable "AppxManifest.xml") -ErrorAction SilentlyContinue
    Compress-Archive -Path "$portable\*" -DestinationPath (Join-Path $dist "BarBuddy-portable-$arch.zip") -Force
}

Write-Host "Hazır:"
Write-Host "  Store paketi : $bundle"
Write-Host "  Test (zip)   : $(Join-Path $dist 'BarBuddy-portable-*.zip')"
