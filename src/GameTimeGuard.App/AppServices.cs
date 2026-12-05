using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public sealed class AppServices : IDisposable
{
    public ConfigService Config { get; private set; } = null!;
    public UsageService Usage { get; private set; } = null!;
    public GameDiscoveryService Library { get; private set; } = null!;
    public GameMonitor Monitor { get; private set; } = null!;
    public ParentalService Parental { get; private set; } = null!;
    public SettingsPasswordService SettingsPassword { get; private set; } = null!;
    public HolidayCalendarService HolidayCalendar { get; private set; } = null!;
    public ThemeService Theme { get; private set; } = null!;
    public LanguageService Language { get; private set; } = null!;
    public TrayService? Tray { get; set; }
    public GameOverlayWindow? Overlay { get; set; }
    public MainWindow? MainWindow { get; set; }
    public ViewModels.MainViewModel? ViewModel { get; set; }

    private bool _disposed;

    public void Initialize()
    {
        AppPaths.Initialize();
        Config = new ConfigService(AppPaths.ConfigFile);
        Usage = new UsageService(AppPaths.UsageFile);
        Library = new GameDiscoveryService(Config);
        Monitor = new GameMonitor(Config, Usage);
        Parental = new ParentalService(Config);
        Parental.Refresh();
        SettingsPassword = new SettingsPasswordService(Config);
        HolidayCalendar = new HolidayCalendarService(Config);
        _ = HolidayCalendar.RefreshIfNeededAsync();
        Theme = new ThemeService(Config);
        Theme.Initialize();
        Language = new LanguageService(Config);
        Language.Initialize();

        var config = Config.Snapshot();
        if (config.StartWithWindows && !StartupManager.IsEnabled())
        {
            Log.Warn(LanguageService.T("开机自启配置为开启，但所有用户启动项尚未写入；请在设置中重新勾选并同意管理员授权。"));
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { Language?.Dispose(); } catch { }
        try { Theme?.Dispose(); } catch { }
        try { Overlay?.Close(); } catch { }
        try { Tray?.Dispose(); } catch { }
        try { Monitor?.Dispose(); } catch { }
        try { ViewModel?.Dispose(); } catch { }
        try { Usage?.Save(); } catch { }
    }
}
