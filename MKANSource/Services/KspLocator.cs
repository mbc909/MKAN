using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MKAN.Services;

public static class KspLocator
{
    public static bool IsValidKspDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        return Directory.Exists(Path.Combine(path, "GameData", "Squad")) ||
               File.Exists(Path.Combine(path, "KSP_x64.exe"));
    }

    public static string? AutoDetectKspPath(string? preferredPath = null)
    {
        if (IsValidKspDirectory(preferredPath))
            return preferredPath;

        List<string> candidates = new()
        {
            AppContext.BaseDirectory.TrimEnd('\\', '/'),
            Environment.CurrentDirectory.TrimEnd('\\', '/'),
            @"C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program",
            @"C:\Program Files\Steam\steamapps\common\Kerbal Space Program",
            @"D:\SteamLibrary\steamapps\common\Kerbal Space Program",
            @"E:\SteamLibrary\steamapps\common\Kerbal Space Program",
            @"C:\GOG Games\Kerbal Space Program"
        };

        string? steamPath = GetSteamInstallPath();
        if (!string.IsNullOrWhiteSpace(steamPath))
        {
            candidates.Add(Path.Combine(steamPath, "steamapps", "common", "Kerbal Space Program"));

            string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdfPath))
            {
                foreach (string libPath in ParseSteamLibraryFolders(vdfPath))
                {
                    candidates.Add(Path.Combine(libPath, "steamapps", "common", "Kerbal Space Program"));
                }
            }
        }

        foreach (string candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (IsValidKspDirectory(candidate))
                return candidate;
        }

        return null;
    }

    public static string? FindCkanExecutable(string? kspPath)
    {
        List<string> candidates = new();
        if (!string.IsNullOrWhiteSpace(kspPath))
        {
            candidates.Add(Path.Combine(kspPath, "ckan.exe"));
            candidates.Add(Path.Combine(kspPath, "CKAN", "ckan.exe"));
        }

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        candidates.Add(Path.Combine(userProfile, "Downloads", "ckan.exe"));
        candidates.Add(Path.Combine(userProfile, "Desktop", "ckan.exe"));
        candidates.Add(@"C:\CKAN\ckan.exe");

        foreach (string c in candidates)
        {
            if (File.Exists(c))
                return c;
        }

        return null;
    }

    public static string ReadKspVersion(string kspPath)
    {
        try
        {
            string readmePath = Path.Combine(kspPath, "readme.txt");
            if (File.Exists(readmePath))
            {
                foreach (string line in File.ReadLines(readmePath).Take(25))
                {
                    Match match = Regex.Match(line, @"Version\s+(\d+\.\d+\.\d+)", RegexOptions.IgnoreCase);
                    if (match.Success)
                        return match.Groups[1].Value;
                }
            }

            string buildIdPath = Path.Combine(kspPath, "buildID64.txt");
            if (File.Exists(buildIdPath))
            {
                string firstLine = File.ReadLines(buildIdPath).FirstOrDefault() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(firstLine))
                    return firstLine.Trim();
            }
        }
        catch
        {
            // Ignore read errors.
        }

        return "1.12.5";
    }

    private static string? GetSteamInstallPath()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            object? val = key?.GetValue("SteamPath");
            if (val is string s && Directory.Exists(s))
                return s.Replace('/', '\\');
        }
        catch
        {
            // Ignore registry access failures.
        }

        return null;
    }

    private static IEnumerable<string> ParseSteamLibraryFolders(string vdfPath)
    {
        List<string> results = new();
        try
        {
            string text = File.ReadAllText(vdfPath);
            foreach (Match match in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            {
                string raw = match.Groups[1].Value.Replace("\\\\", "\\");
                if (Directory.Exists(raw))
                    results.Add(raw);
            }
        }
        catch
        {
            // Ignore malformed libraryfolders.vdf.
        }

        return results;
    }
}
