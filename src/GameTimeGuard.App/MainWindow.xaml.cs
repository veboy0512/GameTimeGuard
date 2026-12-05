using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GameTimeGuard.App.ViewModels;
using GameTimeGuard.Models;
using GameTimeGuard.Services;
using Microsoft.Win32;

namespace GameTimeGuard.App;

public partial class MainWindow : Window
{
    private static readonly (string Title, string Subtitle)[] Pages =
    {
        ("概览", "今天也要留点时间给生活。"),
        ("游戏库", "自动发现已安装游戏；只有游戏窗口在前台才计时。"),
        ("统计", "看看最近 7 天把时间花在了哪里。"),
        ("设置", "限额、提醒与启动选项。")
    };

    private readonly AppServices _services;
    private readonly MainViewModel _viewModel;
    private ToastWindow? _toast;
    private LimitWindow? _limitWindow;
    private HwndSource? _hwndSource;
    private bool _hideHintShown;
    private int _currentPage;
    private bool _themeReady;
    private bool _languageReady;

    public MainWindow(AppServices services, MainViewModel viewModel)
    {
        InitializeComponent();
        _services = services;
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.ConfirmGameLibraryChange = () =>
        {
            if (!PasswordPromptWindow.Prompt(
                    this,
                    _services.SettingsPassword,
                    LanguageService.T("游戏库操作"),
                    LanguageService.T("取消勾选或移除游戏需要密码")))
            {
                return false;
            }

            if (!TryUnlockParentalWithSettingsPassword())
            {
                return false;
            }

            _viewModel.RefreshParental();
            return true;
        };
        _viewModel.GamesDiscovered += count =>
            ShowToast(LanguageService.T("发现新游戏"), $"{count} 个新游戏已自动加入监控。", ToastKind.Success);

        var work = SystemParameters.WorkArea;
        Width = Math.Min(1180, Math.Max(MinWidth, work.Width - 32));
        Height = Math.Min(800, Math.Max(MinHeight, work.Height - 32));
        Left = work.Left + Math.Max(8, (work.Width - Width) / 2);
        Top = work.Top + Math.Max(8, (work.Height - Height) / 2);
    }

