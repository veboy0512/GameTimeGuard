using System.Text.Json;
using GameTimeGuard.Models;

namespace GameTimeGuard.Services.Discovery;

public static class EpicDiscovery
{
    public static IReadOnlyList<GameInfo> Discover()
    {
        var manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

        var result = DiscoverFromManifestFolder(manifests).ToList();
        if (result.Count == 0)
        {
            var installed = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
            result.AddRange(DiscoverFromLauncherInstalled(installed));
        }

        return result;
    }

    public static IReadOnlyList<GameInfo> DiscoverFromManifestFolder(string folder)
    {
        var result = new List<GameInfo>();
        if (!Directory.Exists(folder)) return result;

        string[] files;
        try
        {
            files = Directory.GetFiles(folder, "*.item", SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex)
        {
            Log.Error($"读取 Epic 清单目录失败：{folder}", ex);
            return result;
        }

        foreach (var file in files)
        {
            try
            {
                var game = ParseManifest(file);
                if (game != null) result.Add(game);
            }
            catch (Exception ex)
            {
                Log.Error($"解析 Epic 清单失败：{file}", ex);
            }
        }

        return result;
    }

    public static GameInfo? ParseManifest(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var root = document.RootElement;

        var displayName = GetString(root, "DisplayName");
        var installLocation = GetString(root, "InstallLocation");
        var launchExecutable = GetString(root, "LaunchExecutable");
        var appName = GetString(root, "AppName");

        if (string.IsNullOrWhiteSpace(installLocation)) return null;
        var directory = DiscoveryUtil.NormalizeDirectory(installLocation);
        if (!Directory.Exists(directory)) return null;

        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = new DirectoryInfo(directory).Name;
        }

        if (displayName.Contains("Unreal Engine", StringComparison.OrdinalIgnoreCase)) return null;

        if (root.TryGetProperty("AppCategories", out var categories) &&
            categories.ValueKind == JsonValueKind.Array)
        {
            var categoryList = categories.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString() ?? string.Empty)
                .ToList();
            if (categoryList.Any(c => c.Equals("engine", StringComparison.OrdinalIgnoreCase) ||
                                      c.Equals("asset", StringComparison.OrdinalIgnoreCase) ||
                                      c.Equals("plugin", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }
        }

        var exe = string.Empty;
        if (!string.IsNullOrWhiteSpace(launchExecutable))
        {
            var combined = Path.Combine(directory, launchExecutable!.Replace('/', '\\'));
            if (File.Exists(combined)) exe = DiscoveryUtil.NormalizeFile(combined);
        }

        if (string.IsNullOrWhiteSpace(exe))
        {
            exe = DiscoveryUtil.FindBestExecutable(directory, displayName) ?? string.Empty;
        }

        var executables = DiscoveryUtil.FindExecutables(directory, displayName).ToList();
        if (!string.IsNullOrWhiteSpace(exe) &&
            !executables.Contains(exe, StringComparer.OrdinalIgnoreCase))
        {
            executables.Insert(0, exe);
        }

        return new GameInfo
        {
            Id = DiscoveryUtil.StableId(GameSource.Epic, string.IsNullOrWhiteSpace(appName) ? directory : appName!),
            Name = displayName.Trim(),
            Source = GameSource.Epic,
            MatchMode = GameMatchMode.InstallDirectory,
            InstallDirectory = directory,
            MainExecutable = string.IsNullOrWhiteSpace(exe) ? null : exe,
            Executables = executables,
            Enabled = true,
            LastSeenUtc = DateTime.UtcNow
        };
    }

    public static IReadOnlyList<GameInfo> DiscoverFromLauncherInstalled(string file)
    {
        var result = new List<GameInfo>();
        if (!File.Exists(file)) return result;

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!document.RootElement.TryGetProperty("InstallationList", out var list) ||
                list.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var item in list.EnumerateArray())
            {
                var location = GetString(item, "InstallLocation");
                if (string.IsNullOrWhiteSpace(location)) continue;
                var directory = DiscoveryUtil.NormalizeDirectory(location);
                if (!Directory.Exists(directory)) continue;

                var name = new DirectoryInfo(directory).Name;
                var appName = GetString(item, "AppName");
                var exe = DiscoveryUtil.FindBestExecutable(directory, name);
                result.Add(new GameInfo
                {
                    Id = DiscoveryUtil.StableId(
                        GameSource.Epic,
                        string.IsNullOrWhiteSpace(appName) ? directory : appName),
                    Name = name,
                    Source = GameSource.Epic,
                    MatchMode = GameMatchMode.InstallDirectory,
                    InstallDirectory = directory,
                    MainExecutable = exe,
                    Executables = DiscoveryUtil.FindExecutables(directory, name).ToList(),
                    Enabled = true,
                    LastSeenUtc = DateTime.UtcNow
                });
            }
        }
        catch (Exception ex)
        {
            Log.Error($"解析 Epic LauncherInstalled.dat 失败：{file}", ex);
        }

        return result;
    }

    private static string GetString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return string.Empty;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            _ => string.Empty
        };
    }
}
