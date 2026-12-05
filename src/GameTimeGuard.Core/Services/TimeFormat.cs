namespace GameTimeGuard.Services;

public static class TimeFormat
{
    public static bool UseEnglish { get; set; }

    public static string Clock(double seconds)
    {
        var total = Math.Max(0, (long)Math.Floor(seconds));
        var h = total / 3600;
        var m = total % 3600 / 60;
        var s = total % 60;
        return h > 0 ? $"{h:00}:{m:00}:{s:00}" : $"{m:00}:{s:00}";
    }

    public static string Friendly(double seconds, bool roundUp = false)
    {
        if (seconds <= 0) return UseEnglish ? "0 min" : "0 分钟";
        var minutes = roundUp
            ? (int)Math.Ceiling(seconds / 60d)
            : (int)Math.Floor(seconds / 60d);

        if (minutes < 1) return roundUp
            ? (UseEnglish ? "1 min" : "1 分钟")
            : (UseEnglish ? "Less than 1 min" : "不到 1 分钟");
        if (minutes < 60) return UseEnglish ? $"{minutes} min" : $"{minutes} 分钟";

        var hours = minutes / 60;
        var rest = minutes % 60;
        if (UseEnglish) return rest == 0 ? $"{hours} hr" : $"{hours} hr {rest} min";
        return rest == 0 ? $"{hours} 小时" : $"{hours} 小时 {rest} 分";
    }

    public static string Remaining(double seconds)
    {
        if (double.IsInfinity(seconds) || seconds >= int.MaxValue)
        {
            return UseEnglish ? "Unlimited" : "不限额";
        }

        if (seconds <= 0) return UseEnglish ? "0 min" : "0 分钟";
        return Friendly(seconds, roundUp: true);
    }

    public static string TimeOfDay(DateTime time) => time.ToString("HH:mm");

    public static string DateLabel(DateTime date)
    {
        var today = DateTime.Today;
        if (date.Date == today) return UseEnglish ? "Today" : "今天";
        if (date.Date == today.AddDays(-1)) return UseEnglish ? "Yesterday" : "昨天";
        return date.ToString("M/d");
    }

    public static string Weekday(DateTime date) => date.ToString("ddd");
}
