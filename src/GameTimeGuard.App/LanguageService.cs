using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using GameTimeGuard.Services;
using Microsoft.Win32;

namespace GameTimeGuard.App;

public sealed class LanguageService : IDisposable
{
    public const string Chinese = "zh-CN";
    public const string English = "en-US";
    private static readonly CultureInfo StartupUiCulture = CultureInfo.CurrentUICulture;

    private readonly ConfigService _config;
    private ResourceDictionary? _uiDictionary;
    private bool _subscribed;
    private bool _disposed;

    public LanguageService(ConfigService config)
    {
        _config = config;
    }

    public event Action? LanguageChanged;

    public string CurrentLanguage { get; private set; } = Chinese;

    public bool IsEnglish => string.Equals(CurrentLanguage, English, StringComparison.OrdinalIgnoreCase);

    public static bool IsEnglishMode => App.Instance?.Services?.Language?.IsEnglish == true;

    public void Initialize()
    {
        ApplyCurrent();
        if (_subscribed) return;
        try
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _subscribed = true;
        }
        catch
        {
            // Optional.
        }
    }

    public void ApplyCurrent()
    {
        var mode = _config.Snapshot().LanguageMode;
        var language = mode switch
        {
            "Chinese" => Chinese,
            "English" => English,
            _ => IsSystemChinese() ? Chinese : English
        };
        ApplyLanguage(language);
    }

    public static bool IsSystemChinese()
    {
        try
        {
            var langId = GetUserDefaultUILanguage();
            if (langId != 0) return (langId & 0x03FF) == 0x0004;
        }
        catch
        {
            // Fall back to the startup UI culture.
        }

        return StartupUiCulture.TwoLetterISOLanguageName
            .Equals("zh", StringComparison.OrdinalIgnoreCase);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();

    public static string T(string chinese)
    {
        var service = App.Instance?.Services?.Language;
        return service?.Translate(chinese) ?? chinese;
    }

    public string Translate(string chinese)
    {
        if (!IsEnglish || string.IsNullOrEmpty(chinese)) return chinese;
        if (LocalizationData.EnglishCode.TryGetValue(chinese, out var english))
        {
            return english;
        }

        return ExtraEnglish.TryGetValue(chinese, out english) ? english : chinese;
    }

    private static readonly Dictionary<string, string> ExtraEnglish = new()
    {
        ["未检测到游戏"] = "No game detected",
        ["正在计时"] = "Tracking",
        ["启动器 / 更新器 · 不计时"] = "Launcher / updater · not counted",
        ["游戏在后台 · 不计时"] = "Game in background · not counted",
        ["当前为限制游戏时段"] = "Restricted game hours",
        ["启动游戏后自动开始计时；更新和启动器不会计入。"] = "Starts timing when a game launches; updates and launchers are excluded.",
        ["只统计游戏窗口在前台的时间。"] = "Only foreground game time is counted.",
        ["启动器 / 更新器"] = "Launcher / updater",
        ["启动器"] = "Launcher",
        ["更新器"] = "Updater",
        ["更新程序"] = "Updater",
        ["守护服务未运行"] = "Guard service is not running",
        ["家长控制未启用"] = "Parental controls are not enabled",
        ["尚未设置家长密码"] = "No parental password is set",
        ["尝试次数过多，请稍后再试"] = "Too many attempts; try again later",
        ["家长密码不正确"] = "Incorrect parental password",
        ["家长控制已启用"] = "Parental controls are already enabled",
        ["家长密码需要 4-32 位"] = "Parental password must be 4–32 characters",
        ["家长控制已启用。"] = "Parental controls enabled.",
        ["家长控制已关闭。"] = "Parental controls disabled.",
        ["家长密码已修改。"] = "Parental password changed."
    };

    public string Format(string chinese, params object?[] args)
    {
        return string.Format(CultureInfo.CurrentCulture, Translate(chinese), args);
    }

    private void ApplyLanguage(string language)
    {
        if (Application.Current == null) return;
        var resources = Application.Current.Resources;
        try
        {
            var ui = new ResourceDictionary();
            foreach (var pair in LocalizationData.Ui)
            {
                ui[pair.Key] = IsEnglishLanguage(language) ? pair.Value.En : pair.Value.Zh;
            }

            if (_uiDictionary != null) resources.MergedDictionaries.Remove(_uiDictionary);
            resources.MergedDictionaries.Add(ui);
            _uiDictionary = ui;
            CurrentLanguage = language;
            TimeFormat.UseEnglish = IsEnglishLanguage(language);

            try
            {
                var culture = CultureInfo.GetCultureInfo(language);
                CultureInfo.CurrentUICulture = culture;
                CultureInfo.CurrentCulture = culture;
            }
            catch
            {
                // Ignore missing cultures.
            }

            LanguageChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Warn("应用界面语言失败：" + ex.Message);
        }
    }

    private static bool IsEnglishLanguage(string language) =>
        string.Equals(language, English, StringComparison.OrdinalIgnoreCase);

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!string.Equals(_config.Snapshot().LanguageMode, "System", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        dispatcher?.BeginInvoke(new Action(() =>
        {
            if (!_disposed) ApplyCurrent();
        }));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_subscribed) return;
        try { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
        _subscribed = false;
    }
}
