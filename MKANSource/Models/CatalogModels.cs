using System.Text.Json.Serialization;

namespace MKAN.Models;

public sealed class CatalogRoot
{
    [JsonPropertyName("catalogVersion")]
    public int CatalogVersion { get; set; } = 1;

    [JsonPropertyName("name")]
    public string Name { get; set; } = "MKAN Mod Deposu";

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonPropertyName("appVersion")]
    public string? AppVersion { get; set; }

    [JsonPropertyName("appDownloadUrl")]
    public string? AppDownloadUrl { get; set; }

    [JsonPropertyName("appReleaseNotes")]
    public string? AppReleaseNotes { get; set; }

    [JsonPropertyName("mods")]
    public List<ModPackage> Mods { get; set; } = new();
}

public sealed class ModPackage
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("author")]
    public string Author { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = "Genel";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.0";

    [JsonPropertyName("kspVersion")]
    public string KspVersion { get; set; } = "1.12.5";

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("changelog")]
    public string Changelog { get; set; } = string.Empty;

    [JsonPropertyName("downloadUrl")]
    public string DownloadUrl { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }

    [JsonPropertyName("targetFolders")]
    public List<string> TargetFolders { get; set; } = new();

    [JsonPropertyName("preserveIfExists")]
    public List<string> PreserveIfExists { get; set; } = new();

    [JsonPropertyName("requiredCkanMods")]
    public List<CkanDependency> RequiredCkanMods { get; set; } = new();

    [JsonPropertyName("recommendedCkanMods")]
    public List<CkanDependency> RecommendedCkanMods { get; set; } = new();

    [JsonPropertyName("conflictsWithCkan")]
    public List<string> ConflictsWithCkan { get; set; } = new();

    [JsonPropertyName("isDefaultPack")]
    public bool IsDefaultPack { get; set; } = true;
}

public sealed class CkanDependency
{
    [JsonPropertyName("ckanId")]
    public string CkanId { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("folderHints")]
    public List<string> FolderHints { get; set; } = new();

    [JsonPropertyName("fileHints")]
    public List<string> FileHints { get; set; } = new();

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;
}

public sealed class InstalledManifest
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("mods")]
    public Dictionary<string, InstalledModRecord> Mods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class InstalledModRecord
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("installedAtUtc")]
    public DateTime InstalledAtUtc { get; set; }

    [JsonPropertyName("files")]
    public List<string> Files { get; set; } = new();
}

public sealed class MkanSettings
{
    [JsonPropertyName("catalogUrl")]
    public string CatalogUrl { get; set; } = "https://raw.githubusercontent.com/mbc909/MKAN/main/catalog.json";

    [JsonPropertyName("kspPath")]
    public string KspPath { get; set; } = string.Empty;

    [JsonPropertyName("checkUpdatesOnStartup")]
    public bool CheckUpdatesOnStartup { get; set; } = true;
}

public enum ModInstallState
{
    NotInstalled,
    Installed,
    UpdateAvailable,
    ExternalInstalled
}

public enum PendingOperation
{
    None,
    Install,
    Update,
    Uninstall
}

public sealed class DependencyCheckResult
{
    public CkanDependency Dependency { get; init; } = new();
    public bool IsSatisfied { get; init; }
    public string Source { get; init; } = string.Empty;
}
