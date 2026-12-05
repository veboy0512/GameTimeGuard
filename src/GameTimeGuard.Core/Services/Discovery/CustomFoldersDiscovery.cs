using System.Text.RegularExpressions;
using GameTimeGuard.Models;

namespace GameTimeGuard.Services.Discovery;

/// <summary>
/// Scans user-selected folders and removable drives. This is what catches games
/// copied to an arbitrary folder after the initial scan.
/// </summary>
public static class CustomFoldersDiscovery
{
    private static readonly string[] GameKeywords =
    {
        "game", "游戏", "steam", "epic", "xbox", "wegame", "launcher", "单人",
        "单机", "合集", "版", "war", "battle", "combat", "simulator", "racing",
        "minecraft", "我的世界", "暗区", "scp", "pes", "fifa", "dcs", "zuma",
        "plants", "植物", "祖玛", "雷电", "保卫萝卜"
    };

    private static readonly string[] NonGamePathTokens =
    {
        "wudownload", "_download", "\\downloads", "\\cache", "driver", "驱动",
        "\\launcher", "\\install", "\\setup", "\\update", "\\patch", "\\redist",
        "\\support", "\\tools", "windowsupdatebox", "epson", "canon",
        "obsidian", "tinydl", "modelviewer", "unins", "crashreport", "bugreport",
        "办公", "office", "wps", "adobe", "photoshop", "软件"
    };

