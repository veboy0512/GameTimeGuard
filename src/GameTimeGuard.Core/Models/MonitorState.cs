namespace GameTimeGuard.Models;

public sealed class MonitorState
{
    public string StatusTitle { get; init; } = "未检测到游戏";
    public string StatusDetail { get; init; } = "只统计游戏窗口位于前台的时间。";
    public bool IsTracking { get; init; }
    public bool IsLocked { get; init; }
    public LimitKind LockKind { get; init; }
    public GameInfo? CurrentGame { get; init; }
    public string? RunningGameName { get; init; }
    public string? ExcludedReason { get; init; }
    public DateTime UpdatedAt { get; init; } = DateTime.Now;

    public static MonitorState Empty { get; } = new();
}

public sealed class WarningEventArgs : EventArgs
{
    public WarningEventArgs(string gameName, double remainingSeconds, double todaySeconds)
    {
        GameName = gameName;
        RemainingSeconds = remainingSeconds;
        TodaySeconds = todaySeconds;
    }

    public string GameName { get; }
    public double RemainingSeconds { get; }
    public double TodaySeconds { get; }
}

public sealed class LimitEventArgs : EventArgs
{
    public LimitEventArgs(LimitKind kind, DateTime resetAt, double todaySeconds, double weekSeconds)
    {
        Kind = kind;
        ResetAt = resetAt;
        TodaySeconds = todaySeconds;
        WeekSeconds = weekSeconds;
    }

    public LimitKind Kind { get; }
    public DateTime ResetAt { get; }
    public double TodaySeconds { get; }
    public double WeekSeconds { get; }
}

public sealed class GameBlockedEventArgs : EventArgs
{
    public GameBlockedEventArgs(string gameName, string message)
    {
        GameName = gameName;
        Message = message;
    }

    public string GameName { get; }
    public string Message { get; }
}

public sealed class TimeWindowEventArgs : EventArgs
{
    public TimeWindowEventArgs(string message, DateTime startAt, DateTime endAt)
    {
        Message = message;
        StartAt = startAt;
        EndAt = endAt;
    }

    public string Message { get; }
    public DateTime StartAt { get; }
    public DateTime EndAt { get; }
}
