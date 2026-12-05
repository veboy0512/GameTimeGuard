namespace GameTimeGuard.Models;

public sealed class AppConfig
{
    public int Version { get; set; } = 1;

    /// <summary>Daily limit in minutes. 0 means unlimited.</summary>
    public int DailyLimitMinutes { get; set; } = 120;

    /// <summary>Show a warning when this many minutes remain.</summary>
    public int WarningMinutes { get; set; } = 5;

    public bool WeeklyLimitEnabled { get; set; }
    public int WeeklyLimitMinutes { get; set; } = 600;

    /// <summary>Close games and block relaunches once a limit is reached.</summary>
    public bool EnforceLimit { get; set; } = true;

    public bool SoundEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>Last known parental state. The guard service is authoritative.</summary>
    public bool ParentalEnabled { get; set; }

    /// <summary>Additional folders (for example a removable drive) scanned in the background.</summary>
    public List<string> ExtraScanRoots { get; set; } = new();

    /// <summary>Games removed by the user; discovery must not add them again.</summary>
    public List<string> IgnoredGameIds { get; set; } = new();

    /// <summary>Show a small draggable remaining-time overlay while a game is in the foreground.</summary>
    public bool ShowGameOverlay { get; set; }

    /// <summary>Only show the overlay when the game window covers a monitor.</summary>
    public bool OverlayOnlyFullscreen { get; set; } = true;

    /// <summary>Saved overlay position in WPF device-independent pixels; -1 means default.</summary>
    public double OverlayLeft { get; set; } = -1;

    public double OverlayTop { get; set; } = -1;

    /// <summary>0 none, 1 left, 2 right, 3 top, 4 bottom.</summary>
    public int OverlayDockEdge { get; set; }

    public double OverlayDockOffset { get; set; }

    /// <summary>PBKDF2 hash/salt for the settings/exit password. Empty means the built-in default.</summary>
    public string SettingsPasswordHash { get; set; } = string.Empty;

    public string SettingsPasswordSalt { get; set; } = string.Empty;

    /// <summary>System, Light or Dark.</summary>
    public string ThemeMode { get; set; } = "System";

    /// <summary>System, Chinese or English.</summary>
    public string LanguageMode { get; set; } = "System";

    /// <summary>Recurring no-game windows (for example 22:00–06:00).</summary>
    public List<GameTimeWindowRule> TimeWindowRules { get; set; } = new();

    /// <summary>Holiday dates (yyyy-MM-dd) downloaded from the online calendar.</summary>
    public List<string> HolidayDates { get; set; } = new();

    /// <summary>Make-up workdays (yyyy-MM-dd) downloaded from the online calendar.</summary>
    public List<string> WorkdayDates { get; set; } = new();

    public int CalendarYear { get; set; }
    public DateTime CalendarUpdatedUtc { get; set; }

    public List<GameInfo> Games { get; set; } = new();
    public DateTime? LastDiscoveryUtc { get; set; }

    public AppConfig Clone()
    {
        return new AppConfig
        {
            Version = Version,
            DailyLimitMinutes = DailyLimitMinutes,
            WarningMinutes = WarningMinutes,
            WeeklyLimitEnabled = WeeklyLimitEnabled,
            WeeklyLimitMinutes = WeeklyLimitMinutes,
            EnforceLimit = EnforceLimit,
            SoundEnabled = SoundEnabled,
            StartWithWindows = StartWithWindows,
            MinimizeToTray = MinimizeToTray,
            ParentalEnabled = ParentalEnabled,
            ExtraScanRoots = new List<string>(ExtraScanRoots ?? new List<string>()),
            IgnoredGameIds = new List<string>(IgnoredGameIds ?? new List<string>()),
            ShowGameOverlay = ShowGameOverlay,
            OverlayOnlyFullscreen = OverlayOnlyFullscreen,
            OverlayLeft = OverlayLeft,
            OverlayTop = OverlayTop,
            OverlayDockEdge = OverlayDockEdge,
            OverlayDockOffset = OverlayDockOffset,
            SettingsPasswordHash = SettingsPasswordHash,
            SettingsPasswordSalt = SettingsPasswordSalt,
            ThemeMode = ThemeMode,
            LanguageMode = LanguageMode,
            TimeWindowRules = TimeWindowRules.Select(r => r.Clone()).ToList(),
            HolidayDates = new List<string>(HolidayDates ?? new List<string>()),
            WorkdayDates = new List<string>(WorkdayDates ?? new List<string>()),
            CalendarYear = CalendarYear,
            CalendarUpdatedUtc = CalendarUpdatedUtc,
            Games = Games.Select(g => g.Clone()).ToList(),
            LastDiscoveryUtc = LastDiscoveryUtc
        };
    }

