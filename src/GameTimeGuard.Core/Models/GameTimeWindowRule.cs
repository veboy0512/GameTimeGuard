namespace GameTimeGuard.Models;

public enum GameDayKind
{
    EveryDay,
    Workday,
    RestDay
}

public sealed class GameTimeWindowRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public GameDayKind DayKind { get; set; } = GameDayKind.EveryDay;
    public string Start { get; set; } = "22:00";
    public string End { get; set; } = "06:00";
    public bool Enabled { get; set; } = true;

    public GameTimeWindowRule Clone() => new()
    {
        Id = Id,
        DayKind = DayKind,
        Start = Start,
        End = End,
        Enabled = Enabled
    };

    public string DayKindText => DayKind switch
    {
        GameDayKind.Workday => "工作日",
        GameDayKind.RestDay => "休息日",
        _ => "每天"
    };

    public string TimeText => $"{Start} - {End}";
}
