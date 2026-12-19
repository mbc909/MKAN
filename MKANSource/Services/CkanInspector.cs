using System.IO;
using System.Text.Json;
using MKAN.Models;

namespace MKAN.Services;

public sealed class CkanEnvironmentSnapshot
{
    public bool HasCkanDirectory { get; init; }
    public HashSet<string> InstalledCkanIds { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> GameDataFolders { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> GameDataRootFiles { get; init; } = new();
}

public static class CkanInspector
{
    public static CkanEnvironmentSnapshot Scan(string kspPath)
    {
        HashSet<string> ckanIds = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
        List<string> rootFiles = new();

        string ckanDir = Path.Combine(kspPath, "CKAN");
        bool hasCkan = Directory.Exists(ckanDir);

        if (hasCkan)
        {
            foreach (string file in Directory.EnumerateFiles(ckanDir, "installed-*.ckan"))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (doc.RootElement.TryGetProperty("depends", out JsonElement depends) &&
                        depends.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement dep in depends.EnumerateArray())
                        {
                            if (dep.TryGetProperty("name", out JsonElement nameEl))
                            {
                                string? name = nameEl.GetString();
                                if (!string.IsNullOrWhiteSpace(name))
                                    ckanIds.Add(name);
                            }
                        }
                    }
                }
                catch
                {
                    // Skip unreadable CKAN manifest.
                }
            }
        }

        string gameData = Path.Combine(kspPath, "GameData");
        if (Directory.Exists(gameData))
        {
            foreach (string dir in Directory.EnumerateDirectories(gameData))
            {
                folders.Add(Path.GetFileName(dir));
            }

            foreach (string file in Directory.EnumerateFiles(gameData))
            {
                rootFiles.Add(Path.GetFileName(file));
            }
        }

        return new CkanEnvironmentSnapshot
        {
            HasCkanDirectory = hasCkan,
            InstalledCkanIds = ckanIds,
            GameDataFolders = folders,
            GameDataRootFiles = rootFiles
        };
    }

    public static DependencyCheckResult CheckDependency(CkanDependency dep, CkanEnvironmentSnapshot env, string kspPath)
    {
        if (!string.IsNullOrWhiteSpace(dep.CkanId) && env.InstalledCkanIds.Contains(dep.CkanId))
        {
            return new DependencyCheckResult
            {
                Dependency = dep,
                IsSatisfied = true,
                Source = "CKAN"
            };
        }

        foreach (string folder in dep.FolderHints)
        {
            if (env.GameDataFolders.Contains(folder))
            {
                return new DependencyCheckResult
                {
                    Dependency = dep,
                    IsSatisfied = true,
                    Source = "GameData"
                };
            }
        }

        foreach (string pattern in dep.FileHints)
        {
            string gameData = Path.Combine(kspPath, "GameData");
            if (Directory.Exists(gameData))
            {
                try
                {
                    if (pattern.Contains('/') || pattern.Contains('\\'))
                    {
                        string normalized = pattern.Replace('/', Path.DirectorySeparatorChar);
                        if (File.Exists(Path.Combine(gameData, normalized)))
                        {
                            return new DependencyCheckResult
                            {
                                Dependency = dep,
                                IsSatisfied = true,
                                Source = "GameData"
                            };
                        }
                    }
                    else if (Directory.EnumerateFiles(gameData, pattern).Any())
                    {
                        return new DependencyCheckResult
                        {
                            Dependency = dep,
                            IsSatisfied = true,
                            Source = "GameData"
                        };
                    }
                }
                catch
                {
                    // Ignore bad glob patterns.
                }
            }
        }

        return new DependencyCheckResult
        {
            Dependency = dep,
            IsSatisfied = false,
            Source = "Eksik"
        };
    }
}
