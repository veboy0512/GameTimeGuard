using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace GameTimeGuard.App;

public enum ToastKind
{
    Info,
    Success,
    Warning,
    Error
}

public partial class ToastWindow : Window
{
    private readonly Action? _onClick;
    private readonly DispatcherTimer _closeTimer;
    private bool _closing;

    public ToastWindow(string title, string message, ToastKind kind, Action? onClick = null)
    {
        InitializeComponent();
        _onClick = onClick;
        TitleText.Text = title;
        MessageText.Text = message;

        switch (kind)
        {
            case ToastKind.Success:
                IconBack.Background = Brush("#E8F9F2");
                IconText.Foreground = Brush("#10B981");
                IconText.Text = "\uE73E";
                break;
            case ToastKind.Warning:
                IconBack.Background = Brush("#FFF7E6");
                IconText.Foreground = Brush("#F59E0B");
                IconText.Text = "\uE7BA";
                break;
            case ToastKind.Error:
                IconBack.Background = Brush("#FEECEC");
                IconText.Foreground = Brush("#EF4444");
                IconText.Text = "\uE783";
                break;
            default:
                IconBack.Background = Brush("#EEEEFF");
                IconText.Foreground = Brush("#5B5BD6");
                IconText.Text = "\uE946";
                break;
        }

        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            CloseAnimated();
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 18;
        Top = work.Bottom - ActualHeight - 18;
        Opacity = 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _closeTimer.Start();
    }

    private void Window_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _onClick?.Invoke();
        CloseAnimated();
    }

    public void CloseAnimated()
    {
        if (_closing) return;
        _closing = true;
        _closeTimer.Stop();
        var animation = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(150));
        animation.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, animation);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closeTimer.Stop();
        base.OnClosed(e);
    }

    private static Brush Brush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
