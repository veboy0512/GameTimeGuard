using System.Text;
using GameTimeGuard.Models;
using GameTimeGuard.Services;
using GameTimeGuard.Services.Discovery;

namespace GameTimeGuard.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;
    private static string _root = string.Empty;

    private static int Main()
    {
        _root = Path.Combine(Path.GetTempPath(), "gtg-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GAMETIMEGUARD_DATA_DIR", _root);

        try
        {
            Run("配置归一化", TestConfigNormalize);
            Run("每日限额与跨天重置", TestDailyLimit);
            Run("每周限额", TestWeeklyLimit);
            Run("每日与每周同时超限时以周为准", TestWeeklyPreferredLimit);
            Run("用量持久化", TestUsagePersistence);
            Run("游戏匹配与更新排除", TestGameMatcher);
            Run("手动 exe 优先于启动器排除", TestManualOverride);
            Run("最长安装目录优先", TestLongestDirectory);
            Run("Steam 清单解析", TestSteamManifest);
            Run("Steam 库目录解析", TestSteamLibraries);
            Run("Epic 清单解析", TestEpicManifest);
            Run("战网 product.db 路径提取", TestBattleNetPaths);
            Run("XboxGames 目录扫描", TestXboxFolder);
            Run("扫描名称清理", TestDiscoveryNames);
            Run("自定义后台扫描目录", TestCustomScanRoot);
            Run("移除游戏不再自动加回", TestRemoveIsIgnored);
            Run("限制游戏时段", TestGameTimeWindows);
            Run("损坏 JSON 自动恢复", TestCorruptJson);
            Run("时间格式化", TestTimeFormat);
        }
        finally
        {
            try { Directory.Delete(_root, true); } catch { }
        }

        Console.WriteLine();
        Console.WriteLine($"通过 {_passed} 项，失败 {_failed} 项。");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine("       " + ex.Message);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{message}（期望 {expected}，实际 {actual}）");
        }
    }

    private static string NewDir(string name)
    {
        var path = Path.Combine(_root, name, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }

    private static string Touch(string path, string content = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static GameInfo Game(string name, string directory, GameMatchMode mode = GameMatchMode.InstallDirectory)
    {
        return new GameInfo
        {
            Id = name,
            Name = name,
            Source = GameSource.Manual,
            MatchMode = mode,
            InstallDirectory = directory,
            Enabled = true,
            MainExecutable = Path.Combine(directory, name + ".exe")
        };
    }

    private static void TestConfigNormalize()
    {
        var config = new AppConfig
        {
            DailyLimitMinutes = 9999,
            WarningMinutes = 999,
            WeeklyLimitMinutes = -1,
            Games = new List<GameInfo>
            {
                new() { Id = "a", Name = "A" },
                new() { Id = "a", Name = "A duplicate" },
                new() { Id = "", Name = "" }
            }
        };
        config.Normalize();
        Equal(1440, config.DailyLimitMinutes, "每日限额上限");
        Equal(120, config.WarningMinutes, "提醒上限");
        Equal(1, config.WeeklyLimitMinutes, "每周限额下限");
        Equal(2, config.Games.Count, "重复 ID 应被去重");
    }

    private static void TestDailyLimit()
    {
        var path = Path.Combine(NewDir("usage"), "usage.json");
        var usage = new UsageService(path);
        var game = Game("Hades", NewDir("hades"));
        var config = new AppConfig { DailyLimitMinutes = 120, WarningMinutes = 5 };
        var day = new DateTime(2026, 1, 5, 20, 0, 0);

        usage.Record(game, 115 * 60, day);
        var status = usage.GetLimitStatus(config, day);
        Check(!status.IsLocked, "115 分钟不应锁定");
        Equal(300d, Math.Round(status.RemainingSeconds), "剩余时间");

        usage.Record(game, 5 * 60, day);
        status = usage.GetLimitStatus(config, day);
        Check(status.IsLocked, "120 分钟应锁定");
        Equal(LimitKind.Daily, status.Kind, "锁定类型");

        var nextDay = day.AddDays(1);
        status = usage.GetLimitStatus(config, nextDay);
        Check(!status.IsLocked, "跨天应自动解锁");
        Equal(0d, status.TodaySeconds, "新一天用量");
    }

    private static void TestWeeklyLimit()
    {
        var usage = new UsageService(Path.Combine(NewDir("weekly"), "usage.json"));
        var game = Game("Celeste", NewDir("celeste"));
        var config = new AppConfig
        {
            DailyLimitMinutes = 240,
            WeeklyLimitEnabled = true,
            WeeklyLimitMinutes = 300
        };
        var monday = new DateTime(2026, 1, 5, 10, 0, 0);
        usage.Record(game, 200 * 60, monday);
        var status = usage.GetLimitStatus(config, monday.AddDays(1));
        Check(!status.IsLocked, "周额度 200/300 不应锁定");
        usage.Record(game, 100 * 60, monday.AddDays(1));
        status = usage.GetLimitStatus(config, monday.AddDays(1));
        Check(status.IsLocked, "周额度 300/300 应锁定");
        Equal(LimitKind.Weekly, status.Kind, "周锁定类型");
        Check(status.ResetAt > monday.AddDays(1), "周重置时间应在未来");
    }

    private static void TestWeeklyPreferredLimit()
    {
        var usage = new UsageService(Path.Combine(NewDir("weekly-both"), "usage.json"));
        var game = Game("Hades II", NewDir("hades2"));
        var config = new AppConfig
        {
            DailyLimitMinutes = 60,
            WeeklyLimitEnabled = true,
            WeeklyLimitMinutes = 200
        };
        var monday = new DateTime(2026, 1, 5, 10, 0, 0);
        usage.Record(game, 200 * 60, monday);
        var status = usage.GetLimitStatus(config, monday);
        Check(status.IsLocked, "每日和每周都已超限");
        Equal(LimitKind.Weekly, status.Kind, "同时超限时显示周额度");
        Equal(monday.Date.AddDays(7), status.ResetAt, "周额度重置到下周");
    }

    private static void TestUsagePersistence()
    {
        var path = Path.Combine(NewDir("persist"), "usage.json");
        var game = Game("Stardew", NewDir("stardew"));
        var day = new DateTime(2026, 2, 1, 12, 0, 0);
        var usage = new UsageService(path);
        usage.Record(game, 123.5, day);
        usage.Save();

        var reloaded = new UsageService(path);
        Equal(123.5d, reloaded.GetDaySeconds(day), "保存后重新读取");
        Equal(123.5d, reloaded.GetTodayGameSeconds(day)[game.Id], "分游戏统计");
    }

    private static void TestGameMatcher()
    {
        var root = NewDir("matcher-game");
        var gameExe = Touch(Path.Combine(root, "Game.exe"));
        Touch(Path.Combine(root, "updater.exe"));
        Touch(Path.Combine(root, "_CommonRedist", "setup.exe"));
        var config = new AppConfig { Games = { Game("My Game", root) } };
        var matcher = new GameMatcher();

        var foreground = new ForegroundWindowInfo(IntPtr.Zero, 1, "Game", gameExe, "My Game");
        var match = matcher.MatchForeground(foreground, config);
        Check(match.Game != null && !match.IsExcluded, "游戏前台应计时");

        var updater = new ForegroundWindowInfo(IntPtr.Zero, 2, "updater", Path.Combine(root, "updater.exe"), "Updater");
        match = matcher.MatchForeground(updater, config);
        Check(match.IsExcluded, "更新器进程应排除");

        var redist = new ForegroundWindowInfo(IntPtr.Zero, 3, "setup", Path.Combine(root, "_CommonRedist", "setup.exe"), "Setup");
        match = matcher.MatchForeground(redist, config);
        Check(match.IsExcluded, "运行库安装程序应排除");

        var updating = new ForegroundWindowInfo(IntPtr.Zero, 4, "Game", gameExe, "Updating game content...");
        match = matcher.MatchForeground(updating, config);
        Check(match.IsExcluded, "更新标题应排除");

        var launcher = new ForegroundWindowInfo(IntPtr.Zero, 5, "steam", @"C:\Program Files (x86)\Steam\steam.exe", "Steam");
        match = matcher.MatchForeground(launcher, config);
        Check(match.IsExcluded, "Steam 启动器应排除");
    }

    private static void TestManualOverride()
    {
        var root = NewDir("manual-game");
        var launcher = Touch(Path.Combine(root, "launcher.exe"));
        var game = Game("Launcher Game", root, GameMatchMode.ExactExecutable);
        game.IsManual = true;
        game.MainExecutable = launcher;
        game.Executables = new List<string> { launcher };
        var config = new AppConfig { Games = { game } };
        var matcher = new GameMatcher();
        var foreground = new ForegroundWindowInfo(IntPtr.Zero, 1, "launcher", launcher, "Launcher Game");
        var match = matcher.MatchForeground(foreground, config);
        Check(match.Game == game, "手动添加的 exe 应优先计时");

        var updating = new ForegroundWindowInfo(IntPtr.Zero, 2, "launcher", launcher, "Updating game files...");
        match = matcher.MatchForeground(updating, config);
        Check(match.IsExcluded, "手动添加的游戏在更新标题下也不计时");
    }

    private static void TestLongestDirectory()
    {
        var root = NewDir("parent-game");
        var child = Path.Combine(root, "Child");
        var exe = Touch(Path.Combine(child, "Child.exe"));
        var parent = Game("Parent", root);
        var childGame = Game("Child", child);
        var config = new AppConfig { Games = { parent, childGame } };
        var matcher = new GameMatcher();
        var match = matcher.MatchForeground(
            new ForegroundWindowInfo(IntPtr.Zero, 1, "Child", exe, "Child"),
            config);
        Check(match.Game == childGame, "应匹配最长的安装目录");
    }

    private static void TestSteamManifest()
    {
        var steamApps = NewDir("steamapps");
        var gameDir = Path.Combine(steamApps, "common", "Test Game");
        Touch(Path.Combine(gameDir, "TestGame.exe"));
        var manifest = Path.Combine(steamApps, "appmanifest_123.acf");
        File.WriteAllText(manifest,
            "\"AppState\"\n{\n \"appid\" \"123\"\n \"name\" \"Test Game\"\n \"type\" \"Game\"\n \"installdir\" \"Test Game\"\n}\n");

        var game = SteamDiscovery.ParseManifest(manifest, steamApps);
        Check(game != null, "应解析出 Steam 游戏");
        Equal("Test Game", game!.Name, "Steam 游戏名");
        Equal(gameDir, game.InstallDirectory, "Steam 安装目录");
        Equal(GameSource.Steam, game.Source, "Steam 来源");

        var toolManifest = Path.Combine(steamApps, "appmanifest_456.acf");
        File.WriteAllText(toolManifest,
            "\"AppState\"\n{\n \"appid\" \"456\"\n \"name\" \"Some Tool\"\n \"type\" \"Tool\"\n \"installdir\" \"Some Tool\"\n}\n");
        Directory.CreateDirectory(Path.Combine(steamApps, "common", "Some Tool"));
        Check(SteamDiscovery.ParseManifest(toolManifest, steamApps) == null, "Tool 类型应跳过");
    }

    private static void TestSteamLibraries()
    {
        var root = NewDir("steam-root");
        Directory.CreateDirectory(Path.Combine(root, "steamapps"));
        var other = NewDir("steam-library");
        Directory.CreateDirectory(Path.Combine(other, "steamapps"));
        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        File.WriteAllText(vdf,
            "\"libraryfolders\"\n{\n \"0\"\n {\n  \"path\" \"" + root.Replace("\\", "\\\\") + "\"\n }\n" +
            " \"1\"\n {\n  \"path\" \"" + other.Replace("\\", "\\\\") + "\"\n }\n}\n");

        var libraries = SteamDiscovery.GetLibraries(root);
        Check(libraries.Count >= 2, "应解析出多个 Steam 库");
        Check(libraries.Any(p => p.Equals(other, StringComparison.OrdinalIgnoreCase)), "应包含第二个库");
    }

    private static void TestEpicManifest()
    {
        var dir = NewDir("epic-game");
        Touch(Path.Combine(dir, "EpicGame.exe"));
        var manifest = Path.Combine(NewDir("epic-manifest"), "game.item");
        File.WriteAllText(manifest,
            "{\"DisplayName\":\"Epic Game\",\"InstallLocation\":\"" + dir.Replace("\\", "\\\\") +
            "\",\"LaunchExecutable\":\"EpicGame.exe\",\"AppName\":\"EpicGame\",\"AppCategories\":[\"games\"]}");

        var game = EpicDiscovery.ParseManifest(manifest);
        Check(game != null, "应解析 Epic 游戏");
        Equal("Epic Game", game!.Name, "Epic 名称");
        Equal(dir, game.InstallDirectory, "Epic 安装目录");
        Check(game.MainExecutable != null && game.MainExecutable.EndsWith("EpicGame.exe"), "Epic 主程序");
    }

    private static void TestBattleNetPaths()
    {
        var dir = Path.Combine(NewDir("battlenet"), "World of Warcraft");
        Directory.CreateDirectory(dir);
        Touch(Path.Combine(dir, ".build.info"));
        var db = Path.Combine(NewDir("battlenet-db"), "product.db");
        File.WriteAllText(db, $"garbage {dir}\0 more garbage", Encoding.UTF8);

        var paths = BattleNetDiscovery.ReadProductDatabase(db);
        Check(paths.Any(p => p.Equals(dir, StringComparison.OrdinalIgnoreCase)), "应提取存在的战网目录");

        var candidates = BattleNetDiscovery.ExtractPathCandidates("C:\\Games\\World of Warcraft\0next");
        Check(candidates.Count == 1 && candidates[0].Contains("World of Warcraft"), "路径正则提取");
    }

    private static void TestXboxFolder()
    {
        var root = NewDir("xbox-root");
        var gameDir = Path.Combine(root, "Forza Test", "Content");
        Touch(Path.Combine(gameDir, "Forza.exe"));
        var launcherDir = Path.Combine(root, "Minecraft Launcher", "Content");
        Touch(Path.Combine(launcherDir, "MinecraftLauncher.exe"));
        var games = XboxDiscovery.DiscoverFromXboxGames(root);
        Check(games.Count == 1, "应发现 XboxGames 游戏，并跳过启动器目录");
        Equal("Forza Test", games[0].Name, "Xbox 游戏名");
        Equal(gameDir, games[0].InstallDirectory, "Xbox Content 目录");
    }

    private static void TestDiscoveryNames()
    {
        Equal("War Thunder", InstalledGamesDiscovery.CleanName("War Thunder Launcher 1.0.3.454"),
            "战雷启动器名称清理");
        Equal("ModernWarships", InstalledGamesDiscovery.CleanName("ModernWarshipsLauncher 1.0.3.46"),
            "现代战舰启动器名称清理");
        Equal("Plants Vs Zombies", GameFoldersDiscovery.CleanFolderName("Plants_Vs_Zombies_V1.0.0.1051_EN"),
            "文件夹名称清理");

        var fake = Touch(Path.Combine(NewDir("name-game"), "Gunmetal.exe"));
        var name = GameBarDiscovery.ResolveName(null, fake, "Gunmetal");
        Equal("Gunmetal", name, "无标题 GameBar 记录应回退到 exe 名");
    }

    private static void TestCustomScanRoot()
    {
        var root = NewDir("custom-root");
        var gameDir = Path.Combine(root, "My Game");
        var exe = Touch(Path.Combine(gameDir, "MyGame.exe"));
        var games = CustomFoldersDiscovery.Discover(new[] { root });
        Check(games.Count == 1, "自定义目录应发现一个游戏");
        Equal(gameDir, games[0].InstallDirectory, "自定义游戏目录");
        Equal(exe, games[0].MainExecutable, "自定义游戏 exe");

        var config = new AppConfig { ExtraScanRoots = new List<string> { @"E:\", @"D:\Games\" } };
        config.Normalize();
        Equal(@"E:\", config.ExtraScanRoots[0], "盘符根目录应保留反斜杠");
    }

    private static void TestRemoveIsIgnored()
    {
        var path = Path.Combine(NewDir("ignored"), "config.json");
        var config = new ConfigService(path);
        var game = new GameInfo
        {
            Id = "gtg-test-remove",
            Name = "Test Game",
            Source = GameSource.Installed,
            InstallDirectory = @"C:\TestGame",
            MainExecutable = @"C:\TestGame\game.exe"
        };
        config.Update(c => c.Games.Add(game));

        var discovery = new GameDiscoveryService(config);
        discovery.Remove(game.Id);

        Check(config.Snapshot().Games.Count == 0, "移除后游戏应从配置删除");
        Check(config.Snapshot().IgnoredGameIds.Contains(game.Id), "移除的游戏应写入忽略列表");
    }

    private static void TestGameTimeWindows()
    {
        var config = new AppConfig
        {
            TimeWindowRules = new List<GameTimeWindowRule>
            {
                new()
                {
                    Id = "worknight",
                    DayKind = GameDayKind.Workday,
                    Start = "22:00",
                    End = "06:00"
                }
            }
        };

        // 2026-12-04 is a Friday, 2026-12-05 a Saturday.
        Check(GameTimeWindowService.Evaluate(config, new DateTime(2026, 12, 4, 23, 0, 0)).IsBlocked,
            "工作日 23:00 应被限制");
        Check(GameTimeWindowService.Evaluate(config, new DateTime(2026, 12, 5, 2, 0, 0)).IsBlocked,
            "跨午夜到休息日凌晨仍应被限制");
        Check(!GameTimeWindowService.Evaluate(config, new DateTime(2026, 12, 4, 12, 0, 0)).IsBlocked,
            "工作日中午不应被限制");
        Check(!GameTimeWindowService.Evaluate(config, new DateTime(2026, 12, 5, 23, 0, 0)).IsBlocked,
            "休息日 23:00 不应按工作日规则限制");

        config.HolidayDates.Add("2026-12-07");
        Check(!GameTimeWindowService.IsWorkday(config, new DateTime(2026, 12, 7, 0, 0, 0)),
            "在线节假日应覆盖周一工作日");
    }

    private static void TestCorruptJson()    {
        var path = Path.Combine(NewDir("corrupt"), "config.json");
        File.WriteAllText(path, "{ this is not json");
        var loaded = JsonFileStore.Load(path, () => new AppConfig { DailyLimitMinutes = 77 });
        Equal(77, loaded.DailyLimitMinutes, "损坏文件应回退到默认值");
        Check(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt-*").Length == 1, "应保留损坏副本");
    }

    private static void TestTimeFormat()
    {
        Equal("2 小时 5 分", TimeFormat.Friendly(7500), "友好时长");
        Equal("5 分钟", TimeFormat.Remaining(241), "剩余时间向上取整");
        Equal("01:02:03", TimeFormat.Clock(3723), "时钟格式");
    }
}
