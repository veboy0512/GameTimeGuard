using System.Diagnostics;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using GameTimeGuard.App.ViewModels;
using GameTimeGuard.Services;
using Application = System.Windows.Application;

namespace GameTimeGuard.App;

public partial class App : Application
{
    private const string MutexName = @"Local\GameTimeGuard.SingleInstance";
    private const string ShowEventName = @"Local\GameTimeGuard.ShowWindow";
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private CancellationTokenSource? _listenerCts;
    private DateTime _lastErrorDialogLocal = DateTime.MinValue;
    private bool _errorDialogVisible;

    public static App Instance => (App)Application.Current;
    public bool IsExiting { get; private set; }
    public AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var commandArgs = Environment.GetCommandLineArgs();
        var serviceLaunch = commandArgs.Any(arg =>
            string.Equals(arg, "--service", StringComparison.OrdinalIgnoreCase));
        if (!IsAdministrator() && !serviceLaunch)
        {
            RelaunchAsAdministrator(commandArgs.Skip(1).ToArray());
            return;
        }

        if (!AcquireSingleInstance())
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error(LanguageService.T("未处理的应用异常。"), args.ExceptionObject as Exception);

        try
        {
            Services = new AppServices();
            Services.Initialize();

            var viewModel = new MainViewModel(
                Services.Config,
                Services.Usage,
                Services.Library,
                Services.Monitor,
                Services.Parental,
                Dispatcher);

            var window = new MainWindow(Services, viewModel);
            Services.ViewModel = viewModel;
            Services.MainWindow = window;
            MainWindow = window;
            window.Show();

            Services.Tray = new TrayService(Services, ShowMainWindow, () => RequestExit(true));
            Services.Tray.Initialize();

            Services.Overlay = new GameOverlayWindow(Services);
            Services.Overlay.Initialize();

            Services.Monitor.Warning += (_, args) =>
                Dispatcher.BeginInvoke(new Action(() => window.ShowWarningToast(args)));
            Services.Monitor.TimeWindowBlocked += (_, args) =>
                Dispatcher.BeginInvoke(new Action(() =>
                    window.ShowToast(LanguageService.T("限制游戏时段"), args.Message + LanguageService.T("，游戏已关闭并禁止启动。"), ToastKind.Warning)));
            Services.Monitor.LimitReached += (_, args) =>
                Dispatcher.BeginInvoke(new Action(() => window.ShowLimitWindow(args)));
            Services.Monitor.GameBlocked += (_, args) =>
                Dispatcher.BeginInvoke(new Action(() => window.ShowBlockedToast(args)));
            Services.Monitor.Error += (_, message) =>
                Dispatcher.BeginInvoke(new Action(() => window.ShowErrorToast(message)));

            Services.Monitor.Start();
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("启动游戏时间管家失败。"), ex);
            System.Windows.MessageBox.Show(
                LanguageService.T("游戏时间管家启动失败：\\n\\n") + ex.Message +
                LanguageService.T("\\n\\n请把整个程序文件夹移动到桌面或其他可写位置后重试；") +
                LanguageService.T("如果仍然失败，请检查杀毒软件是否拦截了本程序。"),
                LanguageService.T("游戏时间管家"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public void ShowMainWindow()
    {
        if (MainWindow is MainWindow window)
        {
            window.ShowFromTray();
        }
    }

    public void RequestExit(bool confirm)
    {
        if (IsExiting) return;

        if (!PasswordPromptWindow.Prompt(
                MainWindow is { IsVisible: true, WindowState: WindowState.Normal } ? MainWindow : null,
                Services.SettingsPassword,
                LanguageService.T("退出验证"),
                LanguageService.T("请输入设置密码")))
        {
            return;
        }

        var serviceStopped = false;
        if (Services?.Parental != null && Services.Parental.Enabled)
        {
            if (!Services.Parental.ServiceAvailable)
            {
                System.Windows.MessageBox.Show(
                    LanguageService.T("家长控制已启用，但守护服务未运行。\\n\\n") +
                    LanguageService.T("请以管理员身份启动 GameTimeGuardGuard 服务后再退出。"),
                    LanguageService.T("家长控制"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (Services.Parental.Locked)
            {
                var password = Services.SettingsPassword.SessionPassword;
                var unlock = Services.Parental.Unlock(password);
                if (!unlock.Ok && Services.Parental.Status?.PinSet == true)
                {
                    var oldPin = PinWindow.PromptVerify(
                        MainWindow is { IsVisible: true, WindowState: WindowState.Normal } ? MainWindow : null,
                        LanguageService.T("旧版家长 PIN"),
                        LanguageService.T("输入一次旧版 PIN，之后统一使用设置密码。"));
                    if (oldPin == null) return;

                    var migrate = Services.Parental.ChangePin(oldPin, password);
                    if (migrate.Ok)
                    {
                        unlock = Services.Parental.Unlock(password);
                    }
                    else
                    {
                        unlock = migrate;
                    }
                }

                if (!unlock.Ok)
                {
                    System.Windows.MessageBox.Show(
                        unlock.Message,
                        LanguageService.T("家长验证失败"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
            }

            var result = System.Windows.MessageBox.Show(
                LanguageService.T("家长控制已启用。\\n\\n") +
                LanguageService.T("要完全退出，需要以管理员权限停止 GameTimeGuardGuard 守护服务；") +
                LanguageService.T("否则服务会在几秒后重新启动本程序。\\n\\n确定停止守护服务并退出吗？"),
                LanguageService.T("退出家长控制"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (result != MessageBoxResult.Yes) return;

            if (!Services.Parental.StopGuardServiceElevated())
            {
                System.Windows.MessageBox.Show(
                    LanguageService.T("未能停止守护服务（可能取消了 UAC 或当前账户不是管理员）。\\n\\n") +
                    LanguageService.T("请以管理员身份运行 services.msc，停止 GameTimeGuardGuard 后再退出。"),
                    LanguageService.T("无法退出"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            serviceStopped = true;
        }

        // The watchdog also runs when parental control is disabled. A normal
        // exit must stop it, otherwise it immediately restarts the app.
        if (!serviceStopped && Services?.Parental?.ServiceAvailable == true)
        {
            if (!Services.Parental.StopGuardServiceElevated())
            {
                System.Windows.MessageBox.Show(
                    LanguageService.T("守护服务正在运行。要退出程序，需要管理员权限停止 GameTimeGuardGuard。\\n\\n") +
                    LanguageService.T("否则程序会在几秒后被重新启动。"),
                    LanguageService.T("无法退出"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
        }

        IsExiting = true;
        try
        {
            Services?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("退出时释放服务失败。"), ex);
        }

        try
        {
            MainWindow?.Close();
        }
        catch
        {
            // ignored
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        IsExiting = true;
        try { Services?.Dispose(); } catch { }
        try { _listenerCts?.Cancel(); } catch { }
        try { _showEvent?.Dispose(); } catch { }
        try
        {
            if (_mutex != null)
            {
                _mutex.ReleaseMutex();
                _mutex.Dispose();
            }
        }
        catch
        {
            // ignored
        }

        base.OnExit(e);
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private void RelaunchAsAdministrator(string[] args)
    {
        try
        {
            var executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable))
            {
                System.Windows.MessageBox.Show(
                    LanguageService.T("无法确定程序路径，请右键选择“以管理员身份运行”。"),
                    LanguageService.T("需要管理员权限"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                Shutdown(1);
                return;
            }

            var arguments = string.Join(" ", args.Select(QuoteArgument));
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };
            using var process = Process.Start(startInfo);
            Shutdown();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            System.Windows.MessageBox.Show(
                LanguageService.T("本程序需要管理员权限才能关闭以管理员身份运行的游戏。\\n\\n") +
                LanguageService.T("可以在程序图标上右键选择“以管理员身份运行”。"),
                LanguageService.T("需要管理员权限"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            Shutdown(1);
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("申请管理员权限失败。"), ex);
            System.Windows.MessageBox.Show(
                LanguageService.T("申请管理员权限失败：\\n") + ex.Message,
                LanguageService.T("启动失败"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static string QuoteArgument(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "\"\"";
        return value.Contains(' ') ? "\"" + value.Replace("\"", "\\\"") + "\"" : value;
    }

    private bool AcquireSingleInstance()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(ShowEventName);
                existing.Set();
            }
            catch
            {
                // The other instance may be starting or shutting down.
            }

            System.Windows.MessageBox.Show(
                LanguageService.T("游戏时间管家已经在运行，已为你打开主界面。"),
                LanguageService.T("游戏时间管家"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _listenerCts = new CancellationTokenSource();
        _ = Task.Run(() => ListenForShowRequests(_listenerCts.Token));
        return true;
    }

    private void ListenForShowRequests(CancellationToken token)
    {
        var handles = new WaitHandle[] { _showEvent!, token.WaitHandle };
        while (!token.IsCancellationRequested)
        {
            int index;
            try
            {
                index = WaitHandle.WaitAny(handles);
            }
            catch
            {
                return;
            }

            if (index == 1) return;
            try
            {
                Dispatcher.BeginInvoke(new Action(ShowMainWindow));
            }
            catch
            {
                return;
            }
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(LanguageService.T("界面线程未处理异常。"), e.Exception);
        e.Handled = true;

        // A rendering/binding exception can be raised on every layout pass.
        // Never stack a pile of dialogs; keep one dialog per 20 seconds.
        if (_errorDialogVisible || DateTime.Now - _lastErrorDialogLocal < TimeSpan.FromSeconds(20))
        {
            return;
        }

        _errorDialogVisible = true;
        _lastErrorDialogLocal = DateTime.Now;
        try
        {
            var logHint = string.Empty;
            try
            {
                logHint = LanguageService.T("\\n\\n详细信息已记录到：\\n") + AppPaths.LogFile;
            }
            catch
            {
                // ignored
            }

            System.Windows.MessageBox.Show(
                LanguageService.T("发生了一个未处理的错误，程序会继续运行。\\n\\n") + e.Exception.Message + logHint,
                LanguageService.T("游戏时间管家"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch
        {
            // ignored
        }
        finally
        {
            _errorDialogVisible = false;
        }
    }
}
