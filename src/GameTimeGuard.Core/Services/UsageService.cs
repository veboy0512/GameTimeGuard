using GameTimeGuard.Models;

namespace GameTimeGuard.Services;

public sealed class UsageService
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly UsageDatabase _db;
    private bool _dirty;
    private DateTime _lastSaveUtc = DateTime.MinValue;

    public UsageService(string path)
    {
        _path = path;
        _db = JsonFileStore.Load(path, () => new UsageDatabase());
        _db.Days ??= new Dictionary<string, DayUsage>(StringComparer.Ordinal);
        _db.Prune(DateTime.Now);
    }

    public void Record(GameInfo game, double seconds, DateTime now)
    {
        if (game == null || seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
        lock (_gate)
        {
            var day = _db.GetOrCreateDay(now);
            day.TotalSeconds += seconds;
            day.GameSeconds.TryGetValue(game.Id, out var existing);
            day.GameSeconds[game.Id] = existing + seconds;
            _db.LastUpdatedUtc = DateTime.UtcNow;
            _dirty = true;
        }
    }

    public LimitStatus GetLimitStatus(AppConfig config, DateTime now)
    {
        lock (_gate)
        {
            return LimitEvaluator.Evaluate(config, _db, now);
        }
    }

    public IReadOnlyDictionary<string, double> GetTodayGameSeconds(DateTime now)
    {
        lock (_gate)
        {
            return _db.GetDayGameSeconds(now);
        }
    }

    public IReadOnlyList<DayUsage> GetRecentDays(DateTime now, int count)
    {
        lock (_gate)
        {
            return _db.GetRecentDays(now, count);
        }
    }

    public double GetDaySeconds(DateTime date)
    {
        lock (_gate)
        {
            return _db.GetDaySeconds(date);
        }
    }

    public void SaveIfDirty(TimeSpan minInterval)
    {
        lock (_gate)
        {
            if (!_dirty || DateTime.UtcNow - _lastSaveUtc < minInterval) return;
            SaveLocked();
        }
    }

    public void Save()
    {
        lock (_gate)
        {
            if (!_dirty) return;
            SaveLocked();
        }
    }

    private void SaveLocked()
    {
        try
        {
            _db.Prune(DateTime.Now);
            JsonFileStore.Save(_path, _db);
            _dirty = false;
            _lastSaveUtc = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            Log.Error("保存用量数据失败。", ex);
        }
    }
}
