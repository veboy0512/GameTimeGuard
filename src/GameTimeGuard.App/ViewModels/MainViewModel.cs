using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Threading;
using GameTimeGuard.Models;
using GameTimeGuard.Services;
using Brush = System.Windows.Media.Brush;

namespace GameTimeGuard.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ConfigService _config;
    private readonly UsageService _usage;
    private readonly GameDiscoveryService _library;
    private readonly GameMonitor _monitor;
    private readonly ParentalService _parental;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private DispatcherTimer? _scanTimer;
    private bool _backgroundScanning;

    private string _todayClockText = "00:00";
    private string _todayFriendlyText = LanguageService.T("0 分钟");
    private string _limitText = LanguageService.T("每日限额 2 小时");
    private string _remainingCaption = LanguageService.T("今日剩余");
    private string _remainingText = LanguageService.T("2 小时");
    private double _progressPercent;
    private Brush _progressBrush = UiBrushes.Accent;
    private string _weekSummaryText = LanguageService.T("本周已玩 0 分钟");
    private string _weekLimitSummary = LanguageService.T("未开启每周限额");
    private bool _isLocked;
    private string _limitBannerText = string.Empty;
    private string _statusTitle = LanguageService.T("正在启动");
    private string _statusDetail = LanguageService.T("正在读取游戏库…");
    private string _statusGlyph = "\uE823";
    private Brush _statusBrush = UiBrushes.Gray;
    private string _statusChipText = LanguageService.T("守护中");
    private string _todayDateText = string.Empty;
    private string _weekRangeText = string.Empty;
    private string _gamesSummaryText = LanguageService.T("尚未添加游戏");
    private bool _hasGames;
    private bool _hasTodayGames;
    private string _refreshMessage = string.Empty;
    private bool _isRefreshing;
    private string _weekTotalText = LanguageService.T("0 分钟");
    private string _averageText = LanguageService.T("0 分钟");
    private string _bestDayText = LanguageService.T("暂无记录");
    private string _todayGameIds = string.Empty;
    private int _tickCount;
    private DateTime _lastStatsRefresh = DateTime.MinValue;
    private bool _initialized;
    private int _settingsMessageVersion;

    private string _dailyLimitText = "120";
    private string _warningMinutesText = "5";
    private bool _weeklyLimitEnabled;
    private string _weeklyLimitText = "600";
    private bool _enforceLimit = true;
    private bool _soundEnabled = true;
    private bool _startWithWindows = true;
    private bool _minimizeToTray = true;
    private bool _showGameOverlay;
    private bool _overlayOnlyFullscreen = true;
    private int _themeModeIndex;
    private int _languageModeIndex;
    private string _settingsMessage = string.Empty;
    private bool _isSettingsError;

    public MainViewModel(
        ConfigService config,
        UsageService usage,
        GameDiscoveryService library,
        GameMonitor monitor,
        ParentalService parental,
        Dispatcher dispatcher)
    {
        _config = config;
        _usage = usage;
        _library = library;
        _monitor = monitor;
        _parental = parental;
        _dispatcher = dispatcher;
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += (_, _) => OnTimerTick();
        var scanSeconds = 300;
        var scanOverride = Environment.GetEnvironmentVariable("GAMETIMEGUARD_SCAN_SECONDS");
        if (int.TryParse(scanOverride, out var parsedSeconds))
        {
            scanSeconds = Math.Clamp(parsedSeconds, 5, 3600);
        }

        _scanTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(scanSeconds)
        };
        _scanTimer.Tick += async (_, _) => await BackgroundScanAsync();
        Log.Info($"后台扫描间隔：{scanSeconds} 秒。");
    }

    public event EventHandler? SettingsSaved;
    public event Action<int>? GamesDiscovered;

    public ObservableCollection<GameRowViewModel> Games { get; } = new();
    public ObservableCollection<TodayGameRowViewModel> TodayGames { get; } = new();
    public ObservableCollection<DayBarViewModel> WeekBars { get; } = new();
    public ObservableCollection<string> ExtraScanRoots { get; } = new();
    public ObservableCollection<GameTimeWindowRule> TimeWindowRules { get; } = new();

    /// <summary>UI callback: returns true after the settings password is verified.</summary>
    public Func<bool>? ConfirmGameLibraryChange { get; set; }

    public string TodayClockText { get => _todayClockText; private set => SetProperty(ref _todayClockText, value); }
    public string TodayFriendlyText { get => _todayFriendlyText; private set => SetProperty(ref _todayFriendlyText, value); }
    public string LimitText { get => _limitText; private set => SetProperty(ref _limitText, value); }
    public string RemainingCaption { get => _remainingCaption; private set => SetProperty(ref _remainingCaption, value); }
    public string RemainingText { get => _remainingText; private set => SetProperty(ref _remainingText, value); }
    public double ProgressPercent { get => _progressPercent; private set => SetProperty(ref _progressPercent, value); }
    public Brush ProgressBrush { get => _progressBrush; private set => SetProperty(ref _progressBrush, value); }
    public string WeekSummaryText { get => _weekSummaryText; private set => SetProperty(ref _weekSummaryText, value); }
    public string WeekLimitSummary { get => _weekLimitSummary; private set => SetProperty(ref _weekLimitSummary, value); }
    public bool IsLocked { get => _isLocked; private set => SetProperty(ref _isLocked, value); }
    public string LimitBannerText { get => _limitBannerText; private set => SetProperty(ref _limitBannerText, value); }
    public string StatusTitle { get => _statusTitle; private set => SetProperty(ref _statusTitle, value); }
    public string StatusDetail { get => _statusDetail; private set => SetProperty(ref _statusDetail, value); }
    public string StatusGlyph { get => _statusGlyph; private set => SetProperty(ref _statusGlyph, value); }
    public Brush StatusBrush { get => _statusBrush; private set => SetProperty(ref _statusBrush, value); }
    public string StatusChipText { get => _statusChipText; private set => SetProperty(ref _statusChipText, value); }
    public string TodayDateText { get => _todayDateText; private set => SetProperty(ref _todayDateText, value); }
    public string WeekRangeText { get => _weekRangeText; private set => SetProperty(ref _weekRangeText, value); }
    public string GamesSummaryText { get => _gamesSummaryText; private set => SetProperty(ref _gamesSummaryText, value); }
    public bool HasGames { get => _hasGames; private set => SetProperty(ref _hasGames, value); }
    public bool HasTodayGames { get => _hasTodayGames; private set => SetProperty(ref _hasTodayGames, value); }
    public string RefreshMessage { get => _refreshMessage; private set => SetProperty(ref _refreshMessage, value); }
    public string WeekTotalText { get => _weekTotalText; private set => SetProperty(ref _weekTotalText, value); }
    public string AverageText { get => _averageText; private set => SetProperty(ref _averageText, value); }
    public string BestDayText { get => _bestDayText; private set => SetProperty(ref _bestDayText, value); }
    public string DataDirectory => AppPaths.Root;
    public string VersionText => "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.0") +
                                (LanguageService.IsEnglishMode ? " · Personal" : " · 自律版");

    public bool IsRefreshing
    {
        get => _isRefreshing;
        private set
        {
            if (SetProperty(ref _isRefreshing, value))
            {
                OnPropertyChanged(nameof(IsNotRefreshing));
                OnPropertyChanged(nameof(RefreshButtonText));
            }
        }
    }

    public bool IsNotRefreshing => !IsRefreshing;
    public string RefreshButtonText => IsRefreshing ? LanguageService.T("扫描中…") : LanguageService.T("刷新游戏库");

    public string DailyLimitText { get => _dailyLimitText; set => SetProperty(ref _dailyLimitText, value); }
    public string WarningMinutesText { get => _warningMinutesText; set => SetProperty(ref _warningMinutesText, value); }
    public bool WeeklyLimitEnabled { get => _weeklyLimitEnabled; set => SetProperty(ref _weeklyLimitEnabled, value); }
    public string WeeklyLimitText { get => _weeklyLimitText; set => SetProperty(ref _weeklyLimitText, value); }
    public bool EnforceLimit { get => _enforceLimit; set => SetProperty(ref _enforceLimit, value); }
    public bool SoundEnabled { get => _soundEnabled; set => SetProperty(ref _soundEnabled, value); }
    public bool StartWithWindows { get => _startWithWindows; set => SetProperty(ref _startWithWindows, value); }
    public bool MinimizeToTray { get => _minimizeToTray; set => SetProperty(ref _minimizeToTray, value); }
    public bool ShowGameOverlay { get => _showGameOverlay; set => SetProperty(ref _showGameOverlay, value); }
    public bool OverlayOnlyFullscreen
    {
        get => _overlayOnlyFullscreen;
        set => SetProperty(ref _overlayOnlyFullscreen, value);
    }

    /// <summary>0=follow system, 1=light, 2=dark.</summary>
    public int ThemeModeIndex
    {
        get => _themeModeIndex;
        set => SetProperty(ref _themeModeIndex, value);
    }

    /// <summary>0=follow system, 1=Chinese, 2=English.</summary>
    public int LanguageModeIndex
    {
        get => _languageModeIndex;
        set => SetProperty(ref _languageModeIndex, value);
    }
    public string SettingsMessage { get => _settingsMessage; private set => SetProperty(ref _settingsMessage, value); }
    public bool IsSettingsError { get => _isSettingsError; private set => SetProperty(ref _isSettingsError, value); }
    public Brush SettingsMessageBrush => IsSettingsError ? UiBrushes.Red : UiBrushes.Green;

    public bool IsGuardServiceAvailable => _parental.ServiceAvailable;
    public bool IsParentalEnabled => _parental.Enabled;
    public bool IsParentalLocked => _parental.Enabled && _parental.Locked;
    public bool IsParentEditable => _parental.IsEditable;
    public bool ShowGuardInstall => !_parental.ServiceAvailable;
    public bool ShowParentalEnable => _parental.ServiceAvailable && !_parental.Enabled;
    public bool ShowParentalUnlock => _parental.ServiceAvailable && _parental.Enabled && _parental.Locked;
    public bool ShowParentalManage => _parental.ServiceAvailable && _parental.Enabled && !_parental.Locked;

    public string ParentalStatusText
    {
        get
        {
            if (!_parental.ServiceAvailable)
            {
                return _parental.Enabled
                    ? LanguageService.T("守护服务未运行，家长控制处于锁定保护状态。请以管理员身份启动守护服务。")
                    : LanguageService.T("守护服务未安装或未运行。安装后才能真正防止被强制关闭。");
            }

            if (!_parental.Enabled) return LanguageService.T("未启用。启用后，修改设置、停用游戏和退出都使用设置密码。");
            if (_parental.Locked) return LanguageService.T("已启用 · 当前已锁定。修改设置和退出需要设置密码。");
            var minutes = Math.Max(0, (int)Math.Ceiling((_parental.UnlockUntil - DateTime.Now).TotalMinutes));
            return LanguageService.IsEnglishMode
                ? $"Enabled · unlocked for about {minutes} minutes before auto-lock."
                : $"已启用 · 家长已解锁，约 {minutes} 分钟后自动锁定。";
        }
    }

    public string GuardianStatusText => _parental.ServiceAvailable
        ? LanguageService.T("守护服务：运行中") +
          (string.IsNullOrWhiteSpace(_parental.Status?.Version) ? string.Empty : " v" + _parental.Status!.Version)
        : LanguageService.T("守护服务：未运行");

    public void RefreshLocalization()
    {
        ReloadGames();
        RefreshLive();
        RefreshStats(force: true);
        OnPropertyChanged(string.Empty);
    }

    public void RefreshParental()
    {
        _parental.Refresh();
        OnPropertyChanged(nameof(IsGuardServiceAvailable));
        OnPropertyChanged(nameof(IsParentalEnabled));
        OnPropertyChanged(nameof(IsParentalLocked));
        OnPropertyChanged(nameof(IsParentEditable));
        OnPropertyChanged(nameof(ShowGuardInstall));
        OnPropertyChanged(nameof(ShowParentalEnable));
        OnPropertyChanged(nameof(ShowParentalUnlock));
        OnPropertyChanged(nameof(ShowParentalManage));
        OnPropertyChanged(nameof(ParentalStatusText));
        OnPropertyChanged(nameof(GuardianStatusText));
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        RefreshParental();
        LoadSettingsFromConfig();
        ReloadGames();
        RefreshLive();
        RefreshStats(force: true);
        _timer.Start();
        await RefreshLibraryAsync();
        _scanTimer?.Start();
    }

    public async Task BackgroundScanAsync()
    {
        if (IsRefreshing || _backgroundScanning) return;
        _backgroundScanning = true;
        try
        {
            Log.Info(LanguageService.T("开始后台扫描。"));
            var summary = await _library.RefreshAsync();
            Log.Info($"后台扫描完成，新增 {summary.Added} 个。");
            if (summary.Added <= 0) return;

            ReloadGames();
            RefreshLive();
            RefreshStats(force: true);
            RefreshMessage = $"后台扫描发现 {summary.Added} 个新游戏，已自动加入监控";
            GamesDiscovered?.Invoke(summary.Added);
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("后台扫描游戏失败。"), ex);
        }
        finally
        {
            _backgroundScanning = false;
        }
    }

    public async Task RefreshLibraryAsync()
    {
        if (IsRefreshing) return;
        IsRefreshing = true;
        RefreshMessage = LanguageService.T("正在扫描 Steam / Epic / 战网 / Xbox …");

        try
        {
            var summary = await _library.RefreshAsync();
            ReloadGames();
            RefreshLive();
            RefreshStats(force: true);

            var errorText = summary.Errors.Count == 0
                ? string.Empty
                : "；" + string.Join("；", summary.Errors.Take(2));
            var countText = string.Join(" · ", summary.ProviderCounts
                .Where(pair => pair.Value > 0)
                .Select(pair => $"{pair.Key} {pair.Value}"));
            var countSuffix = countText.Length == 0 ? string.Empty : $"（{countText}）";
            RefreshMessage = summary.Added > 0
                ? $"扫描完成 · 新增 {summary.Added} 个{countSuffix}{errorText}"
                : $"扫描完成 · 游戏库已是最新{countSuffix}{errorText}";
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("刷新游戏库失败。"), ex);
            RefreshMessage = LanguageService.T("扫描失败：") + ex.Message;
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    public void ReloadGames()
    {
        var config = _config.Snapshot();
        Games.Clear();
        foreach (var game in config.Games
                     .OrderByDescending(g => g.Enabled)
                     .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Games.Add(new GameRowViewModel(game, OnGameEnabledChanged));
        }

        HasGames = Games.Count > 0;
        var enabled = Games.Count(g => g.Enabled);
        GamesSummaryText = Games.Count == 0
            ? LanguageService.T("尚未添加游戏")
            : LanguageService.IsEnglishMode
                ? $"{Games.Count} games · {enabled} enabled"
                : $"共 {Games.Count} 个游戏 · {enabled} 个启用";
        RefreshMessage = Games.Count == 0 ? LanguageService.T("没有发现游戏，可以手动添加 exe。") : RefreshMessage;
    }

    public void AddManualGame(string path)
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return;
        }

        var game = _library.AddManual(path);
        ReloadGames();
        RefreshLive();
        RefreshMessage = LanguageService.IsEnglishMode
            ? $"Added: {game.Name}"
            : $"已添加：{game.Name}";
    }

    public void RemoveGame(GameRowViewModel row)
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return;
        }

        if (!row.CanRemove) return;
        _library.Remove(row.Id);
        ReloadGames();
        RefreshLive();
        RefreshMessage = LanguageService.IsEnglishMode
            ? $"Removed: {row.Name}"
            : $"已移除：{row.Name}";
    }

    public bool ResetOverlayPosition()
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return false;
        }

        _config.Update(config =>
        {
            config.OverlayLeft = -1;
            config.OverlayTop = -1;
        });
        SetSettingsMessage(LanguageService.T("悬浮窗位置已重置。"), error: false);
        return true;
    }

    public void SaveSettings()
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return;
        }

        if (!int.TryParse(DailyLimitText.Trim(), out var daily) || daily < 0 || daily > 1440)
        {
            SetSettingsMessage(LanguageService.T("每日限额请输入 0–1440 分钟（0 表示不限）。"), error: true);
            return;
        }

        if (!int.TryParse(WarningMinutesText.Trim(), out var warning) || warning < 1 || warning > 120)
        {
            SetSettingsMessage(LanguageService.T("提前提醒请输入 1–120 分钟。"), error: true);
            return;
        }

        if (daily > 0 && warning >= daily)
        {
            SetSettingsMessage(LanguageService.T("提前提醒必须小于每日限额。"), error: true);
            return;
        }

        var weekly = 600;
        if (WeeklyLimitEnabled &&
            (!int.TryParse(WeeklyLimitText.Trim(), out weekly) || weekly < 1 || weekly > 10080))
        {
            SetSettingsMessage(LanguageService.T("每周限额请输入 1–10080 分钟。"), error: true);
            return;
        }

        _config.Update(config =>
        {
            config.DailyLimitMinutes = daily;
            config.WarningMinutes = warning;
            config.WeeklyLimitEnabled = WeeklyLimitEnabled;
            config.WeeklyLimitMinutes = weekly;
            config.EnforceLimit = EnforceLimit;
            config.SoundEnabled = SoundEnabled;
            config.StartWithWindows = StartWithWindows;
            config.MinimizeToTray = MinimizeToTray;
            config.ShowGameOverlay = ShowGameOverlay;
            config.OverlayOnlyFullscreen = OverlayOnlyFullscreen;
            config.ThemeMode = ThemeModeIndex switch
            {
                1 => "Light",
                2 => "Dark",
                _ => "System"
            };

        });

        LoadSettingsFromConfig();
        SetSettingsMessage(LanguageService.T("设置已保存，立即生效。"), error: false);
        SettingsSaved?.Invoke(this, EventArgs.Empty);
        RefreshLive();
    }

    private static string LocalizeStatusDetail(MonitorState state)
    {
        if (!LanguageService.IsEnglishMode) return state.StatusDetail;
        if (state.CurrentGame != null)
        {
            return $"{state.CurrentGame.Name} · Only foreground game time is counted.";
        }

        if (!string.IsNullOrWhiteSpace(state.ExcludedReason))
        {
            return $"{LanguageService.T(state.ExcludedReason)} · Only a foreground game window is timed.";
        }

        if (!string.IsNullOrWhiteSpace(state.RunningGameName))
        {
            return $"{state.RunningGameName} · Switch back to the game window to continue timing.";
        }

        return LanguageService.T(state.StatusDetail);
    }

    public void RefreshLive()
    {
        try
        {
            var now = DateTime.Now;
            var config = _config.Snapshot();
            var status = _usage.GetLimitStatus(config, now);
            var state = _monitor.CurrentState;

            TodayClockText = TimeFormat.Clock(status.TodaySeconds);
            TodayFriendlyText = TimeFormat.Friendly(status.TodaySeconds);
            LimitText = status.DailyLimitEnabled
                ? (LanguageService.IsEnglishMode
                    ? $"Daily limit {TimeFormat.Friendly(status.DailyLimitSeconds)}"
                    : $"每日限额 {TimeFormat.Friendly(status.DailyLimitSeconds)}")
                : LanguageService.T("每日不限时");
            IsLocked = status.IsLocked;
            ProgressPercent = status.ProgressPercent;
            ProgressBrush = status.IsLocked || status.ProgressPercent >= 85
                ? UiBrushes.Red
                : status.ProgressPercent >= 65 ? UiBrushes.Amber : UiBrushes.Accent;

            if (status.IsLocked)
            {
                RemainingCaption = status.Kind == LimitKind.Weekly ? LanguageService.T("本周剩余") : LanguageService.T("今日剩余");
                RemainingText = LanguageService.T("已用完");
                LimitBannerText = status.Kind == LimitKind.Weekly
                    ? (LanguageService.IsEnglishMode
                        ? $"Weekly limit used up. Resets at {status.ResetAt:M/d HH:mm}"
                        : $"本周额度已用完，将在 {status.ResetAt:M月d日 HH:mm} 自动重置")
                    : (LanguageService.IsEnglishMode
                        ? $"Today's limit used up. Resets at {status.ResetAt:HH:mm}"
                        : $"今日额度已用完，将在 {status.ResetAt:HH:mm} 自动重置");
            }
            else
            {
                RemainingCaption = LanguageService.T("今日剩余");
                RemainingText = double.IsInfinity(status.RemainingSeconds) ||
                                status.RemainingSeconds >= int.MaxValue
                    ? LanguageService.T("不限额")
                    : TimeFormat.Remaining(status.RemainingSeconds);
                LimitBannerText = string.Empty;
            }

            WeekSummaryText = LanguageService.IsEnglishMode
                ? $"Week {TimeFormat.Friendly(status.WeekSeconds)}"
                : $"本周已玩 {TimeFormat.Friendly(status.WeekSeconds)}";
            WeekLimitSummary = status.WeeklyEnabled
                ? (LanguageService.IsEnglishMode
                    ? $"{TimeFormat.Friendly(status.WeeklyLimitSeconds)} / wk"
                    : $"每周限额 {TimeFormat.Friendly(status.WeeklyLimitSeconds)}")
                : LanguageService.T("未开启每周限额");

            TodayDateText = LanguageService.IsEnglishMode
                ? now.ToString("MMM d, dddd", CultureInfo.GetCultureInfo("en-US"))
                : now.ToString("M月d日 dddd", CultureInfo.GetCultureInfo("zh-CN"));
            WeekRangeText = $"{now.AddDays(-6):M/d} - {now:M/d}";

            if (state == null || state.UpdatedAt == default)
            {
                StatusTitle = LanguageService.T("正在启动");
                StatusDetail = LanguageService.T("正在读取游戏库…");
                StatusGlyph = "\uE823";
                StatusBrush = UiBrushes.Gray;
                StatusChipText = LanguageService.T("守护中");
            }
            else
            {
                StatusTitle = LanguageService.T(state.StatusTitle);
                StatusDetail = LocalizeStatusDetail(state);
                IsLocked = state.IsLocked || status.IsLocked;
                StatusGlyph = state.IsLocked
                    ? "\uE72E"
                    : state.IsTracking ? "\uE7FC"
                    : !string.IsNullOrWhiteSpace(state.ExcludedReason) ? "\uE895"
                    : "\uE823";
                StatusBrush = state.IsLocked
                    ? UiBrushes.Red
                    : state.IsTracking ? UiBrushes.Green
                    : !string.IsNullOrWhiteSpace(state.ExcludedReason) ? UiBrushes.Amber
                    : UiBrushes.Gray;
                StatusChipText = state.IsLocked ? LanguageService.T("额度已用完")
                    : state.IsTracking ? LanguageService.T("计时中")
                    : !string.IsNullOrWhiteSpace(state.ExcludedReason) ? LanguageService.T("不计时")
                    : LanguageService.T("守护中");
            }

            SyncGames(config, status, now);
            if (now - _lastStatsRefresh > TimeSpan.FromSeconds(5))
            {
                RefreshStats();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("刷新界面数据失败。"), ex);
        }
    }

    public void RefreshStats(bool force = false)
    {
        if (!force && DateTime.Now - _lastStatsRefresh < TimeSpan.FromSeconds(4)) return;
        _lastStatsRefresh = DateTime.Now;

        var config = _config.Snapshot();
        var now = DateTime.Now;
        var days = _usage.GetRecentDays(now, 7);
        var limitSeconds = Math.Max(0, config.DailyLimitMinutes) * 60d;
        var maxSeconds = days.Count == 0 ? 0 : days.Max(d => d.TotalSeconds);
        var scale = Math.Max(1, Math.Max(limitSeconds, maxSeconds));

        WeekBars.Clear();
        foreach (var day in days)
        {
            var date = DateTime.ParseExact(day.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var height = day.TotalSeconds <= 0
                ? 2
                : Math.Clamp(day.TotalSeconds / scale * 150, 6, 150);
            var share = limitSeconds > 0
                ? Math.Clamp(day.TotalSeconds / limitSeconds * 100, 0, 100)
                : 0;
            WeekBars.Add(new DayBarViewModel
            {
                Date = date,
                DayLabel = WeekdayName(date),
                DateLabel = date.ToString("M/d"),
                Seconds = day.TotalSeconds,
                BarHeight = height,
                TotalText = TimeFormat.Friendly(day.TotalSeconds),
                MinutesText = ((int)Math.Floor(day.TotalSeconds / 60)).ToString(CultureInfo.InvariantCulture),
                PercentText = $"{share:0}%",
                SharePercent = share,
                IsToday = date.Date == now.Date
            });
        }

        var total = days.Sum(d => d.TotalSeconds);
        WeekTotalText = TimeFormat.Friendly(total);
        AverageText = TimeFormat.Friendly(total / 7d);
        var best = days.OrderByDescending(d => d.TotalSeconds).FirstOrDefault();
        if (best == null || best.TotalSeconds <= 0)
        {
            BestDayText = LanguageService.T("暂无记录");
        }
        else
        {
            var date = DateTime.ParseExact(best.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            BestDayText = $"{date:M/d} · {TimeFormat.Friendly(best.TotalSeconds)}";
        }
    }

    public void LoadSettingsFromConfig()
    {
        var config = _config.Snapshot();
        DailyLimitText = config.DailyLimitMinutes.ToString(CultureInfo.InvariantCulture);
        WarningMinutesText = config.WarningMinutes.ToString(CultureInfo.InvariantCulture);
        WeeklyLimitEnabled = config.WeeklyLimitEnabled;
        WeeklyLimitText = config.WeeklyLimitMinutes.ToString(CultureInfo.InvariantCulture);
        EnforceLimit = config.EnforceLimit;
        SoundEnabled = config.SoundEnabled;
        StartWithWindows = StartupManager.IsEnabled();
        MinimizeToTray = config.MinimizeToTray;
        ShowGameOverlay = config.ShowGameOverlay;
        OverlayOnlyFullscreen = config.OverlayOnlyFullscreen;
        ThemeModeIndex = config.ThemeMode switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0
        };
        LanguageModeIndex = config.LanguageMode switch
        {
            "Chinese" => 1,
            "English" => 2,
            _ => 0
        };

        ExtraScanRoots.Clear();
        foreach (var root in config.ExtraScanRoots) ExtraScanRoots.Add(root);

        TimeWindowRules.Clear();
        foreach (var rule in config.TimeWindowRules) TimeWindowRules.Add(rule.Clone());
    }

    public bool AddTimeWindow(GameDayKind dayKind, string start, string end)
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return false;
        }

        if (!TryParseClock(start, out var startText) ||
            !TryParseClock(end, out var endText) ||
            string.Equals(startText, endText, StringComparison.Ordinal))
        {
            SetSettingsMessage(LanguageService.T("时段格式应为 HH:mm，且开始和结束不能相同。"), error: true);
            return false;
        }

        var rule = new GameTimeWindowRule
        {
            Id = Guid.NewGuid().ToString("N"),
            DayKind = dayKind,
            Start = startText,
            End = endText,
            Enabled = true
        };
        _config.Update(config => config.TimeWindowRules.Add(rule));
        LoadSettingsFromConfig();
        SetSettingsMessage(LanguageService.T("限制时段已添加。"), error: false);
        return true;
    }

    public bool RemoveTimeWindow(string id)
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return false;
        }

        _config.Update(config => config.TimeWindowRules.RemoveAll(r => r.Id == id));
        LoadSettingsFromConfig();
        SetSettingsMessage(LanguageService.T("限制时段已移除。"), error: false);
        return true;
    }

    private static bool TryParseClock(string value, out string normalized)
    {
        normalized = string.Empty;
        if (!DateTime.TryParseExact(
                (value ?? string.Empty).Trim(),
                new[] { "H:mm", "HH:mm" },
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            return false;
        }

        normalized = parsed.ToString("HH:mm", CultureInfo.InvariantCulture);
        return true;
    }

    public bool AddExtraScanRoot(string path)
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return false;
        }

        try
        {
            var full = Path.GetFullPath(path);
            if (full.Length == 3 && full[1] == ':' && full[2] == '\\')
            {
                // keep the trailing slash for a drive root
            }
            else
            {
                full = full.TrimEnd('\\', '/');
            }

            if (!Directory.Exists(full))
            {
                SetSettingsMessage(LanguageService.T("目录不存在或当前不可用。"), error: true);
                return false;
            }

            if (ExtraScanRoots.Any(r => string.Equals(r, full, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            _config.Update(c => c.ExtraScanRoots.Add(full));
            LoadSettingsFromConfig();
            RefreshMessage = LanguageService.T("已添加后台扫描目录：") + full;
            return true;
        }
        catch (Exception ex)
        {
            SetSettingsMessage(LanguageService.T("添加目录失败：") + ex.Message, error: true);
            return false;
        }
    }

    public bool RemoveExtraScanRoot(string path)
    {
        if (!IsParentEditable)
        {
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return false;
        }

        _config.Update(c => c.ExtraScanRoots.RemoveAll(r =>
            string.Equals(r, path, StringComparison.OrdinalIgnoreCase)));
        LoadSettingsFromConfig();
        RefreshMessage = LanguageService.T("已移除后台扫描目录：") + path;
        return true;
    }

    private void OnGameEnabledChanged(GameRowViewModel row, bool enabled)
    {
        if (enabled && !IsParentEditable)
        {
            row.Game.Enabled = false;
            ReloadGames();
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return;
        }

        // Disabling monitoring is the bypass path: require the settings password.
        if (!enabled &&
            (ConfirmGameLibraryChange == null || !ConfirmGameLibraryChange()))
        {
            ReloadGames();
            RefreshLive();
            return;
        }

        if (!IsParentEditable)
        {
            row.Game.Enabled = true;
            ReloadGames();
            SetSettingsMessage(LanguageService.T("家长控制已锁定，请先输入设置密码解锁。"), error: true);
            return;
        }

        _library.SetEnabled(row.Id, enabled);
        var enabledCount = Games.Count(g => g.Enabled);
        GamesSummaryText = Games.Count == 0
            ? LanguageService.T("尚未添加游戏")
            : LanguageService.IsEnglishMode
                ? $"{Games.Count} games · {enabledCount} enabled"
                : $"共 {Games.Count} 个游戏 · {enabledCount} 个启用";
    }

    private void SyncGames(AppConfig config, LimitStatus status, DateTime now)
    {
        var secondsById = _usage.GetTodayGameSeconds(now);
        var gameById = config.Games.ToDictionary(g => g.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var row in Games)
        {
            row.TodayText = secondsById.TryGetValue(row.Id, out var seconds) && seconds > 0
                ? (seconds < 60 ? LanguageService.T("不到 1 分钟") : TimeFormat.Friendly(seconds))
                : LanguageService.T("0 分钟");
        }

        var games = secondsById
            .Where(pair => pair.Value > 0 && gameById.ContainsKey(pair.Key))
            .OrderByDescending(pair => pair.Value)
            .Take(6)
            .ToList();

        var key = string.Join("|", games.Select(pair => pair.Key));
        if (key != _todayGameIds)
        {
            _todayGameIds = key;
            TodayGames.Clear();
            foreach (var pair in games)
            {
                var game = gameById[pair.Key];
                var row = new TodayGameRowViewModel(game.Id, game.Name, game.SourceLabel);
                row.Update(pair.Value, status.TodaySeconds);
                TodayGames.Add(row);
            }
        }
        else
        {
            var total = status.TodaySeconds;
            foreach (var row in TodayGames)
            {
                if (secondsById.TryGetValue(row.Id, out var seconds)) row.Update(seconds, total);
            }
        }

        HasTodayGames = TodayGames.Count > 0;
    }

    private void OnTimerTick()
    {
        _tickCount++;
        RefreshLive();
        if (_tickCount % 5 == 0)
        {
            RefreshStats(force: true);
            RefreshParental();
        }
    }

    private void SetSettingsMessage(string message, bool error)
    {
        SettingsMessage = message;
        IsSettingsError = error;
        OnPropertyChanged(nameof(SettingsMessageBrush));

        var version = ++_settingsMessageVersion;
        _ = Task.Delay(5000).ContinueWith(_ =>
        {
            _dispatcher.BeginInvoke(() =>
            {
                if (version == _settingsMessageVersion) SettingsMessage = string.Empty;
            });
        });
    }

    private static string WeekdayName(DateTime date)
    {
        return date.DayOfWeek switch
        {
            DayOfWeek.Monday => LanguageService.T("周一"),
            DayOfWeek.Tuesday => LanguageService.T("周二"),
            DayOfWeek.Wednesday => LanguageService.T("周三"),
            DayOfWeek.Thursday => LanguageService.T("周四"),
            DayOfWeek.Friday => LanguageService.T("周五"),
            DayOfWeek.Saturday => LanguageService.T("周六"),
            _ => LanguageService.T("周日")
        };
    }

    public void Dispose()
    {
        _timer.Stop();
        _scanTimer?.Stop();
    }
}
