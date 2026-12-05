using System.Globalization;
using System.Text.Json.Serialization;

namespace GameTimeGuard.Models;

public sealed class UsageDatabase
{
    public int Version { get; set; } = 1;
    public Dictionary<string, DayUsage> Days { get; set; } = new(StringComparer.Ordinal);
    public DateTime? LastUpdatedUtc { get; set; }

    public static string KeyFor(DateTime localDate) =>
        localDate.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public DayUsage GetOrCreateDay(DateTime localDate)
    {
        var key = KeyFor(localDate);
        if (!Days.TryGetValue(key, out var day) || day == null)
        {
            day = new DayUsage { Date = key };
            Days[key] = day;
        }

        day.GameSeconds ??= new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        return day;
    }

    public double GetDaySeconds(DateTime localDate)
    {
        return Days.TryGetValue(KeyFor(localDate), out var day) && day != null
            ? Math.Max(0, day.TotalSeconds)
            : 0;
    }

    public IReadOnlyDictionary<string, double> GetDayGameSeconds(DateTime localDate)
    {
        if (Days.TryGetValue(KeyFor(localDate), out var day) && day?.GameSeconds != null)
        {
            return new Dictionary<string, double>(day.GameSeconds, StringComparer.OrdinalIgnoreCase);
        }

        return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    }

    public static DateTime WeekStart(DateTime localDate)
    {
        var date = localDate.Date;
        var offset = ((int)date.DayOfWeek + 6) % 7; // Monday = 0
        return date.AddDays(-offset);
    }

    public double GetWeekSeconds(DateTime localDate)
    {
        var start = WeekStart(localDate);
        var total = 0d;
        for (var i = 0; i < 7; i++)
        {
            total += GetDaySeconds(start.AddDays(i));
        }

        return total;
    }

    public IReadOnlyList<DayUsage> GetRecentDays(DateTime localDate, int count)
    {
        var result = new List<DayUsage>(count);
        for (var i = count - 1; i >= 0; i--)
        {
            var date = localDate.Date.AddDays(-i);
            var key = KeyFor(date);
            if (Days.TryGetValue(key, out var day) && day != null)
            {
                result.Add(new DayUsage
                {
                    Date = key,
                    TotalSeconds = Math.Max(0, day.TotalSeconds),
                    GameSeconds = new Dictionary<string, double>(
                        day.GameSeconds ?? new Dictionary<string, double>(),
                        StringComparer.OrdinalIgnoreCase)
                });
            }
            else
            {
                result.Add(new DayUsage { Date = key });
            }
        }

        return result;
    }

    public void Prune(DateTime localDate, int keepDays = 400)
    {
        var oldest = KeyFor(localDate.Date.AddDays(-keepDays));
        var remove = Days.Keys
            .Where(k => string.CompareOrdinal(k, oldest) < 0)
            .ToList();
        foreach (var key in remove) Days.Remove(key);
    }
}

public sealed class DayUsage
{
    public string Date { get; set; } = string.Empty;
    public double TotalSeconds { get; set; }
    public Dictionary<string, double> GameSeconds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
