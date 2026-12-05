using System.Diagnostics;
using GameTimeGuard.Models;

namespace GameTimeGuard.Services;

public sealed class GameMonitor : IDisposable
{
    private readonly ConfigService _config;
    private readonly UsageService _usage;
    private readonly GameMatcher _matcher;
    private readonly ProcessScanner _scanner;
    private readonly Timer _timer;

    private readonly object _stateGate = new();
    private DateTime _lastTickLocal = DateTime.MinValue;
    private DateTime _lastScanLocal = DateTime.MinValue;
    private DateTime _lastBlockNoticeLocal = DateTime.MinValue;
    private DateTime _lastKillErrorLocal = DateTime.MinValue;
    private IReadOnlyList<MatchedProcess> _lastRunning = Array.Empty<MatchedProcess>();
    private MonitorState _state = MonitorState.Empty;
    private string _warningKey = string.Empty;
    private string _lockKey = string.Empty;
    private string _timeWindowKey = string.Empty;
    private int _tickBusy;
    private int _killBusy;
    private int _started;
    private int _stopped;

    public GameMonitor(ConfigService config, UsageService usage)
    {
        _config = config;
        _usage = usage;
        _matcher = new GameMatcher();
        _scanner = new ProcessScanner();
        _timer = new Timer(Tick, null, Timeout.Infinite, Timeout.Infinite);
    }

    public event EventHandler<MonitorState>? StateChanged;
    public event EventHandler<WarningEventArgs>? Warning;
    public event EventHandler<LimitEventArgs>? LimitReached;
    public event EventHandler<TimeWindowEventArgs>? TimeWindowBlocked;
    public event EventHandler<GameBlockedEventArgs>? GameBlocked;
    public event EventHandler<string>? Error;

    public MonitorState CurrentState => _state;

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;
        _lastTickLocal = DateTime.Now;

        try
        {
            var config = _config.Snapshot();
            var status = _usage.GetLimitStatus(config, DateTime.Now);
            if (status.IsLocked) _lockKey = MakeLockKey(config, status, DateTime.Now);
        }
        catch (Exception ex)
        {
            Log.Error("初始化游戏监视器失败。", ex);
        }

