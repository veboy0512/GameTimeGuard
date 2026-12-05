using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace GameTimeGuard.App;

public partial class PasswordPromptWindow : Window
{
    private readonly Func<string, PasswordCheckResult> _verify;
    private readonly DispatcherTimer _lockTimer;
    private int _lockRemaining;

    public PasswordPromptWindow(
        string title,
        string message,
        string hint,
        Func<string, PasswordCheckResult> verify,
        int initialLockSeconds)
    {
        InitializeComponent();
        _verify = verify;
        SourceInitialized += (_, _) => ThemeService.ApplyWindowChrome(this);
        TitleText.Text = title;
        MessageText.Text = message;
        HintText.Text = hint;

        _lockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _lockTimer.Tick += (_, _) => LockTimerTick();
        if (initialLockSeconds > 0) BeginLockout(initialLockSeconds);
        Loaded += (_, _) => PasswordBox.Focus();
    }

    public static bool Prompt(
        Window? owner,
        SettingsPasswordService service,
        string title,
        string message)
    {
        var dialog = new PasswordPromptWindow(
            title,
            message,
            service.Hint,
            service.Verify,
            service.LockoutRemainingSeconds);
        if (owner != null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!OkButton.IsEnabled) return;
        var password = PasswordBox.Password;
        if (password.Length == 0)
        {
            ErrorText.Text = LanguageService.T("请输入密码。");
            return;
        }

        var result = _verify(password);
        if (result.Success)
        {
            DialogResult = true;
            return;
        }

        ErrorText.Text = result.Message;
        PasswordBox.Clear();
        if (result.LockedOut)
        {
            BeginLockout(result.LockoutRemainingSeconds);
        }
    }

    private void BeginLockout(int seconds)
    {
        _lockRemaining = Math.Max(1, seconds);
        _lockTimer.Start();
        OkButton.IsEnabled = false;
        PasswordBox.IsEnabled = false;
        UpdateLockoutText();
    }

    private void LockTimerTick()
    {
        _lockRemaining--;
        if (_lockRemaining > 0)
        {
            UpdateLockoutText();
            return;
        }

        _lockTimer.Stop();
        OkButton.IsEnabled = true;
        PasswordBox.IsEnabled = true;
        ErrorText.Text = LanguageService.T("可以重新输入密码。");
        PasswordBox.Focus();
    }

    private void UpdateLockoutText()
    {
        ErrorText.Text = $"密码错误次数过多，请 {_lockRemaining} 秒后再试。";
    }

    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        HintText.Visibility = PasswordBox.Password.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Ok_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
