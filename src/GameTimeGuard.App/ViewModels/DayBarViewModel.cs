using System.Windows.Media;
using GameTimeGuard.Services;
using Brush = System.Windows.Media.Brush;

namespace GameTimeGuard.App.ViewModels;

public sealed class DayBarViewModel : ObservableObject
{
    private double _barHeight;
    private string _totalText = LanguageService.T("0 分钟");
    private string _minutesText = "0";
    private string _percentText = "0%";
    private double _sharePercent;
    private bool _isToday;

    public DateTime Date { get; init; }
    public string DayLabel { get; init; } = string.Empty;
    public string DateLabel { get; init; } = string.Empty;
    public double Seconds { get; init; }

    public double BarHeight
    {
        get => _barHeight;
        set => SetProperty(ref _barHeight, value);
    }

    public string TotalText
    {
        get => _totalText;
        set => SetProperty(ref _totalText, value);
    }

    public string MinutesText
    {
        get => _minutesText;
        set => SetProperty(ref _minutesText, value);
    }

    public string PercentText
    {
        get => _percentText;
        set => SetProperty(ref _percentText, value);
    }

    public double SharePercent
    {
        get => _sharePercent;
        set => SetProperty(ref _sharePercent, value);
    }

    public bool IsToday
    {
        get => _isToday;
        set
        {
            if (SetProperty(ref _isToday, value)) OnPropertyChanged(nameof(BarBrush));
        }
    }

    public Brush BarBrush => IsToday ? UiBrushes.Accent : UiBrushes.LightIndigo;
    public string Tooltip => $"{DateLabel} {DayLabel} · {TotalText}";
}
