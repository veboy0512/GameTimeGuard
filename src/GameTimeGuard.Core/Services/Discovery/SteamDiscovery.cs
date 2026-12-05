using System.Text.RegularExpressions;
using GameTimeGuard.Models;
using Microsoft.Win32;

namespace GameTimeGuard.Services.Discovery;

public static class SteamDiscovery
{
    private static readonly Regex PathRegex = new(
        @"""path""\s+""((?:\\.|[^""])*)""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex KeyValueRegex = new(
        @"""([^""]+)""\s+""((?:\\.|[^""])*)""",
        RegexOptions.Compiled);

    private static readonly string[] ExcludedNames =
    {
        "steamworks common redistributables",
        "steam linux runtime",
        "proton",
        "steamvr",
        "steam audio",
        "steam controller",
        "steamworks sdk"
    };

    public static IReadOnlyList<GameInfo> Discover()
    {
        var roots = new List<string>();
        AddCandidate(roots, ReadRegistryString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"));
        AddCandidate(roots, ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
        AddCandidate(roots, ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"));
        AddCandidate(roots, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        AddCandidate(roots, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));

        var result = new List<GameInfo>();
        var seenLibraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            foreach (var library in GetLibraries(root))
            {
                if (!seenLibraries.Add(library)) continue;
                result.AddRange(DiscoverLibrary(library));
            }
        }

        // Steam sometimes leaves a library out of libraryfolders.vdf after a
        // drive-letter change or a manual move. Probe conventional per-drive
        // locations as well.
        foreach (var drive in DiscoveryUtil.GetReadyDrives())
        {
            foreach (var candidate in new[]
                     {
                         Path.Combine(drive, "SteamLibrary"),
                         Path.Combine(drive, "Games", "SteamLibrary"),
                         Path.Combine(drive, "Program Files (x86)", "Steam"),
                         Path.Combine(drive, "Program Files", "Steam")
                     })
            {
                var normalized = DiscoveryUtil.NormalizeDirectory(candidate);
                if (!Directory.Exists(Path.Combine(normalized, "steamapps"))) continue;
                foreach (var library in GetLibraries(normalized))
                {
                    if (!seenLibraries.Add(library)) continue;
                    result.AddRange(DiscoverLibrary(library));
                }
            }
        }

        return result;
    }

    public static IReadOnlyList<GameInfo> DiscoverFromRoot(string steamRoot)
    {
        var result = new List<GameInfo>();
        foreach (var library in GetLibraries(DiscoveryUtil.NormalizeDirectory(steamRoot)))
        {
            result.AddRange(DiscoverLibrary(library));
        }

        return result;
    }

    public static IReadOnlyList<string> GetLibraries(string steamRoot)
    {
        var libraries = new List<string>();
        var root = DiscoveryUtil.NormalizeDirectory(steamRoot);
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return libraries;

        libraries.Add(root);
        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            try
            {
                var text = File.ReadAllText(vdf);
                foreach (Match match in PathRegex.Matches(text))
                {
                    var path = UnescapeVdf(match.Groups[1].Value);
                    path = DiscoveryUtil.NormalizeDirectory(path);
                    if (Directory.Exists(path) && !libraries.Contains(path, StringComparer.OrdinalIgnoreCase))
                    {
                        libraries.Add(path);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("解析 Steam 库目录失败。", ex);
            }
        }

        // Older Steam clients stored secondary libraries in config.vdf.
        var legacy = Path.Combine(root, "config", "config.vdf");
        if (File.Exists(legacy))
        {
            try
            {
                var text = File.ReadAllText(legacy);
                foreach (Match match in Regex.Matches(
                             text,
                             @"""BaseInstallFolder_\d+""\s+""((?:\\.|[^""])*)""",
                             RegexOptions.IgnoreCase))
                {
                    var path = DiscoveryUtil.NormalizeDirectory(
                        UnescapeVdf(match.Groups[1].Value));
                    if (Directory.Exists(path) &&
                        !libraries.Contains(path, StringComparer.OrdinalIgnoreCase))
                    {
                        libraries.Add(path);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("解析 Steam config.vdf 失败。", ex);
            }
        }

        return libraries;
    }

    private static IEnumerable<GameInfo> DiscoverLibrary(string library)
    {
        var steamApps = Path.Combine(library, "steamapps");
        if (!Directory.Exists(steamApps)) yield break;

        string[] manifests;
        try
        {
            manifests = Directory.GetFiles(steamApps, "appmanifest_*.acf", SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex)
        {
            Log.Error($"读取 Steam 清单失败：{steamApps}", ex);
            yield break;
        }

        foreach (var manifest in manifests)
        {
            GameInfo? game = null;
            try
            {
                game = ParseManifest(manifest, steamApps);
            }
            catch (Exception ex)
            {
                Log.Error($"解析 Steam 清单失败：{manifest}", ex);
            }

            if (game != null) yield return game;
        }
    }

    public static GameInfo? ParseManifest(string manifestPath, string steamAppsDirectory)
    {
        var text = File.ReadAllText(manifestPath);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in KeyValueRegex.Matches(text))
        {
            values[match.Groups[1].Value] = UnescapeVdf(match.Groups[2].Value);
        }

        values.TryGetValue("appid", out var appId);
        values.TryGetValue("name", out var name);
        values.TryGetValue("installdir", out var installDir);
        values.TryGetValue("type", out var type);

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir)) return null;
        if (!string.IsNullOrWhiteSpace(type) && !type.Equals("Game", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (appId == "228980") return null;
        if (ExcludedNames.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase))) return null;

        var directory = DiscoveryUtil.NormalizeDirectory(
            Path.Combine(steamAppsDirectory, "common", installDir));
        if (!Directory.Exists(directory)) return null;

        var exe = DiscoveryUtil.FindBestExecutable(directory, name);
        var executables = DiscoveryUtil.FindExecutables(directory, name);
        var key = string.IsNullOrWhiteSpace(appId) ? directory : appId!;

        return new GameInfo
        {
            Id = DiscoveryUtil.StableId(GameSource.Steam, key),
            Name = name.Trim(),
            Source = GameSource.Steam,
            MatchMode = GameMatchMode.InstallDirectory,
            InstallDirectory = directory,
            Executables = executables.ToList(),
            MainExecutable = exe,
            Enabled = true,
            LastSeenUtc = DateTime.UtcNow
        };
    }

    private static string? ReadRegistryString(RegistryKey root, string path, string name)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            return key?.GetValue(name) as string;
        }
        catch
        {
            return null;
        }
    }

    private static void AddCandidate(List<string> list, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var normalized = DiscoveryUtil.NormalizeDirectory(path);
        if (Directory.Exists(normalized) && !list.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(normalized);
        }
    }

    private static string UnescapeVdf(string value)
    {
        return value.Replace("\\\\", "\\").Replace("\\/", "/");
    }
}