    private static readonly HashSet<string> SkipDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "windows", "program files", "program files (x86)", "programdata", "users",
        "system volume information", "$recycle.bin", "recovery", "perflogs",
        "msocache", "boot", "documents and settings", "node_modules", "packages",
        "cache", "temp", "tmp", "backup", "backups", "drivers", "tools",
        "windows.old", "$windows.~bt", "$windows.~ws",
        "movies", "music", "photos", "pictures", "documents", "downloads"
    };

    private static readonly HashSet<string> ContainerFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "games", "游戏", "steamlibrary", "xboxgames", "wegameapps",
        "gog games", "epic games", "my games"
    };

    private static readonly HashSet<string> KnownNonGameFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "adobe", "office", "visual studio", "python", "java", "nodejs",
        "portableapps", "software", "install", "setup", "drivers", "dell",
        "nvidia", "intel", "amd", "epson", "realtek", "tencent", "qq",
        "wegame", "steam", "epicgameslauncher", "battle.net", "fevergames",
        "gamestore", "gamecenter"
    };

    public static IReadOnlyList<GameInfo> Discover(IReadOnlyList<string> roots)
    {
        return ScanRoots(roots, requireGameSignal: false, maxDepth: 2);
    }

    public static IReadOnlyList<GameInfo> DiscoverRemovable()
    {
        var roots = new List<string>();
        foreach (var drive in DiscoveryUtil.GetReadyDrives())
        {
            try
            {
                var info = new DriveInfo(drive);
                if (info.DriveType != DriveType.Fixed && info.DriveType != DriveType.Removable)
                {
                    continue;
                }

                // Scan every ready fixed/removable drive's top level, including the
                // system drive; Windows/Program Files/Users are skipped by name.
                roots.Add(drive);
            }
            catch
            {
                // ignored
            }
        }

        return ScanRoots(roots, requireGameSignal: true, maxDepth: 2);
    }

    private static IReadOnlyList<GameInfo> ScanRoots(
        IReadOnlyList<string> roots,
        bool requireGameSignal,
        int maxDepth)
    {
        var result = new List<GameInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots ?? Array.Empty<string>())
        {
            try
            {
                var normalized = DiscoveryUtil.NormalizeDirectory(root);
                if (!Directory.Exists(normalized)) continue;
                var budget = 600;
                ScanDirectory(normalized, maxDepth, requireGameSignal, result, seen, ref budget);
            }
            catch (Exception ex)
            {
                Log.Error($"扫描目录失败：{root}", ex);
            }
        }

        return result;
    }

    private static void ScanDirectory(
        string directory,
        int depth,
        bool requireGameSignal,
        List<GameInfo> result,
        HashSet<string> seen,
        ref int budget)
    {
        if (budget-- <= 0) return;
        if (!seen.Add(directory)) return;

        var folderName = Path.GetFileName(directory.TrimEnd('\\', '/'));
        if (string.IsNullOrWhiteSpace(folderName)) folderName = directory;
        var isDriveRoot = directory.Length == 3 && directory[1] == ':' && directory[2] == '\\';
        var isContainer = ContainerFolderNames.Contains(folderName);

        var exe = DiscoveryUtil.FindBestExecutable(
            directory, CleanName(folderName), includeNestedDirectories: false);
        if (!isDriveRoot &&
            !isContainer &&
            !string.IsNullOrWhiteSpace(exe) &&
            IsPlausibleGame(directory, folderName, exe!, requireGameSignal))
        {
            AddGame(directory, folderName, exe!, result);
            return; // A detected game root may contain tools; do not scan inside it.
        }

        if (depth <= 0) return;

        string[] children;
        try
        {
            children = Directory.GetDirectories(directory, "*", SearchOption.TopDirectoryOnly);
        }
        catch
        {
            return;
        }

        var scanned = 0;
        foreach (var child in children)
        {
            if (++scanned > 200) break;
            var leaf = Path.GetFileName(child);
            if (string.IsNullOrWhiteSpace(leaf)) continue;
            if (SkipDirectoryNames.Contains(leaf)) continue;
            if (leaf.StartsWith("$", StringComparison.Ordinal)) continue;
            ScanDirectory(child, depth - 1, requireGameSignal, result, seen, ref budget);
        }
    }

    private static bool IsPlausibleGame(string directory, string folderName, string exe, bool requireGameSignal)
    {
        if (KnownNonGameFolders.Contains(folderName)) return false;

        if (!requireGameSignal) return true;

        var combined = (folderName + " " + exe).ToLowerInvariant();
        if (NonGamePathTokens.Any(token => combined.Contains(token, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (GameKeywords.Any(keyword => combined.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            var product = (info.ProductName ?? string.Empty).ToLowerInvariant();
            var description = (info.FileDescription ?? string.Empty).ToLowerInvariant();
            if (GameKeywords.Any(keyword =>
                    product.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    description.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // A large standalone executable on a removable drive is likely a
            // game. Portable applications are filtered by their folder name.
            var size = new FileInfo(exe).Length;
            if (size > 20 * 1024 * 1024) return true;
        }
        catch
        {
            // Version info/size is optional.
        }

        return false;
    }

    private static void AddGame(string directory, string folderName, string exe, List<GameInfo> result)
    {
        var name = CleanName(folderName);
        var resolved = GameBarDiscovery.ResolveName(null, exe, Path.GetFileNameWithoutExtension(exe));
        if (!string.IsNullOrWhiteSpace(resolved) &&
            (name.All(char.IsDigit) || NamesAreRelated(name, resolved!)))
        {
            name = resolved!;
        }

        var normalized = DiscoveryUtil.NormalizeDirectory(directory);
        result.Add(new GameInfo
        {
            Id = DiscoveryUtil.StableId(GameSource.Installed, normalized),
            Name = name,
            Source = GameSource.Installed,
            MatchMode = GameMatchMode.InstallDirectory,
            InstallDirectory = normalized,
            MainExecutable = exe,
            Executables = new List<string> { exe },
            Enabled = true,
            LastSeenUtc = DateTime.UtcNow
        });
    }

    public static string CleanName(string folderName)
    {
        var name = folderName.Trim();
        name = Regex.Replace(name, @"[._-]v?\d+(\.\d+){1,4}.*$", string.Empty,
            RegexOptions.IgnoreCase);
        name = name.Replace('.', ' ').Replace('_', ' ');
        name = Regex.Replace(name, @"\s{2,}", " ", RegexOptions.None).Trim();
        return GameBarDiscovery.CleanName(name);
    }

    private static bool NamesAreRelated(string folderName, string resolvedName)
    {
        var folder = DiscoveryUtil.Alphanumeric(folderName);
        var resolved = DiscoveryUtil.Alphanumeric(resolvedName);
        if (folder.Length < 3 || resolved.Length < 3) return false;
        return folder.Contains(resolved, StringComparison.Ordinal) ||
               resolved.Contains(folder, StringComparison.Ordinal);
    }
}
