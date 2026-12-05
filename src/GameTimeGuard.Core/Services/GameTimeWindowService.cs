using GameTimeGuard.Models;

namespace GameTimeGuard.Services;

public sealed record GameTimeWindowStatus(
    bool IsBlocked,
    string RuleText,
    DateTime StartAt,
    DateTime EndAt,
    GameTimeWindowRule? Rule);

public static class GameTimeWindowService
{
    public static GameTimeWindowStatus Evaluate(AppConfig config, DateTime now)
    {
        foreach (var rule in config.TimeWindowRules)
        {
            if (!rule.Enabled) continue;
            if (!TryParseTime(rule.Start, out var start) ||
                !TryParseTime(rule.End, out var end) ||
                start == end)
            {
                continue;
            }

            // A normal interval (08:00–12:00) belongs to the day it starts.
            if (start < end)
            {
                var from = now.Date + start;
                var to = now.Date + end;
                if (now >= from && now < to && MatchesDay(rule.DayKind, config, now.Date))
                {
                    return new GameTimeWindowStatus(true, Describe(rule), from, to, rule);
                }

                continue;
            }

            // An overnight interval (22:00–06:00) can start today, or yesterday.
            var todayStart = now.Date + start;
            if (now >= todayStart && MatchesDay(rule.DayKind, config, now.Date))
            {
                return new GameTimeWindowStatus(
                    true, Describe(rule), todayStart, todayStart.AddDays(1) + end, rule);
            }

            var yesterdayStart = now.Date.AddDays(-1) + start;
            var todayEnd = now.Date + end;
            if (now >= yesterdayStart && now < todayEnd &&
                MatchesDay(rule.DayKind, config, yesterdayStart.Date))
            {
                return new GameTimeWindowStatus(true, Describe(rule), yesterdayStart, todayEnd, rule);
            }
        }

        return new GameTimeWindowStatus(false, string.Empty, DateTime.MinValue, DateTime.MinValue, null);
    }

    public static bool IsWorkday(AppConfig config, DateTime date)
    {
        var key = date.ToString("yyyy-MM-dd");
        if (config.WorkdayDates.Contains(key, StringComparer.Ordinal)) return true;
        if (config.HolidayDates.Contains(key, StringComparer.Ordinal)) return false;
        return date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday;
    }

    public static string DescribeDay(GameDayKind kind) => kind switch
    {
        GameDayKind.Workday => "工作日",
        GameDayKind.RestDay => "休息日",
        _ => "每天"
    };

    private static bool MatchesDay(GameDayKind kind, AppConfig config, DateTime date)
    {
        return kind switch
        {
            GameDayKind.Workday => IsWorkday(config, date),
            GameDayKind.RestDay => !IsWorkday(config, date),
            _ => true
        };
    }

    private static bool TryParseTime(string value, out TimeSpan time)
    {
        return TimeSpan.TryParseExact(
            value,
            new[] { "h\\:mm", "hh\\:mm" },
            System.Globalization.CultureInfo.InvariantCulture,
            out time);
    }

    private static string Describe(GameTimeWindowRule rule)
    {
        return $"{rule.DayKindText} {rule.Start}–{rule.End} 禁止游戏";
    }
}
