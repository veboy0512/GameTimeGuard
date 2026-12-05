using System.Text.RegularExpressions;
using GameTimeGuard.Models;
using Microsoft.Win32;

namespace GameTimeGuard.Services.Discovery;

/// <summary>
/// Finds games registered by conventional Windows installers. This catches
/// standalone games and launcher games that do not keep a discoverable Steam,
/// Epic or Xbox manifest, without treating every installed application as a game.
/// </summary>
public static class InstalledGamesDiscovery
{
    private static readonly string[] GameKeywords =
    {
        "game", "游戏", "war", "battle", "combat", "simulator", "racing", "flight",
        "football", "soccer", "fifa", "pes", "dcs", "scp", "minecraft", "我的世界",
        "plants vs", "plantsvs", "zombie", "植物", "现代战舰", "modernwarships",
        "暗区突围", "arena breakout", "crossfire", "穿越火线", "dungeon", "fighter",
        "dnf", "地下城", "ace combat", "皇牌空战", "forza", "halo", "call of duty",
        "使命召唤", "battlefield", "战地", "assassin", "far cry", "tom clancy",
        "rainbow six", "gta", "red dead", "elden", "cyberpunk", "witcher", "巫师",
        "overwatch", "守望先锋", "diablo", "暗黑", "warcraft", "魔兽", "starcraft",
        "星际", "hearthstone", "炉石", "league of legends", "英雄联盟", "valorant",
        "无畏契约", "counter-strike", "cs2", "dota", "apex", "pubg", "绝地求生",
        "fortnite", "堡垒之夜", "genshin", "原神", "honkai", "崩坏", "和平精英",
        "王者荣耀", "naraka", "永劫无间", "黑神话", "wukong", "赛博朋克",
        "艾尔登", "荒野大镖客", "极限竞速", "地平线", "死亡搁浅", "战神",
        "god of war", "spider-man", "蜘蛛侠", "resident evil", "生化危机",
        "monster hunter", "怪物猎人", "final fantasy", "最终幻想", "persona",
        "女神异闻录", "sekiro", "只狼", "dark souls", "黑暗之魂", "warframe",
        "星际战甲", "path of exile", "流放之路", "lost ark", "命运方舟"
    };

    private static readonly string[] StrongGamePathParts =
    {
        "\\steamapps\\common\\", "\\epic games\\", "\\xboxgames\\", "\\games\\",
        "\\wegame\\apps\\", "\\warthunder\\", "\\dcs world", "\\pes", "\\fifa",
        "\\modernwarships", "\\暗区突围", "\\scp", "\\plantsvszombies", "\\minecraft",
        "\\battle.net\\", "\\ubisoft\\", "\\ea games\\", "\\origin games\\",
        "\\riot games\\", "\\gog games\\", "\\rockstar games\\"
    };

    private static readonly string[] NonGameNameParts =
    {
        "steam", "wegame", "epic games", "battle.net", "ubisoft connect", "ea app",
        "origin", "gog galaxy", "riot client", "game center", "游戏商城", "游戏中心",
        "游戏平台", "商店", "anti-cheat", "anticheat", "easy anti-cheat", "battleye",
        "redistributable", "runtime", "driver", "update", "service", "sdk",
        "visual studio", "microsoft", "adobe", "intel", "nvidia", "dell", "epson",
        "realtek", "python", "java", "office", "teams", "onedrive", "chrome",
        "edge", "wps", "winrar", "7-zip", "realplayer", "百度", "钉钉", "微信",
        "腾讯会议", "火绒", "剪映", "bilibili", "classin", "software",
        "fevergames", "网易发烧", "发烧游戏", "gamestore", "game store",
        "游戏商店", "游戏商城", "游戏中心", "游戏平台", "商店"
    };

    private static readonly string[] SkipDirectoryNames =
    {
        "launcher", "launchers", "support", "redist", "_commonredist", "tools",
        "installer", "updater", "anticheatexpert", "easyanticheat", "battleye"
    };

    private static readonly string[] BadPathParts =
    {
        "\\fevergames\\", "\\fevergames", "\\gamestore\\", "\\gamecenter\\",
        "\\网易发烧", "\\游戏商城"
    };

