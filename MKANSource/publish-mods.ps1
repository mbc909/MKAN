param(
    [string]$KspRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path,
    [string]$OutputDir = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot "..")).Path "MKANRelease"),
    [string]$GitHubOwner = "mbc909",
    [string]$GitHubRepo = "MKAN",
    [string]$ReleaseTag = "",
    [string]$KozmosVersion = "",
    [string]$RamOptimizerVersion = "",
    [string]$LmpVersion = "",
    [string]$KozmosChangelog = "",
    [string]$RamChangelog = "",
    [string]$LmpChangelog = "",
    [string]$AppVersion = "1.0.0",
    [switch]$ForceRepackageAll,
    [switch]$LocalTest,
    [switch]$Publish
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$packagesDir = Join-Path $OutputDir "packages"
New-Item -ItemType Directory -Force -Path $packagesDir | Out-Null

$catalogPath = Join-Path $OutputDir "catalog.json"
$statePath = Join-Path $OutputDir "packager-state.json"
$utf8NoBom = New-Object System.Text.UTF8Encoding $false

$existingCatalog = $null
if (Test-Path $catalogPath) {
    $existingCatalog = ([System.IO.File]::ReadAllText($catalogPath).TrimStart([char]0xFEFF)) | ConvertFrom-Json
}

$existingState = @{}
if (Test-Path $statePath) {
    $parsedState = ([System.IO.File]::ReadAllText($statePath).TrimStart([char]0xFEFF)) | ConvertFrom-Json
    foreach ($p in $parsedState.PSObject.Properties) {
        $existingState[$p.Name] = $p.Value
    }
}

function Get-ExistingModEntry {
    param([string]$ModId)
    if ($null -eq $existingCatalog -or $null -eq $existingCatalog.mods) { return $null }
    return $existingCatalog.mods | Where-Object { $_.id -eq $ModId } | Select-Object -First 1
}

function Step-PatchVersion {
    param([string]$CurrentVersion)
    if ([string]::IsNullOrWhiteSpace($CurrentVersion)) { return "1.0.0" }
    $parts = $CurrentVersion.Split('.')
    if ($parts.Count -ge 3 -and [int]::TryParse($parts[2], [ref]$null)) {
        $parts[2] = ([int]$parts[2] + 1).ToString()
        return ($parts -join '.')
    }
    return $CurrentVersion + ".1"
}

