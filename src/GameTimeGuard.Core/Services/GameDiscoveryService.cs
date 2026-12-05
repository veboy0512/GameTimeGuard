using System.Diagnostics;
using GameTimeGuard.Models;
using GameTimeGuard.Services.Discovery;

namespace GameTimeGuard.Services;

public sealed class DiscoverySummary
{
    public int Added { get; init; }
    public int Updated { get; init; }
    public int TotalGames { get; init; }
    public DateTime CompletedAt { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, int> ProviderCounts { get; init; } =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    public bool AnyProviderSucceeded { get; init; }
}

public sealed class GameDiscoveryService
{
    private readonly ConfigService _config;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public GameDiscoveryService(ConfigService config)
    {
        _config = config;
    }

    public async Task<DiscoverySummary> RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var errors = new List<string>();
            var providers = new (string Name, Func<IReadOnlyList<GameInfo>> Discover)[]
            {
                ("Steam", SteamDiscovery.Discover),
                ("Epic", EpicDiscovery.Discover),
                ("战网", BattleNetDiscovery.Discover),
                ("Xbox", XboxDiscovery.Discover),
                ("Windows 游戏记录", GameBarDiscovery.Discover),
                ("本机安装", InstalledGamesDiscovery.Discover),
                ("游戏目录", GameFoldersDiscovery.Discover),
                ("外接/本机", CustomFoldersDiscovery.DiscoverRemovable),
                ("自定义目录", () => CustomFoldersDiscovery.Discover(
                    _config.Snapshot().ExtraScanRoots))
            };

            var tasks = providers.Select(async provider =>
            {
                try
                {
                    var games = await Task.Run(provider.Discover, cancellationToken).ConfigureAwait(false);
                    Log.Info($"发现 {provider.Name} 游戏 {games.Count} 个。");
                    return (provider.Name, Games: games, Error: (string?)null);
                }
                catch (Exception ex)
                {
                    Log.Error($"扫描 {provider.Name} 游戏失败。", ex);
                    return (provider.Name, Games: (IReadOnlyList<GameInfo>)Array.Empty<GameInfo>(),
                        Error: (string?)$"{provider.Name}：{ex.Message}");
                }
            });

            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            var discovered = Deduplicate(results.SelectMany(r => r.Games)).ToList();
            errors.AddRange(results.Where(r => r.Error != null).Select(r => r.Error!));
            var providerCounts = results.ToDictionary(
                r => r.Name,
                r => r.Games.Count,
                StringComparer.OrdinalIgnoreCase);

