using System.Drawing;
using System.Windows.Threading;
using GameTimeGuard.Models;
using GameTimeGuard.Services;
using WinForms = System.Windows.Forms;

namespace GameTimeGuard.App;

public sealed class TrayService : IDisposable
{
    private readonly AppServices _services;
    private readonly Action _showMainWindow;
    private readonly Action _exitApplication;

    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ContextMenuStrip? _menu;
    private WinForms.ToolStripMenuItem? _openItem;
    private WinForms.ToolStripMenuItem? _exitItem;
    private WinForms.ToolStripMenuItem? _remainingItem;
    private WinForms.ToolStripMenuItem? _statusItem;
    private DispatcherTimer? _timer;
    private Icon? _icon;
    private bool _disposed;

    public TrayService(AppServices services, Action showMainWindow, Action exitApplication)
    {
        _services = services;
        _showMainWindow = showMainWindow;
        _exitApplication = exitApplication;
    }

    public void Initialize()
    {
        try
        {
            _menu = new WinForms.ContextMenuStrip
            {
                ShowImageMargin = false
            };

            var open = new WinForms.ToolStripMenuItem(LanguageService.T("打开游戏时间管家"));
            _openItem = open;
            open.Font = new Font(open.Font, FontStyle.Bold);
            open.Click += (_, _) => _showMainWindow();

            _remainingItem = new WinForms.ToolStripMenuItem(LanguageService.T("今日剩余：--")) { Enabled = false };
            _statusItem = new WinForms.ToolStripMenuItem(LanguageService.T("状态：正在启动")) { Enabled = false };

            var exit = new WinForms.ToolStripMenuItem(LanguageService.T("退出")) { ForeColor = Color.FromArgb(220, 38, 38) };
            _exitItem = exit;
            exit.Click += (_, _) => _exitApplication();

            _menu.Items.Add(open);
            _menu.Items.Add(new WinForms.ToolStripSeparator());
            _menu.Items.Add(_remainingItem);
            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new WinForms.ToolStripSeparator());
            _menu.Items.Add(exit);

            _icon = LoadIcon();
            _notifyIcon = new WinForms.NotifyIcon
            {
                Icon = _icon,
                Text = LanguageService.T("游戏时间管家"),
                Visible = true,
                ContextMenuStrip = _menu
            };
            _notifyIcon.DoubleClick += (_, _) => _showMainWindow();
            _notifyIcon.MouseClick += (_, args) =>
            {
                if (args.Button == WinForms.MouseButtons.Left) _showMainWindow();
            };
            _notifyIcon.BalloonTipClicked += (_, _) => _showMainWindow();

            Update();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _timer.Tick += (_, _) => Update();
            _timer.Start();
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("初始化托盘图标失败。"), ex);
        }
    }

    public void ShowBalloon(string title, string message)
    {
        if (_notifyIcon == null) return;
        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(5000);
        }
        catch
        {
            // Notifications can be disabled by the user or by policy.
        }
    }

    public void RefreshLanguage()
    {
        if (_disposed) return;
        try
        {
            if (_openItem != null) _openItem.Text = LanguageService.T("打开游戏时间管家");
            if (_exitItem != null) _exitItem.Text = LanguageService.T("退出");
            Update();
        }
        catch
        {
            // Optional.
        }
    }

    private void Update()
    {
        if (_notifyIcon == null || _disposed) return;
        try
        {
            var config = _services.Config.Snapshot();
            var status = _services.Usage.GetLimitStatus(config, DateTime.Now);
            var state = _services.Monitor.CurrentState;

            var remaining = status.IsLocked
                ? LanguageService.T("已用完")
                : status.RemainingSeconds >= int.MaxValue
                    ? LanguageService.T("不限额")
                    : TimeFormat.Remaining(status.RemainingSeconds);

            if (_remainingItem != null)
            {
                _remainingItem.Text = status.Kind == LimitKind.Weekly
                    ? (LanguageService.IsEnglishMode ? $"This week: {remaining}" : $"本周剩余：{remaining}")
                    : (LanguageService.IsEnglishMode ? $"Today: {remaining}" : $"今日剩余：{remaining}");
            }

            if (_statusItem != null)
            {
                _statusItem.Text = (LanguageService.IsEnglishMode ? "Status: " : "状态：") +
                                   LanguageService.T(state.StatusTitle);
            }

            var tooltip = status.IsLocked
                ? LanguageService.T("游戏时间管家 · 今日额度已用完")
                : LanguageService.IsEnglishMode
                    ? $"Game Time Guard · {remaining} left today"
                    : $"游戏时间管家 · 今日剩余 {remaining}";
            _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("更新托盘状态失败。"), ex);
        }
    }

    private static Icon LoadIcon()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(path)) return new Icon(path);
        }
        catch
        {
            // ignored
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            {
                var icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
                if (icon != null) return icon;
            }
        }
        catch
        {
            // ignored
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer?.Stop(); } catch { }
        try
        {
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
        }
        catch { }
        try { _menu?.Dispose(); } catch { }
        try { _icon?.Dispose(); } catch { }
    }
}
