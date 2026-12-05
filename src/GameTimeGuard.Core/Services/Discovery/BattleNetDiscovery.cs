using System.Text;
using System.Text.RegularExpressions;
using GameTimeGuard.Models;
using Microsoft.Win32;

namespace GameTimeGuard.Services.Discovery;

public static class BattleNetDiscovery
{
    private static readonly Regex WindowsPathRegex = new(
        @"[A-Za-z]:\\[^\x00-\x1F""<>|*?]+",
        RegexOptions.Compiled);

    private static readonly string[] KnownGameFolders =
    {
        "world of warcraft", "world of warcraft public test", "diablo iv", "diablo iii",
        "diablo ii resurrected", "overwatch", "overwatch 2", "hearthstone",
        "starcraft ii", "heroes of the storm", "warcraft iii", "warcraft ii",
        "starcraft remastered", "call of duty", "modern warfare", "black ops",
        "crash bandicoot", "tony hawk", "spyro"
    };

    public static IReadOnlyList<GameInfo> Discover()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var productDb = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Battle.net", "Agent", "product.db");
        foreach (var path in ReadProductDatabase(productDb)) paths.Add(path);

        foreach (var path in ReadRegistryPaths()) paths.Add(path);

        foreach (var path in CommonInstallPaths()) paths.Add(path);

        var result = new List<GameInfo>();
        foreach (var path in paths)
        {
            var normalized = NormalizeGameRoot(DiscoveryUtil.NormalizeDirectory(path));
            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized)) continue;
            if (!LooksLikeGame(normalized)) continue;

            var name = new DirectoryInfo(normalized).Name;
            if (name.Equals("Battle.net", StringComparison.OrdinalIgnoreCase)) continue;

            var exe = DiscoveryUtil.FindBestExecutable(normalized, name);
            result.Add(new GameInfo
            {
                Id = DiscoveryUtil.StableId(GameSource.BattleNet, normalized),
                Name = CleanName(name),
                Source = GameSource.BattleNet,
                MatchMode = GameMatchMode.InstallDirectory,
                InstallDirectory = normalized,
                MainExecutable = exe,
                Executables = DiscoveryUtil.FindExecutables(normalized, name).ToList(),
                Enabled = true,
                LastSeenUtc = DateTime.UtcNow
            });
        }

        return result
            .GroupBy(g => g.InstallDirectory, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    public static IReadOnlyList<string> ReadProductDatabase(string file)
    {
        var result = new List<string>();
        if (!File.Exists(file)) return result;

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var bytes = memory.ToArray();

            var utf8 = Encoding.UTF8.GetString(bytes);
            var utf16 = Encoding.Unicode.GetString(bytes);
            foreach (var text in new[] { utf8, utf16 })
            {
                foreach (Match match in WindowsPathRegex.Matches(text))
                {
                    var existing = FindExistingDirectory(match.Value);
                    if (existing != null) result.Add(existing);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error($"读取战网 product.db 失败：{file}", ex);
        }

        return result
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<string> ExtractPathCandidates(string text)
    {
        return WindowsPathRegex.Matches(text)
            .Select(m => m.Value.Trim().TrimEnd('.', ' '))
            .Where(v => v.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<string> ReadRegistryPaths()
    {
        var bases = new[]
        {
            (Registry.CurrentUser, @"Software\Blizzard Entertainment"),
            (Registry.LocalMachine, @"SOFTWARE\Blizzard Entertainment"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Blizzard Entertainment")
        };

        foreach (var (root, basePath) in bases)
        {
            RegistryKey? baseKey = null;
            try
            {
                baseKey = root.OpenSubKey(basePath, false);
            }
            catch
            {
                // ignored
            }

            if (baseKey == null) continue;
            using (baseKey)
            {
                foreach (var subName in SafeSubKeyNames(baseKey))
                {
                    RegistryKey? sub = null;
                    try
                    {
                        sub = baseKey.OpenSubKey(subName, false);
                    }
                    catch
                    {
                        // ignored
                    }

                    if (sub == null) continue;
                    using (sub)
                    {
                        foreach (var valueName in new[] { "InstallPath", "InstallLocation", "Path" })
                        {
                            if (sub.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
                            {
                                foreach (var part in SplitRegistryPath(value))
                                {
                                    yield return part;
                                }
                            }
                        }

                        foreach (var childName in SafeSubKeyNames(sub))
                        {
                            RegistryKey? child = null;
                            try
                            {
                                child = sub.OpenSubKey(childName, false);
                            }
                            catch
                            {
                                // ignored
                            }

                            if (child == null) continue;
                            using (child)
                            {
                                foreach (var valueName in new[] { "InstallPath", "InstallLocation", "Path" })
                                {
                                    if (child.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
                                    {
                                        foreach (var part in SplitRegistryPath(value))
                                        {
                                            yield return part;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private static IEnumerable<string> CommonInstallPaths()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };

        var folders = new[]
        {
            "World of Warcraft", "Diablo IV", "Diablo III", "Diablo II Resurrected",
            "Overwatch", "Hearthstone", "StarCraft II", "Heroes of the Storm",
            "Warcraft III"
        };

        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            foreach (var folder in folders)
            {
                var path = Path.Combine(root, folder);
                if (Directory.Exists(path)) yield return path;
            }
        }
    }

    private static string? FindExistingDirectory(string raw)
    {
        var candidate = raw.Trim().TrimEnd('.', ' ', '\\');
        for (var i = 0; i < 8 && candidate.Length > 3; i++)
        {
            if (Directory.Exists(candidate)) return candidate;
            var index = candidate.LastIndexOf('\\');
            if (index <= 2) break;
            candidate = candidate[..index].TrimEnd('.', ' ');
        }

        return null;
    }

    private static string NormalizeGameRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        var name = Path.GetFileName(path).ToLowerInvariant();
        if (name.StartsWith("_") && Directory.Exists(Path.GetDirectoryName(path)))
        {
            return Path.GetDirectoryName(path)!;
        }

        return path;
    }

    private static bool LooksLikeGame(string directory)
    {
        if (File.Exists(Path.Combine(directory, ".build.info"))) return true;
        if (Directory.Exists(Path.Combine(directory, "_retail_"))) return true;
        if (Directory.Exists(Path.Combine(directory, "Data"))) return true;

        var name = new DirectoryInfo(directory).Name.ToLowerInvariant();
        return KnownGameFolders.Any(k => name.Contains(k, StringComparison.Ordinal));
    }

    private static string CleanName(string name)
    {
        return name.Replace('_', ' ').Trim();
    }

    private static IEnumerable<string> SafeSubKeyNames(RegistryKey key)
    {
        try
        {
            return key.GetSubKeyNames();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static IEnumerable<string> SplitRegistryPath(string value)
    {
        // Some Blizzard keys store multiple paths separated by semicolons.
        foreach (var part in value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = part.Trim().Trim('"');
            if (trimmed.Length > 2) yield return trimmed;
        }
    }
}