        _timer.Change(400, 1000);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1) return;
        _timer.Dispose();
        try
        {
            _usage.Save();
        }
        catch (Exception ex)
        {
            Log.Error("退出时保存用量失败。", ex);
        }
    }

    private void Tick(object? _)
    {
        if (Volatile.Read(ref _stopped) == 1) return;
        if (Interlocked.Exchange(ref _tickBusy, 1) == 1) return;

        try
        {
            var now = DateTime.Now;
            var config = _config.Snapshot();
            var elapsed = TakeElapsed(now);
            var status = _usage.GetLimitStatus(config, now);
            if (!status.IsLocked) _lockKey = string.Empty;
            var foreground = ForegroundWindowService.GetForeground();
            if (foreground != null && foreground.ProcessId == Environment.ProcessId)
            {
                foreground = null;
            }

            var match = _matcher.MatchForeground(foreground, config);

            var window = GameTimeWindowService.Evaluate(config, now);
            if (window.IsBlocked)
            {
                _lockKey = string.Empty;
                var running = GetRunning(config, force: false);
                if (config.EnforceLimit &&
                    running.Count > 0 &&
                    Volatile.Read(ref _killBusy) == 0)
                {
                    var killList = BuildKillList(running, null, foreground);
                    StartKill(killList, notifyBlocked: false);
                }

                RaiseTimeWindowOnce(window, config, now);
                var blockedState = new MonitorState
                {
                    StatusTitle = "当前为限制游戏时段",
                    StatusDetail = window.RuleText + "，游戏已禁止启动。",
                    RunningGameName = running.FirstOrDefault()?.Game.Name,
                    UpdatedAt = now
                };
                _state = blockedState;
                RaiseStateChanged(blockedState);
                _usage.SaveIfDirty(TimeSpan.FromSeconds(15));
                return;
            }

            _timeWindowKey = string.Empty;

            MonitorState state;
            if (status.IsLocked)
            {
                RaiseLimitOnce(status, config, now);
                var running = GetRunning(config, force: false);
                if (config.EnforceLimit && running.Count > 0 && Volatile.Read(ref _killBusy) == 0)
                {
                    var killList = BuildKillList(running, match.Game, foreground);
                    StartKill(killList, notifyBlocked: true);
                }

                state = BuildLockedState(status, config, match, running);
            }
            else if (match.Game != null && !match.IsExcluded)
            {
                if (elapsed > 0)
                {
                    _usage.Record(match.Game, elapsed, now);
                }

                status = _usage.GetLimitStatus(config, now);
                var running = GetRunning(config, force: false);

                if (status.IsLocked)
                {
                    _usage.Save();
                    RaiseLimitOnce(status, config, now);

                    if (config.EnforceLimit)
                    {
                        var killList = BuildKillList(running, match.Game, foreground);
                        StartKill(killList, notifyBlocked: false);
                    }

                    state = BuildLockedState(status, config, match, running);
                }
                else
                {
                    RaiseWarningOnce(status, config, match.Game, now);
                    state = new MonitorState
                    {
                        StatusTitle = "正在计时",
                        StatusDetail = $"{match.Game.Name} · 只统计游戏窗口在前台的时间",
                        IsTracking = true,
                        CurrentGame = match.Game,
                        UpdatedAt = now
                    };
                }
            }
            else
            {
                var running = GetRunning(config, force: false);
                if (match.IsExcluded)
                {
                    state = new MonitorState
                    {
                        StatusTitle = "启动器 / 更新器 · 不计时",
                        StatusDetail = $"{match.ExcludedReason}，只有游戏窗口在前台才会计时",
                        ExcludedReason = match.ExcludedReason,
                        RunningGameName = running.FirstOrDefault()?.Game.Name,
                        UpdatedAt = now
                    };
                }
                else if (running.Count > 0)
                {
                    var names = string.Join("、", running
                        .Select(r => r.Game.Name)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Take(3));
                    state = new MonitorState
                    {
                        StatusTitle = "游戏在后台 · 不计时",
                        StatusDetail = $"{names}，切回游戏窗口后继续计时",
                        RunningGameName = running[0].Game.Name,
                        UpdatedAt = now
                    };
                }
                else
                {
                    state = new MonitorState
                    {
                        StatusTitle = "未检测到游戏",
                        StatusDetail = "启动游戏后自动开始计时；更新和启动器不会计入。",
                        UpdatedAt = now
                    };
                }
            }

            _state = state;
            RaiseStateChanged(state);
            _usage.SaveIfDirty(TimeSpan.FromSeconds(15));
        }
        catch (Exception ex)
        {
            Log.Error("游戏监视器采样失败。", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _tickBusy, 0);
        }
    }

    private double TakeElapsed(DateTime now)
    {
        if (_lastTickLocal == DateTime.MinValue)
        {
            _lastTickLocal = now;
            return 0;
        }

        var seconds = (now - _lastTickLocal).TotalSeconds;
        _lastTickLocal = now;
        if (seconds <= 0 || seconds > 5) return 0;
        return seconds;
    }

    private IReadOnlyList<MatchedProcess> GetRunning(AppConfig config, bool force)
    {
        if (config.Games.Count == 0) return Array.Empty<MatchedProcess>();
        var now = DateTime.Now;
        if (!force && now - _lastScanLocal < TimeSpan.FromSeconds(2))
        {
            return _lastRunning;
        }

        try
        {
            _lastRunning = _scanner.FindMatchingGames(config.Games, _matcher);
            _lastScanLocal = now;
        }
        catch (Exception ex)
        {
            Log.Error("扫描运行中的游戏失败。", ex);
        }

        return _lastRunning;
    }

    private static IReadOnlyList<MatchedProcess> BuildKillList(
        IReadOnlyList<MatchedProcess> running,
        GameInfo? currentGame,
        ForegroundWindowInfo? foreground)
    {
        var result = running.ToList();
        if (currentGame != null && foreground != null &&
            !result.Any(r => r.Process.ProcessId == foreground.ProcessId))
        {
            result.Add(new MatchedProcess(
                currentGame,
                new ProcessEntry(foreground.ProcessId, foreground.ProcessName, foreground.ExecutablePath)));
        }

        return result;
    }

    private void StartKill(IReadOnlyList<MatchedProcess> matched, bool notifyBlocked)
    {
        if (matched.Count == 0) return;
        if (Interlocked.CompareExchange(ref _killBusy, 1, 0) != 0) return;

        var targets = matched
            .GroupBy(m => m.Process.ProcessId)
            .Select(g => g.First())
            .ToList();

        Log.Info("准备关闭游戏进程：" + string.Join(", ", targets
            .Select(t => $"{t.Game.Name}({t.Process.ProcessId})")));

        if (notifyBlocked)
        {
            var now = DateTime.Now;
            if (now - _lastBlockNoticeLocal > TimeSpan.FromSeconds(30))
            {
                _lastBlockNoticeLocal = now;
                var game = targets[0].Game;
                Raise(GameBlocked, new GameBlockedEventArgs(
                    game.Name,
                    $"已达到时间限额，已阻止 {game.Name} 启动。"));
            }
        }

        Task.Run(async () =>
        {
            var startTimes = new Dictionary<int, DateTime?>();
            var gameNames = new Dictionary<int, string>();
            foreach (var target in targets)
            {
                gameNames[target.Process.ProcessId] = target.Game.Name;
                try
                {
                    using var process = Process.GetProcessById(target.Process.ProcessId);
                    startTimes[target.Process.ProcessId] = process.StartTime;
                    if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero)
                    {
                        _ = process.CloseMainWindow();
                    }
                }
                catch
                {
                    startTimes[target.Process.ProcessId] = null;
                }
            }

            await Task.Delay(2500).ConfigureAwait(false);

            var failures = new List<string>();
            foreach (var pair in startTimes)
            {
                try
                {
                    using var process = Process.GetProcessById(pair.Key);
                    if (process.HasExited) continue;
                    if (pair.Value.HasValue && process.StartTime != pair.Value.Value)
                    {
                        continue; // PID was reused by another process
                    }

                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex)
                {
                    Log.Error($"关闭游戏进程 {pair.Key} 失败。", ex);
                    if (gameNames.TryGetValue(pair.Key, out var name) && !failures.Contains(name))
                    {
                        failures.Add(name);
                    }
                }
            }

            if (failures.Count > 0)
            {
                var now = DateTime.Now;
                if (now - _lastKillErrorLocal > TimeSpan.FromMinutes(5))
                {
                    _lastKillErrorLocal = now;
                    Raise(Error,
                        $"无法关闭 {string.Join("、", failures)}。请以管理员身份运行本工具，或手动退出游戏。");
                }
            }

            Interlocked.Exchange(ref _killBusy, 0);
        });
    }

    private void RaiseWarningOnce(LimitStatus status, AppConfig config, GameInfo game, DateTime now)
    {
        if (config.WarningMinutes <= 0) return;
        if (status.RemainingSeconds <= 0 || status.RemainingSeconds > config.WarningMinutes * 60d) return;

        var key = $"{now:yyyy-MM-dd}|{config.DailyLimitMinutes}|{config.WeeklyLimitMinutes}|{config.WeeklyLimitEnabled}";
        if (_warningKey == key) return;
        _warningKey = key;

        Raise(Warning, new WarningEventArgs(
            game.Name,
            status.RemainingSeconds,
            status.TodaySeconds));
    }

    private void RaiseLimitOnce(LimitStatus status, AppConfig config, DateTime now)
    {
        var key = MakeLockKey(config, status, now);
        if (_lockKey == key) return;
        _lockKey = key;

        Log.Info($"达到游戏时间限额：{status.Kind}，今日 {TimeFormat.Friendly(status.TodaySeconds)}，本周 {TimeFormat.Friendly(status.WeekSeconds)}。");
        Raise(LimitReached, new LimitEventArgs(
            status.Kind,
            status.ResetAt,
            status.TodaySeconds,
            status.WeekSeconds));
    }

    private static string MakeLockKey(AppConfig config, LimitStatus status, DateTime now)
    {
        return $"{now:yyyy-MM-dd}|{status.Kind}|{config.DailyLimitMinutes}|{config.WeeklyLimitMinutes}|{config.WeeklyLimitEnabled}";
    }

    private void RaiseTimeWindowOnce(GameTimeWindowStatus window, AppConfig config, DateTime now)
    {
        var key = $"{now:yyyy-MM-dd}|{window.Rule?.Id}|{window.StartAt:yyyy-MM-dd HH:mm}";
        if (_timeWindowKey == key) return;
        _timeWindowKey = key;
        Log.Info("进入限制游戏时段：" + window.RuleText);
        Raise(TimeWindowBlocked, new TimeWindowEventArgs(
            window.RuleText,
            window.StartAt,
            window.EndAt));
    }

    private static MonitorState BuildLockedState(
        LimitStatus status,
        AppConfig config,
        GameMatch match,
        IReadOnlyList<MatchedProcess> running)
    {
        var title = status.Kind == LimitKind.Weekly
            ? "本周游戏时间已用完"
            : "今日游戏时间已用完";

        var resetText = status.Kind == LimitKind.Weekly
            ? $"{status.ResetAt:M月d日 HH:mm}"
            : $"{status.ResetAt:HH:mm}";

        var detail = config.EnforceLimit
            ? $"游戏已关闭，将在 {resetText} 自动重置"
            : $"仅提醒模式，将在 {resetText} 自动重置";

        return new MonitorState
        {
            StatusTitle = title,
            StatusDetail = detail,
            IsLocked = true,
            LockKind = status.Kind,
            CurrentGame = match.Game,
            RunningGameName = running.FirstOrDefault()?.Game.Name,
            UpdatedAt = DateTime.Now
        };
    }

    private void RaiseStateChanged(MonitorState state)
    {
        try
        {
            StateChanged?.Invoke(this, state);
        }
        catch (Exception ex)
        {
            Log.Error("刷新界面状态失败。", ex);
        }
    }

    private void Raise<T>(EventHandler<T>? handler, T args)
    {
        try
        {
            handler?.Invoke(this, args);
        }
        catch (Exception ex)
        {
            Log.Error("处理监控事件失败。", ex);
        }
    }
}
