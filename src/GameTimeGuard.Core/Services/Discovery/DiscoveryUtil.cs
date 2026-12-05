using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GameTimeGuard.Models;

namespace GameTimeGuard.Services.Discovery;

internal static class DiscoveryUtil
{
    public static string StableId(GameSource source, string key)
    {
        var bytes = Encoding.UTF8.GetBytes(source + "\n" + key.Trim().ToLowerInvariant());
        var hash = SHA1.HashData(bytes);
        return "gtg-" + Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    public static string NormalizeDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try
        {
            var full = Path.GetFullPath(path!.Trim().Trim('"'));
            // Preserve a drive root ("E:\"); trimming it would turn it into "E:".
            if (full.Length == 3 && full[1] == ':' && full[2] == '\\') return full;
            return full.TrimEnd('\\', '/');
        }
        catch
        {
            return path!.Trim().TrimEnd('\\', '/');
        }
    }

    public static IReadOnlyList<string> GetReadyDrives()
    {
        var result = new List<string>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady) continue;
                    if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) continue;
                    result.Add(drive.RootDirectory.FullName);
                }
                catch
                {
                    // A disconnected drive is not fatal.
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("枚举磁盘驱动器失败。", ex);
        }

        return result;
    }

    public static string NormalizeFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try
        {
            return Path.GetFullPath(path!.Trim().Trim('"'));
        }
        catch
        {
            return path!.Trim();
        }
    }

    public static string Alphanumeric(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value!)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString();
    }

    public static string? FindBestExecutable(
        string installDirectory,
        string gameName,
        bool includeNestedDirectories = true)
    {
        if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
        {
            return null;
        }

        var candidates = new List<string>();
        AddDirectoryExecutables(candidates, installDirectory, 40);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "Binaries", "Win64"), 30);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "Binaries", "Win32"), 20);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "bin", "x64"), 30);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "bin", "Win64"), 20);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "bin"), 20);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "Game", "Binaries", "Win64"), 30);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "x64"), 20);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "x86"), 10);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "Win64"), 10);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "win32"), 15);
        if (includeNestedDirectories)
        {
            AddNestedExecutables(candidates, installDirectory);
        }

        var distinct = candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(File.Exists)
            .Where(p => !GameMatcher.IsExcludedProcess(Path.GetFileNameWithoutExtension(p), p, null, out _))
            .ToList();

        if (distinct.Count == 0) return null;

        var gameToken = Alphanumeric(gameName);
        var scored = new List<(string Path, int Score)>();
        var versionChecks = 0;

        foreach (var path in distinct)
        {
            var fileToken = Alphanumeric(Path.GetFileNameWithoutExtension(path));
            var score = 0;

            if (gameToken.Length >= 3 && fileToken.Length >= 3)
            {
                if (fileToken.Contains(gameToken, StringComparison.Ordinal) ||
                    gameToken.Contains(fileToken, StringComparison.Ordinal))
                {
                    score += 100;
                }
            }

            if (Path.GetDirectoryName(path)!.Equals(
                    installDirectory.TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase))
            {
                score += 25;
            }

            if (Path.GetFileNameWithoutExtension(path).Contains("Shipping", StringComparison.OrdinalIgnoreCase))
            {
                score += 20;
            }

            try
            {
                var size = new FileInfo(path).Length;
                score += (int)Math.Min(20, size / (1024 * 1024));
            }
            catch
            {
                // ignored
            }

            if (versionChecks < 30)
            {
                versionChecks++;
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(path);
                    var description = Alphanumeric(info.FileDescription);
                    var product = Alphanumeric(info.ProductName);
                    if (gameToken.Length >= 3 &&
                        (description.Contains(gameToken, StringComparison.Ordinal) ||
                         product.Contains(gameToken, StringComparison.Ordinal)))
                    {
                        score += 45;
                    }
                }
                catch
                {
                    // ignored
                }
            }

            scored.Add((path, score));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Path.Length)
            .Select(x => x.Path)
            .FirstOrDefault();
    }

    public static IReadOnlyList<string> FindExecutables(string installDirectory, string gameName, int max = 6)
    {
        if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
        {
            return Array.Empty<string>();
        }

        var candidates = new List<string>();
        AddDirectoryExecutables(candidates, installDirectory, 20);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "Binaries", "Win64"), 15);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "bin", "x64"), 15);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "Game", "Binaries", "Win64"), 15);
        AddDirectoryExecutables(candidates, Path.Combine(installDirectory, "win64"), 10);

        var gameToken = Alphanumeric(gameName);
        return candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(File.Exists)
            .Where(p => !GameMatcher.IsExcludedProcess(Path.GetFileNameWithoutExtension(p), p, null, out _))
            .OrderByDescending(p =>
            {
                var token = Alphanumeric(Path.GetFileNameWithoutExtension(p));
                return gameToken.Length >= 3 && token.Contains(gameToken, StringComparison.Ordinal);
            })
            .Take(max)
            .ToList();
    }

    private static void AddDirectoryExecutables(List<string> target, string directory, int limit)
    {
        if (!Directory.Exists(directory)) return;
        try
        {
            var count = 0;
            foreach (var path in Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly))
            {
                target.Add(path);
                if (++count >= limit) break;
            }
        }
        catch
        {
            // Access denied or a disappearing directory is not fatal.
        }
    }

    private static void AddNestedExecutables(List<string> target, string installDirectory)
    {
        string[] directories;
        try
        {
            directories = Directory.GetDirectories(installDirectory, "*", SearchOption.TopDirectoryOnly);
        }
        catch
        {
            return;
        }

        var skipped = new[]
        {
            "support", "redist", "_commonredist", "tools", "engine", "easyanticheat",
            "battleye", "crashreport", "crashhandler", "mods", "saves", "save"
        };

        var scanned = 0;
        foreach (var directory in directories)
        {
            if (++scanned > 20) break;
            var leaf = Path.GetFileName(directory);
            if (string.IsNullOrWhiteSpace(leaf) ||
                skipped.Any(s => leaf.Contains(s, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            AddDirectoryExecutables(target, directory, 12);
            AddDirectoryExecutables(target, Path.Combine(directory, "Binaries", "Win64"), 12);
            AddDirectoryExecutables(target, Path.Combine(directory, "bin", "x64"), 12);
            AddDirectoryExecutables(target, Path.Combine(directory, "win64"), 12);
        }
    }
}
