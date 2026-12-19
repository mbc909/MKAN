using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using MKAN.Models;

namespace MKAN.Services;

public sealed class CatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;

    public CatalogService(HttpClient http)
    {
        _http = http;
    }

    public async Task<(CatalogRoot Catalog, string BaseLocation)> FetchCatalogAsync(string catalogUrlOrPath, CancellationToken ct = default)
    {
        string trimmed = catalogUrlOrPath.Trim();

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            using HttpRequestMessage req = new(HttpMethod.Get, uri);
            req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            req.Headers.UserAgent.ParseAdd("MKAN/1.0");

            using HttpResponseMessage resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            string json = (await resp.Content.ReadAsStringAsync(ct)).TrimStart('\uFEFF');

            CatalogRoot catalog = JsonSerializer.Deserialize<CatalogRoot>(json, JsonOptions)
                ?? throw new InvalidDataException("Katalog JSON ayrıştırılamadı.");

            string baseUrl = trimmed[..(trimmed.LastIndexOf('/') + 1)];
            return (catalog, baseUrl);
        }

        string localPath = trimmed;
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? fileUri) && fileUri.IsFile)
            localPath = fileUri.LocalPath;

        if (!File.Exists(localPath))
            throw new FileNotFoundException("Katalog dosyası bulunamadı: " + localPath);

        string localJson = (await File.ReadAllTextAsync(localPath, ct)).TrimStart('\uFEFF');
        CatalogRoot localCatalog = JsonSerializer.Deserialize<CatalogRoot>(localJson, JsonOptions)
            ?? throw new InvalidDataException("Yerel katalog JSON ayrıştırılamadı.");

        string baseDir = Path.GetDirectoryName(localPath) ?? string.Empty;
        return (localCatalog, baseDir);
    }

    public static int CompareVersions(string? left, string? right)
    {
        Version vLeft = ParseLooseVersion(left);
        Version vRight = ParseLooseVersion(right);
        return vLeft.CompareTo(vRight);
    }

    private static Version ParseLooseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new Version(0, 0, 0, 0);

        string cleaned = raw.Trim().TrimStart('v', 'V');
        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx >= 0)
            cleaned = cleaned[..dashIdx];

        string[] parts = cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries);
        int major = parts.Length > 0 && int.TryParse(parts[0], out int m0) ? m0 : 0;
        int minor = parts.Length > 1 && int.TryParse(parts[1], out int m1) ? m1 : 0;
        int build = parts.Length > 2 && int.TryParse(parts[2], out int m2) ? m2 : 0;
        int rev = parts.Length > 3 && int.TryParse(parts[3], out int m3) ? m3 : 0;
        return new Version(major, minor, build, rev);
    }
}
