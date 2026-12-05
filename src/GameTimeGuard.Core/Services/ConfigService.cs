using GameTimeGuard.Models;

namespace GameTimeGuard.Services;

public sealed class ConfigService
{
    private readonly object _gate = new();
    private readonly string _path;
    private AppConfig _config;

    public ConfigService(string path)
    {
        _path = path;
        _config = JsonFileStore.Load(path, () => new AppConfig());
        _config.Normalize();
        SaveLocked();
    }

    public event EventHandler? Changed;

    public AppConfig Snapshot()
    {
        lock (_gate)
        {
            return _config.Clone();
        }
    }

    public void Update(Action<AppConfig> mutate)
    {
        if (mutate == null) throw new ArgumentNullException(nameof(mutate));
        lock (_gate)
        {
            mutate(_config);
            _config.Normalize();
            SaveLocked();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Save()
    {
        lock (_gate)
        {
            SaveLocked();
        }
    }

    private void SaveLocked()
    {
        try
        {
            JsonFileStore.Save(_path, _config);
        }
        catch (Exception ex)
        {
            Log.Error("保存配置失败。", ex);
        }
    }
}
