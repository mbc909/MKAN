param(
    [string]$KspRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path,
    [string]$OutputDir = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot "..")).Path "MKANRelease"),
    [string]$GitHubOwner = "mbc909",
    [string]$GitHubRepo = "MKAN",
    [string]$ReleaseTag = "v1.0.0",
    [string]$KozmosVersion = "1.0.0",
    [string]$RamOptimizerVersion = "1.0.0",
    [string]$LmpVersion = "1.0.0",
    [string]$AppVersion = "1.0.0",
    [switch]$LocalTest
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$packagesDir = Join-Path $OutputDir "packages"
New-Item -ItemType Directory -Force -Path $packagesDir | Out-Null

function New-CleanModZip {
    param(
        [string]$ModFolderName,
        [string]$ZipFileName,
        [string[]]$ExcludeExtensions = @(".pdb", ".tmp", ".log", ".bak"),
        [string[]]$ExcludeFileNames = @("settings_bkp.xml")
    )

    $sourceFolder = Join-Path $KspRoot ("GameData\" + $ModFolderName)
    if (-not (Test-Path $sourceFolder)) {
        throw "Mod klasörü bulunamadı: $sourceFolder"
    }

    $zipPath = Join-Path $packagesDir $ZipFileName
    if (Test-Path $zipPath) {
        Remove-Item $zipPath -Force
    }

    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = Get-ChildItem -Path $sourceFolder -Recurse -File
        foreach ($f in $files) {
            if ($ExcludeExtensions -contains $f.Extension.ToLowerInvariant()) { continue }
            if ($ExcludeFileNames -contains $f.Name.ToLowerInvariant()) { continue }

            $relInsideMod = $f.FullName.Substring($sourceFolder.Length).TrimStart('\', '/')
            $entryName = ("GameData/$ModFolderName/" + $relInsideMod).Replace('\', '/')
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
    finally {
        $zip.Dispose()
    }

    $hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item $zipPath).Length

    return @{
        FileName = $ZipFileName
        FullPath = $zipPath
        Sha256   = $hash
        Size     = $size
    }
}

function Resolve-PackageUrl {
    param([string]$FileName)
    if ($LocalTest) {
        return "packages/$FileName"
    }
    return "https://github.com/$GitHubOwner/$GitHubRepo/releases/download/$ReleaseTag/$FileName"
}

Write-Host "MKAN paketleri oluşturuluyor..." -ForegroundColor Cyan

$kozmosZip = New-CleanModZip -ModFolderName "Kozmos" -ZipFileName "kozmos-$KozmosVersion.zip"
$ramZip    = New-CleanModZip -ModFolderName "KozmosRamOptimizer" -ZipFileName "kozmos-ram-optimizer-$RamOptimizerVersion.zip"
$lmpZip    = New-CleanModZip -ModFolderName "LunaMultiplayer" -ZipFileName "luna-multiplayer-kozmos-$LmpVersion.zip"

$appDownloadUrl = if ($LocalTest) {
    $null
} else {
    "https://github.com/$GitHubOwner/$GitHubRepo/releases/download/$ReleaseTag/MKAN.exe"
}

$catalog = [ordered]@{
    catalogVersion = 1
    name = "MKAN — Kozmos Mod Deposu"
    updatedAt = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    appVersion = $AppVersion
    appDownloadUrl = $appDownloadUrl
    appReleaseNotes = "İlk MKAN sürümü."
    mods = @(
        [ordered]@{
            id = "kozmos"
            name = "Kozmos Gezegen Paketi"
            author = "Ezkin"
            category = "Gezegen Paketi"
            version = $KozmosVersion
            kspVersion = "1.12.5"
            summary = "Muratta, Murados, Murcuk, Volkan ve Tod gökcisimlerini ekleyen Kopernicus gezegen paketi."
            description = "Kopernicus tabanlı özel gökcisimi paketi: volkanik Muratta, uyduları Murados ve 90 derece kutup yörüngeli Murcuk, lav okyanuslu Volkan (LavaHazardPlugin) ve Molniya yörüngeli Tod."
            changelog = "v${KozmosVersion}: MKAN paketi oluşturuldu."
            downloadUrl = (Resolve-PackageUrl $kozmosZip.FileName)
            sha256 = $kozmosZip.Sha256
            sizeBytes = $kozmosZip.Size
            targetFolders = @("GameData/Kozmos")
            preserveIfExists = @()
            isDefaultPack = $true
            requiredCkanMods = @(
                [ordered]@{
                    ckanId = "Kopernicus"
                    displayName = "Kopernicus"
                    folderHints = @("Kopernicus")
                    fileHints = @()
                    note = "Gezegenlerin yüklenmesi için zorunlu."
                },
                [ordered]@{
                    ckanId = "KopernicusExpansionContinueder"
                    displayName = "Kopernicus Expansion Continued-er"
                    folderHints = @("KopernicusExpansion")
                    fileHints = @()
                    note = "Volkan lav efektleri (KEX-EmissiveFX) için gerekli."
                },
                [ordered]@{
                    ckanId = "ModuleManager"
                    displayName = "Module Manager"
                    folderHints = @()
                    fileHints = @("ModuleManager*.dll")
                    note = "Yapılandırma yamaları için zorunlu."
                }
            )
            recommendedCkanMods = @()
            conflictsWithCkan = @()
        },
        [ordered]@{
            id = "kozmos-ram-optimizer"
            name = "Kozmos RAM Optimizer"
            author = "Ezkin"
            category = "Optimizasyon"
            version = $RamOptimizerVersion
            kspVersion = "1.12.5"
            summary = "KSP için uyarlanabilir RAM, doku, mesh ve IVA bellek optimizasyon modu."
            description = "ConfigStringPool yaması, DDS doku budama, sahne bellek temizliği ve isteğe bağlı IVA yükleme servisleriyle yoğun modlu KSP kurulumlarında RAM kullanımını düşürür."
            changelog = "v${RamOptimizerVersion}: MKAN paketi oluşturuldu."
            downloadUrl = (Resolve-PackageUrl $ramZip.FileName)
            sha256 = $ramZip.Sha256
            sizeBytes = $ramZip.Size
            targetFolders = @("GameData/KozmosRamOptimizer")
            preserveIfExists = @("GameData/KozmosRamOptimizer/PluginData/settings.cfg")
            isDefaultPack = $true
            requiredCkanMods = @(
                [ordered]@{
                    ckanId = "Harmony2"
                    displayName = "Harmony 2"
                    folderHints = @("000_Harmony")
                    fileHints = @("000_Harmony/0Harmony.dll")
                    note = "Çalışma zamanı yamaları için zorunlu."
                }
            )
            recommendedCkanMods = @()
            conflictsWithCkan = @()
        },
        [ordered]@{
            id = "luna-multiplayer-kozmos"
            name = "LunaMultiplayer (Kozmos Özel)"
            author = "Ezkin (LMP Fork)"
            category = "Multiplayer"
            version = $LmpVersion
            kspVersion = "1.12.5"
            summary = "Ajans (Agency) sistemi ve senkron iyileştirmeleri eklenmiş özel LunaMultiplayer istemcisi."
            description = "Çok oyunculu sunucu uyumu için güncellenmiş özel LunaMultiplayer sürümü. Resmi LMP'den farklı olarak Agency senkronizasyonu ve uyumluluk iyileştirmeleri içerir."
            changelog = "v${LmpVersion}: MKAN paketi oluşturuldu."
            downloadUrl = (Resolve-PackageUrl $lmpZip.FileName)
            sha256 = $lmpZip.Sha256
            sizeBytes = $lmpZip.Size
            targetFolders = @("GameData/LunaMultiplayer")
            preserveIfExists = @(
                "GameData/LunaMultiplayer/Data/settings.xml",
                "GameData/LunaMultiplayer/Data/LMPModControl.xml"
            )
            isDefaultPack = $true
            requiredCkanMods = @(
                [ordered]@{
                    ckanId = "Harmony2"
                    displayName = "Harmony 2"
                    folderHints = @("000_Harmony")
                    fileHints = @("000_Harmony/0Harmony.dll")
                    note = "LMP istemci Harmony yamaları için zorunlu."
                }
            )
            recommendedCkanMods = @(
                [ordered]@{
                    ckanId = "LunaCompat"
                    displayName = "LunaCompat"
                    folderHints = @("LunaCompat")
                    fileHints = @("LunaCompat/LunaCompat.dll")
                    note = "SCANsat, TUFX, SpaceDust vb. modların multiplayer uyumu için CKAN'dan kurulabilir."
                }
            )
            conflictsWithCkan = @("LunaMultiplayer")
        }
    )
}

$utf8NoBom = New-Object System.Text.UTF8Encoding $false

$catalogPath = Join-Path $OutputDir "catalog.json"
[System.IO.File]::WriteAllText($catalogPath, ($catalog | ConvertTo-Json -Depth 10), $utf8NoBom)

$configPath = Join-Path $OutputDir "mkan.config.json"
$mkanConfig = [ordered]@{
    catalogUrl = if ($LocalTest) { $catalogPath } else { "https://raw.githubusercontent.com/$GitHubOwner/$GitHubRepo/main/catalog.json" }
    checkUpdatesOnStartup = $true
}
[System.IO.File]::WriteAllText($configPath, ($mkanConfig | ConvertTo-Json -Depth 4), $utf8NoBom)

Write-Host "Hazır!" -ForegroundColor Green
Write-Host "  Katalog: $catalogPath"
Write-Host "  Paketler: $packagesDir"
Write-Host "  Kozmos: $($kozmosZip.Size) bayt | sha256=$($kozmosZip.Sha256)"
Write-Host "  RamOptimizer: $($ramZip.Size) bayt | sha256=$($ramZip.Sha256)"
Write-Host "  LunaMultiplayer: $($lmpZip.Size) bayt | sha256=$($lmpZip.Sha256)"
