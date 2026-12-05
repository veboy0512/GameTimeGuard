using GameTimeGuard.Models;

namespace GameTimeGuard.Services.Discovery;

public static class XboxDiscovery
{
    private static readonly string[] SkipFolderNames =
    {
        "Support", "Temp", "Delivered", "WindowsApps", "ModifiableWindowsApps"
    };

    public static IReadOnlyList<GameInfo> Discover()
    {
        var result = new List<GameInfo>();
        foreach (var drive in DiscoveryUtil.GetReadyDrives())
        {
            result.AddRange(DiscoverFromXboxGames(Path.Combine(drive, "XboxGames")));
        }

        return result
            .GroupBy(g => g.InstallDirectory, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    public static IReadOnlyList<GameInfo> DiscoverFromXboxGames(string root)
    {
        var result = new List<GameInfo>();
        if (!Directory.Exists(root)) return result;

        string[] folders;
        try
        {
            folders = Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex)
        {
            Log.Error($"读取 XboxGames 目录失败：{root}", ex);
            return result;
        }

        foreach (var folder in folders)
        {
            var folderName = Path.GetFileName(folder);
            if (SkipFolderNames.Contains(folderName, StringComparer.OrdinalIgnoreCase)) continue;
            if (folderName.Contains("launcher", StringComparison.OrdinalIgnoreCase) ||
                folderName.Contains("installer", StringComparison.OrdinalIgnoreCase) ||
                folderName.Contains("updater", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var content = Path.Combine(folder, "Content");
            var installDir = Directory.Exists(content) ? content : folder;

            var exe = DiscoveryUtil.FindBestExecutable(installDir, folderName);
            if (string.IsNullOrWhiteSpace(exe)) continue;

            result.Add(new GameInfo
            {
                Id = DiscoveryUtil.StableId(GameSource.Xbox, installDir),
                Name = folderName,
                Source = GameSource.Xbox,
                MatchMode = GameMatchMode.InstallDirectory,
                InstallDirectory = installDir,
                MainExecutable = exe,
                Executables = DiscoveryUtil.FindExecutables(installDir, folderName).ToList(),
                Enabled = true,
                LastSeenUtc = DateTime.UtcNow
            });
        }

        return result;
    }
}
