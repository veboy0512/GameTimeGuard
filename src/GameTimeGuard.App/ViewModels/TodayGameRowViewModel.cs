using GameTimeGuard.Services;

namespace GameTimeGuard.App.ViewModels;

public sealed class TodayGameRowViewModel : ObservableObject
{
    private string _timeText = LanguageService.T("0 分钟");
    private double _share;

    public TodayGameRowViewModel(string id, string name, string sourceLabel)
    {
        Id = id;
        Name = name;
        SourceLabel = sourceLabel;
    }

    public string Id { get; }
    public string Name { get; }
    public string SourceLabel { get; }

    public string TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    public double Share
    {
        get => _share;
        private set => SetProperty(ref _share, value);
    }

    public void Update(double seconds, double totalSeconds)
    {
        TimeText = seconds < 1 ? LanguageService.T("不到 1 分钟") : TimeFormat.Friendly(seconds);
        Share = totalSeconds <= 0 ? 0 : Math.Clamp(seconds / totalSeconds * 100, 0, 100);
    }
}
