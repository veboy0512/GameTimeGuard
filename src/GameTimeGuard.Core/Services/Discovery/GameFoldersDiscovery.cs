using System.Text.RegularExpressions;
using GameTimeGuard.Models;

namespace GameTimeGuard.Services.Discovery;

/// <summary>
/// Scans conventional per-drive game folders (for example D:\Games\...).
/// These games are often installed from a standalone installer or a launcher
/// that does not expose a standard manifest.
/// </summary>
public static class GameFoldersDiscovery
{
    private static readonly string[] FolderNames = { "Games", "Game", "游戏", "WeGameApps" };

    private static readonly string[] SkipFolderParts =
    {
        "redist", "_commonredist", "support", "tools", "mods", "save", "saves",
        "cache", "temp", "installer", "updater", "launcher", "store", "shop",
        "download", "torrent", "platform", "client"
    };

    public static IReadOnlyList<GameInfo> Discover()
    {
        var result = new List<GameInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<string>();

        foreach (var drive in DiscoveryUtil.GetReadyDrives())
        {
            foreach (var folderName in FolderNames)
            {
                roots.Add(Path.Combine(drive, folderName));
            }
        }

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        if (!string.IsNullOrWhiteSpace(desktop))
        {
            roots.Add(Path.Combine(desktop, "Games"));
            roots.Add(Path.Combine(desktop, "GAMES"));
            roots.Add(Path.Combine(desktop, "图片", "GAMES"));
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(documents))
        {
            roots.Add(Path.Combine(documents, "Games"));
            roots.Add(Path.Combine(documents, "GAMES"));
        }

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;

                string[] folders;
                try
                {
                    folders = Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly);
                }
                catch (Exception ex)
                {
                    Log.Error($"扫描游戏目录失败：{root}", ex);
                    continue;
                }

                foreach (var folder in folders)
                {
                    try
                    {
                        var leaf = Path.GetFileName(folder);
                        if (string.IsNullOrWhiteSpace(leaf)) continue;
                        if (SkipFolderParts.Any(part => leaf.Contains(part, StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        var name = CleanFolderName(leaf);
                        if (name.Length < 2) continue;

                        var exe = DiscoveryUtil.FindBestExecutable(folder, name);
                        if (string.IsNullOrWhiteSpace(exe)) continue;

                        var resolvedName = GameBarDiscovery.ResolveName(
                            null, exe, Path.GetFileNameWithoutExtension(exe));
                        if (!string.IsNullOrWhiteSpace(resolvedName) &&
                            (name.All(char.IsDigit) || NamesAreRelated(name, resolvedName!)))
                        {
                            name = resolvedName!;
                        }

                        var normalized = DiscoveryUtil.NormalizeDirectory(folder);
                        if (!seen.Add(normalized)) continue;

                        result.Add(new GameInfo
                        {
                            Id = DiscoveryUtil.StableId(GameSource.Installed, normalized),
                            Name = name,
                            Source = GameSource.Installed,
                            MatchMode = GameMatchMode.InstallDirectory,
                            InstallDirectory = normalized,
                            MainExecutable = exe,
                            Executables = DiscoveryUtil.FindExecutables(normalized, name).ToList(),
                            Enabled = true,
                            LastSeenUtc = DateTime.UtcNow
                        });
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"扫描游戏文件夹失败：{folder}", ex);
                    }
                }
            }

        return result;
    }

    public static string CleanFolderName(string folderName)
    {
        var name = folderName.Trim();
        name = Regex.Replace(name, @"[._-]v?\d+(\.\d+){1,4}.*$", string.Empty,
            RegexOptions.IgnoreCase);
        name = name.Replace('.', ' ').Replace('_', ' ');
        name = Regex.Replace(name, @"\s{2,}", " ").Trim();
        name = GameBarDiscovery.CleanName(name);
        return name;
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
