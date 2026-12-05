using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameTimeGuard.Services;

public static class Log
{
    private static readonly object Gate = new();
    private static long _lastSizeCheckTicks;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}{Environment.NewLine}{ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                AppPaths.EnsureCreated();
                var path = AppPaths.LogFile;
                var now = DateTime.Now;
                if (now.Ticks - _lastSizeCheckTicks > TimeSpan.TicksPerMinute)
                {
                    _lastSizeCheckTicks = now.Ticks;
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 1024 * 1024)
                    {
                        var old = path + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                }

                File.AppendAllText(
                    path,
                    $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take down the guard.
        }
    }
}

public static class JsonFileStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static T Load<T>(string path, Func<T> factory) where T : class
    {
        if (!File.Exists(path)) return factory();
        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            return JsonSerializer.Deserialize<T>(json, Options) ?? factory();
        }
        catch (Exception ex)
        {
            Log.Error($"读取 {path} 失败，尝试备份。", ex);
            var backup = path + ".bak";
            if (File.Exists(backup))
            {
                try
                {
                    var json = File.ReadAllText(backup, Encoding.UTF8);
                    var value = JsonSerializer.Deserialize<T>(json, Options);
                    if (value != null)
                    {
                        Log.Warn($"已从备份恢复 {path}。");
                        return value;
                    }
                }
                catch (Exception backupEx)
                {
                    Log.Error($"读取备份 {backup} 失败。", backupEx);
                }
            }

            try
            {
                var corrupt = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Copy(path, corrupt, true);
                Log.Warn($"已保留损坏文件副本：{corrupt}");
            }
            catch
            {
                // ignored
            }

            return factory();
        }
    }

    public static void Save<T>(string path, T value) where T : class
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(value, Options);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(temp, json, new UTF8Encoding(false));

        if (File.Exists(path))
        {
            try
            {
                File.Copy(path, path + ".bak", true);
            }
            catch
            {
                // A failed backup should not prevent the primary save.
            }
        }

        File.Move(temp, path, true);
    }
}