function Get-ModFolderFingerprint {
    param(
        [string]$ModFolderName,
        [string[]]$ExcludeExtensions = @(".pdb", ".tmp", ".log", ".bak"),
        [string[]]$ExcludeFileNames = @("settings_bkp.xml", "settings.xml", "settings.cfg", "lmpmodcontrol.xml")
    )

    $sourceFolder = Join-Path $KspRoot ("GameData\" + $ModFolderName)
    if (-not (Test-Path $sourceFolder)) {
        throw "Mod klasörü bulunamadı: $sourceFolder"
    }

    $lines = New-Object System.Collections.Generic.List[string]
    $files = Get-ChildItem -Path $sourceFolder -Recurse -File | Sort-Object FullName
    foreach ($f in $files) {
        if ($ExcludeExtensions -contains $f.Extension.ToLowerInvariant()) { continue }
        if ($ExcludeFileNames -contains $f.Name.ToLowerInvariant()) { continue }
        $rel = $f.FullName.Substring($sourceFolder.Length).TrimStart('\', '/').Replace('\', '/')
        $sha = (Get-FileHash -Path $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $lines.Add("$rel|$($f.Length)|$sha")
    }

    $joined = [string]::Join("`n", $lines)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($joined)
    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hashBytes = $sha256.ComputeHash($bytes)
        return ([BitConverter]::ToString($hashBytes)).Replace("-", "").ToLowerInvariant()
    }
    finally {
        $sha256.Dispose()
    }
}

function New-CleanModZip {
    param(
        [string]$ModFolderName,
        [string]$ZipFileName,
        [string[]]$ExcludeExtensions = @(".pdb", ".tmp", ".log", ".bak"),
        [string[]]$ExcludeFileNames = @("settings_bkp.xml")
    )

    $sourceFolder = Join-Path $KspRoot ("GameData\" + $ModFolderName)
    $zipPath = Join-Path $packagesDir $ZipFileName
    if (Test-Path $zipPath) {
        Remove-Item $zipPath -Force
    }

    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = Get-ChildItem -Path $sourceFolder -Recurse -File | Sort-Object FullName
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

$modSpecs = @(
    @{
        Id = "kozmos"
        Folder = "Kozmos"
        ZipPrefix = "kozmos"
        ExplicitVersion = $KozmosVersion
        ExplicitChangelog = $KozmosChangelog
    },
    @{
        Id = "kozmos-ram-optimizer"
        Folder = "KozmosRamOptimizer"
        ZipPrefix = "kozmos-ram-optimizer"
        ExplicitVersion = $RamOptimizerVersion
        ExplicitChangelog = $RamChangelog
    },
    @{
        Id = "luna-multiplayer-kozmos"
        Folder = "LunaMultiplayer"
        ZipPrefix = "luna-multiplayer-kozmos"
        ExplicitVersion = $LmpVersion
        ExplicitChangelog = $LmpChangelog
    }
)

$resolvedMods = @{}
$newState = [ordered]@{}
$builtReleaseAssets = New-Object System.Collections.Generic.List[string]
$anyChanged = $false

Write-Host "Mod klasörleri taranıyor..." -ForegroundColor Cyan

foreach ($spec in $modSpecs) {
    $id = $spec.Id
    $prevMod = Get-ExistingModEntry $id
    $fingerprint = Get-ModFolderFingerprint -ModFolderName $spec.Folder
    $newState[$id] = $fingerprint

    $prevFingerprint = if ($existingState.ContainsKey($id)) { $existingState[$id] } else { "" }
    $hasExplicitVersion = -not [string]::IsNullOrWhiteSpace($spec.ExplicitVersion)
    $explicitSameAsPrev = $hasExplicitVersion -and ($null -ne $prevMod) -and ($spec.ExplicitVersion -eq $prevMod.version)
    $versionChanged = $hasExplicitVersion -and ($null -eq $prevMod -or $spec.ExplicitVersion -ne $prevMod.version)
    $contentChanged = (-not $explicitSameAsPrev) -and (($null -eq $prevMod) -or ($prevFingerprint -ne $fingerprint))

    $needsRepackage = $ForceRepackageAll -or $versionChanged -or $contentChanged -or $LocalTest

    if ($hasExplicitVersion) {
        $targetVersion = $spec.ExplicitVersion
    } elseif ($null -ne $prevMod -and -not $contentChanged) {
        $targetVersion = $prevMod.version
    } elseif ($null -ne $prevMod -and $contentChanged) {
        $targetVersion = Step-PatchVersion $prevMod.version
    } else {
        $targetVersion = "1.0.0"
    }

    if ($needsRepackage) {
        $anyChanged = $true
        $zipName = "$($spec.ZipPrefix)-$targetVersion.zip"
        $zipInfo = New-CleanModZip -ModFolderName $spec.Folder -ZipFileName $zipName
        $builtReleaseAssets.Add($zipInfo.FullPath)

        $tagForUrl = if (-not [string]::IsNullOrWhiteSpace($ReleaseTag)) {
            $ReleaseTag
        } else {
            "v$targetVersion"
        }

        $url = if ($LocalTest) {
            "packages/$zipName"
        } else {
            "https://github.com/$GitHubOwner/$GitHubRepo/releases/download/$tagForUrl/$zipName"
        }

        $changelogText = if (-not [string]::IsNullOrWhiteSpace($spec.ExplicitChangelog)) {
            $spec.ExplicitChangelog
        } elseif ($null -eq $prevMod) {
            "v${targetVersion}: MKAN paketi oluşturuldu."
        } else {
            "v${targetVersion}: Güncellenmiş mod dosyaları paketlendi."
        }

        $resolvedMods[$id] = @{
            Version     = $targetVersion
            DownloadUrl = $url
            Sha256      = $zipInfo.Sha256
            SizeBytes   = $zipInfo.Size
            Changelog   = $changelogText
            Tag         = $tagForUrl
            Repackaged  = $true
        }
        Write-Host "  [YENİ] $($spec.Folder) -> v$targetVersion ($($zipInfo.Size) bayt)" -ForegroundColor Yellow
    } else {
        $resolvedMods[$id] = @{
            Version     = $prevMod.version
            DownloadUrl = $prevMod.downloadUrl
            Sha256      = $prevMod.sha256
            SizeBytes   = $prevMod.sizeBytes
            Changelog   = $prevMod.changelog
            Tag         = ""
            Repackaged  = $false
        }
        Write-Host "  [AYNI] $($spec.Folder) -> v$($prevMod.version) (değişiklik yok)" -ForegroundColor DarkGray
    }
}

$effectiveReleaseTag = if (-not [string]::IsNullOrWhiteSpace($ReleaseTag)) {
    $ReleaseTag
} else {
    $firstChanged = $resolvedMods.Values | Where-Object { $_.Repackaged } | Select-Object -First 1
    if ($null -ne $firstChanged) { $firstChanged.Tag } else { "v1.0.0" }
}

$appDownloadUrl = if ($LocalTest) {
    $null
} elseif ($null -ne $existingCatalog -and -not [string]::IsNullOrWhiteSpace($existingCatalog.appDownloadUrl)) {
    $existingCatalog.appDownloadUrl
} else {
    "https://github.com/$GitHubOwner/$GitHubRepo/releases/download/v1.0.0/MKAN.exe"
}

$k = $resolvedMods["kozmos"]
$r = $resolvedMods["kozmos-ram-optimizer"]
$l = $resolvedMods["luna-multiplayer-kozmos"]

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
            version = $k.Version
            kspVersion = "1.12.5"
            summary = "Hocasun, Muratta, Volkan, Pala, Kedi Yusuf, Yosof, Maximus ve uydularını ekleyen Kopernicus gezegen paketi."
            description = "Kopernicus ve Kozmos.dll tabanlı özel gezegen paketi: Hocasun (3D yıldız + halka), Muratta (uyduları Murados ve Murcuk), Volkan (lav okyanuslu + LavaHazardPlugin) ve uydusu Tod, Pala, Kedi Yusuf ve ikizi Yosof, Dogsimusmarine ile Maximus."
            changelog = $k.Changelog
            downloadUrl = $k.DownloadUrl
            sha256 = $k.Sha256
            sizeBytes = $k.SizeBytes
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
            version = $r.Version
            kspVersion = "1.12.5"
            summary = "KSP için uyarlanabilir RAM, doku, mesh ve IVA bellek optimizasyon modu."
            description = "ConfigStringPool yaması, DDS doku budama, sahne bellek temizliği ve isteğe bağlı IVA yükleme servisleriyle yoğun modlu KSP kurulumlarında RAM kullanımını düşürür."
            changelog = $r.Changelog
            downloadUrl = $r.DownloadUrl
            sha256 = $r.Sha256
            sizeBytes = $r.SizeBytes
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
            version = $l.Version
            kspVersion = "1.12.5"
            summary = "Ajans (Agency) sistemi ve senkron iyileştirmeleri eklenmiş özel LunaMultiplayer istemcisi."
            description = "Çok oyunculu sunucu uyumu için güncellenmiş özel LunaMultiplayer sürümü. Resmi LMP'den farklı olarak Agency senkronizasyonu ve uyumluluk iyileştirmeleri içerir."
            changelog = $l.Changelog
            downloadUrl = $l.DownloadUrl
            sha256 = $l.Sha256
            sizeBytes = $l.SizeBytes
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

[System.IO.File]::WriteAllText($catalogPath, ($catalog | ConvertTo-Json -Depth 10), $utf8NoBom)
[System.IO.File]::WriteAllText($statePath, ($newState | ConvertTo-Json -Depth 4), $utf8NoBom)

$configPath = Join-Path $OutputDir "mkan.config.json"
$mkanConfig = [ordered]@{
    catalogUrl = if ($LocalTest) { $catalogPath } else { "https://raw.githubusercontent.com/$GitHubOwner/$GitHubRepo/main/catalog.json" }
    checkUpdatesOnStartup = $true
}
[System.IO.File]::WriteAllText($configPath, ($mkanConfig | ConvertTo-Json -Depth 4), $utf8NoBom)

Write-Host "Katalog güncellendi: $catalogPath" -ForegroundColor Green

if ($Publish) {
    if ($LocalTest) {
        throw "-Publish ve -LocalTest birlikte kullanılamaz."
    }
    if ($builtReleaseAssets.Count -eq 0) {
        Write-Host "Yayınlanacak yeni mod paketi yok." -ForegroundColor Gray
        exit 0
    }

    $gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
    if (-not $gh -and (Test-Path "C:\Program Files\GitHub CLI\gh.exe")) {
        $gh = "C:\Program Files\GitHub CLI\gh.exe"
    }
    if (-not $gh) {
        throw "GitHub CLI (gh.exe) bulunamadı."
    }

    $tempClone = Join-Path $env:TEMP ("mkan-publish-" + [guid]::NewGuid().ToString("N"))
    try {
        & $gh repo clone "$GitHubOwner/$GitHubRepo" $tempClone -- --depth 1
        if ($LASTEXITCODE -ne 0) { throw "Repo klonlanamadı." }

        Copy-Item $catalogPath (Join-Path $tempClone "catalog.json") -Force
        Copy-Item $PSScriptRoot\publish-mods.ps1 (Join-Path $tempClone "MKANSource\publish-mods.ps1") -Force

        git -C $tempClone add catalog.json MKANSource/publish-mods.ps1
        $status = git -C $tempClone status --porcelain
        if (-not [string]::IsNullOrWhiteSpace($status)) {
            git -C $tempClone commit -m "Update catalog for release $effectiveReleaseTag"
            git -C $tempClone push origin main
            if ($LASTEXITCODE -ne 0) { throw "git push başarısız." }
        }

        $prevEap = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        & $gh release view $effectiveReleaseTag --repo "$GitHubOwner/$GitHubRepo" 2>&1 | Out-Null
        $releaseExists = ($LASTEXITCODE -eq 0)
        $ErrorActionPreference = $prevEap

        $appExePath = Join-Path $OutputDir "MKAN.exe"
        $releaseAssets = New-Object System.Collections.Generic.List[string]
        foreach ($asset in $builtReleaseAssets) { $releaseAssets.Add($asset) }
        if (Test-Path $appExePath) { $releaseAssets.Add($appExePath) }

        if ($releaseExists) {
            & $gh release upload $effectiveReleaseTag @releaseAssets --repo "$GitHubOwner/$GitHubRepo" --clobber
        } else {
            & $gh release create $effectiveReleaseTag @releaseAssets --repo "$GitHubOwner/$GitHubRepo" --title "MKAN $effectiveReleaseTag" --notes "Otomatik paketlenen mod güncellemesi ($effectiveReleaseTag)."
        }
        if ($LASTEXITCODE -ne 0) { throw "GitHub Release yükleme başarısız." }

        Write-Host "GitHub yayını tamamlandı: https://github.com/$GitHubOwner/$GitHubRepo/releases/tag/$effectiveReleaseTag" -ForegroundColor Green
    }
    finally {
        if (Test-Path $tempClone) {
            Remove-Item $tempClone -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