    public void ShowFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        Dispatcher.BeginInvoke(new Action(EnsureTaskbarButton));
    }

    private void EnsureTaskbarButton()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var style = GetWindowLong(hwnd, -20);
            var newStyle = (style | 0x00040000) & ~0x00000080;
            if (newStyle != style)
            {
                SetWindowLong(hwnd, -20, newStyle);
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                    0x0001 | 0x0002 | 0x0004 | 0x0020);
            }
        }
        catch
        {
            // The taskbar icon is a cosmetic fallback; never fail showing the window.
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    public void ShowWarningToast(WarningEventArgs args)
    {
        if (_viewModel.IsLocked) return;
        PlaySound(warning: true);
        var enforce = _services.Config.Snapshot().EnforceLimit;
        var message = enforce
            ? (LanguageService.IsEnglishMode
                ? $"{args.GameName} has {TimeFormat.Remaining(args.RemainingSeconds)} left; the game will close automatically at the limit."
                : $"{args.GameName} 还能玩 {TimeFormat.Remaining(args.RemainingSeconds)}，到点后将自动关闭游戏。")
            : (LanguageService.IsEnglishMode
                ? $"{args.GameName} has {TimeFormat.Remaining(args.RemainingSeconds)} left. Currently in reminder-only mode."
                : $"{args.GameName} 还能玩 {TimeFormat.Remaining(args.RemainingSeconds)}。当前为仅提醒模式。");
        ShowToast(LanguageService.T("时间提醒"), message, ToastKind.Warning);
    }

    public void ShowLimitWindow(LimitEventArgs args)
    {
        try { _toast?.Close(); } catch { }
        _toast = null;
        _viewModel.RefreshLive();
        _viewModel.RefreshStats(force: true);
        PlaySound(warning: false);
        if (_limitWindow != null && _limitWindow.IsVisible)
        {
            _limitWindow.Activate();
            return;
        }

        var config = _services.Config.Snapshot();
        _limitWindow = new LimitWindow(args, config.EnforceLimit, () =>
        {
            ShowFromTray();
            SelectPage(2);
        });
        _limitWindow.Closed += (_, _) => _limitWindow = null;
        _limitWindow.Show();
        _limitWindow.Activate();
    }

    public void ShowBlockedToast(GameBlockedEventArgs args)
    {
        ShowToast(LanguageService.T("已阻止游戏启动"), args.Message, ToastKind.Warning);
    }

    public void ShowErrorToast(string message)
    {
        PlaySound(warning: false);
        ShowToast(LanguageService.T("无法关闭游戏"), message, ToastKind.Error);
    }

    public void ShowToast(string title, string message, ToastKind kind, Action? onClick = null)
    {
        try
        {
            _toast?.Close();
            var toast = new ToastWindow(title, message, kind, onClick ?? ShowFromTray);
            _toast = toast;
            toast.Closed += (_, _) =>
            {
                if (ReferenceEquals(_toast, toast)) _toast = null;
            };
            toast.Show();
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("显示提示窗失败。"), ex);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            _hwndSource = source;
            source.AddHook(WndProc);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmDeviceChange = 0x0219;
        const int DbtDeviceArrival = 0x8000;
        if (message == WmDeviceChange && wParam.ToInt64() == DbtDeviceArrival)
        {
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                // Wait for the volume to be mounted and assigned a drive letter.
                await Task.Delay(2500);
                await _viewModel.BackgroundScanAsync();
            }));
        }

        return IntPtr.Zero;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        SelectPage(0);
        UpdatePasswordStatus();
        UpdateCalendarStatus();
        ThemeService.ApplyWindowChrome(this);
        try
        {
            await _viewModel.InitializeAsync();
            LanguageModeCombo.SelectedIndex = _viewModel.LanguageModeIndex;
            ThemeModeCombo.SelectedIndex = _viewModel.ThemeModeIndex;
            await Task.Delay(2500);
            UpdateCalendarStatus();
            _themeReady = true;
            _languageReady = true;
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("初始化主界面失败。"), ex);
            ShowToast(LanguageService.T("初始化失败"), ex.Message, ToastKind.Error);
        }
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && int.TryParse(tag, out var index))
        {
            if (index == 3 && !PasswordPromptWindow.Prompt(
                    this,
                    _services.SettingsPassword,
                    LanguageService.T("进入设置"),
                    LanguageService.T("请输入设置密码")))
            {
                SelectPage(_currentPage);
                return;
            }

            if (index == 3)
            {
                TryUnlockParentalWithSettingsPassword();
                _viewModel.RefreshParental();
            }

            SelectPage(index);
        }
    }

    private void UpdatePageHeader()
    {
        if (_currentPage < 0 || _currentPage >= Pages.Length) return;
        PageTitle.Text = LanguageService.T(Pages[_currentPage].Title);
        PageSubtitle.Text = LanguageService.T(Pages[_currentPage].Subtitle);
    }

    private void SelectPage(int index)
    {
        if (MainTabs == null || index < 0 || index >= Pages.Length) return;
        _currentPage = index;
        MainTabs.SelectedIndex = index;
        UpdatePageHeader();

        if (index == 2) _viewModel.RefreshStats(force: true);

        // Set all four explicitly. This also keeps the highlight correct if a
        // theme or automation layer fails to enforce the RadioButton group.
        NavOverview.IsChecked = index == 0;
        NavLibrary.IsChecked = index == 1;
        NavStats.IsChecked = index == 2;
        NavSettings.IsChecked = index == 3;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await _viewModel.RefreshLibraryAsync();
        if (_viewModel.RefreshMessage.Contains(LanguageService.T("失败"), StringComparison.Ordinal))
        {
            ShowToast(LanguageService.T("扫描失败"), _viewModel.RefreshMessage, ToastKind.Error);
        }
    }

    private void AddGame_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = LanguageService.T("选择游戏主程序"),
            Filter = LanguageService.T("游戏程序 (*.exe)|*.exe|所有文件 (*.*)|*.*"),
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _viewModel.AddManualGame(dialog.FileName);
            ShowToast(LanguageService.T("已添加游戏"), Path.GetFileName(dialog.FileName) + LanguageService.T(" 已加入游戏库。"), ToastKind.Success);
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("添加游戏失败。"), ex);
            System.Windows.MessageBox.Show(this, ex.Message, LanguageService.T("添加游戏失败"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RemoveGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GameRowViewModel row }) return;
        if (_viewModel.ConfirmGameLibraryChange == null ||
            !_viewModel.ConfirmGameLibraryChange())
        {
            return;
        }

        var result = System.Windows.MessageBox.Show(
            this,
            LanguageService.IsEnglishMode
                ? $"Remove “{row.Name}” from the game library?\n\nIt will no longer be counted in play time."
                : $"确定要从游戏库移除“{row.Name}”吗？\n\n移除后不会再计入时长统计。",
            LanguageService.T("移除游戏"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;

        _viewModel.RemoveGame(row);
        ShowToast(LanguageService.T("已移除"), row.Name + LanguageService.T(" 已从游戏库移除。"), ToastKind.Info);
    }

    private void PresetLimit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            _viewModel.DailyLimitText = tag;
            _viewModel.SaveSettings();
            if (_viewModel.IsSettingsError)
            {
                ShowToast(LanguageService.T("限额未更新"), _viewModel.SettingsMessage, ToastKind.Error);
            }
            else
            {
                ShowToast(LanguageService.T("限额已更新"),
                    LanguageService.IsEnglishMode
                        ? $"Daily limit set to {tag} minutes and applied immediately."
                        : $"每日限额已设为 {tag} 分钟，立即生效。",
                    ToastKind.Success);
            }
        }
    }

    private void SettingsTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // Typing a new value and then clicking anywhere else applies it immediately.
        _viewModel.SaveSettings();
    }

    private void SettingsTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _viewModel.SaveSettings();
        e.Handled = true;
    }

    private void SettingsCheckBox_Click(object sender, RoutedEventArgs e)
    {
        // Let WPF finish the two-way binding before saving.
        Dispatcher.BeginInvoke(new Action(() => _viewModel.SaveSettings()));
    }

    private void StartupCheckBox_Click(object sender, RoutedEventArgs e)
    {
        var desired = _viewModel.StartWithWindows;
        if (!StartupManager.SetAllUsersElevated(desired, out var error))
        {
            _viewModel.StartWithWindows = !desired;
            ShowToast(LanguageService.T("开机自启未修改"), error, ToastKind.Error);
            return;
        }

        _viewModel.SaveSettings();
        ShowToast(
            LanguageService.T("开机自启已设置"),
            desired ? LanguageService.T("已为所有用户设置开机启动。") : LanguageService.T("已关闭所有用户的开机启动。"),
            ToastKind.Success);
    }

    private void ExitProgram_Click(object sender, RoutedEventArgs e)
    {
        App.Instance.RequestExit(confirm: true);
    }

    private void ResetOverlay_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.ResetOverlayPosition()) return;
        _services.Overlay?.ResetPosition();
        ShowToast(LanguageService.T("悬浮窗位置已重置"), LanguageService.T("再次进入游戏时会显示在右上角。"), ToastKind.Info);
    }

    private void PreviewOverlay_Click(object sender, RoutedEventArgs e)
    {
        _services.Overlay?.ShowPreview();
        ShowToast(LanguageService.T("悬浮窗预览"), LanguageService.T("按住悬浮窗即可拖动位置，位置会自动保存。"), ToastKind.Info);
    }

    private void ChangeSettingsPassword_Click(object sender, RoutedEventArgs e)
    {
        var oldPassword = _services.SettingsPassword.SessionPassword;
        var dialog = new ChangePasswordWindow(_services.SettingsPassword) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        if (_services.Parental.Enabled && !string.IsNullOrWhiteSpace(oldPassword))
        {
            var result = _services.Parental.ChangePin(
                oldPassword,
                _services.SettingsPassword.SessionPassword);
            if (!result.Ok)
            {
                ShowToast(LanguageService.T("家长密码同步失败"), result.Message, ToastKind.Warning);
            }
        }

        UpdatePasswordStatus();
        ShowToast(LanguageService.T("设置密码已修改"), LanguageService.T("进入设置、退出程序和家长控制都使用新密码。"), ToastKind.Success);
    }

    private void UpdatePasswordStatus()
    {
        PasswordStatusText.Text = _services.SettingsPassword.IsDefaultPassword
            ? LanguageService.T("当前为默认密码 1234，建议立即修改。")
            : LanguageService.T("已自定义设置密码。");
    }

    private void AddTimeWindow_Click(object sender, RoutedEventArgs e)
    {
        var kind = GameDayKind.EveryDay;
        if (TimeWindowDayKind.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<GameDayKind>(tag, out var parsed))
        {
            kind = parsed;
        }

        if (_viewModel.AddTimeWindow(kind, TimeWindowStart.Text, TimeWindowEnd.Text))
        {
            ShowToast(LanguageService.T("限制时段已添加"), LanguageService.T("该时段内启动游戏会被立即关闭。"), ToastKind.Success);
        }
        else
        {
            ShowToast(LanguageService.T("添加失败"), _viewModel.SettingsMessage, ToastKind.Error);
        }
    }

    private void RemoveTimeWindow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        _viewModel.RemoveTimeWindow(id);
    }

    private async void RefreshCalendar_Click(object sender, RoutedEventArgs e)
    {
        await _services.HolidayCalendar.RefreshAsync();
        UpdateCalendarStatus();
        ShowToast(LanguageService.T("工作日/休息日"), _services.HolidayCalendar.StatusText, ToastKind.Info);
    }

    private void ThemeMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_themeReady) return;
        _viewModel.SaveSettings();
        _services.Theme.ApplyCurrent();
    }

    private void LanguageMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_languageReady) return;
        var mode = LanguageModeCombo.SelectedIndex switch
        {
            1 => "Chinese",
            2 => "English",
            _ => "System"
        };
        _services.Config.Update(c => c.LanguageMode = mode);
        _services.Language.ApplyCurrent();
        RefreshLanguageTexts();
    }

    private void RefreshLanguageTexts()
    {
        UpdatePageHeader();
        UpdatePasswordStatus();
        UpdateCalendarStatus();
        _viewModel.RefreshLocalization();
        _services.Tray?.RefreshLanguage();
        _services.Overlay?.RefreshLanguage();
    }

    private void UpdateCalendarStatus()
    {
        var config = _services.Config.Snapshot();
        var today = GameTimeWindowService.IsWorkday(config, DateTime.Now) ? LanguageService.T("工作日") : LanguageService.T("休息日");
        var source = config.CalendarYear == DateTime.Now.Year && config.HolidayDates.Count > 0
            ? LanguageService.T("在线日历")
            : LanguageService.T("本地周末规则");
        CalendarStatusText.Text = LanguageService.IsEnglishMode
            ? $"{_services.HolidayCalendar.StatusText}\nToday: {today} ({source})"
            : $"{_services.HolidayCalendar.StatusText}\n今天：{today}（{source}）";
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SaveSettings();
        if (!_viewModel.IsSettingsError)
        {
            ShowToast(LanguageService.T("设置已保存"), LanguageService.T("新的限额和提醒设置已立即生效。"), ToastKind.Success);
        }
        else
        {
            ShowToast(LanguageService.T("保存失败"), _viewModel.SettingsMessage, ToastKind.Error);
        }
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureCreated();
            Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.Root,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("打开数据目录失败。"), ex);
            System.Windows.MessageBox.Show(this, LanguageService.T("无法打开数据目录：\\n") + ex.Message,
                LanguageService.T("打开失败"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void InstallGuardService_Click(object sender, RoutedEventArgs e)
    {
        var script = Path.Combine(AppContext.BaseDirectory, "install-guard-service.ps1");
        if (!File.Exists(script))
        {
            System.Windows.MessageBox.Show(this,
                LanguageService.T("找不到 install-guard-service.ps1。请把完整的便携版文件夹放在一起后再安装。"),
                LanguageService.T("缺少安装脚本"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"",
                UseShellExecute = true,
                Verb = "runas"
            };
            using var process = Process.Start(startInfo);
            if (process == null) return;
            process.WaitForExit(60000);
            _viewModel.RefreshParental();
            if (process.HasExited && process.ExitCode == 0)
            {
                ShowToast(LanguageService.T("守护服务已安装"), LanguageService.T("家长控制守护服务已运行。现在可以启用家长控制。"), ToastKind.Success);
            }
            else
            {
                System.Windows.MessageBox.Show(this,
                    LanguageService.T("安装没有完成。请确认已同意管理员权限（UAC），并检查是否有杀毒软件拦截。"),
                    LanguageService.T("安装未完成"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // User cancelled UAC.
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("安装守护服务失败。"), ex);
            System.Windows.MessageBox.Show(this, LanguageService.T("安装守护服务失败：\\n") + ex.Message,
                LanguageService.T("安装失败"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void EnableParental_Click(object sender, RoutedEventArgs e)
    {
        if (!_services.Parental.ServiceAvailable)
        {
            System.Windows.MessageBox.Show(this,
                LanguageService.T("请先安装并启动守护服务，再启用家长控制。"),
                LanguageService.T("守护服务未运行"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var password = RequireSettingsPassword();
        if (password == null) return;

        var result = _services.Parental.Enable(password);
        _viewModel.RefreshParental();
        if (!result.Ok)
        {
            System.Windows.MessageBox.Show(this, result.Message, LanguageService.T("启用失败"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ShowToast(LanguageService.T("家长控制已启用"), LanguageService.T("以后进入设置、修改游戏库和退出都使用同一个设置密码。"), ToastKind.Success);
    }

    private void UnlockParental_Click(object sender, RoutedEventArgs e)
    {
        if (!TryUnlockParentalWithSettingsPassword(useCachedPassword: false)) return;

        _viewModel.RefreshParental();
        ShowToast(LanguageService.T("家长已解锁"), LanguageService.T("10 分钟后会自动重新锁定。"), ToastKind.Success);
    }

    private void DisableParental_Click(object sender, RoutedEventArgs e)
    {
        var password = RequireSettingsPassword();
        if (password == null) return;

        var result = _services.Parental.Disable(password);
        _viewModel.RefreshParental();
        if (!result.Ok)
        {
            System.Windows.MessageBox.Show(this, result.Message, LanguageService.T("关闭失败"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ShowToast(LanguageService.T("家长控制已关闭"), LanguageService.T("守护服务仍在运行，但不再锁定设置。"), ToastKind.Info);
    }

    private void LockParental_Click(object sender, RoutedEventArgs e)
    {
        _services.Parental.LockNow();
        _viewModel.RefreshParental();
        ShowToast(LanguageService.T("已锁定"), LanguageService.T("设置和游戏库已锁定。"), ToastKind.Info);
    }

    private string? RequireSettingsPassword(bool useCachedPassword = true)
    {
        if (useCachedPassword &&
            !string.IsNullOrWhiteSpace(_services.SettingsPassword.SessionPassword))
        {
            return _services.SettingsPassword.SessionPassword;
        }

        return PasswordPromptWindow.Prompt(
            this,
            _services.SettingsPassword,
            LanguageService.T("设置密码"),
            LanguageService.T("请输入设置密码"))
            ? _services.SettingsPassword.SessionPassword
            : null;
    }

    private bool TryUnlockParentalWithSettingsPassword(bool useCachedPassword = true)
    {
        if (!_services.Parental.Enabled || !_services.Parental.Locked) return true;

        var password = RequireSettingsPassword(useCachedPassword);
        if (string.IsNullOrWhiteSpace(password)) return false;

        var result = _services.Parental.Unlock(password);
        if (result.Ok)
        {
            _viewModel.RefreshParental();
            return true;
        }

        // One-time upgrade for legacy parental PIN installs.
        if (_services.Parental.Status?.PinSet == true)
        {
            var oldPin = PinWindow.PromptVerify(
                this,
                LanguageService.T("旧版家长 PIN"),
                LanguageService.T("输入一次旧版 PIN，之后统一使用设置密码。"));
            if (oldPin != null)
            {
                var migrate = _services.Parental.ChangePin(oldPin, password);
                if (migrate.Ok)
                {
                    var unlock = _services.Parental.Unlock(password);
                    if (unlock.Ok)
                    {
                        _viewModel.RefreshParental();
                        return true;
                    }

                    result = unlock;
                }
                else
                {
                    result = migrate;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(result.Message))
        {
            System.Windows.MessageBox.Show(this, result.Message, LanguageService.T("家长验证失败"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        return false;
    }

    private void RefreshGuard_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.RefreshParental();
        ShowToast(LanguageService.T("状态已刷新"), _viewModel.ParentalStatusText, ToastKind.Info);
    }

    private void AddScanRoot_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = LanguageService.T("选择要定期扫描的游戏目录（可以是外接硬盘盘符或某个游戏文件夹）"),
            ShowNewFolderButton = false,
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        if (_viewModel.AddExtraScanRoot(dialog.SelectedPath))
        {
            ShowToast(LanguageService.T("扫描目录已添加"), LanguageService.T("后台扫描会定期检查该目录中的新游戏。"), ToastKind.Success);
        }
    }

    private void RemoveScanRoot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path }) return;
        if (_viewModel.RemoveExtraScanRoot(path))
        {
            ShowToast(LanguageService.T("扫描目录已移除"), path, ToastKind.Info);
        }
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && _viewModel.MinimizeToTray)
        {
            // Keep a taskbar button available as well as the tray icon, so the
            // window can always be restored with a double-click.
            ShowTrayHint();
        }
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (App.Instance.IsExiting) return;

        e.Cancel = true;
        if (_viewModel.MinimizeToTray)
        {
            _viewModel.SaveSettings();
            ShowInTaskbar = false;
            Hide();
            ShowTrayHint();
        }
        else
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => App.Instance.RequestExit(confirm: true)));
        }
    }

    private void ShowTrayHint()
    {
        if (_hideHintShown) return;
        _hideHintShown = true;
        _services.Tray?.ShowBalloon(
            LanguageService.T("游戏时间管家"),
            LanguageService.T("窗口已隐藏到托盘。双击托盘图标即可打开，计时和到点关闭仍在运行。"));
    }

    private void PlaySound(bool warning)
    {
        if (!_services.Config.Snapshot().SoundEnabled) return;
        try
        {
            if (warning) System.Media.SystemSounds.Exclamation.Play();
            else System.Media.SystemSounds.Hand.Play();
        }
        catch
        {
            // Sound is optional.
        }
    }
}
