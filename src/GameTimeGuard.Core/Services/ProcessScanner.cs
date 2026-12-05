using System.Diagnostics;

namespace GameTimeGuard.Services;

public sealed record ProcessEntry(int ProcessId, string ProcessName, string? ExecutablePath);

public sealed class ProcessScanner
{
    private readonly object _gate = new();
    private List<ProcessEntry> _cache = new();
    private DateTime _cacheAt = DateTime.MinValue;

    public IReadOnlyList<ProcessEntry> GetProcesses(bool force = false)
    {
        lock (_gate)
        {
            if (!force && DateTime.UtcNow - _cacheAt < TimeSpan.FromMilliseconds(1200) && _cache.Count > 0)
            {
                return _cache;
            }

            var result = new List<ProcessEntry>(256);
            Process[] processes;
            try
            {
                processes = Process.GetProcesses();
            }
            catch (Exception ex)
            {
                Log.Error("枚举进程失败。", ex);
                return _cache;
            }

            foreach (var process in processes)
            {
                try
                {
                    if (process.Id <= 4 || process.Id == Environment.ProcessId) continue;
                    var name = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (name is "Idle" or "System" or "Registry" or "Memory Compression" or "Secure System")
                    {
                        continue;
                    }

                    var path = Interop.NativeMethods.TryGetProcessPath(process.Id);
                    result.Add(new ProcessEntry(process.Id, name, path));
                }
                catch
                {
                    // The process may have exited between enumeration and inspection.
                }
                finally
                {
                    process.Dispose();
                }
            }

            _cache = result;
            _cacheAt = DateTime.UtcNow;
            return _cache;
        }
    }

    public IReadOnlyList<MatchedProcess> FindMatchingGames(
        IReadOnlyList<Models.GameInfo> games,
        GameMatcher matcher)
    {
        var result = new List<MatchedProcess>();
        foreach (var process in GetProcesses())
        {
            var game = matcher.MatchProcess(process.ExecutablePath, process.ProcessName, games);
            if (game != null)
            {
                result.Add(new MatchedProcess(game, process));
            }
        }

        return result;
    }

    public Process? TryGetProcess(int pid)
    {
        try
        {
            return Process.GetProcessById(pid);
        }
        catch
        {
            return null;
        }
    }
}

public sealed record MatchedProcess(Models.GameInfo Game, ProcessEntry Process);