            var added = 0;
            var updated = 0;
            _config.Update(config =>
            {
                foreach (var game in discovered)
                {
                    if (config.IgnoredGameIds.Contains(game.Id, StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var existing = config.Games.FirstOrDefault(g =>
                        g.Id.Equals(game.Id, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(g.InstallDirectory) &&
                         g.Source == game.Source &&
                         g.InstallDirectory.Equals(game.InstallDirectory, StringComparison.OrdinalIgnoreCase)));

                    if (existing == null)
                    {
                        config.Games.Add(game);
                        added++;
                        continue;
                    }

                    if (existing.IsManual) continue;

                    existing.Name = game.Name;
                    existing.Source = game.Source;
                    existing.MatchMode = game.MatchMode;
                    existing.InstallDirectory = game.InstallDirectory;
                    if (!string.IsNullOrWhiteSpace(game.MainExecutable))
                    {
                        existing.MainExecutable = game.MainExecutable;
                    }

                    foreach (var exe in game.Executables)
                    {
                        if (!existing.Executables.Contains(exe, StringComparer.OrdinalIgnoreCase))
                        {
                            existing.Executables.Add(exe);
                        }
                    }

                    existing.LastSeenUtc = DateTime.UtcNow;
                    updated++;
                }

                config.LastDiscoveryUtc = DateTime.UtcNow;
            });

            return new DiscoverySummary
            {
                Added = added,
                Updated = updated,
                TotalGames = _config.Snapshot().Games.Count,
                CompletedAt = DateTime.Now,
                Errors = errors,
                ProviderCounts = providerCounts,
                AnyProviderSucceeded = results.Any(r => r.Error == null)
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    private static IReadOnlyList<GameInfo> Deduplicate(IEnumerable<GameInfo> games)
    {
        var unique = new List<GameInfo>();
        foreach (var game in games
                     .OrderBy(g => SourcePriority(g.Source))
                     .ThenByDescending(g => g.MainExecutable?.Length ?? 0))
        {
            if (unique.Any(existing => IsSameOrNested(existing, game))) continue;
            unique.Add(game);
        }

        return unique;
    }

    private static int SourcePriority(GameSource source)
    {
        return source switch
        {
            GameSource.Steam => 0,
            GameSource.Epic => 1,
            GameSource.BattleNet => 2,
            GameSource.Xbox => 3,
            GameSource.Installed => 4,
            GameSource.GameBar => 5,
            _ => 6
        };
    }

    private static bool IsSameOrNested(GameInfo existing, GameInfo candidate)
    {
        if (!string.IsNullOrWhiteSpace(existing.InstallDirectory) &&
            !string.IsNullOrWhiteSpace(candidate.InstallDirectory) &&
            PathsEqual(existing.InstallDirectory, candidate.InstallDirectory))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(existing.MainExecutable) &&
            !string.IsNullOrWhiteSpace(candidate.MainExecutable) &&
            PathsEqual(existing.MainExecutable!, candidate.MainExecutable!))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(candidate.MainExecutable) &&
            GameMatcher.IsUnderDirectory(candidate.MainExecutable, existing.InstallDirectory))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(existing.MainExecutable) &&
            GameMatcher.IsUnderDirectory(existing.MainExecutable, candidate.InstallDirectory))
        {
            return true;
        }

        return false;
    }

    public GameInfo AddManual(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath)) throw new ArgumentException("请选择游戏程序。");
        var fullPath = Path.GetFullPath(executablePath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("选择的程序不存在。", fullPath);

        var existing = _config.Snapshot().Games.FirstOrDefault(g =>
            !string.IsNullOrWhiteSpace(g.MainExecutable) &&
            PathsEqual(g.MainExecutable!, fullPath));
        if (existing != null) return existing;

        var name = string.Empty;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(fullPath);
            name = (info.FileDescription ?? string.Empty).Trim();
            if (name.Length == 0) name = (info.ProductName ?? string.Empty).Trim();
        }
        catch
        {
            // fall through to file name
        }

        if (name.Length == 0) name = Path.GetFileNameWithoutExtension(fullPath);

        var game = new GameInfo
        {
            Id = DiscoveryUtil.StableId(GameSource.Manual, fullPath),
            Name = name,
            Source = GameSource.Manual,
            MatchMode = GameMatchMode.ExactExecutable,
            InstallDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty,
            MainExecutable = fullPath,
            Executables = new List<string> { fullPath },
            Enabled = true,
            IsManual = true,
            AddedUtc = DateTime.UtcNow,
            LastSeenUtc = DateTime.UtcNow
        };

        _config.Update(config => config.Games.Add(game));
        _config.Update(config => config.IgnoredGameIds.RemoveAll(id =>
            string.Equals(id, game.Id, StringComparison.OrdinalIgnoreCase)));
        return game;
    }

    public void SetEnabled(string gameId, bool enabled)
    {
        _config.Update(config =>
        {
            var game = config.Games.FirstOrDefault(g => g.Id == gameId);
            if (game != null) game.Enabled = enabled;
        });
    }

    public void Remove(string gameId)
    {
        _config.Update(config =>
        {
            var game = config.Games.FirstOrDefault(g => g.Id == gameId);
            config.Games.RemoveAll(g => g.Id == gameId);
            if (game is { IsManual: false } &&
                !config.IgnoredGameIds.Contains(gameId, StringComparer.OrdinalIgnoreCase))
            {
                config.IgnoredGameIds.Add(gameId);
            }
        });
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
