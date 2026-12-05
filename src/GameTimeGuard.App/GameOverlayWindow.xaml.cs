using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GameTimeGuard.Models;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public partial class GameOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;

    private readonly AppServices _services;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _dragTimer;
    private readonly DispatcherTimer _hoverFoldTimer;
    private bool _positionSet;
    private bool _dragging;
    private bool _folded;
    private int _dockEdge;
    private double _dockOffset;
    private Point _dragOffset;
    private DateTime _previewUntil = DateTime.MinValue;

    public GameOverlayWindow(AppServices services)
    {
        InitializeComponent();
        _services = services;
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += (_, _) => UpdateOverlay();
        _dragTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(30)
        };
        _dragTimer.Tick += (_, _) => DragTimerTick();
        _hoverFoldTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _hoverFoldTimer.Tick += (_, _) => HoverFoldTick();
        Loaded += (_, _) =>
        {
            ApplySavedPosition();
            UpdateOverlay();
        };
    }

    public void Initialize()
    {
        _timer.Start();
        UpdateOverlay();
    }

    public void ShowPreview()
    {
        _previewUntil = DateTime.Now.AddSeconds(60);
        if (!_positionSet) ApplySavedPosition();
        ExpandOverlay();
        UpdateOverlay();
    }

    public void RefreshLanguage()
    {
        if (IsVisible) UpdateOverlay();
    }

    public void ResetPosition()
    {        _positionSet = false;
        _dockEdge = 0;
        _folded = false;
        _services.Config.Update(c =>
        {
            c.OverlayDockEdge = 0;
            c.OverlayDockOffset = 0;
            c.OverlayLeft = -1;
            c.OverlayTop = -1;
        });
        ApplySavedPosition(saveDefault: true);
        if (IsVisible) ActivateOverlay();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, style | WsExToolWindow);
    }

    private void UpdateOverlay()
    {
        try
        {
            var config = _services.Config.Snapshot();
            var preview = DateTime.Now < _previewUntil;
            if (!config.ShowGameOverlay && !preview)
            {
                HideOverlay();
                return;
            }

            // Keep the content visible while the user is dragging, even if
            // clicking the overlay takes the foreground away from the game for
            // a moment.
            if (_dragging) return;

            var state = _services.Monitor.CurrentState;
            if (!preview && (!state.IsTracking || state.CurrentGame == null))
            {
                HideOverlay();
                return;
            }

            if (!preview && config.OverlayOnlyFullscreen && !FullscreenDetector.IsForegroundFullscreen())
            {
                HideOverlay();
                return;
            }

            if (!_positionSet) ApplySavedPosition();

            var status = _services.Usage.GetLimitStatus(config, DateTime.Now);
            GameNameText.Text = preview ? LanguageService.T("悬浮窗预览") : state.CurrentGame!.Name;

            if (status.IsLocked)
            {
                CaptionText.Text = LanguageService.T("时间到");
                RemainingText.Text = "00:00";
                RemainingText.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            }
            else if (status.RemainingSeconds >= int.MaxValue / 2d)
            {
                CaptionText.Text = LanguageService.T("当前");
                RemainingText.Text = LanguageService.T("不限时");
                RemainingText.Foreground = Brushes.White;
            }
            else
            {
                CaptionText.Text = status.Kind == LimitKind.Weekly ? LanguageService.T("本周剩余") : LanguageService.T("今日剩余");
                RemainingText.Text = TimeFormat.Remaining(status.RemainingSeconds);
                RemainingText.Foreground = Brushes.White;
            }

            if (!IsVisible) Show();
            Topmost = true;
        }
        catch (Exception ex)
        {
            Log.Error(LanguageService.T("更新游戏悬浮窗失败。"), ex);
            HideOverlay();
        }
    }

    private void ActivateOverlay()
    {
        if (!IsVisible) Show();
        Topmost = true;
    }

    private void HideOverlay()
    {
        if (IsVisible) Hide();
    }

    private void ApplySavedPosition(bool saveDefault = false)
    {
        var config = _services.Config.Snapshot();
        if (config.OverlayDockEdge is >= 1 and <= 4)
        {
            _dockEdge = config.OverlayDockEdge;
            _dockOffset = config.OverlayDockOffset;
            ApplyDockPosition(folded: true);
            _positionSet = true;
            return;
        }

        _dockEdge = 0;
        if (config.OverlayLeft >= 0 && config.OverlayTop >= 0)
        {
            SetFolded(false);
            Left = ClampX(config.OverlayLeft);
            Top = ClampY(config.OverlayTop);
            _positionSet = true;
            return;
        }

        SetFolded(false);
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 20;
        Top = work.Top + 20;
        _positionSet = true;
        if (saveDefault) SavePosition();
    }

    private void SavePosition()
    {
        if (!_positionSet || double.IsNaN(Left) || double.IsNaN(Top)) return;

        const double snapDistance = 48;
        var work = SystemParameters.WorkArea;
        var width = _folded ? 26 : Width;
        var height = _folded ? 62 : Math.Max(ActualHeight, 70);
        var distances = new[]
        {
            (Edge: 1, Distance: Math.Abs(Left - work.Left)),
            (Edge: 2, Distance: Math.Abs(work.Right - (Left + width))),
            (Edge: 3, Distance: Math.Abs(Top - work.Top)),
            (Edge: 4, Distance: Math.Abs(work.Bottom - (Top + height)))
        };
        var nearest = distances.OrderBy(d => d.Distance).First();

        if (nearest.Distance <= snapDistance)
        {
            _dockEdge = nearest.Edge;
            _dockOffset = _dockEdge is 1 or 2
                ? Math.Clamp(Top - work.Top, 8, Math.Max(8, work.Height - height - 8))
                : Math.Clamp(Left - work.Left, 8, Math.Max(8, work.Width - width - 8));
            ApplyDockPosition(folded: true);
            SaveDockPosition();
        }
        else
        {
            _dockEdge = 0;
            SetFolded(false);
            _services.Config.Update(c =>
            {
                c.OverlayDockEdge = 0;
                c.OverlayDockOffset = 0;
                c.OverlayLeft = Math.Round(Left);
                c.OverlayTop = Math.Round(Top);
            });
        }
    }

    private void SaveDockPosition()
    {
        _services.Config.Update(c =>
        {
            c.OverlayDockEdge = _dockEdge;
            c.OverlayDockOffset = _dockOffset;
            c.OverlayLeft = Math.Round(Left);
            c.OverlayTop = Math.Round(Top);
        });
    }

    private void ApplyDockPosition(bool folded)
    {
        var work = SystemParameters.WorkArea;
        if (folded)
        {
            SetFolded(true);
        }
        else
        {
            SetFolded(false);
        }

        var width = _folded ? 26 : Width;
        var height = _folded ? 62 : Math.Max(ActualHeight, 70);
        switch (_dockEdge)
        {
            case 1:
                Left = work.Left;
                Top = work.Top + _dockOffset;
                break;
            case 2:
                Left = work.Right - width;
                Top = work.Top + _dockOffset;
                break;
            case 3:
                Top = work.Top;
                Left = work.Left + _dockOffset;
                break;
            case 4:
                Top = work.Bottom - height;
                Left = work.Left + _dockOffset;
                break;
        }

        _dockOffset = _dockEdge is 1 or 2
            ? Math.Clamp(Top - work.Top, 8, Math.Max(8, work.Height - height - 8))
            : Math.Clamp(Left - work.Left, 8, Math.Max(8, work.Width - width - 8));
    }

    private void SetFolded(bool folded)
    {
        _folded = folded;
        FullContent.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
        FoldedHandle.Visibility = folded ? Visibility.Visible : Visibility.Collapsed;
        RootBorder.Padding = folded ? new Thickness(0) : new Thickness(13, 10, 12, 10);
        SizeToContent = folded ? SizeToContent.Manual : SizeToContent.Height;
        Width = folded ? 26 : 230;
        if (folded)
        {
            Height = 62;
        }
        else
        {
            ClearValue(HeightProperty);
        }
    }

    private void ExpandOverlay()
    {
        _hoverFoldTimer.Stop();
        if (_folded)
        {
            ApplyDockPosition(folded: false);
        }

        Topmost = true;
    }

    private void Root_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoverFoldTimer.Stop();
        if (_folded) ExpandOverlay();
    }

    private void Root_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_dockEdge != 0 && !_dragging)
        {
            _hoverFoldTimer.Start();
        }
    }

    private void FoldedHandle_MouseEnter(object sender, MouseEventArgs e)
    {
        ExpandOverlay();
    }

    private void HoverFoldTick()
    {
        _hoverFoldTimer.Stop();
        if (_dragging || _dockEdge == 0) return;
        if (IsMouseOver) return;
        ApplyDockPosition(folded: true);
    }

    private static double ClampX(double value)
    {
        var left = SystemParameters.VirtualScreenLeft;
        var right = left + SystemParameters.VirtualScreenWidth;
        return Math.Clamp(value, left - 100, Math.Max(left - 100, right - 80));
    }

    private static double ClampY(double value)
    {
        var top = SystemParameters.VirtualScreenTop;
        var bottom = top + SystemParameters.VirtualScreenHeight;
        return Math.Clamp(value, top - 40, Math.Max(top - 40, bottom - 50));
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        Log.Info(LanguageService.T("悬浮窗拖动开始。"));
        _hoverFoldTimer.Stop();
        if (_folded) ExpandOverlay();
        _dragging = true;
        _dragOffset = e.GetPosition(this);
        _dragTimer.Start();
        e.Handled = true;
    }

    private void DragTimerTick()
    {
        if (!_dragging)
        {
            _dragTimer.Stop();
            return;
        }

        if ((GetAsyncKeyState(0x01) & 0x8000) == 0)
        {
            _dragging = false;
            _dragTimer.Stop();
            SavePosition();
            Log.Info(LanguageService.T("悬浮窗拖动结束。"));
            return;
        }

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget == null) return;
        var cursor = new Point(
            System.Windows.Forms.Cursor.Position.X,
            System.Windows.Forms.Cursor.Position.Y);
        var dip = source.CompositionTarget.TransformFromDevice.Transform(cursor);
        Left = ClampX(dip.X - _dragOffset.X);
        Top = ClampY(dip.Y - _dragOffset.Y);
        _positionSet = true;
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        // Dragging is polled from DragTimerTick so it still works if the
        // overlay loses mouse capture while the game has focus.
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _dragTimer.Stop();
        SavePosition();
        Log.Info(LanguageService.T("悬浮窗拖动结束。"));
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _dragTimer.Stop();
        _hoverFoldTimer.Stop();
        base.OnClosed(e);
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
