using System.Text.Json.Serialization;

namespace GameTimeGuard.Models;

public enum GameSource
{
    Steam,
    Epic,
    BattleNet,
    Xbox,
    GameBar,
    Installed,
    Manual
}

public enum GameMatchMode
{
    /// <summary>Count any non-launcher process running from the install directory.</summary>
    InstallDirectory,

    /// <summary>Only count the exact executable that was selected.</summary>
    ExactExecutable,

    /// <summary>Only count a process by image name (used for unusual launchers).</summary>
    ProcessName
}

public sealed class GameInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public GameSource Source { get; set; } = GameSource.Manual;
    public GameMatchMode MatchMode { get; set; } = GameMatchMode.InstallDirectory;
    public string InstallDirectory { get; set; } = string.Empty;
    public List<string> Executables { get; set; } = new();
    public string? MainExecutable { get; set; }
    public bool Enabled { get; set; } = true;
    public bool IsManual { get; set; }
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastSeenUtc { get; set; }

    [JsonIgnore]
    public string SourceLabel => Source switch
    {
        GameSource.Steam => "Steam",
        GameSource.Epic => "Epic",
        GameSource.BattleNet => "战网",
        GameSource.Xbox => "Xbox",
        GameSource.GameBar => "Windows",
        GameSource.Installed => "本机",
        _ => "手动"
    };

    [JsonIgnore]
    public string DisplayPath
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(MainExecutable)) return MainExecutable!;
            if (!string.IsNullOrWhiteSpace(InstallDirectory)) return InstallDirectory;
            return Executables.FirstOrDefault() ?? string.Empty;
        }
    }

    [JsonIgnore]
    public bool PathExists
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(MainExecutable) && File.Exists(MainExecutable)) return true;
            if (!string.IsNullOrWhiteSpace(InstallDirectory) && Directory.Exists(InstallDirectory)) return true;
            return Executables.Any(File.Exists);
        }
    }

    public GameInfo Clone()
    {
        return new GameInfo
        {
            Id = Id,
            Name = Name,
            Source = Source,
            MatchMode = MatchMode,
            InstallDirectory = InstallDirectory,
            Executables = new List<string>(Executables ?? new List<string>()),
            MainExecutable = MainExecutable,
            Enabled = Enabled,
            IsManual = IsManual,
            AddedUtc = AddedUtc,
            LastSeenUtc = LastSeenUtc
        };
    }
}
