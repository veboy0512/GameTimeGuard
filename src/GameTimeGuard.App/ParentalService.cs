using System.Diagnostics;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public sealed class ParentalService
{
    public static readonly TimeSpan UnlockDuration = TimeSpan.FromMinutes(10);

    private readonly ConfigService _config;
    private readonly GuardianClient _client;
    private DateTime _unlockUntil = DateTime.MinValue;

    public ParentalService(ConfigService config)
    {
        _config = config;
        _client = new GuardianClient();
    }

    public bool ServiceAvailable { get; private set; }
    public bool Enabled { get; private set; }
    public bool Locked { get; private set; }
    public GuardStatus? Status { get; private set; }
    public DateTime UnlockUntil => _unlockUntil;
    public bool IsEditable => !Enabled || !Locked;

    public void Refresh()
    {
        var status = _client.GetStatus();
        Status = status;
        if (status == null)
        {
            ServiceAvailable = false;
            var local = _config.Snapshot().ParentalEnabled;
            Enabled = local;
            Locked = local;
            _unlockUntil = DateTime.MinValue;
            return;
        }

        ServiceAvailable = true;
        Enabled = status.Enabled;
        var configFlag = _config.Snapshot().ParentalEnabled;
        if (configFlag != status.Enabled)
        {
            _config.Update(c => c.ParentalEnabled = status.Enabled);
        }

        if (!Enabled)
        {
            Locked = false;
            _unlockUntil = DateTime.MinValue;
            return;
        }

        if (_unlockUntil > DateTime.Now)
        {
            Locked = false;
        }
        else
        {
            Locked = true;
            _unlockUntil = DateTime.MinValue;
        }
    }

    public GuardResponse Enable(string password)
    {
        var result = _client.Enable(password);
        if (result.Ok)
        {
            _config.Update(c => c.ParentalEnabled = true);
            ServiceAvailable = true;
            Enabled = true;
            Locked = false;
            _unlockUntil = DateTime.Now.Add(UnlockDuration);
        }

        return result;
    }

    public GuardResponse Unlock(string password)
    {
        var result = _client.Unlock(password);
        if (result.Ok)
        {
            ServiceAvailable = true;
            Enabled = true;
            Locked = false;
            _unlockUntil = DateTime.Now.Add(UnlockDuration);
        }

        return result;
    }

    public GuardResponse ChangePin(string oldPassword, string newPassword)
    {
        return _client.ChangePin(oldPassword, newPassword);
    }

    public GuardResponse Disable(string password)
    {
        var result = _client.Disable(password);
        if (result.Ok)
        {
            _config.Update(c => c.ParentalEnabled = false);
            ServiceAvailable = true;
            Enabled = false;
            Locked = false;
            _unlockUntil = DateTime.MinValue;
        }

        return result;
    }

    public void LockNow()
    {
        _unlockUntil = DateTime.MinValue;
        if (Enabled) Locked = true;
    }

    public bool StopGuardServiceElevated()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Stop-Service -Name GameTimeGuardGuard -Force\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var process = Process.Start(startInfo);
            if (process == null) return false;
            process.WaitForExit(15000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
