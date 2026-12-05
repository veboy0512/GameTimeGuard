using System.Windows;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public partial class PinWindow : Window
{
    private readonly bool _confirm;

    public PinWindow(bool confirm, string title, string message)
    {
        InitializeComponent();
        _confirm = confirm;
        SourceInitialized += (_, _) => ThemeService.ApplyWindowChrome(this);
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmPanel.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => PinBox.Focus();
    }

    public string Pin { get; private set; } = string.Empty;

    public static string? PromptVerify(Window? owner, string title, string message)
    {
        var dialog = new PinWindow(false, title, message);
        if (owner != null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true ? dialog.Pin : null;
    }

    public static string? PromptCreate(Window? owner, string title, string message)
    {
        var dialog = new PinWindow(true, title, message);
        if (owner != null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true ? dialog.Pin : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var pin = PinBox.Password;
        if (pin.Length < 4 || pin.Length > 32)
        {
            ErrorText.Text = LanguageService.T("家长密码长度需要 4–32 位。");
            return;
        }

        if (_confirm && !string.Equals(pin, ConfirmBox.Password, StringComparison.Ordinal))
        {
            ErrorText.Text = LanguageService.T("两次输入的密码不一致。");
            return;
        }

        Pin = pin;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