    public static IReadOnlyList<GameInfo> Discover()
    {
        var result = new List<GameInfo>();
        var seenDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hive, view, path) in GetUninstallRoots())
        {
            RegistryKey? root = null;
            try
            {
                root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(path, false);
            }
            catch
            {
                // ignored
            }

            if (root == null) continue;
            using (root)
            {
                string[] names;
                try
                {
                    names = root.GetSubKeyNames();
                }
                catch
                {
                    continue;
                }

                foreach (var subName in names)
                {
                    RegistryKey? key = null;
                    try
                    {
                        key = root.OpenSubKey(subName, false);
                    }
                    catch
                    {
                        // ignored
                    }

                    if (key == null) continue;
                    using (key)
                    {
                        TryAddRegisteredGame(key, result, seenDirectories);
                    }
                }
            }
        }

        return result;
    }

    private static void TryAddRegisteredGame(
        RegistryKey key,
        List<GameInfo> result,
        HashSet<string> seenDirectories)
    {
        try
        {
            var displayName = (key.GetValue("DisplayName") as string ?? string.Empty).Trim();
            if (displayName.Length == 0) return;
            if (displayName.Contains("server", StringComparison.OrdinalIgnoreCase)) return;
            if (displayName.Contains("启动器", StringComparison.Ordinal)) return;

            var name = CleanName(displayName);
            if (name.Length == 0) return;
            if (NonGameNameParts.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            var directory = ResolveInstallDirectory(
                key.GetValue("InstallLocation") as string,
                key.GetValue("DisplayIcon") as string,
                key.GetValue("UninstallString") as string);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return;
            }

            var normalized = DiscoveryUtil.NormalizeDirectory(directory);
            var leaf = Path.GetFileName(normalized);
            if (SkipDirectoryNames.Contains(leaf, StringComparer.OrdinalIgnoreCase)) return;
            if (BadPathParts.Any(part =>
                    normalized.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            if (!seenDirectories.Add(normalized)) return;

            var strongPath = StrongGamePathParts.Any(part =>
                normalized.Contains(part, StringComparison.OrdinalIgnoreCase));
            var gameKeyword = GameKeywords.Any(keyword =>
                name.Contains(keyword, StringComparison.OrdinalIgnoreCase));

            if (!strongPath && !gameKeyword) return;
            if (name.Contains("launcher", StringComparison.OrdinalIgnoreCase) && !strongPath) return;

            var exe = DiscoveryUtil.FindBestExecutable(normalized, name);
            var executables = DiscoveryUtil.FindExecutables(normalized, name).ToList();
            if (!string.IsNullOrWhiteSpace(exe) &&
                !executables.Contains(exe, StringComparer.OrdinalIgnoreCase))
            {
                executables.Insert(0, exe);
            }

            result.Add(new GameInfo
            {
                Id = DiscoveryUtil.StableId(GameSource.Installed, normalized + "|" + name),
                Name = name,
                Source = GameSource.Installed,
                MatchMode = GameMatchMode.InstallDirectory,
                InstallDirectory = normalized,
                MainExecutable = string.IsNullOrWhiteSpace(exe) ? null : exe,
                Executables = executables,
                Enabled = true,
                LastSeenUtc = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            Log.Error("解析已安装程序记录失败。", ex);
        }
    }

    public static string CleanName(string value)
    {
        var name = (value ?? string.Empty).Trim();
        name = Regex.Replace(name, @"[\x00-\x1F\x7F]", string.Empty);
        name = name.Replace("™", string.Empty).Replace("®", string.Empty);
        name = Regex.Replace(name, @"\s*\((x64|x86|64-bit|32-bit)\)\s*$", string.Empty,
            RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\s+v?\d+(\.\d+){1,4}.*$", string.Empty,
            RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\s*(launcher|server)\s*$", string.Empty,
            RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\s{2,}", " ").Trim();
        return name;
    }

    private static string? ResolveInstallDirectory(
        string? installLocation,
        string? displayIcon,
        string? uninstallString)
    {
        var location = CleanPath(installLocation);
        if (location.Length > 0 && Directory.Exists(location)) return location;

        var icon = CleanPath(displayIcon);
        if (icon.Length > 0)
        {
            if (File.Exists(icon)) return Path.GetDirectoryName(icon);
            if (Directory.Exists(icon)) return icon;
        }

        var uninstall = CleanPath(uninstallString);
        if (uninstall.Length > 0 && File.Exists(uninstall))
        {
            return Path.GetDirectoryName(uninstall);
        }

        return null;
    }

    private static string CleanPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var text = value!.Trim();

        // DisplayIcon and UninstallString often look like:
        // "C:\Game\launcher.exe",0   or   "C:\Game\unins000.exe" /S
        var indexed = Regex.Match(text, @"^(.*?),\s*-?\d+\s*$");
        if (indexed.Success) text = indexed.Groups[1].Value;

        text = text.Trim().Trim('"');
        if (text.Length == 0) return string.Empty;

        if (!File.Exists(text) && !Directory.Exists(text))
        {
            var exe = Regex.Match(text, @"^(.*?\.exe)(?:\s+|$)", RegexOptions.IgnoreCase);
            if (exe.Success) text = exe.Groups[1].Value.Trim('"');
        }

        try
        {
            return Path.GetFullPath(text).TrimEnd('\\', '/');
        }
        catch
        {
            return text.TrimEnd('\\', '/');
        }
    }

    private static IEnumerable<(RegistryHive Hive, RegistryView View, string Path)> GetUninstallRoots()
    {
        const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        yield return (RegistryHive.CurrentUser, RegistryView.Default, uninstall);
        yield return (RegistryHive.LocalMachine, RegistryView.Registry64, uninstall);
        yield return (RegistryHive.LocalMachine, RegistryView.Registry32, uninstall);
    }
}
