using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public sealed class ThemeService : IDisposable
{
    private readonly ConfigService _config;
    private bool _subscribed;
    private bool _disposed;

    public ThemeService(ConfigService config)
    {
        _config = config;
    }

    public void Initialize()
    {
        ApplyCurrent();
        if (_subscribed) return;
        try
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _subscribed = true;
        }
        catch (Exception ex)
        {
            Log.Warn(LanguageService.T("无法监听系统主题变化：") + ex.Message);
        }
    }

    public void ApplyCurrent()
    {
        var mode = _config.Snapshot().ThemeMode;
        var dark = string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase) ||
                   (!string.Equals(mode, "Light", StringComparison.OrdinalIgnoreCase) && IsSystemDark());
        Apply(dark);
        if (Application.Current != null)
        {
            foreach (Window window in Application.Current.Windows)
            {
                ApplyWindowChrome(window, dark);
            }
        }
    }

    public static void ApplyWindowChrome(Window window, bool? dark = null)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var useDark = dark ?? IsSystemDark();
            var value = useDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, 19, ref value, sizeof(int));
            }
        }
        catch
        {
            // DWM chrome is optional.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int attribute, ref int value, int size);

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_disposed) ApplyCurrent();
        }));
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void Apply(bool dark)
    {
        var values = dark ? Dark : Light;
        foreach (var pair in values)
        {
            SetBrush(pair.Key, pair.Value);
        }
    }

    private static void SetBrush(string key, string color)
    {
        try
        {
            if (Application.Current == null) return;
            var value = (Color)ColorConverter.ConvertFromString(color);
            Application.Current.Resources[key] = new SolidColorBrush(value);
        }
        catch (Exception ex)
        {
            Log.Warn($"应用主题颜色 {key} 失败：{ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_subscribed) return;
        try { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
        _subscribed = false;
    }

    private static readonly Dictionary<string, string> Light = new()
    {
        ["AppBackground"] = "#F4F5FA",
        ["SidebarBackground"] = "#111528",
        ["SidebarMuted"] = "#8D95B2",
        ["CardBackground"] = "#FFFFFF",
        ["CardBorder"] = "#E9EBF3",
        ["TextPrimary"] = "#151A2D",
        ["TextSecondary"] = "#6B7280",
        ["TextMuted"] = "#9CA3AF",
        ["Accent"] = "#5B5BD6",
        ["AccentSoft"] = "#EEEEFF",
        ["Green"] = "#10B981",
        ["GreenSoft"] = "#E8F9F2",
        ["Amber"] = "#F59E0B",
        ["AmberSoft"] = "#FFF7E6",
        ["Red"] = "#EF4444",
        ["RedSoft"] = "#FEECEC",
        ["Divider"] = "#EEF0F6",
        ["InputBackground"] = "#FFFFFF",
        ["InputBorder"] = "#DDE1EC",
        ["InputDisabledBackground"] = "#F5F6FA",
        ["SecondaryButtonBackground"] = "#F1F2F8",
        ["SecondaryButtonForeground"] = "#3F455C",
        ["SecondaryButtonHover"] = "#E8EAF4",
        ["GhostHover"] = "#F1F2F8",
        ["NavHover"] = "#1B2138",
        ["NavChecked"] = "#252C4C",
        ["ProgressBackground"] = "#ECEEF6",
        ["SubtleSurface"] = "#F7F8FC",
        ["SubtleBorder"] = "#EDEFF7",
        ["HeaderSurface"] = "#FAFBFE",
        ["RowHover"] = "#F8F9FD",
        ["RowSelected"] = "#F1F2FF",
        ["AccentText"] = "#4F4FA8",
        ["GreenText"] = "#047857",
        ["AmberText"] = "#B45309",
        ["AmberBorder"] = "#FDE68A",
        ["HeaderText"] = "#4B5563",
        ["ScrollThumb"] = "#C9CEDB",
        ["ScrollThumbHover"] = "#9AA2B8",
        ["PopupShadow"] = "#22000000"
    };

    private static readonly Dictionary<string, string> Dark = new()
    {
        ["AppBackground"] = "#0F1320",
        ["SidebarBackground"] = "#0A0D18",
        ["SidebarMuted"] = "#7D86A3",
        ["CardBackground"] = "#181E2C",
        ["CardBorder"] = "#293247",
        ["TextPrimary"] = "#ECF0F8",
        ["TextSecondary"] = "#A7B0C4",
        ["TextMuted"] = "#7D879F",
        ["Accent"] = "#8B8BFF",
        ["AccentSoft"] = "#24294A",
        ["Green"] = "#34D399",
        ["GreenSoft"] = "#12362D",
        ["Amber"] = "#FBBF24",
        ["AmberSoft"] = "#3A2C12",
        ["Red"] = "#F87171",
        ["RedSoft"] = "#3B1C1C",
        ["Divider"] = "#2B3348",
        ["InputBackground"] = "#111724",
        ["InputBorder"] = "#35405A",
        ["InputDisabledBackground"] = "#1B2232",
        ["SecondaryButtonBackground"] = "#232C3E",
        ["SecondaryButtonForeground"] = "#D6DCEA",
        ["SecondaryButtonHover"] = "#2E394D",
        ["GhostHover"] = "#232C3E",
        ["NavHover"] = "#1A2134",
        ["NavChecked"] = "#27314B",
        ["ProgressBackground"] = "#2A3348",
        ["SubtleSurface"] = "#202838",
        ["SubtleBorder"] = "#2B354A",
        ["HeaderSurface"] = "#141A28",
        ["RowHover"] = "#232C3E",
        ["RowSelected"] = "#2A3150",
        ["AccentText"] = "#C4B5FD",
        ["GreenText"] = "#6EE7B7",
        ["AmberText"] = "#FCD34D",
        ["AmberBorder"] = "#6B4F17",
        ["HeaderText"] = "#C7CDDB",
        ["ScrollThumb"] = "#3A455D",
        ["ScrollThumbHover"] = "#56627D",
        ["PopupShadow"] = "#66000000"
    };
}
