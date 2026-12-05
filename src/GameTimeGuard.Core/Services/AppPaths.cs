using System.Text;

namespace GameTimeGuard.Services;

public static class AppPaths
{
    private static readonly object Gate = new();
    private static string? _root;

    public static string Root
    {
        get
        {
            lock (Gate)
            {
                _root ??= ResolveRoot();
                return _root;
            }
        }
    }

    public static string ConfigFile => Path.Combine(Root, "config.json");
    public static string UsageFile => Path.Combine(Root, "usage.json");
    public static string LogFile => Path.Combine(Root, "logs", "app.log");

    /// <summary>
    /// Selects the first writable data directory and creates it. Called once at
    /// application startup so a locked-down profile cannot prevent startup.
    /// </summary>
    public static void Initialize()
    {
        lock (Gate)
        {
            _root ??= ResolveRoot();
            Directory.CreateDirectory(_root);
            Directory.CreateDirectory(Path.Combine(_root, "logs"));
        }
    }

    public static void EnsureCreated()
    {
        var root = Root;
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "logs"));
    }

    private static string ResolveRoot()
    {
        var explicitRoot = Environment.GetEnvironmentVariable("GAMETIMEGUARD_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(explicitRoot))
        {
            var normalized = Normalize(explicitRoot!);
            if (TryPrepare(normalized, out var error)) return normalized;
            throw new IOException(
                $"GAMETIMEGUARD_DATA_DIR 指定的数据目录不可写：{normalized}\n{error}");
        }

        var baseDirectory = AppContext.BaseDirectory;
        var candidates = new List<string>();

        // A portable marker keeps data next to the app, which is useful when the
        // app runs from a USB drive or a folder that can be moved as a whole.
        if (File.Exists(Path.Combine(baseDirectory, "portable.mode")))
        {
            candidates.Add(Path.Combine(baseDirectory, "GameTimeGuardData"));
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            candidates.Add(Path.Combine(localAppData, "GameTimeGuard"));
        }

        // Fallback for restricted profiles and sandboxed environments where
        // %LocalAppData% cannot be written.
        candidates.Add(Path.Combine(baseDirectory, "GameTimeGuardData"));

        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(roamingAppData))
        {
            candidates.Add(Path.Combine(roamingAppData, "GameTimeGuard"));
        }

        candidates.Add(Path.Combine(Path.GetTempPath(), "GameTimeGuard"));

        var tried = new List<string>();
        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var normalized = Normalize(candidate);
            tried.Add(normalized);
            if (TryPrepare(normalized, out _)) return normalized;
        }

        throw new IOException(
            "无法创建可写的数据目录。请把整个程序文件夹移动到桌面或其他可写位置后重试。\n\n" +
            "已尝试：\n" + string.Join("\n", tried));
    }

    private static bool TryPrepare(string directory, out string error)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var logDirectory = Path.Combine(directory, "logs");
            Directory.CreateDirectory(logDirectory);

            var probe = Path.Combine(directory, ".gtg-write-test-" + Guid.NewGuid().ToString("N"));
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = Encoding.UTF8.GetBytes("ok");
                stream.Write(bytes, 0, bytes.Length);
            }

            File.Delete(probe);
            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\', '/');
        }
        catch
        {
            return path.Trim().TrimEnd('\\', '/');
        }
    }
}
