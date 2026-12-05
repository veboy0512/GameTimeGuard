namespace GameTimeGuard.Models;

public enum LimitKind
{
    None,
    Daily,
    Weekly
}

public sealed class LimitStatus
{
    public double TodaySeconds { get; init; }
    public double WeekSeconds { get; init; }
    public double DailyLimitSeconds { get; init; }
    public double WeeklyLimitSeconds { get; init; }
    public bool WeeklyEnabled { get; init; }
    public bool DailyLimitEnabled => DailyLimitSeconds > 0;
    public bool IsLocked => Kind != LimitKind.None;
    public LimitKind Kind { get; init; }
    public double RemainingSeconds { get; init; }
    public double RemainingTodaySeconds { get; init; }
    public double RemainingWeekSeconds { get; init; }
    public DateTime ResetAt { get; init; }

    public double ProgressPercent
    {
        get
        {
            if (!DailyLimitEnabled) return 0;
            return Math.Clamp(TodaySeconds / DailyLimitSeconds * 100, 0, 100);
        }
    }

    public double WeekProgressPercent
    {
        get
        {
            if (!WeeklyEnabled || WeeklyLimitSeconds <= 0) return 0;
            return Math.Clamp(WeekSeconds / WeeklyLimitSeconds * 100, 0, 100);
        }
    }
}

public static class LimitEvaluator
{
    public static LimitStatus Evaluate(AppConfig config, UsageDatabase db, DateTime now)
    {
        var today = db.GetDaySeconds(now);
        var week = db.GetWeekSeconds(now);
        var dailyLimit = Math.Max(0, config.DailyLimitMinutes) * 60d;
        var weeklyLimit = config.WeeklyLimitEnabled
            ? Math.Max(0, config.WeeklyLimitMinutes) * 60d
            : 0d;

        var dailyHit = dailyLimit > 0 && today + 0.001 >= dailyLimit;
        var weeklyHit = weeklyLimit > 0 && week + 0.001 >= weeklyLimit;

        // If both limits are hit, the weekly limit is the one that keeps the
        // user locked in for longer, so report it as the primary reason.
        var kind = weeklyHit ? LimitKind.Weekly : dailyHit ? LimitKind.Daily : LimitKind.None;
        var remainingToday = dailyLimit > 0 ? Math.Max(0, dailyLimit - today) : double.MaxValue;
        var remainingWeek = weeklyLimit > 0 ? Math.Max(0, weeklyLimit - week) : double.MaxValue;
        var remaining = Math.Min(remainingToday, remainingWeek);

        DateTime resetAt;
        if (kind == LimitKind.Weekly)
        {
            resetAt = UsageDatabase.WeekStart(now).AddDays(7);
        }
        else
        {
            resetAt = now.Date.AddDays(1);
        }

        return new LimitStatus
        {
            TodaySeconds = today,
            WeekSeconds = week,
            DailyLimitSeconds = dailyLimit,
            WeeklyLimitSeconds = weeklyLimit,
            WeeklyEnabled = config.WeeklyLimitEnabled,
            Kind = kind,
            RemainingSeconds = kind == LimitKind.None ? remaining : 0,
            RemainingTodaySeconds = remainingToday,
            RemainingWeekSeconds = remainingWeek,
            ResetAt = resetAt
        };
    }
}
