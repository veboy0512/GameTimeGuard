using System.Text.RegularExpressions;
using GameTimeGuard.Models;

namespace GameTimeGuard.Services;

public sealed record GameMatch(GameInfo? Game, bool IsExcluded, string? ExcludedReason)
{
    public static GameMatch None { get; } = new(null, false, null);
    public static GameMatch Excluded(string reason) => new(null, true, reason);
}

public sealed class GameMatcher
{
    private static readonly HashSet<string> KnownLaunchers = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "steamwebhelper", "steamservice", "steamerrorreporter", "steamtours",
        "gameoverlayui", "epicgameslauncher", "epicwebhelper", "battle.net",
        "battle.net helper", "agent", "blizzardbrowser", "blizzarderror",
        "blizzardservice", "xboxapp", "gamingoverlay", "gamebar", "gamebarftserver",
        "xboxgamebarwidgets", "gamingservices", "gamingservicesnet", "gameinputsvc",
        "riotclientservices", "riotclientux", "riotclientuxrender", "origin",
        "eadesktop", "eabackgroundservice", "uplay", "ubisoftconnect", "upc",
        "galaxyclient", "goggalaxy", "playnite", "launchpad", "steamvr",
        "vrserver", "vrmonitor", "vrdashboard"
    };

    private static readonly string[] GenericExcludedTokens =
    {
        "updater", "patcher", "installer", "setup", "repair", "bootstrap",
        "launcher", "helper", "service", "crash", "report", "redist",
        "vcredist", "dxsetup", "dxwebsetup", "anticheat", "easyanticheat",
        "battleye", "beclient", "beservice", "unins", "uninstall", "webhelper",
        "errorreport", "bugreport", "telemetry", "crashpad", "overlay",
        "卸载", "安装", "更新", "修复", "启动器"
    };

    private static readonly string[] ExcludedPathSegments =
    {
        "\\_commonredist\\", "\\commonredist\\", "\\redist\\", "\\directx\\",
        "\\dotnet\\", "\\support\\", "\\installer\\", "\\updater\\", "\\tools\\",
        "\\easyanticheat\\", "\\battleye\\", "\\crashreport", "\\crashhandler",
        "\\steamworks common redistributables\\", "\\__installer\\",
        "\\engine\\extras\\", "\\vcredist\\"
    };

    private static readonly Regex UpdateTitleRegex = new(
        @"(^|[\s\-–—:：])(updating|downloading|installing|patching|verifying|preparing|repairing|initializing)(\s|\.{2,}|$)" +
        @"|正在(更新|下载|安装|校验|修补|修复|准备)|(更新|下载|安装|校验|修补)中|启动器",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public GameMatch MatchForeground(ForegroundWindowInfo? foreground, AppConfig config)
    {
        if (foreground == null) return GameMatch.None;

        if (IsUpdateTitle(foreground.WindowTitle))
        {
            return GameMatch.Excluded("更新 / 安装界面");
        }

        var games = config.Games.Where(g => g.Enabled).ToList();

        // An explicitly added executable is the user's decision. Do not let the
        // generic launcher-name blacklist override a manual selection.
        var manualExact = games.FirstOrDefault(g =>
            g.IsManual &&
            g.MatchMode == GameMatchMode.ExactExecutable &&
            MatchesExecutable(g, foreground.ExecutablePath, foreground.ProcessName));
        if (manualExact != null)
        {
            return new GameMatch(manualExact, false, null);
        }

        if (IsExcludedProcess(
                foreground.ProcessName,
                foreground.ExecutablePath,
                foreground.WindowTitle,
                out var reason))
        {
            return GameMatch.Excluded(reason);
        }

        var game = FindBestGame(games, foreground.ExecutablePath, foreground.ProcessName);
        if (game == null) return GameMatch.None;

        return new GameMatch(game, false, null);
    }

    public GameInfo? MatchProcess(string? path, string processName, IReadOnlyList<GameInfo> games)
    {
        var enabled = games.Where(g => g.Enabled).ToList();

        var manualExact = enabled.FirstOrDefault(g =>
            g.IsManual &&
            g.MatchMode == GameMatchMode.ExactExecutable &&
            MatchesExecutable(g, path, processName));
        if (manualExact != null) return manualExact;

        if (IsExcludedProcess(processName, path, null, out _)) return null;
        return FindBestGame(enabled, path, processName);
    }

    public static bool IsExcludedProcess(
        string processName,
        string? executablePath,
        string? windowTitle,
        out string reason)
    {
        reason = string.Empty;
        var name = NormalizeProcessName(processName);

        if (name.Length > 0 && KnownLaunchers.Contains(name))
        {
            reason = "启动器 / 游戏平台";
            return true;
        }

        if (name.Length > 0 && GenericExcludedTokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            reason = "更新器 / 安装器 / 辅助进程";
            return true;
        }

        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            var normalized = executablePath!.Replace('/', '\\').ToLowerInvariant();
            if (ExcludedPathSegments.Any(segment => normalized.Contains(segment, StringComparison.Ordinal)))
            {
                reason = "运行库 / 反作弊 / 安装目录";
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(windowTitle) && UpdateTitleRegex.IsMatch(windowTitle!))
        {
            reason = "更新 / 安装界面";
            return true;
        }

        return false;
    }

    public static bool IsUpdateTitle(string? windowTitle)
    {
        return !string.IsNullOrWhiteSpace(windowTitle) && UpdateTitleRegex.IsMatch(windowTitle!);
    }

    public static bool IsUnderDirectory(string? filePath, string? directory)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(directory)) return false;
        try
        {
            var file = Path.GetFullPath(filePath!).TrimEnd('\\', '/');
            var dir = Path.GetFullPath(directory!).TrimEnd('\\', '/');
            if (dir.Length <= 2) return false;
            return file.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static string NormalizeProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return string.Empty;
        var name = processName!.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return name.Trim();
    }

    private static GameInfo? FindBestGame(
        IEnumerable<GameInfo> games,
        string? executablePath,
        string processName)
    {
        GameInfo? bestDirectory = null;
        var bestDirectoryLength = -1;

        foreach (var game in games)
        {
            if (MatchesExecutable(game, executablePath, processName)) return game;

            if (game.MatchMode == GameMatchMode.InstallDirectory &&
                !string.IsNullOrWhiteSpace(game.InstallDirectory) &&
                IsUnderDirectory(executablePath, game.InstallDirectory))
            {
                var length = game.InstallDirectory.Length;
                if (length > bestDirectoryLength)
                {
                    bestDirectory = game;
                    bestDirectoryLength = length;
                }
            }

            if (game.MatchMode == GameMatchMode.ProcessName && MatchesProcessName(game, processName))
            {
                return game;
            }
        }

        return bestDirectory;
    }

    private static bool MatchesExecutable(GameInfo game, string? executablePath, string processName)
    {
        var fileNameMatches = MatchesProcessName(game, processName);

        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            if (!string.IsNullOrWhiteSpace(game.MainExecutable) &&
                PathsEqual(game.MainExecutable!, executablePath!))
            {
                return true;
            }

            foreach (var exe in game.Executables)
            {
                if (PathsEqual(exe, executablePath!)) return true;
            }

            // If the exact process is known by name, a missing path is still a match.
            if (fileNameMatches && game.MatchMode == GameMatchMode.ExactExecutable) return true;
            return false;
        }

        return fileNameMatches && game.MatchMode is GameMatchMode.ExactExecutable or GameMatchMode.ProcessName;
    }

    private static bool MatchesProcessName(GameInfo game, string processName)
    {
        var name = NormalizeProcessName(processName);
        if (name.Length == 0) return false;

        if (!string.IsNullOrWhiteSpace(game.MainExecutable) &&
            Path.GetFileNameWithoutExtension(game.MainExecutable)
                .Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return game.Executables.Any(exe =>
            Path.GetFileNameWithoutExtension(exe).Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool PathsEqual(string left, string right)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(left).TrimEnd('\\', '/'),
                Path.GetFullPath(right).TrimEnd('\\', '/'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