    public void Normalize()
    {
        DailyLimitMinutes = Math.Clamp(DailyLimitMinutes, 0, 1440);
        WarningMinutes = Math.Clamp(WarningMinutes, 1, 120);
        if (DailyLimitMinutes > 0 && WarningMinutes >= DailyLimitMinutes)
        {
            WarningMinutes = Math.Max(1, DailyLimitMinutes - 1);
        }

        WeeklyLimitMinutes = Math.Clamp(WeeklyLimitMinutes, 1, 10080);
        if (Games == null) Games = new List<GameInfo>();
        if (ExtraScanRoots == null) ExtraScanRoots = new List<string>();
        ExtraScanRoots = ExtraScanRoots
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(NormalizeScanRoot)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .ToList();
        if (IgnoredGameIds == null) IgnoredGameIds = new List<string>();
        IgnoredGameIds = IgnoredGameIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(500)
            .ToList();
        if (TimeWindowRules == null) TimeWindowRules = new List<GameTimeWindowRule>();
        TimeWindowRules = TimeWindowRules
            .Where(rule => rule != null)
            .Select(NormalizeTimeWindow)
            .OfType<GameTimeWindowRule>()
            .Take(50)
            .ToList();
        HolidayDates = NormalizeDateList(HolidayDates);
        WorkdayDates = NormalizeDateList(WorkdayDates);
        CalendarYear = CalendarYear is < 2000 or > 2100 ? 0 : CalendarYear;
        if (double.IsNaN(OverlayLeft) || double.IsInfinity(OverlayLeft) ||
            OverlayLeft < -10000 || OverlayLeft > 100000)
        {
            OverlayLeft = -1;
        }

        if (double.IsNaN(OverlayTop) || double.IsInfinity(OverlayTop) ||
            OverlayTop < -10000 || OverlayTop > 100000)
        {
            OverlayTop = -1;
        }

        OverlayDockEdge = OverlayDockEdge is < 0 or > 4 ? 0 : OverlayDockEdge;
        if (double.IsNaN(OverlayDockOffset) || double.IsInfinity(OverlayDockOffset))
        {
            OverlayDockOffset = 0;
        }

        SettingsPasswordHash = (SettingsPasswordHash ?? string.Empty).Trim();
        SettingsPasswordSalt = (SettingsPasswordSalt ?? string.Empty).Trim();
        if (SettingsPasswordHash.Length == 0 || SettingsPasswordSalt.Length == 0)
        {
            SettingsPasswordHash = string.Empty;
            SettingsPasswordSalt = string.Empty;
        }

        ThemeMode = (ThemeMode ?? string.Empty).Trim();
        if (!string.Equals(ThemeMode, "Light", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(ThemeMode, "Dark", StringComparison.OrdinalIgnoreCase))
        {
            ThemeMode = "System";
        }

        LanguageMode = (LanguageMode ?? string.Empty).Trim();
        if (!string.Equals(LanguageMode, "Chinese", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(LanguageMode, "English", StringComparison.OrdinalIgnoreCase))
        {
            LanguageMode = "System";
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<GameInfo>(Games.Count);
        foreach (var game in Games)
        {
            if (game == null) continue;
            game.Name = (game.Name ?? string.Empty).Trim();
            game.Id = (game.Id ?? string.Empty).Trim();
            game.InstallDirectory = (game.InstallDirectory ?? string.Empty).Trim().TrimEnd('\\', '/');
            game.MainExecutable = string.IsNullOrWhiteSpace(game.MainExecutable)
                ? null
                : game.MainExecutable!.Trim();
            game.Executables ??= new List<string>();
            game.Executables = game.Executables
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (game.Id.Length == 0)
            {
                game.Id = Guid.NewGuid().ToString("N");
            }

            if (game.Name.Length == 0)
            {
                game.Name = string.IsNullOrWhiteSpace(game.MainExecutable)
                    ? "未命名游戏"
                    : Path.GetFileNameWithoutExtension(game.MainExecutable);
            }

            if (seen.Add(game.Id))
            {
                clean.Add(game);
            }
        }

        Games = clean;
    }

    private static string NormalizeScanRoot(string path)
    {
        var value = path.Trim().Trim('"');
        try
        {
            var full = Path.GetFullPath(value);
            if (full.Length == 3 && full[1] == ':' && full[2] == '\\') return full;
            return full.TrimEnd('\\', '/');
        }
        catch
        {
            return value.TrimEnd('\\', '/');
        }
    }

    private static GameTimeWindowRule? NormalizeTimeWindow(GameTimeWindowRule rule)
    {
        if (!TryNormalizeTime(rule.Start, out var start) ||
            !TryNormalizeTime(rule.End, out var end) ||
            string.Equals(start, end, StringComparison.Ordinal))
        {
            return null;
        }

        rule.Id = string.IsNullOrWhiteSpace(rule.Id)
            ? Guid.NewGuid().ToString("N")
            : rule.Id.Trim();
        rule.Start = start;
        rule.End = end;
        return rule;
    }

    private static bool TryNormalizeTime(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (!DateTime.TryParseExact(
                (value ?? string.Empty).Trim(),
                new[] { "H:mm", "HH:mm" },
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var parsed))
        {
            return false;
        }

        normalized = parsed.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    private static List<string> NormalizeDateList(List<string>? values)
    {
        return (values ?? new List<string>())
            .Where(v => DateTime.TryParseExact(
                (v ?? string.Empty).Trim(),
                "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out _))
            .Select(v => DateTime.ParseExact(
                v.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture).ToString("yyyy-MM-dd"))
            .Distinct(StringComparer.Ordinal)
            .Take(800)
            .ToList();
    }
}
