using System.IO;
using System.Text.Json;
using MKAN.Models;

namespace MKAN.Services;

public static class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MKAN");

    private static string UserSettingsPath => Path.Combine(AppDataDir, "settings.json");

    private static string BundledConfigPath =>
        Path.Combine(AppContext.BaseDirectory, "mkan.config.json");

    public static MkanSettings Load()
    {
        MkanSettings settings = new();

        if (File.Exists(BundledConfigPath))
        {
            TryMergeFromFile(BundledConfigPath, settings);
        }

        if (File.Exists(UserSettingsPath))
        {
            TryMergeFromFile(UserSettingsPath, settings);
        }

        if (settings.CatalogUrl.Contains("HebeleHubele909/MKAN", StringComparison.OrdinalIgnoreCase))
        {
            settings.CatalogUrl = "https://raw.githubusercontent.com/mbc909/MKAN/main/catalog.json";
            Save(settings);
        }

        return settings;
    }

    public static void Save(MkanSettings settings)
    {
        Directory.CreateDirectory(AppDataDir);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(UserSettingsPath, json);
    }

    private static void TryMergeFromFile(string path, MkanSettings target)
    {
        try
        {
            string json = File.ReadAllText(path).TrimStart('\uFEFF');
            MkanSettings? loaded = JsonSerializer.Deserialize<MkanSettings>(json, JsonOptions);
            if (loaded is null) return;

            if (!string.IsNullOrWhiteSpace(loaded.CatalogUrl))
                target.CatalogUrl = loaded.CatalogUrl.Trim();
            if (!string.IsNullOrWhiteSpace(loaded.KspPath))
                target.KspPath = loaded.KspPath.Trim();

            target.CheckUpdatesOnStartup = loaded.CheckUpdatesOnStartup;
        }
        catch
        {
            // Ignore malformed config and fall back to defaults.
        }
    }
}
