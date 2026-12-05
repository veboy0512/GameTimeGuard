using System.Diagnostics;
using GameTimeGuard.Models;
using Microsoft.Win32;

namespace GameTimeGuard.Services.Discovery;

/// <summary>
/// Reads the Game Bar's list of games that have been launched on this PC. This
/// catches standalone games, WeGame games and Store games that do not expose a
/// conventional library manifest. Many entries have no Title value, so the
/// display name is derived from version info, the executable and its folder.
/// </summary>
public static class GameBarDiscovery
{
    private static readonly HashSet<string> SkipProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "gamelaunchhelper", "xboxapp", "gamebar", "gamingoverlay", "xboxgamebarwidgets",
        "gamebarftserver", "gamingservices", "gamingservicesnet", "java", "javaw",
        "node", "python", "pythonw", "dotnet", "powershell", "cmd", "conhost",
        "explorer", "applicationframehost", "chrome", "msedge", "firefox", "electron",
        "bin", "bugreport", "crashsender", "werfault", "dwm", "steam", "steamwebhelper",
        "epicgameslauncher", "battle.net", "agent", "wegame", "tencent", "qq", "wechat",
        "winword", "excel", "powerpnt"
    };

    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "java", "javaw", "node", "python", "dotnet", "powershell", "cmd",
        "conhost", "explorer", "electron", "chrome", "msedge", "firefox",
        "applicationframehost", "gamebar", "xbox", "launcher", "setup", "install",
        "updater", "patcher", "unins", "uagame", "game", "app", "client", "server",
        "win64", "win32", "binaries", "helper", "bugreport", "crashsender",
        "tencent", "wegame", "tencent.wegame", "tencent.pallas", "crossinstallerexternal",
        "anti-cheat expert", "ace-helper"
    };

    private static readonly HashSet<string> GenericFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "win64", "win32", "binaries", "bin", "x64", "x86", "game", "content",
        "engine", "shipping", "uagame", "client", "app", "apps", "release",
        "retail", "_retail_", "build", "builds", "system", "support", "tools"
    };

    private static readonly string[] SkipPathParts =
    {
        "\\appdata\\", "\\mcl download\\", "\\jre\\", "\\jdk\\", "\\java\\",
        "\\windows\\", "\\node_modules\\", "\\program files\\dotnet\\",
        "\\program files\\google\\", "\\microsoft\\edge\\", "\\steam\\bin\\",
        "\\steamapps\\common\\steamworks common redistributables\\",
        "\\epicgameslauncher\\", "\\battle.net\\agent\\", "\\program files\\windowsapps\\microsoft.xbox"
    };

    public static IReadOnlyList<GameInfo> Discover()
    {
        var result = new List<GameInfo>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var children = Registry.CurrentUser.OpenSubKey(
                @"System\GameConfigStore\Children", false);
            if (children == null) return result;

            foreach (var subName in children.GetSubKeyNames())
            {
                using var child = children.OpenSubKey(subName, false);
                if (child == null) continue;

                var rawPath = child.GetValue("MatchedExeFullPath") as string;
                var title = child.GetValue("Title") as string;
                if (string.IsNullOrWhiteSpace(rawPath)) continue;

                var path = DiscoveryUtil.NormalizeFile(rawPath);
                if (path.Length == 0) continue;
                if (!File.Exists(path) &&
                    !path.Contains("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var processName = Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrWhiteSpace(processName)) continue;
                if (SkipProcessNames.Contains(processName)) continue;
                if (GameMatcher.IsExcludedProcess(processName, path, null, out _)) continue;
                if (ShouldSkipPath(path)) continue;
                if (!seenPaths.Add(path)) continue;

                var name = ResolveName(title, path, processName);
                if (string.IsNullOrWhiteSpace(name)) continue;

                var directory = Path.GetDirectoryName(path) ?? string.Empty;
                result.Add(new GameInfo
                {
                    Id = DiscoveryUtil.StableId(GameSource.GameBar, path),
                    Name = name!,
                    Source = GameSource.GameBar,
                    MatchMode = GameMatchMode.ExactExecutable,
                    InstallDirectory = directory,
                    MainExecutable = path,
                    Executables = new List<string> { path },
                    Enabled = true,
                    LastSeenUtc = DateTime.UtcNow
                });
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取 Windows Game Bar 游戏记录失败。", ex);
        }

        return result;
    }

    public static string? ResolveName(string? title, string executablePath, string processName)
    {
        var candidates = new List<string>();
        var catalogName = GameExeCatalog.Resolve(Path.GetFileName(executablePath)) ??
                          GameExeCatalog.Resolve(processName);
        if (!string.IsNullOrWhiteSpace(catalogName)) candidates.Add(catalogName!);
        if (!string.IsNullOrWhiteSpace(title)) candidates.Add(title.Trim());

        try
        {
            var info = FileVersionInfo.GetVersionInfo(executablePath);
            if (!string.IsNullOrWhiteSpace(info.FileDescription)) candidates.Add(info.FileDescription.Trim());
            if (!string.IsNullOrWhiteSpace(info.ProductName)) candidates.Add(info.ProductName.Trim());
        }
        catch
        {
            // Version info is optional.
        }

        candidates.Add(processName);
        var folder = BestFolderName(Path.GetDirectoryName(executablePath));
        if (!string.IsNullOrWhiteSpace(folder)) candidates.Add(folder!);

        foreach (var candidate in candidates)
        {
            var cleaned = CleanName(candidate);
            if (IsUsableName(cleaned)) return cleaned;
        }

        return null;
    }

    private static bool IsUsableName(string name)
    {
        if (name.Length < 2 || name.Length > 80) return false;
        if (name.All(char.IsDigit)) return false;
        if (GenericNames.Contains(name)) return false;
        if (name.EndsWith(" Application", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(" Service", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(" Runtime", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        if (name.Contains("Microsoft® Windows®", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Microsoft Windows", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Tencent Crash", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Anti-Cheat Expert", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("CrossInstallerExternal", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    public static string CleanName(string value)
    {
        var name = (value ?? string.Empty).Trim();
        name = name.Replace("™", string.Empty).Replace("®", string.Empty)
            .Replace("(TM)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("(R)", string.Empty, StringComparison.OrdinalIgnoreCase);
        name = System.Text.RegularExpressions.Regex.Replace(
            name,
            @"\s+v?\d+(\.\d+){1,4}.*$",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        name = System.Text.RegularExpressions.Regex.Replace(
            name,
            @"\s+(launcher|server)\s*$",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        name = name.Replace('_', ' ').Trim();
        return name;
    }

    private static string? BestFolderName(string? directory)
    {
        var current = directory;
        for (var i = 0; i < 6 && !string.IsNullOrWhiteSpace(current); i++)
        {
            var leaf = Path.GetFileName(current.TrimEnd('\\', '/'));
            if (!string.IsNullOrWhiteSpace(leaf) && !GenericFolders.Contains(leaf))
            {
                return leaf;
            }

            current = Path.GetDirectoryName(current);
        }

        return null;
    }

    private static bool ShouldSkipPath(string path)
    {
        var lower = path.Replace('/', '\\').ToLowerInvariant();
        return SkipPathParts.Any(part => lower.Contains(part, StringComparison.Ordinal));
    }
}
