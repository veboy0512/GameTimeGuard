using System.Windows;

namespace GameTimeGuard.App;

public partial class ChangePasswordWindow : Window
{
    private readonly SettingsPasswordService _service;

    public ChangePasswordWindow(SettingsPasswordService service)
    {
        InitializeComponent();
        _service = service;
        SourceInitialized += (_, _) => ThemeService.ApplyWindowChrome(this);
        DefaultHint.Visibility = service.IsDefaultPassword
            ? Visibility.Visible
            : Visibility.Collapsed;
        Loaded += (_, _) => CurrentBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var current = CurrentBox.Password;
        var next = NewBox.Password;
        var confirm = ConfirmBox.Password;

        if (current.Length == 0)
        {
            ErrorText.Text = LanguageService.T("请输入当前密码。");
            return;
        }

        if (next.Length < 4 || next.Length > 32)
        {
            ErrorText.Text = LanguageService.T("新密码长度需要 4–32 位。");
            return;
        }

        if (!string.Equals(next, confirm, StringComparison.Ordinal))
        {
            ErrorText.Text = LanguageService.T("两次输入的新密码不一致。");
            return;
        }

        var result = _service.ChangePassword(current, next);
        if (!result.Success)
        {
            ErrorText.Text = result.Message;
            return;
        }

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
