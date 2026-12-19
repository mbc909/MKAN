using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using MKAN.Models;

namespace MKAN.Services;

public sealed class InstallProgress
{
    public string Message { get; init; } = string.Empty;
    public double Percentage { get; init; }
}

public sealed class ModInstallerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;

    public ModInstallerService(HttpClient http)
    {
        _http = http;
    }

    public static string GetManifestPath(string kspPath) =>
        Path.Combine(kspPath, "MKAN", "installed.json");

    public static InstalledManifest LoadManifest(string kspPath)
    {
        string path = GetManifestPath(kspPath);
        if (!File.Exists(path))
            return new InstalledManifest();

        try
        {
            string json = File.ReadAllText(path).TrimStart('\uFEFF');
            return JsonSerializer.Deserialize<InstalledManifest>(json, JsonOptions) ?? new InstalledManifest();
        }
        catch
        {
            return new InstalledManifest();
        }
    }

    public static void SaveManifest(string kspPath, InstalledManifest manifest)
    {
        string path = GetManifestPath(kspPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOptions));
    }

    public async Task InstallOrUpdateAsync(
        ModPackage mod,
        string catalogBaseLocation,
        string kspPath,
        IProgress<InstallProgress> progress,
        CancellationToken ct = default)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "MKAN", "downloads");
        Directory.CreateDirectory(tempDir);
        string zipPath = Path.Combine(tempDir, $"{SanitizeFileName(mod.Id)}-{SanitizeFileName(mod.Version)}.zip");

        try
        {
            progress.Report(new InstallProgress { Message = $"{mod.Name} indiriliyor...", Percentage = 5 });
            await AcquirePackageZipAsync(mod.DownloadUrl, catalogBaseLocation, zipPath, mod.SizeBytes, progress, ct);

            if (!string.IsNullOrWhiteSpace(mod.Sha256))
            {
                progress.Report(new InstallProgress { Message = $"{mod.Name} doğrulanıyor (SHA256)...", Percentage = 72 });
                string actualHash = await ComputeSha256Async(zipPath, ct);
                if (!string.Equals(actualHash, mod.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"{mod.Name} SHA256 doğrulaması başarısız! Beklenen: {mod.Sha256}, Bulunan: {actualHash}");
                }
            }

            InstalledManifest manifest = LoadManifest(kspPath);
            HashSet<string> preserveSet = new(
                mod.PreserveIfExists.Select(NormalizeRelPath),
                StringComparer.OrdinalIgnoreCase);

            if (manifest.Mods.TryGetValue(mod.Id, out InstalledModRecord? existing))
            {
                progress.Report(new InstallProgress { Message = $"{mod.Name} eski sürüm temizleniyor...", Percentage = 78 });
                DeleteTrackedFiles(kspPath, existing.Files, preserveSet);
            }

            progress.Report(new InstallProgress { Message = $"{mod.Name} GameData'ya kuruluyor...", Percentage = 85 });
            List<string> installedFiles = ExtractPackageSafely(zipPath, kspPath, preserveSet, ct);

            manifest.Mods[mod.Id] = new InstalledModRecord
            {
                Id = mod.Id,
                Name = mod.Name,
                Version = mod.Version,
                Sha256 = mod.Sha256,
                InstalledAtUtc = DateTime.UtcNow,
                Files = installedFiles
            };

            SaveManifest(kspPath, manifest);
            progress.Report(new InstallProgress { Message = $"{mod.Name} v{mod.Version} kuruldu.", Percentage = 100 });
        }
        finally
        {
            try
            {
                if (File.Exists(zipPath))
                    File.Delete(zipPath);
            }
            catch
            {
                // Ignore temp cleanup failure.
            }
        }
    }

    public void Uninstall(ModPackage mod, string kspPath)
    {
        InstalledManifest manifest = LoadManifest(kspPath);

        if (manifest.Mods.TryGetValue(mod.Id, out InstalledModRecord? record))
        {
            DeleteTrackedFiles(kspPath, record.Files, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            manifest.Mods.Remove(mod.Id);
            SaveManifest(kspPath, manifest);
            return;
        }

        // Fallback when removing an externally installed version of a managed mod folder.
        foreach (string folder in mod.TargetFolders)
        {
            string full = ResolveSafeRelativePath(kspPath, folder);
            if (Directory.Exists(full))
            {
                Directory.Delete(full, recursive: true);
            }
        }
    }

    private async Task AcquirePackageZipAsync(
        string downloadUrl,
        string baseLocation,
        string destZipPath,
        long expectedSizeBytes,
        IProgress<InstallProgress> progress,
        CancellationToken ct)
    {
        string resolved = ResolveDownloadSource(downloadUrl, baseLocation);

        if (Uri.TryCreate(resolved, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            using HttpRequestMessage req = new(HttpMethod.Get, uri);
            req.Headers.UserAgent.ParseAdd("MKAN/1.0");

            using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long total = resp.Content.Headers.ContentLength ?? expectedSizeBytes;
            await using Stream src = await resp.Content.ReadAsStreamAsync(ct);
            await using FileStream dst = File.Create(destZipPath);

            byte[] buffer = new byte[81920];
            long readTotal = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                readTotal += read;
                if (total > 0)
                {
                    double pct = 5.0 + (65.0 * readTotal / total);
                    progress.Report(new InstallProgress
                    {
                        Message = $"İndiriliyor: {FormatBytes(readTotal)} / {FormatBytes(total)}",
                        Percentage = Math.Min(70.0, pct)
                    });
                }
            }

            return;
        }

        string localFile = resolved;
        if (Uri.TryCreate(resolved, UriKind.Absolute, out Uri? fileUri) && fileUri.IsFile)
            localFile = fileUri.LocalPath;

        if (!File.Exists(localFile))
            throw new FileNotFoundException("Mod paketi bulunamadı: " + localFile);

        await using FileStream inStream = File.OpenRead(localFile);
        await using FileStream outStream = File.Create(destZipPath);
        await inStream.CopyToAsync(outStream, ct);
        progress.Report(new InstallProgress { Message = "Yerel paket kopyalandı.", Percentage = 70 });
    }

    private static string ResolveDownloadSource(string downloadUrl, string baseLocation)
    {
        if (Uri.TryCreate(downloadUrl, UriKind.Absolute, out _))
            return downloadUrl;

        if (Uri.TryCreate(baseLocation, UriKind.Absolute, out Uri? baseUri) &&
            (baseUri.Scheme == Uri.UriSchemeHttp || baseUri.Scheme == Uri.UriSchemeHttps))
        {
            return new Uri(baseUri, downloadUrl).ToString();
        }

        return Path.GetFullPath(Path.Combine(baseLocation, downloadUrl));
    }

    private static List<string> ExtractPackageSafely(
        string zipPath,
        string kspPath,
        HashSet<string> preserveSet,
        CancellationToken ct)
    {
        List<string> installedFiles = new();
        using ZipArchive archive = ZipFile.OpenRead(zipPath);

        bool startsWithGameData = archive.Entries.Any(e =>
            !string.IsNullOrEmpty(e.FullName) &&
            (e.FullName.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase) ||
             e.FullName.StartsWith("GameData\\", StringComparison.OrdinalIgnoreCase)));

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();

            if (string.IsNullOrEmpty(entry.Name))
                continue; // Directory entry.

            string normalizedEntry = NormalizeRelPath(entry.FullName);
            string relativeToKsp = startsWithGameData
                ? normalizedEntry
                : "GameData/" + normalizedEntry;

            string destPath = ResolveSafeRelativePath(kspPath, relativeToKsp);

            if (preserveSet.Contains(relativeToKsp) && File.Exists(destPath))
            {
                installedFiles.Add(relativeToKsp);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            entry.ExtractToFile(destPath, overwrite: true);
            installedFiles.Add(relativeToKsp);
        }

        return installedFiles;
    }

    private static void DeleteTrackedFiles(string kspPath, IEnumerable<string> relativeFiles, HashSet<string> preserveSet)
    {
        HashSet<string> candidateDirs = new(StringComparer.OrdinalIgnoreCase);
        string gameDataRoot = Path.GetFullPath(Path.Combine(kspPath, "GameData"));

        foreach (string rel in relativeFiles)
        {
            string norm = NormalizeRelPath(rel);
            if (preserveSet.Contains(norm))
                continue;

            string full = ResolveSafeRelativePath(kspPath, norm);
            if (File.Exists(full))
            {
                File.Delete(full);
            }

            string? dir = Path.GetDirectoryName(full);
            while (!string.IsNullOrEmpty(dir) &&
                   dir.Length > gameDataRoot.Length &&
                   dir.StartsWith(gameDataRoot, StringComparison.OrdinalIgnoreCase))
            {
                candidateDirs.Add(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }

        foreach (string dir in candidateDirs.OrderByDescending(d => d.Length))
        {
            try
            {
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir);
                }
            }
            catch
            {
                // Ignore non-empty or locked folders.
            }
        }
    }

    private static string ResolveSafeRelativePath(string root, string relativePath)
    {
        string fullRoot = Path.GetFullPath(root);
        string combined = Path.GetFullPath(Path.Combine(fullRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

        if (!combined.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Güvenlik hatası: Arşiv içinde geçersiz yol: " + relativePath);

        return combined;
    }

    private static string NormalizeRelPath(string path) =>
        path.Replace('\\', '/').TrimStart('/');

    private static string SanitizeFileName(string raw)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            raw = raw.Replace(c, '_');
        return raw;
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct)
    {
        await using FileStream stream = File.OpenRead(filePath);
        byte[] hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024.0;
            idx++;
        }
        return $"{val:0.##} {units[idx]}";
    }
}
