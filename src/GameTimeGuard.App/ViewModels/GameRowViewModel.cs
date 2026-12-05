using GameTimeGuard.Models;
using GameTimeGuard.Services;

namespace GameTimeGuard.App.ViewModels;

public sealed class GameRowViewModel : ObservableObject
{
    private readonly Action<GameRowViewModel, bool> _onEnabledChanged;
    private string _todayText = LanguageService.T("0 分钟");

    public GameRowViewModel(GameInfo game, Action<GameRowViewModel, bool> onEnabledChanged)
    {
        Game = game;
        _onEnabledChanged = onEnabledChanged;
    }

    public GameInfo Game { get; }
    public string Id => Game.Id;
    public string Name => Game.Name;
    public string SourceLabel => Game.SourceLabel;
    public string PathText => Game.DisplayPath;
    public bool IsAvailable => Game.PathExists;
    public bool CanRemove => Game.IsManual || !Game.PathExists;

    public bool Enabled
    {
        get => Game.Enabled;
        set
        {
            if (Game.Enabled == value) return;
            Game.Enabled = value;
            OnPropertyChanged();
            _onEnabledChanged(this, value);
        }
    }

    public string TodayText
    {
        get => _todayText;
        set => SetProperty(ref _todayText, value);
    }
}
